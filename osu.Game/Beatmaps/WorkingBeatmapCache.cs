// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Buffers;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
using osu.Game.Skinning;
using osu.Game.Storyboards;

namespace osu.Game.Beatmaps
{
    public class WorkingBeatmapCache : IBeatmapResourceProvider, IWorkingBeatmapCache
    {
        private readonly WeakList<BeatmapManagerWorkingBeatmap> workingCache = new WeakList<BeatmapManagerWorkingBeatmap>();
        private readonly System.Collections.Generic.Dictionary<Guid, WeakReference<BeatmapManagerWorkingBeatmap>> fastWorkingCache = new System.Collections.Generic.Dictionary<Guid, WeakReference<BeatmapManagerWorkingBeatmap>>();
        private int missCounter;
        private const int max_strong_cache_size = 12;
        private readonly System.Collections.Generic.List<BeatmapManagerWorkingBeatmap> strongCache = new System.Collections.Generic.List<BeatmapManagerWorkingBeatmap>(max_strong_cache_size);

        private void touchStrongCache(BeatmapManagerWorkingBeatmap working)
        {
            int count = strongCache.Count;
            if (count > 0 && strongCache[count - 1] == working)
                return;

            strongCache.Remove(working);
            strongCache.Add(working);

            if (strongCache.Count > max_strong_cache_size)
                strongCache.RemoveAt(0);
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

        public WorkingBeatmapCache(ITrackStore trackStore, AudioManager audioManager, IResourceStore<byte[]> resources, IResourceStore<byte[]> files, WorkingBeatmap defaultBeatmap = null,
                                   GameHost host = null, RealmAccess realm = null)
        {
            DefaultBeatmap = defaultBeatmap;

            this.audioManager = audioManager;
            this.resources = resources;
            this.host = host;
            this.files = files;
            largeTextureStore = new RetainingLargeTextureStore(host?.Renderer ?? new DummyRenderer(), host?.CreateTextureLoaderStore(files), capacity: 6, maxRetainedBytes: 96L * 1024 * 1024);
            beatmapPanelTextureStore = new RetainingLargeTextureStore(host?.Renderer ?? new DummyRenderer(), new BeatmapPanelBackgroundTextureLoaderStore(host?.CreateTextureLoaderStore(files)), capacity: 96, maxRetainedBytes: 64L * 1024 * 1024);
            this.trackStore = trackStore;
            this.realm = realm;
        }

        public void Invalidate(BeatmapSetInfo info)
        {
            var beatmaps = info.Beatmaps;
            for (int i = 0; i < beatmaps.Count; i++)
                Invalidate(beatmaps[i]);
        }

        public void Invalidate(BeatmapInfo info)
        {
            lock (workingCache)
            {
                if (info.ID != Guid.Empty)
                    fastWorkingCache.Remove(info.ID);

                BeatmapManagerWorkingBeatmap working = null;

                foreach (var w in workingCache)
                {
                    if (info.Equals(w.BeatmapInfo))
                    {
                        working = w;
                        break;
                    }
                }

                if (working != null)
                {
                    Logger.Log($"Invalidating working beatmap cache for {info}");
                    workingCache.Remove(working);
                    strongCache.Remove(working);
                    OnInvalidated?.Invoke(working);
                }
                else
                {
                    strongCache.RemoveAll(w => info.Equals(w.BeatmapInfo));
                }
            }

            string backgroundFile = info.Metadata?.BackgroundFile;
            if (!string.IsNullOrEmpty(backgroundFile))
            {
                var setFiles = info.BeatmapSet?.Files;
                if (setFiles != null)
                {
                    for (int i = 0; i < setFiles.Count; i++)
                    {
                        var file = setFiles[i];
                        if (string.Equals(file.Filename, backgroundFile, StringComparison.OrdinalIgnoreCase))
                        {
                            string storagePath = ModelExtensions.GetStoragePathFromHash(file.File?.Hash);
                            if (!string.IsNullOrEmpty(storagePath))
                            {
                                beatmapPanelTextureStore.Invalidate(storagePath);
                                largeTextureStore.Invalidate(storagePath);
                            }

                            break;
                        }
                    }
                }
            }
        }

        public event Action<WorkingBeatmap> OnInvalidated;

        internal bool TryGetCachedWorkingBeatmap([CanBeNull] BeatmapInfo beatmapInfo, out WorkingBeatmap working)
        {
            if (beatmapInfo == null || ReferenceEquals(beatmapInfo, DefaultBeatmap.BeatmapInfo))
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
        {
            if (beatmapInfo == null || ReferenceEquals(beatmapInfo, DefaultBeatmap.BeatmapInfo))
                return DefaultBeatmap;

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

                if (working == null)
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

                workingCache.Add(working = new BeatmapManagerWorkingBeatmap(beatmapInfo, this));
                if (beatmapInfo.ID != Guid.Empty)
                {
                    if (weakWorking != null)
                        weakWorking.SetTarget(working);
                    else
                        fastWorkingCache[beatmapInfo.ID] = new WeakReference<BeatmapManagerWorkingBeatmap>(working);
                }

                touchStrongCache(working);

                // best effort; may be higher than expected.
                if ((++missCounter & 31) == 0)
                {
                    int cacheCount = 0;
                    foreach (var _ in workingCache)
                        cacheCount++;

                    GlobalStatistics.Get<int>("Beatmaps", $"Cached {nameof(WorkingBeatmap)}s").Value = cacheCount;
                }

                return working;
            }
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
                    if (BeatmapInfo.Path != null)
                    {
                        string hash = BeatmapInfo.File?.File?.Hash;
                        if (!string.IsNullOrEmpty(hash) && hash.Length >= 32)
                            beatmapFileStorePath = ModelExtensions.GetStoragePathFromHash(hash);
                        else
                            beatmapFileStorePath = BeatmapSetInfo.GetPathForFile(BeatmapInfo.Path);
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
                Task<Texture> loadTask = BackgroundLoadTask;

                if (loadTask != null && (!Task.CurrentId.HasValue || loadTask.Id != Task.CurrentId.Value) && !loadTask.IsFaulted && !loadTask.IsCanceled)
                {
                    try
                    {
                        var result = await loadTask.WaitAsync(cancellationToken).ConfigureAwait(false);
                        if (result != null)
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
    }
}
