// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using JetBrains.Annotations;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Extensions;
using osu.Framework.Graphics.Textures;
using osu.Framework.Logging;
using osu.Game.Graphics.Textures;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.UI;
using osu.Game.Skinning;
using osu.Game.Localisation;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Storyboards;

namespace osu.Game.Beatmaps
{
    public abstract class WorkingBeatmap : IWorkingBeatmap
    {
        public readonly BeatmapInfo BeatmapInfo;
        public readonly BeatmapSetInfo BeatmapSetInfo;

        // TODO: remove once the fallback lookup is not required (and access via `working.BeatmapInfo.Metadata` directly).
        public BeatmapMetadata Metadata => BeatmapInfo.Metadata;

        private string backgroundFileHash;
        private bool backgroundFileHashResolved;

        /// <summary>
        /// Cached hash of the background file associated with this beatmap, if any.
        /// </summary>
        public virtual string BackgroundFileHash
        {
            get
            {
                if (!backgroundFileHashResolved)
                {
                    backgroundFileHash = !string.IsNullOrEmpty(Metadata?.BackgroundFile)
                        ? BeatmapSetInfo.GetFile(Metadata.BackgroundFile)?.File?.Hash
                        : null;
                    backgroundFileHashResolved = true;
                }

                return backgroundFileHash;
            }
        }

        /// <summary>
        /// Attempts to obtain <see cref="BackgroundFileHash"/> without performing any blocking database lookups.
        /// </summary>
        public virtual bool TryGetCachedBackgroundFileHash(out string hash)
        {
            hash = BackgroundFileHash;
            return true;
        }

        public Storyboard Storyboard
        {
            get
            {
                var existing = storyboard;
                if (existing != null)
                    return existing;

                lock (resourceLock)
                    return storyboard ??= GetStoryboard();
            }
        }

        public ISkin Skin
        {
            get
            {
                var existing = skin;
                if (existing != null)
                    return existing;

                lock (resourceLock)
                    return skin ??= GetSkin();
            }
        }

        private AudioManager audioManager { get; }

        private CancellationTokenSource loadCancellationSource;

        private readonly Lock beatmapFetchLock = new Lock();
        private readonly Lock resourceLock = new Lock();

        private volatile Storyboard storyboard;
        private volatile ISkin skin;

        private Track track; // track is not Lazy as we allow transferring and loading multiple times.
        private Waveform waveform; // waveform is also not Lazy as the track may change.

        protected WorkingBeatmap(BeatmapInfo beatmapInfo, AudioManager audioManager)
        {
            this.audioManager = audioManager;

            BeatmapInfo = beatmapInfo;
            BeatmapSetInfo = beatmapInfo.BeatmapSet ?? new BeatmapSetInfo();
        }

        #region Resource getters

        protected virtual Waveform GetWaveform() => new Waveform(null);

        protected virtual Storyboard GetStoryboard() => new Storyboard
        {
            BeatmapInfo = BeatmapInfo,
            Beatmap = Beatmap,
        };

        protected abstract IBeatmap GetBeatmap();
        public abstract Texture GetBackground();
        public virtual async Task<Texture> GetBackgroundAsync(CancellationToken cancellationToken = default)
        {
            Task<Texture> loadTask;

            lock (backgroundFetchLock)
                loadTask = backgroundLoadTask;

            if (loadTask != null && (!Task.CurrentId.HasValue || loadTask.Id != Task.CurrentId.Value) && !loadTask.IsFaulted && !loadTask.IsCanceled)
            {
                try
                {
                    var result = await loadTask.WaitAsync(cancellationToken).ConfigureAwait(false);
                    if (result != null && !RetainingLargeTextureStore.IsRefCountedTexture(result) && result.Available)
                        return result;
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                }
            }

            return await Task.Run(GetBackground, cancellationToken).ConfigureAwait(false);
        }
        public virtual Texture GetPanelBackground() => GetBackground();
        public virtual Texture TryGetCachedPanelBackground() => null;
        public virtual Texture TryGetCachedBackground() => null;
        protected abstract Track GetBeatmapTrack();

