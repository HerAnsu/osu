// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Realms;
using JetBrains.Annotations;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Extensions;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Rendering.Dummy;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Framework.Lists;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Development;
using osu.Framework.Statistics;
using osu.Game.Beatmaps.Formats;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Graphics.Textures;
using osu.Game.IO;
using osu.Game.Models;
using osu.Game.Skinning;
using osu.Game.Storyboards;

namespace osu.Game.Beatmaps
{
    public class WorkingBeatmapCache : IBeatmapResourceProvider, IWorkingBeatmapCache
    {
        private readonly WeakList<BeatmapManagerWorkingBeatmap> workingCache = new WeakList<BeatmapManagerWorkingBeatmap>();
        private readonly System.Collections.Generic.Dictionary<Guid, WeakReference<BeatmapManagerWorkingBeatmap>> fastWorkingCache = new System.Collections.Generic.Dictionary<Guid, WeakReference<BeatmapManagerWorkingBeatmap>>();
        private int missCounter;
        private const int max_strong_cache_size = 8;
        private readonly List<BeatmapManagerWorkingBeatmap> strongCache = new List<BeatmapManagerWorkingBeatmap>(max_strong_cache_size);
        private long lastBackgroundGcTick;
        private List<Guid> deadWorkingCacheKeysScratch;

        private const int max_background_hash_cache_size = 65536;
        private readonly Lock backgroundHashLock = new Lock();
        private readonly Dictionary<BackgroundHashKey, BackgroundHashEntry> backgroundHashMap = new Dictionary<BackgroundHashKey, BackgroundHashEntry>(BackgroundHashKeyComparer.Instance);
        private readonly LinkedList<BackgroundHashKey> backgroundHashLru = new LinkedList<BackgroundHashKey>();
        private List<BackgroundHashKey> backgroundHashRemovalScratch;

        private const string background_cache_filename = @"beatmap-backgrounds.v1.cache";
        private const uint background_cache_magic = 0x4F534247;
        private const int background_cache_version = 1;
        private int backgroundCacheSaveGeneration;
        private bool backgroundCacheDirty;

        private const int max_set_files_cache_size = 2048;
        private readonly Lock setFilesLock = new Lock();
        private readonly Dictionary<Guid, SetFilesCacheEntry> setFilesMap = new Dictionary<Guid, SetFilesCacheEntry>();
        private readonly LinkedList<Guid> setFilesLru = new LinkedList<Guid>();

        private void touchStrongCache(BeatmapManagerWorkingBeatmap working)
        {
            int count = strongCache.Count;
            if (count > 0 && strongCache[count - 1] == working)
                return;

            strongCache.Remove(working);
            strongCache.Add(working);

            if (strongCache.Count > max_strong_cache_size)
            {
                strongCache.RemoveAt(0);

                // Under SustainedLowLatency, dead AsyncBufferStream LOH arrays from evicted WorkingBeatmaps
                // otherwise remain uncollected in Gen3 until manual collection; request a non-blocking sweep periodically.
                if (GC.GetTotalMemory(false) > 256L * 1024 * 1024)
                {
                    long now = Environment.TickCount64;
                    if (now - Volatile.Read(ref lastBackgroundGcTick) >= 10_000)
                    {
                        Volatile.Write(ref lastBackgroundGcTick, now);
                        SixLabors.ImageSharp.Configuration.Default.MemoryAllocator.ReleaseRetainedResources();
                        GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
                    }
                }
            }
        }

        /// <summary>
        /// Beatmap files may specify this filename to denote that they don't have an audio track.
        /// </summary>
        private const string virtual_track_filename = @"virtual";

        /// <summary>
        /// A default representation of a WorkingBeatmap to use when no beatmap is available.
        /// </summary>
        public readonly WorkingBeatmap DefaultBeatmap;

        private readonly AudioManager audioManager;
        private readonly IResourceStore<byte[]> resources;
        private readonly RetainingLargeTextureStore largeTextureStore;
        private readonly RetainingLargeTextureStore beatmapPanelTextureStore;
        private readonly ITrackStore trackStore;
        private readonly IResourceStore<byte[]> files;
        private readonly RealmAccess realm;

        [CanBeNull]
        private readonly GameHost host;

        [CanBeNull]
        private readonly Storage cacheStorage;

        public WorkingBeatmapCache(ITrackStore trackStore, AudioManager audioManager, IResourceStore<byte[]> resources, IResourceStore<byte[]> files, WorkingBeatmap defaultBeatmap = null,
                                   GameHost host = null, RealmAccess realm = null, Storage cacheStorage = null)
        {
            DefaultBeatmap = defaultBeatmap;

            this.audioManager = audioManager;
            this.resources = resources;
            this.host = host;
            this.files = files;
            largeTextureStore = new RetainingLargeTextureStore(host?.Renderer ?? new DummyRenderer(), host?.CreateTextureLoaderStore(files), capacity: 18, maxRetainedBytes: 192L * 1024 * 1024);
            beatmapPanelTextureStore = new RetainingLargeTextureStore(host?.Renderer ?? new DummyRenderer(), new BeatmapPanelBackgroundTextureLoaderStore(host?.CreateTextureLoaderStore(files)), capacity: 256, maxRetainedBytes: 128L * 1024 * 1024);
            this.trackStore = trackStore;
            this.realm = realm;
            this.cacheStorage = cacheStorage;

            if (this.cacheStorage != null)
                Task.Run(loadBackgroundHashCache);
        }

        public void Invalidate(BeatmapSetInfo info)
        {
            if (info == null)
                return;

            removeCachedSetFiles(info.ID);
            invalidateBackgroundHashCacheForSet(info);

            var beatmaps = info.Beatmaps;
            int beatmapCount = beatmaps.Count;

            if (beatmapCount > 0)
            {
                lock (workingCache)
                {
                    for (int i = 0; i < beatmapCount; i++)
                        invalidateBeatmapEntryLocked(beatmaps[i]);
                }

                for (int i = 0; i < beatmapCount; i++)
                    invalidateSetFileBackgroundTexture(beatmaps[i]);
            }
        }

        public void Invalidate(BeatmapInfo info)
        {
            if (info.BeatmapSet != null && info.BeatmapSet.ID != Guid.Empty)
                removeCachedSetFiles(info.BeatmapSet.ID);

            lock (workingCache)
                invalidateBeatmapEntryLocked(info);

            string backgroundFile = info.Metadata?.BackgroundFile;
            if (!string.IsNullOrEmpty(backgroundFile))
            {
                if (info.BeatmapSet != null && info.BeatmapSet.ID != Guid.Empty)
                {
                    if (removeCachedBackgroundFile(info.BeatmapSet.ID, backgroundFile, out string cachedStoragePath)
                        && !string.IsNullOrEmpty(cachedStoragePath))
                    {
                        invalidateBackgroundTexture(cachedStoragePath);
                    }
                }

                invalidateSetFileBackgroundTexture(info);
            }
        }

        private void invalidateBeatmapEntryLocked(BeatmapInfo info)
        {
            BeatmapManagerWorkingBeatmap working = null;

            if (info.ID != Guid.Empty)
            {
                if (fastWorkingCache.Remove(info.ID, out var weakWorking))
                    weakWorking.TryGetTarget(out working);
            }
            else
            {
                foreach (var w in workingCache)
                {
                    if (info.Equals(w.BeatmapInfo))
                    {
                        working = w;
                        break;
                    }
                }
            }

            if (working != null)
            {
                Logger.Log($"Invalidating working beatmap cache for {info}");
                workingCache.Remove(working);
                strongCache.Remove(working);
                OnInvalidated?.Invoke(working);
            }
            else if (info.ID == Guid.Empty)
            {
                for (int i = strongCache.Count - 1; i >= 0; i--)
                {
                    if (info.Equals(strongCache[i].BeatmapInfo))
                        strongCache.RemoveAt(i);
                }
            }
        }

