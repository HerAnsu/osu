// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Buffers;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using osu.Framework.Extensions;
using osu.Framework.IO.Stores;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Extensions;
using osu.Game.IO;
using osu.Game.Models;
using Realms;

namespace osu.Game.Database
{
    /// <summary>
    /// Handles the storing of files to the file system (and database) backing.
    /// </summary>
    public class RealmFileStore
    {
        private const int file_write_lock_count = 64;
        private static readonly object[] file_write_locks = createFileWriteLocks();

        private readonly RealmAccess realm;

        public readonly IResourceStore<byte[]> Store;

        public readonly Storage Storage;

        private static object[] createFileWriteLocks()
        {
            var locks = new object[file_write_lock_count];
            for (int i = 0; i < locks.Length; i++)
                locks[i] = new object();
            return locks;
        }

        public RealmFileStore(RealmAccess realm, Storage storage)
        {
            this.realm = realm;

            Storage = storage.GetStorageForDirectory(@"files");
            Store = new StorageBackedResourceStore(Storage);
        }

        /// <summary>
        /// Computes the SHA-256 hash of <paramref name="data"/> and ensures the file is stored on disk
        /// without requiring a <see cref="Realm"/> instance. Safe to call concurrently from multiple threads.
        /// </summary>
        internal string EnsureFileOnDisk(Stream data, bool preferHardLinks = false)
        {
            string hash = computeSha2Hash(data);
            string storagePath = ModelExtensions.GetStoragePathFromHash(hash) ?? string.Empty;

            lock (file_write_locks[hash.GetHashCode() & (file_write_lock_count - 1)])
            {
                if (!checkFileExistsAndMatchesHash(hash, storagePath))
                    copyToStore(storagePath, data, preferHardLinks);
            }

            return hash;
        }

        /// <summary>
        /// Add a new file to the game-wide database, copying it to permanent storage if not already present.
        /// </summary>
        /// <param name="data">The file data stream.</param>
        /// <param name="realm">The realm instance to add to. Should already be in a transaction.</param>
        /// <param name="addToRealm">Whether the <see cref="RealmFile"/> should immediately be added to the underlying realm. If <c>false</c> is provided here, the instance must be manually added.</param>
        /// <param name="preferHardLinks">Whether this import should use hard links rather than file copy operations if available.</param>
        public RealmFile Add(Stream data, Realm realm, bool addToRealm = true, bool preferHardLinks = false)
        {
            string hash = EnsureFileOnDisk(data, preferHardLinks);

            var existing = realm.Find<RealmFile>(hash);
            var file = existing ?? new RealmFile { Hash = hash };

            if (addToRealm && !file.IsManaged)
                realm.Add(file);

            return file;
        }

        private static string computeSha2Hash(Stream stream)
        {
            if (stream.CanSeek)
                stream.Seek(0, SeekOrigin.Begin);

            Span<byte> hashBytes = stackalloc byte[SHA256.HashSizeInBytes];

            if (stream is IHasMemoryBuffer hasBuffer)
            {
                SHA256.HashData(hasBuffer.Buffer.Span, hashBytes);
                return Convert.ToHexStringLower(hashBytes);
            }

            if (stream is MemoryStream ms && ms.TryGetBuffer(out ArraySegment<byte> segment))
            {
                SHA256.HashData(segment.AsSpan(), hashBytes);
                ms.Seek(0, SeekOrigin.Begin);
                return Convert.ToHexStringLower(hashBytes);
            }

            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = ArrayPool<byte>.Shared.Rent(81920);

            try
            {
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                    hasher.AppendData(buffer, 0, read);

                hasher.TryGetHashAndReset(hashBytes, out _);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);

                if (stream.CanSeek)
                    stream.Seek(0, SeekOrigin.Begin);
            }

            return Convert.ToHexStringLower(hashBytes);
        }

        private void copyToStore(string storagePath, Stream data, bool preferHardLinks)
        {
            if (data is FileStream fs && preferHardLinks)
            {
                // attempt to do a fast hard link rather than copy.
                if (HardLinkHelper.TryCreateHardLink(Storage.GetFullPath(storagePath, true), fs.Name))
                    return;
            }

            if (data is IHasMemoryBuffer hasBuffer)
            {
                using (var output = Storage.CreateFileSafely(storagePath))
                    output.Write(hasBuffer.Buffer.Span);

                return;
            }

            if (data is MemoryStream ms && ms.TryGetBuffer(out ArraySegment<byte> segment))
            {
                using (var output = Storage.CreateFileSafely(storagePath))
                    output.Write(segment.AsSpan());

                ms.Seek(0, SeekOrigin.Begin);
                return;
            }

            data.Seek(0, SeekOrigin.Begin);

            using (var output = Storage.CreateFileSafely(storagePath))
                data.CopyTo(output);

            data.Seek(0, SeekOrigin.Begin);
        }

        private bool checkFileExistsAndMatchesHash(string expectedHash, string storagePath)
        {
            // we may be re-adding a file to fix missing store entries.
            if (!Storage.Exists(storagePath))
                return false;

            // even if the file already exists, check the existing checksum for safety.
            using (var stream = Storage.GetStream(storagePath))
                return computeSha2Hash(stream) == expectedHash;
        }

        public void Cleanup() => realm.Run(Cleanup);

        internal void Cleanup(Realm r)
        {
            Logger.Log(@"Beginning realm file store cleanup");

            int totalFiles = 0;
            int removedFiles = 0;

            if (r.All<RealmFile>().Filter(@$"{nameof(RealmFile.Usages)}.@count = 0").Any())
            {
                // can potentially be run asynchronously, although we will need to consider operation order for disk deletion vs realm removal.
                r.Write(writeRealm =>
                {
                    foreach (var file in writeRealm.All<RealmFile>().Filter(@$"{nameof(RealmFile.Usages)}.@count = 0"))
                    {
                        totalFiles++;

                        Debug.Assert(file.BacklinksCount == 0);

                        try
                        {
                            removedFiles++;
                            Storage.Delete(file.GetStoragePath());
                            writeRealm.Remove(file);
                        }
                        catch (Exception e)
                        {
                            Logger.Error(e, $@"Could not delete databased file {file.Hash}");
                        }
                    }
                });
            }

            Logger.Log($@"Finished realm file store cleanup ({removedFiles} of {totalFiles} deleted)");
        }
    }
}