        protected virtual Task<Track> GetBeatmapTrackAsync(CancellationToken cancellationToken = default)
            => Task.Run(GetBeatmapTrack, cancellationToken);

        /// <summary>
        /// Creates a new skin instance for this beatmap.
        /// </summary>
        /// <remarks>
        /// This should only be called externally in scenarios where it is explicitly desired to get a new instance of a skin
        /// (e.g. for editing purposes, to avoid state pollution).
        /// For standard reading purposes, <see cref="Skin"/> should always be used directly.
        /// </remarks>
        protected internal abstract ISkin GetSkin();

        #endregion

        #region Async load control

        private Task<Track> trackLoadTask;
        private readonly object trackFetchLock = new object();
        private CancellationTokenSource trackLoadCancellationSource;

        private Task<Texture> backgroundLoadTask;
        private readonly object backgroundFetchLock = new object();
        private CancellationTokenSource backgroundLoadCancellationSource;

        protected Task<Texture> BackgroundLoadTask
        {
            get
            {
                lock (backgroundFetchLock)
                    return backgroundLoadTask;
            }
        }

        public virtual bool BackgroundLoaded
        {
            get
            {
                lock (backgroundFetchLock)
                    return backgroundLoadTask?.IsCompletedSuccessfully == true;
            }
        }

        internal Task<IBeatmap> GetBeatmapAsync() => loadBeatmapAsync();

        internal Task<IEnumerable<BeatmapStatistic>> GetStatisticsAsync(IRulesetInfo ruleset, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(ruleset);

            if (TryGetCachedStatistics(ruleset, out var cached))
                return Task.FromResult<IEnumerable<BeatmapStatistic>>(cached);

            if (BeatmapLoaded)
                return Task.Run(() => GetStatistics(ruleset), cancellationToken);

            return loadStatisticsAfterBeatmapAsync(ruleset, cancellationToken);
        }

        private async Task<IEnumerable<BeatmapStatistic>> loadStatisticsAfterBeatmapAsync(IRulesetInfo ruleset, CancellationToken cancellationToken)
        {
            await loadBeatmapAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return GetStatistics(ruleset);
        }

        public void BeginAsyncLoad() => BeginAsyncLoad(includeBackground: true, includeTrack: true);

        internal void BeginAsyncLoad(bool includeBackground, bool includeTrack = true)
        {
            loadBeatmapAsync();
            if (includeTrack)
                loadTrackAsync();
            if (includeBackground)
                loadBackgroundAsync();
        }

        private Task<Texture> loadBackgroundAsync()
        {
            lock (backgroundFetchLock)
            {
                if (backgroundLoadTask != null)
                    return backgroundLoadTask;

                if (string.IsNullOrEmpty(Metadata?.BackgroundFile))
                    return backgroundLoadTask = Task.FromResult<Texture>(null);

                backgroundLoadCancellationSource = new CancellationTokenSource();
                var token = backgroundLoadCancellationSource.Token;

                return backgroundLoadTask = Task.Run(GetBackground, token);
            }
        }

        private Task<Track> loadTrackAsync()
        {
            lock (trackFetchLock)
            {
                if (track is { IsDisposed: false })
                {
                    if (trackLoadTask != null && trackLoadTask.IsCompletedSuccessfully && trackLoadTask.GetAwaiter().GetResult() == track)
                        return trackLoadTask;

                    return trackLoadTask = Task.FromResult(track);
                }

                if (trackLoadTask != null)
                    return trackLoadTask;

                trackLoadCancellationSource = new CancellationTokenSource();
                var token = trackLoadCancellationSource.Token;

                return trackLoadTask = Task.Run(async () =>
                {
                    try
                    {
                        var t = await GetBeatmapTrackAsync(token).ConfigureAwait(false) ?? GetVirtualTrack(1000);

                        if (token.IsCancellationRequested)
                        {
                            t?.Dispose();
                            return null;
                        }

                        return t;
                    }
                    catch (OperationCanceledException)
                    {
                        return null;
                    }
                }, token);
            }
        }

