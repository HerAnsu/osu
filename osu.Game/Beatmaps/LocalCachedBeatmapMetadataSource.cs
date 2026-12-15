// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using osu.Framework.Development;
using osu.Framework.IO.Network;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Database;
using SharpCompress.Compressors;
using SharpCompress.Compressors.BZip2;
using SQLitePCL;

namespace osu.Game.Beatmaps
{
    /// <summary>
    /// Performs online metadata lookups using a copy of a database containing metadata for a large subset of beatmaps (stored to <see cref="cache_database_name"/>).
    /// The database will be asynchronously downloaded - if not already present locally - when this component is constructed.
    /// </summary>
    public class LocalCachedBeatmapMetadataSource : IOnlineBeatmapMetadataSource
    {
        private readonly Storage storage;

        private FileWebRequest? cacheDownloadRequest;
        private Task? ongoingFetchTask;

        private const string cache_database_name = @"online.db";

        private readonly object queryLock = new object();
        private SqliteConnection? cachedConnection;
        private int? cachedSchemaVersion;
        private SqliteCommand? cachedChecksumCommand;
        private SqliteCommand? cachedFilenameCommand;
        private SqliteCommand? cachedTagsCommand;

        public LocalCachedBeatmapMetadataSource(Storage storage)
        {
            try
            {
                // required to initialise native SQLite libraries on some platforms.
                Batteries_V2.Init();
                raw.sqlite3_config(2 /*SQLITE_CONFIG_MULTITHREAD*/);
            }
            catch
            {
                // may fail if platform not supported.
            }

            this.storage = storage;

            if (shouldFetchCache())
                FetchCache();
        }

        private bool shouldFetchCache()
        {
            // avoid downloading / using cache for unit tests.
            if (DebugUtils.IsNUnitRunning)
                return false;

            if (!storage.Exists(cache_database_name))
            {
                log(@"Fetching local cache because it does not exist.");
                return true;
            }

            // periodically update the cache to include newer beatmaps.
            var fileInfo = new FileInfo(storage.GetFullPath(cache_database_name));

            if (fileInfo.LastWriteTime < DateTime.Now.AddMonths(-1))
            {
                log($@"Refetching local cache because it was last written to on {fileInfo.LastWriteTime}.");
                return true;
            }

            return false;
        }

        public bool Available =>
            // no download in progress.
            cacheDownloadRequest == null
            // cached database exists on disk (skip filesystem stat if already open).
            && (cachedConnection != null || storage.Exists(cache_database_name));

        public bool TryLookup(BeatmapInfo beatmapInfo, [NotNullWhen(true)] out OnlineBeatmapMetadata? onlineMetadata)
        {
            Debug.Assert(beatmapInfo.BeatmapSet != null);

            if (!Available)
            {
                onlineMetadata = null;
                return false;
            }

            if (string.IsNullOrEmpty(beatmapInfo.MD5Hash)
                && string.IsNullOrEmpty(beatmapInfo.Path))
            {
                onlineMetadata = null;
                return false;
            }

            try
            {
                lock (queryLock)
                {
                    if (!Available)
                    {
                        onlineMetadata = null;
                        return false;
                    }

                    ensureConnection();

                    switch (cachedSchemaVersion)
                    {
                        // can be removed 20270527
                        case 3:
                            return queryPreparedCache(beatmapInfo, version4: false, out onlineMetadata);

                        case 4:
                            return queryPreparedCache(beatmapInfo, version4: true, out onlineMetadata);
                    }
                }

                onlineMetadata = null;
                return false;
            }
            catch (SqliteException sqliteException)
            {
                onlineMetadata = null;

                // There have been cases where the user's local database is corrupt.
                // Let's attempt to identify these cases and re-initialise the local cache.
                switch (sqliteException.SqliteErrorCode)
                {
                    case 26: // SQLITE_NOTADB
                    case 11: // SQLITE_CORRUPT
                        // only attempt purge & re-download if there is no other refetch in progress
                        if (cacheDownloadRequest != null)
                            return false;

                        tryPurgeCache();
                        FetchCache();
                        return false;
                }

                logForModel(beatmapInfo.BeatmapSet, $@"Cached local retrieval for {beatmapInfo} failed with unhandled sqlite error {sqliteException}.");
                return false;
            }
            catch (Exception ex)
            {
                logForModel(beatmapInfo.BeatmapSet, $@"Cached local retrieval for {beatmapInfo} failed with {ex}.");
                onlineMetadata = null;
                return false;
            }
        }

        private void invalidateCachedConnection()
        {
            lock (queryLock)
            {
                cachedChecksumCommand?.Dispose();
                cachedChecksumCommand = null;

                cachedFilenameCommand?.Dispose();
                cachedFilenameCommand = null;

                cachedTagsCommand?.Dispose();
                cachedTagsCommand = null;

                cachedConnection?.Dispose();
                cachedConnection = null;

                cachedSchemaVersion = null;
            }
        }

