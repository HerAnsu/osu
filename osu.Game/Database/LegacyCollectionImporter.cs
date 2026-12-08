// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Collections;
using osu.Game.IO.Legacy;
using osu.Game.Localisation;
using osu.Game.Overlays.Notifications;

namespace osu.Game.Database
{
    public class LegacyCollectionImporter
    {
        public Action<Notification>? PostNotification { protected get; set; }

        private readonly RealmAccess realm;

        private const string database_name = "collection.db";

        public LegacyCollectionImporter(RealmAccess realm)
        {
            this.realm = realm;
        }

        public Task<int> GetAvailableCount(Storage storage)
        {
            if (!storage.Exists(database_name))
                return Task.FromResult(0);

            return Task.Run(() =>
            {
                using (var stream = storage.GetStream(database_name))
                    return countCollections(stream);
            });
        }

        /// <summary>
        /// This is a temporary method and will likely be replaced by a full-fledged (and more correctly placed) migration process in the future.
        /// </summary>
        public Task ImportFromStorage(Storage storage)
        {
            if (!storage.Exists(database_name))
            {
                // This handles situations like when the user does not have a collections.db file
                Logger.Log($"No {database_name} available in osu!stable installation", LoggingTarget.Information, LogLevel.Error);
                return Task.CompletedTask;
            }

            return Task.Run(async () =>
            {
                using (var stream = storage.GetStream(database_name))
                    await Import(stream).ConfigureAwait(false);
            });
        }

        public async Task Import(Stream stream)
        {
            var notification = new ProgressNotification
            {
                State = ProgressNotificationState.Active,
                Text = NotificationsStrings.CollectionsImportInitialising,
            };

            PostNotification?.Invoke(notification);

            var importedCollections = readCollections(stream, notification);
            await importCollections(importedCollections).ConfigureAwait(false);

            notification.CompletionText = NotificationsStrings.CollectionsImportProgress(importedCollections.Count);
            notification.State = ProgressNotificationState.Completed;
        }

        private Task importCollections(List<BeatmapCollection> newCollections)
        {
            var tcs = new TaskCompletionSource<bool>();

            try
            {
                realm.Write(r =>
                {
                    var existingByName = new Dictionary<string, BeatmapCollection>();

                    foreach (var existingCollection in r.All<BeatmapCollection>())
                        existingByName.TryAdd(existingCollection.Name, existingCollection);

                    foreach (var collection in newCollections)
                    {
                        if (existingByName.TryGetValue(collection.Name, out var existing))
                        {
                            var existingHashes = new HashSet<string>(existing.BeatmapMD5Hashes.Count, StringComparer.Ordinal);
                            foreach (string hash in existing.BeatmapMD5Hashes)
                                existingHashes.Add(hash);

                            foreach (string newBeatmap in collection.BeatmapMD5Hashes)
                            {
                                if (existingHashes.Add(newBeatmap))
                                    existing.BeatmapMD5Hashes.Add(newBeatmap);
                            }
                        }
                        else
                        {
                            r.Add(collection);
                            existingByName.TryAdd(collection.Name, collection);
                        }
                    }
                });

                tcs.SetResult(true);
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to import collection.");
                tcs.SetException(e);
            }

            return tcs.Task;
        }

        private List<BeatmapCollection> readCollections(Stream stream, ProgressNotification? notification = null)
        {
            if (notification != null)
            {
                notification.Text = NotificationsStrings.ReadingCollections;
                notification.Progress = 0;
            }

            var result = new List<BeatmapCollection>();

            try
            {
                using (var sr = new SerializationReader(stream))
                {
                    sr.ReadInt32(); // Version

                    int collectionCount = sr.ReadInt32();
                    result.Capacity = collectionCount;

                    for (int i = 0; i < collectionCount; i++)
                    {
                        if (notification?.CancellationToken.IsCancellationRequested == true)
                            return result;

                        var collection = new BeatmapCollection(sr.ReadString());
                        int mapCount = sr.ReadInt32();

                        if (mapCount > 0 && collection.BeatmapMD5Hashes is List<string> hashList)
                            hashList.Capacity = mapCount;

                        for (int j = 0; j < mapCount; j++)
                        {
                            if (notification?.CancellationToken.IsCancellationRequested == true)
                                return result;

                            string checksum = sr.ReadString();

                            collection.BeatmapMD5Hashes.Add(checksum);
                        }

                        if (notification != null)
                        {
                            notification.Text = NotificationsStrings.CollectionsImportProgressTotal(i + 1, collectionCount);
                            notification.Progress = (float)(i + 1) / collectionCount;
                        }

                        result.Add(collection);
                    }
                }
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to read collection database.");
            }

            return result;
        }

        private static int countCollections(Stream stream)
        {
            int count = 0;

            try
            {
                using (var sr = new SerializationReader(stream))
                {
                    sr.ReadInt32(); // Version

                    int collectionCount = sr.ReadInt32();

                    for (int i = 0; i < collectionCount; i++)
                    {
                        skipLegacyString(sr);
                        int mapCount = sr.ReadInt32();

                        for (int j = 0; j < mapCount; j++)
                            skipLegacyString(sr);

                        count++;
                    }
                }
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to read collection database.");
            }

            return count;
        }

        private static void skipLegacyString(SerializationReader sr)
        {
            if (sr.ReadByte() == 0)
                return;

            int byteLength = sr.Read7BitEncodedInt();
            if (byteLength <= 0)
                return;

            if (sr.BaseStream.CanSeek)
            {
                long target = sr.BaseStream.Position + byteLength;
                if (target > sr.BaseStream.Length)
                    throw new EndOfStreamException();

                sr.BaseStream.Position = target;
            }
            else
            {
                sr.ReadBytes(byteLength);
            }
        }
    }
}