        public void CancelAsyncLoad()
        {
            lock (beatmapFetchLock)
            {
                loadCancellationSource?.Cancel();
                loadCancellationSource = null;

                if (beatmapLoadTask?.IsCompletedSuccessfully != true)
                {
                    beatmapLoadTask = null;
                    cachedBeatmap = null;
                }
            }

            lock (trackFetchLock)
            {
                trackLoadCancellationSource?.Cancel();
                trackLoadCancellationSource = null;

                if (track == null && trackLoadTask?.IsCompletedSuccessfully != true)
                {
                    trackLoadTask = null;
                }
            }

            lock (backgroundFetchLock)
            {
                backgroundLoadCancellationSource?.Cancel();
                backgroundLoadCancellationSource = null;

                if (backgroundLoadTask?.IsCompletedSuccessfully != true)
                {
                    backgroundLoadTask = null;
                }
            }
        }

        internal void CancelTrackAsyncLoad() => DisposeUnclaimedTrack();

        internal void DisposeUnclaimedTrack()
        {
            Track unclaimedTrack = null;

            lock (trackFetchLock)
            {
                trackLoadCancellationSource?.Cancel();
                trackLoadCancellationSource = null;

                if (track == null && trackLoadTask?.IsCompletedSuccessfully == true)
                    unclaimedTrack = trackLoadTask.GetAwaiter().GetResult();

                trackLoadTask = null;
            }

            unclaimedTrack?.Dispose();
        }

        #endregion

        #region Track

        public virtual bool TrackLoaded => track is { IsDisposed: false };

        internal bool IsTrackReady
        {
            get
            {
                lock (trackFetchLock)
                    return track is { IsDisposed: false } || trackLoadTask?.IsCompleted == true;
            }
        }

        public Track LoadTrack()
        {
            lock (trackFetchLock)
            {
                Track loadedTrack = null;

                if (trackLoadTask != null)
                {
                    try
                    {
                        if (trackLoadTask.IsCompletedSuccessfully)
                            loadedTrack = trackLoadTask.GetAwaiter().GetResult();
                        else
                            loadedTrack = trackLoadTask.GetResultSafely();
                    }
                    catch
                    {
                    }

                    trackLoadTask = null;
                }

                if (loadedTrack is { IsDisposed: true })
                    loadedTrack = null;

                track = loadedTrack ?? GetBeatmapTrack() ?? GetVirtualTrack(1000);

                // the track may have changed, recycle the current waveform.
                waveform?.Dispose();
                waveform = null;

                return track;
            }
        }

        public void PrepareTrackForPreview(bool looping, double? offsetFromPreviewPoint = null)
        {
            Track.Looping = looping;
            Track.RestartPoint = Metadata.PreviewTime;

            if (!Track.IsLoaded)
            {
                // force length to be populated (https://github.com/ppy/osu-framework/issues/4202)
                Track.Seek(Track.CurrentTime);
            }

            if (Track.RestartPoint < 0 || Track.RestartPoint > Track.Length)
                Track.RestartPoint = 0.4f * Track.Length;

            offsetFromPreviewPoint ??= -MusicController.DELAY_BEFORE_FADE;

            Track.RestartPoint = Math.Clamp(Track.RestartPoint + offsetFromPreviewPoint.Value, 0, Track.Length);
        }

        /// <summary>
        /// Attempts to transfer the audio track to a target working beatmap, if valid for transferring.
        /// Used as an optimisation to avoid reload / track swap across difficulties in the same beatmap set.
        /// </summary>
        /// <param name="target">The target working beatmap to transfer this track to.</param>
        /// <returns>Whether the track has been transferred to the <paramref name="target"/>.</returns>
        public virtual bool TryTransferTrack([NotNull] WorkingBeatmap target)
        {
            if (!TrackLoaded || track.IsDisposed || BeatmapInfo?.AudioEquals(target.BeatmapInfo) != true || track.IsDummyDevice)
                return false;

            target.CancelTrackAsyncLoad();
            target.track = track;
            return true;
        }

        /// <summary>
        /// Get the loaded audio track instance. <see cref="LoadTrack"/> must have first been called.
        /// This generally happens via MusicController when changing the global beatmap.
        /// </summary>
        [NotNull]
        public Track Track
        {
            get
            {
                if (track is { IsDisposed: true })
                    return LoadTrack();

                if (!TrackLoaded)
                    throw new InvalidOperationException($"Cannot access {nameof(Track)} without first calling {nameof(LoadTrack)}.");

                return track;
            }
        }