        private void invalidateSetFileBackgroundTexture(BeatmapInfo info)
        {
            string backgroundFile = info.Metadata?.BackgroundFile;
            if (string.IsNullOrEmpty(backgroundFile))
                return;

            var setFiles = info.BeatmapSet?.Files;
            if (setFiles == null)
                return;

            for (int i = 0; i < setFiles.Count; i++)
            {
                var file = setFiles[i];
                if (string.Equals(file.Filename, backgroundFile, StringComparison.OrdinalIgnoreCase))
                {
                    string storagePath = ModelExtensions.GetStoragePathFromHash(file.File?.Hash);
                    if (!string.IsNullOrEmpty(storagePath))
                        invalidateBackgroundTexture(storagePath);

                    break;
                }
            }
        }

        private void invalidateBackgroundTexture(string storagePath)
        {
            beatmapPanelTextureStore.Invalidate(storagePath);
            largeTextureStore.Invalidate(storagePath);
        }

        private void invalidateBackgroundHashCacheForSet(BeatmapSetInfo info)
        {
            if (info == null)
                return;

            if (info.ID != Guid.Empty)
            {
                lock (backgroundHashLock)
                {
                    if (backgroundHashMap.Count > 0)
                    {
                        backgroundHashRemovalScratch ??= new List<BackgroundHashKey>();
                        backgroundHashRemovalScratch.Clear();

                        foreach (var key in backgroundHashMap.Keys)
                        {
                            if (key.SetId == info.ID)
                                backgroundHashRemovalScratch.Add(key);
                        }

                        for (int i = 0; i < backgroundHashRemovalScratch.Count; i++)
                        {
                            var key = backgroundHashRemovalScratch[i];
                            if (backgroundHashMap.Remove(key, out var entry))
                            {
                                backgroundHashLru.Remove(entry.Node);
                                backgroundCacheDirty = true;
                                string resolvedStoragePath = entry.StoragePath ?? ModelExtensions.GetStoragePathFromHash(entry.Hash);
                                if (!string.IsNullOrEmpty(resolvedStoragePath))
                                    invalidateBackgroundTexture(resolvedStoragePath);
                            }
                        }

                        backgroundHashRemovalScratch.Clear();
                    }
                }

                if (backgroundCacheDirty)
                    scheduleSaveBackgroundHashCache();
            }
        }

        private bool removeCachedBackgroundFile(Guid setId, string backgroundFile, out string storagePath)
        {
            bool removed = false;

            lock (backgroundHashLock)
            {
                if (backgroundHashMap.Remove(new BackgroundHashKey(setId, backgroundFile), out var entry))
                {
                    backgroundHashLru.Remove(entry.Node);
                    backgroundCacheDirty = true;
                    storagePath = entry.StoragePath ?? ModelExtensions.GetStoragePathFromHash(entry.Hash);
                    removed = true;
                }
                else
                {
                    storagePath = null;
                }
            }

            if (removed)
                scheduleSaveBackgroundHashCache();

            return removed;
        }

        internal bool TryGetCachedBackgroundFile(BeatmapInfo beatmapInfo, out string hash, out string storagePath)
        {
            string backgroundFile = beatmapInfo?.Metadata?.BackgroundFile;

            if (string.IsNullOrEmpty(backgroundFile))
            {
                hash = null;
                storagePath = null;
                return true;
            }

            var beatmapSet = beatmapInfo.BeatmapSet;
            Guid setId = beatmapSet?.ID ?? Guid.Empty;
            string beatmapSetHash = beatmapSet?.Hash;

            if (setId != Guid.Empty)
            {
                lock (backgroundHashLock)
                {
                    if (backgroundHashMap.TryGetValue(new BackgroundHashKey(setId, backgroundFile), out var entry))
                    {
                        bool hashMatches = string.IsNullOrEmpty(beatmapSetHash)
                                           || string.IsNullOrEmpty(entry.SetHash)
                                           || string.Equals(entry.SetHash, beatmapSetHash, StringComparison.Ordinal);

                        if (hashMatches)
                        {
                            backgroundHashLru.Remove(entry.Node);
                            backgroundHashLru.AddLast(entry.Node);
                            entry.StoragePath ??= ModelExtensions.GetStoragePathFromHash(entry.Hash);
                            hash = entry.Hash;
                            storagePath = entry.StoragePath;
                            return true;
                        }
                    }
                }

                if (tryGetCachedBackgroundFromSetFiles(setId, beatmapSetHash, backgroundFile, out hash, out storagePath))
                    return true;
            }

            if (beatmapSet?.Files.Count > 0)
            {
                hash = beatmapSet.GetFile(backgroundFile)?.File?.Hash;
                storagePath = ModelExtensions.GetStoragePathFromHash(hash);
                cacheBackgroundFile(setId, beatmapSetHash, backgroundFile, hash, storagePath);
                return true;
            }

            hash = null;
            storagePath = null;
            return false;
        }

        internal void ResolveBackgroundFile(BeatmapInfo beatmapInfo, out string hash, out string storagePath)
        {
            if (TryGetCachedBackgroundFile(beatmapInfo, out hash, out storagePath))
                return;

            string backgroundFile = beatmapInfo?.Metadata?.BackgroundFile;
            Guid setId = beatmapInfo?.BeatmapSet?.ID ?? Guid.Empty;

            if (realm != null && setId != Guid.Empty && !string.IsNullOrEmpty(backgroundFile))
            {
                string normalised = backgroundFile.ToStandardisedPath();
                bool hasSeparateRawName = !string.Equals(normalised, backgroundFile, StringComparison.Ordinal);

                var (resolvedSetHash, resolvedFileHash) = realm.Run(r =>
                {
                    var set = r.Find<BeatmapSetInfo>(setId);
                    if (set == null)
                        return ((string)null, (string)null);

                    string setHash = set.Hash;
                    var files = set.Files;
                    int count = files.Count;
                    if (count == 0)
                        return (setHash, (string)null);

                    // For small beatmap sets, scan set.Files directly to avoid creating native Realm Query/Results/SortDescriptor handles.
                    if (count <= 6)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            var f = files[i];
                            string filename = f.Filename;

                            if (string.Equals(filename, normalised, StringComparison.OrdinalIgnoreCase)
                                || (hasSeparateRawName && string.Equals(filename, backgroundFile, StringComparison.OrdinalIgnoreCase))
                                || (filename.IndexOf('\\') >= 0 && string.Equals(filename.ToStandardisedPath(), normalised, StringComparison.OrdinalIgnoreCase)))
                            {
                                return (setHash, f.File?.Hash);
                            }
                        }

                        return (setHash, (string)null);
                    }

                    var filtered = files.Filter($@"{nameof(RealmNamedFileUsage.Filename)} ==[c] $0", normalised).AsRealmCollection();
                    var match = filtered.Count > 0 ? filtered[0] : null;

                    if (match == null && hasSeparateRawName)
                    {
                        var fallbackFiltered = files.Filter($@"{nameof(RealmNamedFileUsage.Filename)} ==[c] $0", backgroundFile).AsRealmCollection();
                        match = fallbackFiltered.Count > 0 ? fallbackFiltered[0] : null;
                    }

                    return (setHash, match?.File?.Hash);
                });