        private void ensureConnection()
        {
            if (cachedConnection != null && cachedSchemaVersion != null)
                return;

            var db = getConnection();

            try
            {
                db.Open();
                int version = getCacheVersion(db);

                if (version is 3 or 4)
                {
                    string selectClause = version == 4
                        ? "SELECT `b`.`beatmapset_id`, `b`.`beatmap_id`, `b`.`approved`, `b`.`user_id`, `b`.`checksum`, `b`.`last_update`, `s`.`submit_date`, `s`.`approved_date`, `s`.`offset` "
                        : "SELECT `b`.`beatmapset_id`, `b`.`beatmap_id`, `b`.`approved`, `b`.`user_id`, `b`.`checksum`, `b`.`last_update`, `s`.`submit_date`, `s`.`approved_date` ";

                    const string from_join = "FROM `osu_beatmaps` AS `b` JOIN `osu_beatmapsets` AS `s` ON `s`.`beatmapset_id` = `b`.`beatmapset_id` ";

                    var checksumCmd = db.CreateCommand();
                    checksumCmd.CommandText = selectClause + from_join + "WHERE `b`.`checksum` = @MD5Hash LIMIT 1";
                    checksumCmd.Parameters.Add("@MD5Hash", SqliteType.Text);
                    checksumCmd.Prepare();

                    var filenameCmd = db.CreateCommand();
                    filenameCmd.CommandText = selectClause + from_join + "WHERE `b`.`filename` = @Path LIMIT 1";
                    filenameCmd.Parameters.Add("@Path", SqliteType.Text);
                    filenameCmd.Prepare();

                    var tagsCmd = db.CreateCommand();
                    tagsCmd.CommandText = "SELECT `name` FROM `tags` WHERE `id` IN (SELECT `tag_id` FROM `beatmap_tags` WHERE `beatmap_id` = @BeatmapID)";
                    tagsCmd.Parameters.Add("@BeatmapID", SqliteType.Integer);
                    tagsCmd.Prepare();

                    cachedChecksumCommand = checksumCmd;
                    cachedFilenameCommand = filenameCmd;
                    cachedTagsCommand = tagsCmd;
                }

                cachedConnection = db;
                cachedSchemaVersion = version;
            }
            catch
            {
                db.Dispose();
                invalidateCachedConnection();
                throw;
            }
        }

        private void tryPurgeCache()
        {
            log(@"Local metadata cache is corrupted; attempting purge.");

            try
            {
                invalidateCachedConnection();
                SqliteConnection.ClearAllPools();
                File.Delete(storage.GetFullPath(cache_database_name));
            }
            catch (Exception ex)
            {
                log($@"Failed to purge local metadata cache: {ex}");
            }

            log(@"Local metadata cache purged due to corruption.");
        }

        private SqliteConnection getConnection() =>
            new SqliteConnection(string.Concat(@"Data Source=", storage.GetFullPath(@"online.db", true), @";Mode=ReadOnly"));

        /// <summary>
        /// Force an immediate fetch of the latest cache database.
        /// </summary>
        public Task FetchCache()
        {
            // This is guarded in the local call, but also included as a safety
            // for any incorrect public usage.
            if (DebugUtils.IsNUnitRunning)
                return Task.CompletedTask;

            if (ongoingFetchTask != null && !ongoingFetchTask.IsCompleted)
                return ongoingFetchTask;

            bool isRefetch = storage.Exists(cache_database_name);

            string cacheFilePath = storage.GetFullPath(cache_database_name);
            string compressedCacheFilePath = Path.ChangeExtension(Path.GetRandomFileName(), @"bz2");

            cacheDownloadRequest = new FileWebRequest(compressedCacheFilePath, $@"https://assets.ppy.sh/client-resources/{cache_database_name}.bz2?{DateTimeOffset.UtcNow:yyyyMMdd}");

            cacheDownloadRequest.Failed += ex =>
            {
                File.Delete(compressedCacheFilePath);

                // don't clobber the cache when refetching if the download didn't succeed. seems excessive.
                // consequently, also null the download request to allow the existing cache to be used (see `Available`).
                if (isRefetch)
                    cacheDownloadRequest = null;
                else
                    File.Delete(cacheFilePath);

                log($@"Online cache download failed: {ex}");
            };

            cacheDownloadRequest.Finished += () =>
            {
                try
                {
                    // `SqliteConnection` by default uses pooling.
                    // disposing an `SqliteConnection` is not enough to get `Microsoft.Data.Sqlite` to close the database file.
                    // this means that overwriting the file may fail if the pools are not cleared before trying.
                    // this fails especially loudly on Windows because of Windows file delete semantics being exclusive-write
                    // rather than Unix's "file is marked for deletion after last reader closes the fd".
                    invalidateCachedConnection();
                    SqliteConnection.ClearAllPools();

                    using (var stream = File.OpenRead(cacheDownloadRequest.Filename))
                    using (var outStream = storage.CreateFileSafely(cache_database_name))
                    {
                        using (var bz2 = BZip2Stream.Create(stream, CompressionMode.Decompress, false))
                            bz2.CopyTo(outStream);
                    }

                    // set to null on completion to allow lookups to begin using the new source
                    cacheDownloadRequest = null;
                    log(@"Local cache fetch completed successfully.");
                }
                catch (Exception ex)
                {
                    log($@"Online cache extraction failed: {ex}");
                    // at this point clobber the cache regardless of whether we're refetching, because by this point who knows what state the cache file is in.
                    File.Delete(cacheFilePath);
                }
                finally
                {
                    File.Delete(compressedCacheFilePath);
                }
            };

            return ongoingFetchTask = Task.Run(async () =>
            {
                try
                {
                    await cacheDownloadRequest.PerformAsync().ConfigureAwait(false);
                }
                catch
                {
                    // Prevent throwing unobserved exceptions, as they will be logged from the network request to the log file anyway.
                }
            });
        }