        protected Track GetVirtualTrack(double emptyLength = 0)
        {
            const double excess_length = 1000;

            double length = (BeatmapInfo?.Length + excess_length) ?? emptyLength;

            return audioManager?.Tracks.GetVirtual(length) ?? new TrackVirtual(length);
        }

        #endregion

        #region Waveform

        public Waveform Waveform => waveform ??= GetWaveform();

        #endregion

        #region Beatmap

        private volatile IBeatmap cachedBeatmap;

        public virtual bool BeatmapLoaded
        {
            get
            {
                if (cachedBeatmap != null)
                    return true;

                lock (beatmapFetchLock)
                    return beatmapLoadTask?.IsCompleted ?? false;
            }
        }

        public IBeatmap Beatmap
        {
            get
            {
                if (cachedBeatmap != null)
                    return cachedBeatmap;

                var task = loadBeatmapAsync();

                if (task.IsCompletedSuccessfully)
                    return task.GetAwaiter().GetResult();

                try
                {
                    return task.GetResultSafely();
                }
                catch (InvalidOperationException)
                {
                    return loadBeatmapDirect();
                }
                catch (AggregateException ae) when (ae.InnerExceptions.FirstOrDefault() is TaskCanceledException or OperationCanceledException)
                {
                    return loadBeatmapDirect();
                }
                catch (OperationCanceledException)
                {
                    return loadBeatmapDirect();
                }
                catch (Exception e)
                {
                    Logger.Error(e, $"Beatmap failed to load ({BeatmapInfo})");
                    return loadBeatmapDirect();
                }
            }
        }

        private IBeatmap loadBeatmapDirect()
        {
            lock (beatmapFetchLock)
            {
                if (cachedBeatmap != null)
                    return cachedBeatmap;

                var b = GetBeatmap() ?? new Beatmap();
                populateBeatmapInfo(b);

                cachedBeatmap = b;
                return b;
            }
        }

        private void populateBeatmapInfo(IBeatmap b)
        {
            // Copy across values of key properties for which the database-backed model has data that the decoded beatmap isn't going to.
            b.BeatmapInfo.ID = BeatmapInfo.ID;
            b.BeatmapInfo.UserSettings = BeatmapInfo.UserSettings;
            b.BeatmapInfo.BeatmapSet = BeatmapInfo.BeatmapSet;
            b.BeatmapInfo.Status = BeatmapInfo.Status;
            b.BeatmapInfo.OnlineID = BeatmapInfo.OnlineID;
            b.BeatmapInfo.OnlineMD5Hash = BeatmapInfo.OnlineMD5Hash;
            b.BeatmapInfo.LastLocalUpdate = BeatmapInfo.LastLocalUpdate;
            b.BeatmapInfo.LastOnlineUpdate = BeatmapInfo.LastOnlineUpdate;
            b.BeatmapInfo.LastPlayed = BeatmapInfo.LastPlayed;
            b.BeatmapInfo.EditorTimestamp = BeatmapInfo.EditorTimestamp;
            b.BeatmapInfo.StarRating = BeatmapInfo.StarRating; // this could be recomputed in the decoding process but it's a bit annoying to do.
        }

        private Task<IBeatmap> beatmapLoadTask;

        private Task<IBeatmap> loadBeatmapAsync()
        {
            lock (beatmapFetchLock)
            {
                if (cachedBeatmap != null)
                {
                    if (beatmapLoadTask != null && beatmapLoadTask.IsCompletedSuccessfully && beatmapLoadTask.GetAwaiter().GetResult() == cachedBeatmap)
                        return beatmapLoadTask;

                    return beatmapLoadTask = Task.FromResult(cachedBeatmap);
                }

                if (beatmapLoadTask != null && beatmapLoadTask.IsCompletedSuccessfully)
                    return beatmapLoadTask;

                loadCancellationSource ??= new CancellationTokenSource();
                var token = loadCancellationSource.Token;

                return beatmapLoadTask = Task.Run(() =>
                {
                    token.ThrowIfCancellationRequested();

                    var b = GetBeatmap() ?? new Beatmap();

                    token.ThrowIfCancellationRequested();

                    populateBeatmapInfo(b);

                    cachedBeatmap = b;
                    return b;
                }, token);
            }
        }