                hash = resolvedFileHash;
                storagePath = ModelExtensions.GetStoragePathFromHash(hash);
                cacheBackgroundFile(setId, resolvedSetHash ?? beatmapInfo.BeatmapSet?.Hash, backgroundFile, hash, storagePath);
                return;
            }

            hash = null;
            storagePath = null;
        }

        private void cacheBackgroundFile(Guid setId, string setHash, string backgroundFile, string hash, string storagePath)
        {
            if (setId == Guid.Empty || string.IsNullOrEmpty(backgroundFile))
                return;

            var key = new BackgroundHashKey(setId, backgroundFile);
            bool changed = false;

            lock (backgroundHashLock)
            {
                if (backgroundHashMap.TryGetValue(key, out var existing))
                {
                    if (!string.Equals(existing.SetHash, setHash, StringComparison.Ordinal) || !string.Equals(existing.Hash, hash, StringComparison.Ordinal))
                    {
                        existing.SetHash = setHash;
                        existing.Hash = hash;
                        existing.StoragePath = storagePath;
                        changed = true;
                    }

                    backgroundHashLru.Remove(existing.Node);
                    backgroundHashLru.AddLast(existing.Node);
                }
                else
                {
                    if (backgroundHashMap.Count >= max_background_hash_cache_size && backgroundHashLru.First != null)
                    {
                        var oldest = backgroundHashLru.First;
                        backgroundHashLru.RemoveFirst();
                        backgroundHashMap.Remove(oldest.Value);
                    }

                    var node = backgroundHashLru.AddLast(key);
                    backgroundHashMap[key] = new BackgroundHashEntry(setHash, hash, storagePath, node);
                    changed = true;
                }

                if (changed && !string.IsNullOrEmpty(setHash))
                    backgroundCacheDirty = true;
            }

            if (changed && !string.IsNullOrEmpty(setHash))
                scheduleSaveBackgroundHashCache();
        }

        private bool tryGetCachedBackgroundFromSetFiles(Guid setId, string expectedSetHash, string backgroundFile, out string hash, out string storagePath)
        {
            CachedSetFile[] cachedFiles = null;
            string matchedSetHash = null;

            lock (setFilesLock)
            {
                if (setFilesMap.TryGetValue(setId, out var entry)
                    && (string.IsNullOrEmpty(expectedSetHash) || string.Equals(entry.Hash, expectedSetHash, StringComparison.Ordinal)))
                {
                    setFilesLru.Remove(entry.Node);
                    setFilesLru.AddLast(entry.Node);
                    cachedFiles = entry.Files;
                    matchedSetHash = entry.Hash;
                }
            }

            if (cachedFiles != null)
            {
                hash = findFileHashInCachedSetFiles(cachedFiles, backgroundFile);
                storagePath = ModelExtensions.GetStoragePathFromHash(hash);
                cacheBackgroundFile(setId, matchedSetHash, backgroundFile, hash, storagePath);
                return true;
            }

            hash = null;
            storagePath = null;
            return false;
        }

        private static string findFileHashInCachedSetFiles(CachedSetFile[] files, string targetFilename)
        {
            string normalised = targetFilename.ToStandardisedPath();
            bool hasSeparateRawName = !string.Equals(normalised, targetFilename, StringComparison.Ordinal);

            for (int i = 0; i < files.Length; i++)
            {
                string candidate = files[i].Filename;

                if (string.Equals(candidate, normalised, StringComparison.OrdinalIgnoreCase)
                    || (hasSeparateRawName && string.Equals(candidate, targetFilename, StringComparison.OrdinalIgnoreCase))
                    || (candidate.IndexOf('\\') >= 0 && string.Equals(candidate.ToStandardisedPath(), normalised, StringComparison.OrdinalIgnoreCase)))
                {
                    return string.IsNullOrEmpty(files[i].Hash) ? null : files[i].Hash;
                }
            }

            return null;
        }

        internal bool TryGetCachedSetFiles(Guid setId, string expectedHash, out CachedSetFile[] files)
        {
            if (setId != Guid.Empty && !string.IsNullOrEmpty(expectedHash))
            {
                lock (setFilesLock)
                {
                    if (setFilesMap.TryGetValue(setId, out var entry) && string.Equals(entry.Hash, expectedHash, StringComparison.Ordinal))
                    {
                        setFilesLru.Remove(entry.Node);
                        setFilesLru.AddLast(entry.Node);
                        files = entry.Files;
                        return true;
                    }
                }
            }

            files = null;
            return false;
        }

        internal void CacheSetFiles(Guid setId, string setHash, IList<RealmNamedFileUsage> sourceFiles, BeatmapSetInfo beatmapSet = null)
        {
            if (setId == Guid.Empty || string.IsNullOrEmpty(setHash) || sourceFiles == null || sourceFiles.Count == 0)
                return;

            lock (setFilesLock)
            {
                if (setFilesMap.TryGetValue(setId, out var existing) && string.Equals(existing.Hash, setHash, StringComparison.Ordinal))
                {
                    setFilesLru.Remove(existing.Node);
                    setFilesLru.AddLast(existing.Node);
                    return;
                }
            }

            var snapshot = new CachedSetFile[sourceFiles.Count];
            for (int i = 0; i < sourceFiles.Count; i++)
            {
                var src = sourceFiles[i];
                snapshot[i] = new CachedSetFile(src.Filename, src.File?.Hash ?? string.Empty);
            }

            lock (setFilesLock)
            {
                if (setFilesMap.TryGetValue(setId, out var existing))
                {
                    existing.Hash = setHash;
                    existing.Files = snapshot;
                    setFilesLru.Remove(existing.Node);
                    setFilesLru.AddLast(existing.Node);
                }
                else
                {
                    if (setFilesMap.Count >= max_set_files_cache_size && setFilesLru.First != null)
                    {
                        var oldest = setFilesLru.First;
                        setFilesLru.RemoveFirst();
                        setFilesMap.Remove(oldest.Value);
                    }

                    var node = setFilesLru.AddLast(setId);
                    setFilesMap[setId] = new SetFilesCacheEntry(setHash, snapshot, node);
                }
            }

            if (beatmapSet != null)
                warmBackgroundHashesFromSetFiles(setId, setHash, snapshot, beatmapSet);
        }

        private void warmBackgroundHashesFromSetFiles(Guid setId, string setHash, CachedSetFile[] snapshot, BeatmapSetInfo beatmapSet)
        {
            var beatmaps = beatmapSet.Beatmaps;
            if (beatmaps == null || beatmaps.Count == 0)
                return;

            string lastBackground = null;

            for (int i = 0; i < beatmaps.Count; i++)
            {
                string bg = beatmaps[i].Metadata?.BackgroundFile;
                if (string.IsNullOrEmpty(bg) || string.Equals(bg, lastBackground, StringComparison.OrdinalIgnoreCase))
                    continue;

                lastBackground = bg;

                lock (backgroundHashLock)
                {
                    if (backgroundHashMap.TryGetValue(new BackgroundHashKey(setId, bg), out var existing)
                        && string.Equals(existing.SetHash, setHash, StringComparison.Ordinal))
                    {
                        continue;
                    }
                }

                string fileHash = findFileHashInCachedSetFiles(snapshot, bg);
                string storagePath = ModelExtensions.GetStoragePathFromHash(fileHash);
                cacheBackgroundFile(setId, setHash, bg, fileHash, storagePath);
            }
        }

        private void removeCachedSetFiles(Guid setId)
        {
            if (setId == Guid.Empty)
                return;

            lock (setFilesLock)
            {
                if (setFilesMap.Remove(setId, out var existing))
                    setFilesLru.Remove(existing.Node);
            }
        }

        public virtual WorkingBeatmap GetPanelWorkingBeatmap([CanBeNull] BeatmapInfo beatmapInfo)
        {
            if (beatmapInfo == null || ReferenceEquals(beatmapInfo, DefaultBeatmap?.BeatmapInfo))
                return DefaultBeatmap;

            if (beatmapInfo.ID != Guid.Empty)
            {
                lock (workingCache)
                {
                    if (fastWorkingCache.TryGetValue(beatmapInfo.ID, out var weakWorking) && weakWorking.TryGetTarget(out var cached))
                        return cached;
                }
            }

            return new PanelWorkingBeatmap(beatmapInfo, this);
        }

        public event Action<WorkingBeatmap> OnInvalidated;

        internal bool TryGetCachedWorkingBeatmap([CanBeNull] BeatmapInfo beatmapInfo, out WorkingBeatmap working)
        {
            if (beatmapInfo == null || ReferenceEquals(beatmapInfo, DefaultBeatmap?.BeatmapInfo))
            {
                working = DefaultBeatmap;
                return true;
            }

            if (beatmapInfo.ID == Guid.Empty)
            {
                working = null;
                return false;
            }

            lock (workingCache)
            {
                if (fastWorkingCache.TryGetValue(beatmapInfo.ID, out var weakWorking) && weakWorking.TryGetTarget(out var cached))
                {
                    touchStrongCache(cached);
                    working = cached;
                    return true;
                }
            }

            working = null;
            return false;
        }

        public virtual WorkingBeatmap GetWorkingBeatmap([CanBeNull] BeatmapInfo beatmapInfo)
            => GetWorkingBeatmap(beatmapInfo, cacheSetFiles: true);

        internal WorkingBeatmap GetWorkingBeatmap([CanBeNull] BeatmapInfo beatmapInfo, bool cacheSetFiles)
        {
            if (beatmapInfo == null || ReferenceEquals(beatmapInfo, DefaultBeatmap?.BeatmapInfo))
                return DefaultBeatmap;

            BeatmapManagerWorkingBeatmap createdWorking = null;

            lock (workingCache)
            {
                BeatmapManagerWorkingBeatmap working = null;
                WeakReference<BeatmapManagerWorkingBeatmap> weakWorking = null;

                if (beatmapInfo.ID != Guid.Empty && fastWorkingCache.TryGetValue(beatmapInfo.ID, out weakWorking))
                {
                    if (weakWorking.TryGetTarget(out working))
                    {
                        touchStrongCache(working);
                        return working;
                    }
                }

                if (working == null && beatmapInfo.ID == Guid.Empty)
                {
                    foreach (var w in workingCache)
                    {
                        if (beatmapInfo.Equals(w.BeatmapInfo))
                        {
                            working = w;
                            break;
                        }
                    }
                }

                if (working != null)
                {
                    if (beatmapInfo.ID != Guid.Empty)
                    {
                        if (weakWorking != null)
                            weakWorking.SetTarget(working);
                        else
                            fastWorkingCache[beatmapInfo.ID] = new WeakReference<BeatmapManagerWorkingBeatmap>(working);
                    }

                    touchStrongCache(working);
                    return working;
                }

                beatmapInfo = beatmapInfo.Detach();

                // If this ever gets hit, a request has arrived with an outdated BeatmapInfo.
                // An outdated BeatmapInfo may contain a reference to a previous version of the beatmap's files on disk.
                Debug.Assert(confirmFileHashIsUpToDate(beatmapInfo), "working beatmap returned with outdated path");

                workingCache.Add(createdWorking = new BeatmapManagerWorkingBeatmap(beatmapInfo, this));
                if (beatmapInfo.ID != Guid.Empty)
                {
                    if (weakWorking != null)
                        weakWorking.SetTarget(createdWorking);
                    else
                        fastWorkingCache[beatmapInfo.ID] = new WeakReference<BeatmapManagerWorkingBeatmap>(createdWorking);
                }

                touchStrongCache(createdWorking);

                // best effort; may be higher than expected.
                if ((++missCounter & 63) == 0)
                {
                    if (fastWorkingCache.Count > max_strong_cache_size * 2)
                    {
                        deadWorkingCacheKeysScratch ??= new List<Guid>();
                        deadWorkingCacheKeysScratch.Clear();

                        foreach (var kvp in fastWorkingCache)
                        {
                            if (!kvp.Value.TryGetTarget(out _))
                                deadWorkingCacheKeysScratch.Add(kvp.Key);
                        }

                        for (int i = 0; i < deadWorkingCacheKeysScratch.Count; i++)
                            fastWorkingCache.Remove(deadWorkingCacheKeysScratch[i]);

                        deadWorkingCacheKeysScratch.Clear();
                    }

                    int cacheCount = 0;
                    foreach (var _ in workingCache)
                        cacheCount++;

                    GlobalStatistics.Get<int>("Beatmaps", $"Cached {nameof(WorkingBeatmap)}s").Value = cacheCount;
                }
            }

            if (cacheSetFiles && beatmapInfo.BeatmapSet != null && beatmapInfo.BeatmapSet.ID != Guid.Empty && beatmapInfo.BeatmapSet.Files.Count > 0 && !string.IsNullOrEmpty(beatmapInfo.BeatmapSet.Hash))
                CacheSetFiles(beatmapInfo.BeatmapSet.ID, beatmapInfo.BeatmapSet.Hash, beatmapInfo.BeatmapSet.Files, beatmapInfo.BeatmapSet);

            return createdWorking;
        }

        private bool confirmFileHashIsUpToDate(BeatmapInfo beatmapInfo)
        {
            string refetchPath = realm.Run(r => r.Find<BeatmapInfo>(beatmapInfo.ID)?.File?.File.Hash);
            return refetchPath == null || refetchPath == beatmapInfo.File?.File.Hash;
        }

        #region IResourceStorageProvider

        TextureStore IBeatmapResourceProvider.LargeTextureStore => largeTextureStore;
        TextureStore IBeatmapResourceProvider.BeatmapPanelTextureStore => beatmapPanelTextureStore;
        ITrackStore IBeatmapResourceProvider.Tracks => trackStore;
        IRenderer IStorageResourceProvider.Renderer => host?.Renderer ?? new DummyRenderer();
        AudioManager IStorageResourceProvider.AudioManager => audioManager;
        RealmAccess IStorageResourceProvider.RealmAccess => realm;
        IResourceStore<byte[]> IStorageResourceProvider.Files => files;
        IResourceStore<byte[]> IStorageResourceProvider.Resources => resources;
        IResourceStore<TextureUpload> IStorageResourceProvider.CreateTextureLoaderStore(IResourceStore<byte[]> underlyingStore) => host?.CreateTextureLoaderStore(underlyingStore);

        #endregion

        private class BeatmapManagerWorkingBeatmap : WorkingBeatmap
        {
            [NotNull]
            private readonly IBeatmapResourceProvider resources;

            [CanBeNull]
            private WeakReference<byte[]> rawBeatmapBytes;

            private string backgroundStoragePath;
            private bool backgroundStoragePathResolved;

            private string audioStoragePath;
            private bool audioStoragePathResolved;

            private string beatmapFileStorePath;
            private bool beatmapFileStorePathResolved;

            private string storyboardFileStorePath;
            private bool storyboardFileStorePathResolved;

            public BeatmapManagerWorkingBeatmap(BeatmapInfo beatmapInfo, [NotNull] IBeatmapResourceProvider resources)
                : base(beatmapInfo, resources.AudioManager)
            {
                this.resources = resources;
            }

            private string getBackgroundStoragePath()
            {
                if (!backgroundStoragePathResolved)
                {
                    if (!string.IsNullOrEmpty(Metadata?.BackgroundFile))
                    {
                        string hash = BackgroundFileHash;
                        if (!string.IsNullOrEmpty(hash) && hash.Length >= 32)
                            backgroundStoragePath = ModelExtensions.GetStoragePathFromHash(hash);
                        else
                            backgroundStoragePath = BeatmapSetInfo.GetPathForFile(Metadata.BackgroundFile);

                        if (resources is WorkingBeatmapCache cache && BeatmapSetInfo.ID != Guid.Empty && BeatmapSetInfo.Files.Count > 0)
                            cache.cacheBackgroundFile(BeatmapSetInfo.ID, BeatmapSetInfo.Hash, Metadata.BackgroundFile, hash, backgroundStoragePath);
                    }
                    else
                    {
                        backgroundStoragePath = null;
                    }

                    backgroundStoragePathResolved = true;
                }
                return backgroundStoragePath;
            }

            private string getAudioStoragePath()
            {
                if (!audioStoragePathResolved)
                {
                    audioStoragePath = !string.IsNullOrEmpty(Metadata?.AudioFile) && Metadata.AudioFile != virtual_track_filename
                        ? BeatmapSetInfo.GetPathForFile(Metadata.AudioFile)
                        : null;
                    audioStoragePathResolved = true;
                }
                return audioStoragePath;
            }

            private string getBeatmapFileStorePath()
            {
                if (!beatmapFileStorePathResolved)
                {
                    var file = BeatmapInfo.File;
                    if (file != null)
                    {
                        string hash = file.File?.Hash;
                        if (!string.IsNullOrEmpty(hash) && hash.Length >= 32)
                            beatmapFileStorePath = ModelExtensions.GetStoragePathFromHash(hash);
                        else
                            beatmapFileStorePath = BeatmapSetInfo.GetPathForFile(file.Filename);
                    }
                    else
                    {
                        beatmapFileStorePath = null;
                    }

                    beatmapFileStorePathResolved = true;
                }
                return beatmapFileStorePath;
            }

            private string getStoryboardFileStorePath()
            {
                if (!storyboardFileStorePathResolved)
                {
                    storyboardFileStorePath = resolveStoryboardStoragePath(BeatmapSetInfo);
                    storyboardFileStorePathResolved = true;
                }
                return storyboardFileStorePath;
            }

            private static string resolveStoryboardStoragePath(BeatmapSetInfo beatmapSetInfo)
            {
                var files = beatmapSetInfo?.Files;
                if (files == null || files.Count == 0)
                    return null;

                bool hasAnyOsb = false;

                for (int i = 0; i < files.Count; i++)
                {
                    if (files[i].Filename.EndsWith(@".osb", StringComparison.OrdinalIgnoreCase))
                    {
                        hasAnyOsb = true;
                        break;
                    }
                }

                if (!hasAnyOsb)
                    return null;

                var metadata = beatmapSetInfo.Metadata;
                ReadOnlySpan<char> artist = metadata.Artist.AsSpan();
                ReadOnlySpan<char> title = artist.Length > 0 ? metadata.Title.AsSpan() : ReadOnlySpan<char>.Empty;
                ReadOnlySpan<char> baseName = artist.Length > 0
                    ? ReadOnlySpan<char>.Empty
                    : Path.GetFileNameWithoutExtension(metadata.AudioFile.AsSpan());
                ReadOnlySpan<char> author = metadata.Author.Username.AsSpan();

                int maxRawLen = (artist.Length > 0 ? artist.Length + 3 + title.Length : baseName.Length)
                                + (author.Length > 0 ? 3 + author.Length : 0)
                                + 4;

                char[] rented = null;
                Span<char> rawBuf = maxRawLen <= 256 ? stackalloc char[maxRawLen] : (rented = ArrayPool<char>.Shared.Rent(maxRawLen));
                char[] validRented = null;
                Span<char> validBuf = maxRawLen <= 256 ? stackalloc char[maxRawLen] : (validRented = ArrayPool<char>.Shared.Rent(maxRawLen));

                try
                {
                    int pos = 0;

                    if (artist.Length > 0)
                    {
                        artist.CopyTo(rawBuf);
                        pos += artist.Length;
                        @" - ".AsSpan().CopyTo(rawBuf[pos..]);
                        pos += 3;
                        title.CopyTo(rawBuf[pos..]);
                        pos += title.Length;
                    }
                    else
                    {
                        baseName.CopyTo(rawBuf);
                        pos += baseName.Length;
                    }

                    if (author.Length > 0)
                    {
                        @" (".AsSpan().CopyTo(rawBuf[pos..]);
                        pos += 2;
                        author.CopyTo(rawBuf[pos..]);
                        pos += author.Length;
                        rawBuf[pos++] = ')';
                    }

                    @".osb".AsSpan().CopyTo(rawBuf[pos..]);
                    pos += 4;

                    int validLen = ModelExtensions.CopyValidFilename(rawBuf[..pos], validBuf);
                    ReadOnlySpan<char> expected = validBuf[..validLen];

                    for (int i = 0; i < files.Count; i++)
                    {
                        var f = files[i];
                        if (f.Filename.AsSpan().Equals(expected, StringComparison.OrdinalIgnoreCase))
                            return f.File.GetStoragePath();
                    }

                    return null;
                }
                finally
                {
                    if (rented != null)
                        ArrayPool<char>.Shared.Return(rented);
                    if (validRented != null)
                        ArrayPool<char>.Shared.Return(validRented);
                }
            }

            private static bool md5Equals(ReadOnlySpan<byte> hash, ReadOnlySpan<char> hex)
            {
                if (hex.Length != 32 || hash.Length != 16)
                    return false;

                for (int i = 0; i < 16; i++)
                {
                    byte b = hash[i];
                    char c1 = hex[i * 2];
                    char c2 = hex[i * 2 + 1];

                    int v1 = c1 >= '0' && c1 <= '9' ? c1 - '0' : (c1 >= 'a' && c1 <= 'f' ? c1 - 'a' + 10 : (c1 >= 'A' && c1 <= 'F' ? c1 - 'A' + 10 : -1));
                    int v2 = c2 >= '0' && c2 <= '9' ? c2 - '0' : (c2 >= 'a' && c2 <= 'f' ? c2 - 'a' + 10 : (c2 >= 'A' && c2 <= 'F' ? c2 - 'A' + 10 : -1));

                    if (v1 < 0 || v2 < 0 || (v1 << 4 | v2) != b)
                        return false;
                }

                return true;
            }

            [CanBeNull]
            private byte[] getRawBeatmapBytes()
            {
                if (rawBeatmapBytes != null && rawBeatmapBytes.TryGetTarget(out byte[] cached))
                    return cached;

                if (BeatmapInfo.Path == null)
                    return null;

                string fileStorePath = getBeatmapFileStorePath();

                using (var stream = GetStream(fileStorePath))
                {
                    if (stream == null)
                    {
                        Logger.Log($"Beatmap failed to load (file {BeatmapInfo.Path} not found on disk at expected location {fileStorePath}).", level: LogLevel.Error);
                        return null;
                    }

                    byte[] bytes;

                    if (stream.CanSeek)
                    {
                        long remaining = stream.Length - stream.Position;

                        if (remaining == 0)
                            bytes = Array.Empty<byte>();
                        else if (remaining > 0 && remaining <= int.MaxValue)
                        {
                            bytes = GC.AllocateUninitializedArray<byte>((int)remaining);
                            stream.ReadExactly(bytes);
                        }
                        else
                        {
                            bytes = stream.ReadAllBytesToArray();
                        }
                    }
                    else
                    {
                        bytes = stream.ReadAllBytesToArray();
                    }

                    if (rawBeatmapBytes == null)
                        rawBeatmapBytes = new WeakReference<byte[]>(bytes);
                    else
                        rawBeatmapBytes.SetTarget(bytes);

                    return bytes;
                }
            }

            protected override IBeatmap GetBeatmap()
            {
                if (BeatmapInfo.Path == null)
                    return new Beatmap { BeatmapInfo = BeatmapInfo };

                try
                {
                    byte[] bytes = getRawBeatmapBytes();

                    if (bytes == null)
                        return null;

                    Span<byte> hashBytes = stackalloc byte[16];
                    MD5.HashData(bytes, hashBytes);

                    if (string.IsNullOrEmpty(BeatmapInfo.MD5Hash) || !md5Equals(hashBytes, BeatmapInfo.MD5Hash.AsSpan()))
                    {
                        Logger.Log($"Beatmap failed to load (file {BeatmapInfo.Path} does not have the expected hash).", level: LogLevel.Error);
                        return null;
                    }

                    string streamMD5 = BeatmapInfo.MD5Hash;

                    string streamSHA2;
                    if (!string.IsNullOrEmpty(BeatmapInfo.Hash))
                    {
                        streamSHA2 = BeatmapInfo.Hash;
                    }
                    else
                    {
                        Span<byte> shaBytes = stackalloc byte[32];
                        SHA256.HashData(bytes, shaBytes);
                        streamSHA2 = Convert.ToHexStringLower(shaBytes);
                    }

                    var beatmap = Decoder.Decode<Beatmap>(bytes);

                    beatmap.BeatmapInfo.MD5Hash = streamMD5;
                    beatmap.BeatmapInfo.Hash = streamSHA2;

                    if (BeatmapInfo.TotalObjectCount > 0 && BeatmapInfo.Length > 0)
                    {
                        beatmap.BeatmapInfo.Length = BeatmapInfo.Length;
                        beatmap.BeatmapInfo.BPM = BeatmapInfo.BPM;
                        beatmap.BeatmapInfo.EndTimeObjectCount = BeatmapInfo.EndTimeObjectCount;
                        beatmap.BeatmapInfo.TotalObjectCount = BeatmapInfo.TotalObjectCount;
                    }
                    else
                    {
                        beatmap.BeatmapInfo.UpdateStatisticsFromBeatmap(beatmap);
                    }

                    return beatmap;
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Beatmap failed to load");
                    return null;
                }
            }

            public override Texture GetPanelBackground() => getBackgroundFromStore(resources.BeatmapPanelTextureStore);

            public override Texture TryGetCachedPanelBackground()
            {
                if (string.IsNullOrEmpty(Metadata?.BackgroundFile))
                    return null;

                string fileStorePath = getBackgroundStoragePath();
                if (string.IsNullOrEmpty(fileStorePath))
                    return null;

                if (resources.BeatmapPanelTextureStore is RetainingLargeTextureStore retainingStore
                    && retainingStore.TryGetRetainedOrCached(fileStorePath, out var cached))
                    return cached;

                return null;
            }

            public override Texture GetBackground() => getBackgroundFromStore(resources.LargeTextureStore);

            public override Texture TryGetCachedBackground()
            {
                if (string.IsNullOrEmpty(Metadata?.BackgroundFile))
                    return null;

                string fileStorePath = getBackgroundStoragePath();
                if (string.IsNullOrEmpty(fileStorePath))
                    return null;

                if (resources.LargeTextureStore is RetainingLargeTextureStore retainingStore
                    && retainingStore.TryGetRetainedOrCached(fileStorePath, out var cached))
                    return cached;

                return null;
            }

            public override async Task<Texture> GetBackgroundAsync(CancellationToken cancellationToken = default)
            {
                var cached = TryGetCachedBackground();
                if (cached != null)
                    return cached;

                Task<Texture> loadTask = BackgroundLoadTask;

                if (loadTask != null && (!Task.CurrentId.HasValue || loadTask.Id != Task.CurrentId.Value) && !loadTask.IsFaulted && !loadTask.IsCanceled)
                {
                    try
                    {
                        var result = await loadTask.WaitAsync(cancellationToken).ConfigureAwait(false);
                        // Ref-counted textures from LargeTextureStore are per-caller handles: never share loadTask's single
                        // handle across callers (or return an already-disposed handle after cancellation or LRU eviction).
                        // Acquire an independent retained reference from the store once loadTask finishes.
                        if (result != null && !RetainingLargeTextureStore.IsRefCountedTexture(result) && result.Available)
                            return result;
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                    }
                }

                return await getBackgroundFromStoreAsync(resources.LargeTextureStore, cancellationToken).ConfigureAwait(false);
            }

            private Texture getBackgroundFromStore(TextureStore store)
            {
                if (string.IsNullOrEmpty(Metadata?.BackgroundFile))
                    return null;

                try
                {
                    string fileStorePath = getBackgroundStoragePath();
                    if (string.IsNullOrEmpty(fileStorePath))
                        return null;

                    var texture = store.Get(fileStorePath);

                    if (texture == null)
                    {
                        Logger.Log($"Beatmap background failed to load (file {Metadata.BackgroundFile} not found on disk at expected location {fileStorePath}).");
                        return null;
                    }

                    return texture;
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Background failed to load");
                    return null;
                }
            }

            private async Task<Texture> getBackgroundFromStoreAsync(TextureStore store, CancellationToken cancellationToken)
            {
                if (string.IsNullOrEmpty(Metadata?.BackgroundFile))
                    return null;

                try
                {
                    string fileStorePath = getBackgroundStoragePath();
                    if (string.IsNullOrEmpty(fileStorePath))
                        return null;

                    Texture texture;

                    if (store is RetainingLargeTextureStore retainingStore)
                        texture = await retainingStore.GetRetainedAsync(fileStorePath, cancellationToken: cancellationToken).ConfigureAwait(false);
                    else
                        texture = await store.GetAsync(fileStorePath, cancellationToken: cancellationToken).ConfigureAwait(false);

                    if (texture == null)
                    {
                        Logger.Log($"Beatmap background failed to load (file {Metadata.BackgroundFile} not found on disk at expected location {fileStorePath}).");
                        return null;
                    }

                    return texture;
                }
                catch (OperationCanceledException)
                {
                    return null;
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Background failed to load");
                    return null;
                }
            }

            protected override async Task<Track> GetBeatmapTrackAsync(CancellationToken cancellationToken = default)
            {
                if (string.IsNullOrEmpty(Metadata?.AudioFile))
                    return null;

                if (Metadata.AudioFile == virtual_track_filename)
                    return null;

                try
                {
                    string fileStorePath = getAudioStoragePath();
                    if (fileStorePath == null)
                        return null;

                    var track = await resources.Tracks.GetAsync(fileStorePath, cancellationToken).ConfigureAwait(false);

                    if (track == null)
                    {
                        Logger.Log($"Beatmap failed to load (file {Metadata.AudioFile} not found on disk at expected location {fileStorePath}).", level: LogLevel.Error);
                        return null;
                    }

                    return track;
                }
                catch (OperationCanceledException)
                {
                    return null;
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Track failed to load");
                    return null;
                }
            }

            protected override Track GetBeatmapTrack()
            {
                if (string.IsNullOrEmpty(Metadata?.AudioFile))
                    return null;

                if (Metadata.AudioFile == virtual_track_filename)
                    return null;

                try
                {
                    string fileStorePath = getAudioStoragePath();
                    var track = resources.Tracks.Get(fileStorePath);

                    if (track == null)
                    {
                        Logger.Log($"Beatmap failed to load (file {Metadata.AudioFile} not found on disk at expected location {fileStorePath}).", level: LogLevel.Error);
                        return null;
                    }

                    return track;
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Track failed to load");
                    return null;
                }
            }

            protected override Waveform GetWaveform()
            {
                if (string.IsNullOrEmpty(Metadata?.AudioFile))
                    return null;

                if (Metadata.AudioFile == virtual_track_filename)
                    return null;

                try
                {
                    string fileStorePath = getAudioStoragePath();

                    var trackData = GetStream(fileStorePath);

                    if (trackData == null)
                    {
                        Logger.Log($"Beatmap waveform failed to load (file {Metadata.AudioFile} not found on disk at expected location {fileStorePath}).", level: LogLevel.Error);
                        return null;
                    }

                    return new Waveform(trackData);
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Waveform failed to load");
                    return null;
                }
            }

            protected override Storyboard GetStoryboard()
            {
                Storyboard storyboard;

                if (BeatmapInfo.Path == null)
                    return new Storyboard();

                try
                {
                    byte[] bytes = getRawBeatmapBytes();

                    if (bytes == null)
                        return new Storyboard();

                    Stream storyboardFileStream = null;
                    string storyboardFileStorePath = getStoryboardFileStorePath();

                    if (storyboardFileStorePath != null)
                    {
                        storyboardFileStream = GetStream(storyboardFileStorePath);

                        if (storyboardFileStream == null)
                            Logger.Log($"Storyboard failed to load (file {getMainStoryboardFilename(BeatmapSetInfo.Metadata)} not found on disk at expected location {storyboardFileStorePath})", level: LogLevel.Error);
                    }

                    if (storyboardFileStream != null)
                    {
                        // Stand-alone storyboard was found, so parse in addition to the beatmap's local storyboard.
                        using (storyboardFileStream)
                        using (var secondaryReader = new LineBufferedReader(storyboardFileStream))
                            storyboard = Decoder.Decode<Storyboard>(bytes, secondaryReader);
                    }
                    else
                    {
                        storyboard = Decoder.Decode<Storyboard>(bytes);
                    }
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Storyboard failed to load");
                    storyboard = new Storyboard();
                }

                storyboard.BeatmapInfo = BeatmapInfo;

                return storyboard;
            }

            protected internal override ISkin GetSkin()
            {
                try
                {
                    byte[] bytes = getRawBeatmapBytes();
                    return bytes != null
                        ? new LegacyBeatmapSkin(BeatmapInfo, resources, bytes.AsMemory())
                        : new LegacyBeatmapSkin(BeatmapInfo, resources);
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Skin failed to load");
                    return null;
                }
            }

            public override Stream GetStream(string storagePath) => resources.Files.GetStream(storagePath);

            private string getMainStoryboardFilename(IBeatmapMetadataInfo metadata)
            {
                // Matches stable implementation, because it's probably simpler than trying to do anything else.
                // This may need to be reconsidered after we begin storing storyboards in the new editor.
                string baseFilename = (metadata.Artist.Length > 0 ? metadata.Artist + @" - " + metadata.Title : Path.GetFileNameWithoutExtension(metadata.AudioFile))
                                      + (metadata.Author.Username.Length > 0 ? @" (" + metadata.Author.Username + @")" : string.Empty)
                                      + @".osb";
                return baseFilename.GetValidFilename();
            }
        }

        private readonly record struct BackgroundHashKey(Guid SetId, string BackgroundFile);

        private sealed class BackgroundHashKeyComparer : IEqualityComparer<BackgroundHashKey>
        {
            public static readonly BackgroundHashKeyComparer Instance = new BackgroundHashKeyComparer();

            public bool Equals(BackgroundHashKey x, BackgroundHashKey y)
                => x.SetId == y.SetId && string.Equals(x.BackgroundFile, y.BackgroundFile, StringComparison.OrdinalIgnoreCase);

            public int GetHashCode(BackgroundHashKey obj)
                => HashCode.Combine(obj.SetId, StringComparer.OrdinalIgnoreCase.GetHashCode(obj.BackgroundFile));
        }

        private sealed class BackgroundHashEntry
        {
            public string SetHash;
            public string Hash;
            public string StoragePath;
            public readonly LinkedListNode<BackgroundHashKey> Node;

            public BackgroundHashEntry(string setHash, string hash, string storagePath, LinkedListNode<BackgroundHashKey> node)
            {
                SetHash = setHash;
                Hash = hash;
                StoragePath = storagePath;
                Node = node;
            }
        }

        private sealed class SetFilesCacheEntry
        {
            public string Hash;
            public CachedSetFile[] Files;
            public readonly LinkedListNode<Guid> Node;

            public SetFilesCacheEntry(string hash, CachedSetFile[] files, LinkedListNode<Guid> node)
            {
                Hash = hash;
                Files = files;
                Node = node;
            }
        }

        private void loadBackgroundHashCache()
        {
            try
            {
                if (cacheStorage == null || !cacheStorage.Exists(background_cache_filename))
                    return;

                using var stream = cacheStorage.GetStream(background_cache_filename, FileAccess.Read, FileMode.Open);
                using var reader = new BinaryReader(stream);

                if (stream.Length < 12)
                    return;

                uint magic = reader.ReadUInt32();
                int version = reader.ReadInt32();
                int count = reader.ReadInt32();

                if (magic != background_cache_magic || version != background_cache_version || count <= 0 || count > max_background_hash_cache_size)
                    return;

                var entries = new (BackgroundHashKey key, string setHash, string fileHash)[count];
                Span<byte> guidBytes = stackalloc byte[16];

                for (int i = 0; i < count; i++)
                {
                    if (reader.Read(guidBytes) != 16)
                        return;

                    var setId = new Guid(guidBytes);
                    string setHash = reader.ReadString();
                    string bgFile = reader.ReadString();
                    string fileHash = reader.ReadString();

                    entries[i] = (new BackgroundHashKey(setId, bgFile), setHash, fileHash.Length == 0 ? null : fileHash);
                }

                lock (backgroundHashLock)
                {
                    for (int i = 0; i < entries.Length; i++)
                    {
                        var item = entries[i];
                        if (item.key.SetId == Guid.Empty || string.IsNullOrEmpty(item.key.BackgroundFile) || string.IsNullOrEmpty(item.setHash))
                            continue;

                        if (backgroundHashMap.ContainsKey(item.key))
                            continue;

                        if (backgroundHashMap.Count >= max_background_hash_cache_size && backgroundHashLru.First != null)
                        {
                            var oldest = backgroundHashLru.First;
                            backgroundHashLru.RemoveFirst();
                            backgroundHashMap.Remove(oldest.Value);
                        }

                        var node = backgroundHashLru.AddLast(item.key);
                        backgroundHashMap[item.key] = new BackgroundHashEntry(item.setHash, item.fileHash, storagePath: null, node);
                    }
                }
            }
            catch
            {
                // Ignore corrupt or unavailable cache files; entries will be re-populated naturally.
            }
        }

        internal void FlushBackgroundHashCache()
        {
            int generation = Interlocked.Increment(ref backgroundCacheSaveGeneration);
            saveBackgroundHashCacheIfLatest(generation);
        }

        private void scheduleSaveBackgroundHashCache()
        {
            if (cacheStorage == null)
                return;

            int generation = Interlocked.Increment(ref backgroundCacheSaveGeneration);
            Task.Delay(2500).ContinueWith(_ => saveBackgroundHashCacheIfLatest(generation), TaskScheduler.Default);
        }

        private void saveBackgroundHashCacheIfLatest(int generation)
        {
            if (cacheStorage == null || Volatile.Read(ref backgroundCacheSaveGeneration) != generation)
                return;

            List<(Guid setId, string setHash, string bgFile, string fileHash)> snapshot;

            lock (backgroundHashLock)
            {
                if (!backgroundCacheDirty)
                    return;

                backgroundCacheDirty = false;
                snapshot = new List<(Guid, string, string, string)>(backgroundHashMap.Count);

                foreach (var kvp in backgroundHashMap)
                {
                    if (!string.IsNullOrEmpty(kvp.Value.SetHash))
                        snapshot.Add((kvp.Key.SetId, kvp.Value.SetHash, kvp.Key.BackgroundFile, kvp.Value.Hash ?? string.Empty));
                }
            }

            try
            {
                using var stream = cacheStorage.CreateFileSafely(background_cache_filename);
                using var writer = new BinaryWriter(stream);

                writer.Write(background_cache_magic);
                writer.Write(background_cache_version);
                writer.Write(snapshot.Count);

                Span<byte> guidBytes = stackalloc byte[16];

                for (int i = 0; i < snapshot.Count; i++)
                {
                    var item = snapshot[i];
                    item.setId.TryWriteBytes(guidBytes);
                    writer.Write(guidBytes);
                    writer.Write(item.setHash);
                    writer.Write(item.bgFile);
                    writer.Write(item.fileHash);
                }
            }
            catch
            {
                // Ignore transient filesystem errors during background cache persistence.
            }
        }

        /// <summary>
        /// Lightweight <see cref="WorkingBeatmap"/> tailored for song select panels: resolves only the single
        /// background file hash (cached per beatmap set + filename) without hydrating <see cref="BeatmapSetInfo.Files"/>
        /// or entering <see cref="strongCache"/>.
        /// </summary>
        private sealed class PanelWorkingBeatmap : WorkingBeatmap
        {
            private readonly WorkingBeatmapCache cache;

            private string backgroundFileHash;
            private string backgroundStoragePath;
            private volatile bool backgroundResolved;

            public PanelWorkingBeatmap(BeatmapInfo beatmapInfo, WorkingBeatmapCache cache)
                : base(beatmapInfo, cache.audioManager)
            {
                this.cache = cache;
            }

            public override bool TryGetCachedBackgroundFileHash(out string hash)
            {
                if (backgroundResolved)
                {
                    hash = backgroundFileHash;
                    return true;
                }

                if (cache.TryGetCachedBackgroundFile(BeatmapInfo, out hash, out string storagePath))
                {
                    backgroundFileHash = hash;
                    backgroundStoragePath = storagePath;
                    backgroundResolved = true;
                    return true;
                }

                return false;
            }

            public override string BackgroundFileHash
            {
                get
                {
                    if (!backgroundResolved)
                    {
                        cache.ResolveBackgroundFile(BeatmapInfo, out string hash, out string storagePath);
                        backgroundFileHash = hash;
                        backgroundStoragePath = storagePath;
                        backgroundResolved = true;
                    }

                    return backgroundFileHash;
                }
            }

            public override Texture TryGetCachedPanelBackground() => tryGetCachedFromStore(cache.beatmapPanelTextureStore);

            public override Texture TryGetCachedBackground() => tryGetCachedFromStore(cache.largeTextureStore);

            public override Texture GetPanelBackground() => getFromStore(cache.beatmapPanelTextureStore);

            public override Texture GetBackground() => getFromStore(cache.largeTextureStore);

            private Texture tryGetCachedFromStore(RetainingLargeTextureStore store)
            {
                if (string.IsNullOrEmpty(Metadata?.BackgroundFile))
                    return null;

                if (!TryGetCachedBackgroundFileHash(out _))
                    return null;

                if (string.IsNullOrEmpty(backgroundStoragePath))
                    return null;

                return store.TryGetRetainedOrCached(backgroundStoragePath, out var cached) ? cached : null;
            }

            private Texture getFromStore(TextureStore store)
            {
                string backgroundFile = Metadata?.BackgroundFile;
                if (string.IsNullOrEmpty(backgroundFile))
                    return null;

                try
                {
                    _ = BackgroundFileHash;
                    if (string.IsNullOrEmpty(backgroundStoragePath))
                        return null;

                    var texture = store.Get(backgroundStoragePath);

                    if (texture == null)
                    {
                        Logger.Log($"Beatmap background failed to load (file {backgroundFile} not found on disk at expected location {backgroundStoragePath}).");
                        return null;
                    }

                    return texture;
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Background failed to load");
                    return null;
                }
            }

            private WorkingBeatmap getFullWorkingBeatmap()
            {
                BeatmapInfo target = BeatmapInfo;

                if (target.IsManaged)
                {
                    target = target.Detach();
                }
                else
                {
                    if (cache.TryGetCachedWorkingBeatmap(target, out var cachedWorking)
                        && (target.BeatmapSet?.Files.Count != 0 || cachedWorking.BeatmapInfo.BeatmapSet?.Files.Count > 0))
                    {
                        return cachedWorking;
                    }

                    if (target.BeatmapSet?.Files.Count == 0)
                    {
                        Guid id = target.ID;
                        Guid setId = target.BeatmapSet.ID;
                        string setHash = target.BeatmapSet.Hash ?? string.Empty;

                        if (setId != Guid.Empty && cache.TryGetCachedSetFiles(setId, setHash, out var cachedFiles))
                        {
                            var hydrated = target.CloneWithFiles(setHash, cachedFiles);
                            if (hydrated != null)
                                return cache.GetWorkingBeatmap(hydrated, cacheSetFiles: false);
                        }

                        if (cache.realm != null)
                        {
                            target = cache.realm.Run(r =>
                            {
                                if (setId != Guid.Empty)
                                {
                                    var set = r.Find<BeatmapSetInfo>(setId);
                                    if (set != null)
                                        return target.CloneWithFiles(set) ?? r.Find<BeatmapInfo>(id)?.Detach();
                                }

                                return r.Find<BeatmapInfo>(id)?.Detach();
                            }) ?? target;
                        }
                    }
                }

                return cache.GetWorkingBeatmap(target);
            }

            protected override IBeatmap GetBeatmap() => getFullWorkingBeatmap().Beatmap;

            protected override Track GetBeatmapTrack() => getFullWorkingBeatmap().LoadTrack();

            protected internal override ISkin GetSkin() => getFullWorkingBeatmap().Skin;

            public override Stream GetStream(string storagePath) => cache.files.GetStream(storagePath);
        }
    }
}