        public bool IsAtLeastVersion(int version)
        {
            try
            {
                using (var connection = getConnection())
                {
                    connection.Open();
                    return getCacheVersion(connection) >= version;
                }
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 26 || ex.SqliteErrorCode == 11) // SQLITE_NOTADB, SQLITE_CORRUPT
            {
                // if the database is corrupted then return `false` as the consumer may want to just refetch the db themselves
                return false;
            }
        }

        private int getCacheVersion(SqliteConnection connection)
        {
            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = @"SELECT COUNT(1) FROM `sqlite_master` WHERE `type` = 'table' AND `name` = 'schema_version'";

                using var reader = cmd.ExecuteReader();

                if (!reader.Read())
                    throw new InvalidOperationException("Error when attempting to check for existence of `schema_version` table.");

                // No versioning table means that this is the very first version of the schema.
                if (reader.GetInt32(0) == 0)
                    return 1;
            }

            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = @"SELECT `number` FROM `schema_version`";

                using var reader = cmd.ExecuteReader();

                if (!reader.Read())
                    throw new InvalidOperationException("Error when attempting to query schema version.");

                return reader.GetInt32(0);
            }
        }

        public DateTime? GetCacheFetchDate()
        {
            string path = storage.GetFullPath(cache_database_name);
            var file = new FileInfo(path);
            if (!file.Exists)
                return null;

            return file.LastWriteTime;
        }

        private bool queryPreparedCache(BeatmapInfo beatmapInfo, bool version4, out OnlineBeatmapMetadata? onlineMetadata)
        {
            Debug.Assert(beatmapInfo.BeatmapSet != null);
            Debug.Assert(cachedChecksumCommand != null && cachedFilenameCommand != null && cachedTagsCommand != null);

            onlineMetadata = null;

            if (!string.IsNullOrEmpty(beatmapInfo.MD5Hash))
            {
                cachedChecksumCommand.Parameters[0].Value = beatmapInfo.MD5Hash;
                onlineMetadata = readMetadataRow(cachedChecksumCommand, beatmapInfo, version4);
            }

            if (onlineMetadata == null && !string.IsNullOrEmpty(beatmapInfo.Path))
            {
                cachedFilenameCommand.Parameters[0].Value = beatmapInfo.Path;
                onlineMetadata = readMetadataRow(cachedFilenameCommand, beatmapInfo, version4);
            }

            if (onlineMetadata == null)
                return false;

            cachedTagsCommand.Parameters[0].Value = onlineMetadata.BeatmapID;

            using (var tagsReader = cachedTagsCommand.ExecuteReader())
            {
                while (tagsReader.Read())
                    onlineMetadata.UserTags.Add(tagsReader.GetString(0));
            }

            return true;
        }

        private OnlineBeatmapMetadata? readMetadataRow(SqliteCommand cmd, BeatmapInfo beatmapInfo, bool version4)
        {
            using var reader = cmd.ExecuteReader();

            if (!reader.Read())
                return null;

            logForModel(beatmapInfo.BeatmapSet!, $@"Cached local retrieval for {beatmapInfo} (cache version {(version4 ? 4 : 3)}).");

            return new OnlineBeatmapMetadata
            {
                BeatmapSetID = reader.GetInt32(0),
                BeatmapID = reader.GetInt32(1),
                BeatmapStatus = (BeatmapOnlineStatus)reader.GetByte(2),
                BeatmapSetStatus = (BeatmapOnlineStatus)reader.GetByte(2),
                AuthorID = reader.GetInt32(3),
                MD5Hash = reader.GetString(4),
                LastUpdated = reader.GetDateTimeOffset(5),
                DateSubmitted = reader.GetDateTimeOffset(6),
                DateRanked = reader.GetDateTimeOffset(7),
                OnlineOffset = version4 ? reader.GetInt16(8) : (short)0,
            };
        }

        private static void log(string message)
            => Logger.Log($@"[{nameof(LocalCachedBeatmapMetadataSource)}] {message}", LoggingTarget.Database);

        private void logForModel(BeatmapSetInfo set, string message) =>
            RealmArchiveModelImporter<BeatmapSetInfo>.LogForModel(set, $@"[{nameof(LocalCachedBeatmapMetadataSource)}] {message}");

        public void Dispose()
        {
            invalidateCachedConnection();
            cacheDownloadRequest?.Dispose();
        }
    }
}