        #endregion

        #region Playable beatmap

        public IBeatmap GetPlayableBeatmap(IRulesetInfo ruleset, IReadOnlyList<Mod> mods = null)
        {
            try
            {
                using (var cancellationTokenSource = new CancellationTokenSource(10_000))
                {
                    // don't apply the default timeout when debugger is attached (may be breakpointing / debugging).
                    return GetPlayableBeatmap(ruleset, mods ?? Array.Empty<Mod>(), Debugger.IsAttached ? CancellationToken.None : cancellationTokenSource.Token);
                }
            }
            catch (OperationCanceledException)
            {
                throw new BeatmapLoadTimeoutException(BeatmapInfo);
            }
        }

        public IBeatmap GetPlayableBeatmap(Ruleset ruleset, IReadOnlyList<Mod> mods = null)
        {
            try
            {
                using (var cancellationTokenSource = new CancellationTokenSource(10_000))
                {
                    // don't apply the default timeout when debugger is attached (may be breakpointing / debugging).
                    return GetPlayableBeatmap(ruleset, mods ?? Array.Empty<Mod>(), Debugger.IsAttached ? CancellationToken.None : cancellationTokenSource.Token);
                }
            }
            catch (OperationCanceledException)
            {
                throw new BeatmapLoadTimeoutException(BeatmapInfo);
            }
        }

        public virtual IBeatmap GetPlayableBeatmap(IRulesetInfo ruleset, IReadOnlyList<Mod> mods, CancellationToken token)
        {
            var rulesetInstance = ruleset.GetCachedInstance() ?? ruleset.CreateInstance();

            if (rulesetInstance == null)
                throw new RulesetLoadException("Creating ruleset instance failed when attempting to create playable beatmap.");

            return GetPlayableBeatmap(rulesetInstance, mods, token);
        }

        public virtual IBeatmap GetPlayableBeatmap(Ruleset ruleset, IReadOnlyList<Mod> mods, CancellationToken token)
        {
            ArgumentNullException.ThrowIfNull(ruleset);

            var currentBeatmap = Beatmap;
            if (currentBeatmap == null)
                throw new BeatmapInvalidForRulesetException("Beatmap could not be loaded.");

            IBeatmapConverter converter = CreateBeatmapConverter(currentBeatmap, ruleset);

            // Check if the beatmap can be converted
            if (currentBeatmap.HitObjects.Count > 0 && !converter.CanConvert())
                throw new BeatmapInvalidForRulesetException($"{nameof(Beatmaps.Beatmap)} can not be converted for the ruleset (ruleset: {ruleset.RulesetInfo.InstantiationInfo}, converter: {converter}).");

            bool hasMods = mods.Count > 0;

            // Apply conversion mods
            if (hasMods)
            {
                for (int i = 0; i < mods.Count; i++)
                {
                    if (mods[i] is IApplicableToBeatmapConverter convMod)
                    {
                        if (token.CanBeCanceled)
                            token.ThrowIfCancellationRequested();
                        convMod.ApplyToBeatmapConverter(converter);
                    }
                }
            }

            // Convert
            IBeatmap converted = converter.Convert(token);

            // Apply conversion mods to the result
            if (hasMods)
            {
                for (int i = 0; i < mods.Count; i++)
                {
                    if (mods[i] is IApplicableAfterBeatmapConversion afterMod)
                    {
                        if (token.CanBeCanceled)
                            token.ThrowIfCancellationRequested();
                        afterMod.ApplyToBeatmap(converted);
                    }
                }

                // Apply difficulty mods
                for (int i = 0; i < mods.Count; i++)
                {
                    if (mods[i] is IApplicableToDifficulty diffMod)
                    {
                        if (token.CanBeCanceled)
                            token.ThrowIfCancellationRequested();
                        diffMod.ApplyToDifficulty(converted.Difficulty);
                    }
                }
            }

            var processor = ruleset.CreateBeatmapProcessor(converted);

            if (processor != null)
            {
                if (hasMods)
                {
                    for (int i = 0; i < mods.Count; i++)
                    {
                        if (mods[i] is IApplicableToBeatmapProcessor procMod)
                            procMod.ApplyToBeatmapProcessor(processor);
                    }
                }

                processor.PreProcess();
            }

            // Compute default values for hitobjects, including creating nested hitobjects in-case they're needed
            var convertedHitObjects = converted.HitObjects;
            var controlPointInfo = converted.ControlPointInfo;
            var difficulty = converted.Difficulty;
            bool canCancel = token.CanBeCanceled;

            if (converted is IHitObjectSpanProvider spanProvider)
            {
                spanProvider.ApplyDefaults(controlPointInfo, difficulty, token);

                if (hasMods)
                {
                    for (int i = 0; i < mods.Count; i++)
                    {
                        if (mods[i] is IApplicableToHitObject hitObjectMod)
                            spanProvider.ApplyHitObjectMod(hitObjectMod, token);
                    }
                }
            }
            else
            {
                for (int i = 0; i < convertedHitObjects.Count; i++)
                {
                    if (canCancel)
                        token.ThrowIfCancellationRequested();
                    convertedHitObjects[i].ApplyDefaults(controlPointInfo, difficulty, token);
                }

                if (hasMods)
                {
                    for (int i = 0; i < mods.Count; i++)
                    {
                        if (mods[i] is IApplicableToHitObject hitObjectMod)
                        {
                            for (int j = 0; j < convertedHitObjects.Count; j++)
                            {
                                if (canCancel)
                                    token.ThrowIfCancellationRequested();
                                hitObjectMod.ApplyToHitObject(convertedHitObjects[j]);
                            }
                        }
                    }
                }
            }

            processor?.PostProcess();

            if (hasMods)
            {
                for (int i = 0; i < mods.Count; i++)
                {
                    if (mods[i] is IApplicableToBeatmap beatmapMod)
                    {
                        if (token.CanBeCanceled)
                            token.ThrowIfCancellationRequested();
                        beatmapMod.ApplyToBeatmap(converted);
                    }
                }
            }

            return converted;
        }

        /// <summary>
        /// Creates a <see cref="IBeatmapConverter"/> to convert a <see cref="IBeatmap"/> for a specified <see cref="Ruleset"/>.
        /// </summary>
        /// <param name="beatmap">The <see cref="IBeatmap"/> to be converted.</param>
        /// <param name="ruleset">The <see cref="Ruleset"/> for which <paramref name="beatmap"/> should be converted.</param>
        /// <returns>The applicable <see cref="IBeatmapConverter"/>.</returns>
        protected virtual IBeatmapConverter CreateBeatmapConverter(IBeatmap beatmap, Ruleset ruleset) => ruleset.CreateBeatmapConverter(beatmap);

        private Dictionary<string, IReadOnlyList<BeatmapStatistic>> cachedStatistics;

        /// <summary>
        /// Attempts to synchronously retrieve cached beatmap statistics for the specified ruleset without computing or converting.
        /// </summary>
        public bool TryGetCachedStatistics(IRulesetInfo ruleset, out IReadOnlyList<BeatmapStatistic> statistics)
        {
            if (ruleset == null)
            {
                statistics = null;
                return false;
            }

            lock (resourceLock)
            {
                if (cachedStatistics == null)
                {
                    statistics = null;
                    return false;
                }

                return cachedStatistics.TryGetValue(ruleset.ShortName, out statistics);
            }
        }

        /// <summary>
        /// Retrieves beatmap statistics (circles, sliders, spinners, etc.) for the specified ruleset, caching the result.
        /// </summary>
        public virtual IEnumerable<BeatmapStatistic> GetStatistics(IRulesetInfo ruleset)
        {
            ArgumentNullException.ThrowIfNull(ruleset);

            string key = ruleset.ShortName;

            lock (resourceLock)
            {
                if (cachedStatistics != null && cachedStatistics.TryGetValue(key, out var stats))
                    return stats;
            }

            try
            {
                var rulesetInstance = ruleset.GetCachedInstance() ?? ruleset.CreateInstance();
                if (rulesetInstance == null)
                    return Array.Empty<BeatmapStatistic>();

                // Fast path for osu! standard: avoid full beatmap cloning, processor instantiation,
                // and nested object/curve generation (ApplyDefaults) just to count 3 statistics.
                if (ruleset.OnlineID == 0 && (BeatmapInfo.Ruleset.OnlineID == 0 || BeatmapInfo.Ruleset.ShortName == "osu"))
                {
                    int circles = 0;
                    int sliders = 0;
                    int spinners = 0;

                    var hitObjects = Beatmap.HitObjects;
                    if (hitObjects is List<HitObject> list)
                    {
                        var span = CollectionsMarshal.AsSpan(list);
                        for (int i = 0; i < span.Length; i++)
                        {
                            var h = span[i];
                            if (h is IHasPathWithRepeats or ConvertSlider)
                                sliders++;
                            else if (h is IHasDuration or ConvertSpinner)
                                spinners++;
                            else
                                circles++;
                        }
                    }
                    else
                    {
                        for (int i = 0; i < hitObjects.Count; i++)
                        {
                            var h = hitObjects[i];
                            if (h is IHasPathWithRepeats or ConvertSlider)
                                sliders++;
                            else if (h is IHasDuration or ConvertSpinner)
                                spinners++;
                            else
                                circles++;
                        }
                    }

                    int sum = Math.Max(1, circles + sliders);

                    var listStats = new[]
                    {
                        new BeatmapStatistic
                        {
                            Name = BeatmapStatisticStrings.Circles,
                            Content = circles.ToString(),
                            CreateIcon = () => new BeatmapStatisticIcon(BeatmapStatisticsIconType.Circles),
                            BarDisplayLength = circles / (float)sum,
                        },
                        new BeatmapStatistic
                        {
                            Name = BeatmapStatisticStrings.Sliders,
                            Content = sliders.ToString(),
                            CreateIcon = () => new BeatmapStatisticIcon(BeatmapStatisticsIconType.Sliders),
                            BarDisplayLength = sliders / (float)sum,
                        },
                        new BeatmapStatistic
                        {
                            Name = BeatmapStatisticStrings.Spinners,
                            Content = spinners.ToString(),
                            CreateIcon = () => new BeatmapStatisticIcon(BeatmapStatisticsIconType.Spinners),
                            BarDisplayLength = spinners / (float)sum,
                        }
                    };

                    lock (resourceLock)
                    {
                        cachedStatistics ??= new Dictionary<string, IReadOnlyList<BeatmapStatistic>>(1);
                        cachedStatistics[key] = listStats;
                    }

                    return listStats;
                }

                // General path: convert top-level hit objects and query statistics without running ApplyDefaults/nested object expansion.
                IBeatmapConverter converter = CreateBeatmapConverter(Beatmap, rulesetInstance);
                if (Beatmap.HitObjects.Count > 0 && !converter.CanConvert())
                    return Array.Empty<BeatmapStatistic>();

                IBeatmap converted = converter.Convert();
                var convertedStats = converted.GetStatistics() as BeatmapStatistic[] ?? converted.GetStatistics().ToArray();

                lock (resourceLock)
                {
                    cachedStatistics ??= new Dictionary<string, IReadOnlyList<BeatmapStatistic>>(1);
                    cachedStatistics[key] = convertedStats;
                }

                return convertedStats;
            }
            catch (BeatmapInvalidForRulesetException)
            {
                return Array.Empty<BeatmapStatistic>();
            }
        }

        #endregion

        public override string ToString() => BeatmapInfo.ToString();

        public abstract Stream GetStream(string storagePath);

        IBeatmapInfo IWorkingBeatmap.BeatmapInfo => BeatmapInfo;

        private class BeatmapLoadTimeoutException : TimeoutException
        {
            public BeatmapLoadTimeoutException(BeatmapInfo beatmapInfo)
                : base($"Timed out while loading beatmap ({beatmapInfo}).")
            {
            }
        }
    }
}
