// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics.Textures;
using osu.Framework.Lists;
using osu.Framework.Logging;
using osu.Framework.Threading;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Skinning;
using osu.Game.Storyboards;

namespace osu.Game.Beatmaps
{
    /// <summary>
    /// A component which performs and acts as a central cache for difficulty calculations of beatmap/ruleset/mod combinations.
    /// Currently not persisted between game sessions.
    /// </summary>
    public partial class BeatmapDifficultyCache : MemoryCachingComponent<BeatmapDifficultyCache.DifficultyCacheLookup, StarDifficulty?>
    {
        // Too many simultaneous updates can lead to stutters. One thread seems to work fine for song select display purposes.
        private readonly ThreadedTaskScheduler updateScheduler = new ThreadedTaskScheduler(1, nameof(BeatmapDifficultyCache));

        /// <summary>
        /// All bindables that should be updated along with the current ruleset + mods.
        /// </summary>
        private readonly WeakList<BindableStarDifficulty> trackedBindables = new WeakList<BindableStarDifficulty>();

        /// <summary>
        /// Cancellation sources used by tracked bindables.
        /// </summary>
        private readonly HashSet<CancellationTokenSource> linkedCancellationSources = new HashSet<CancellationTokenSource>();

        /// <summary>
        /// Lock to be held when operating on <see cref="trackedBindables"/> or <see cref="linkedCancellationSources"/>.
        /// </summary>
        private readonly Lock bindableUpdateLock = new Lock();

        private CancellationTokenSource trackedUpdateCancellationSource = new CancellationTokenSource();

        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        [Resolved]
        private Bindable<RulesetInfo> currentRuleset { get; set; } = null!;

        [Resolved]
        private Bindable<IReadOnlyList<Mod>> currentMods { get; set; } = null!;

        private ModSettingChangeTracker? modSettingChangeTracker;
        private ScheduledDelegate? debouncedModSettingsChange;
        private Mod[] cachedOrderedCurrentMods = Array.Empty<Mod>();

        protected override void LoadComplete()
        {
            base.LoadComplete();

            currentRuleset.BindValueChanged(_ => Scheduler.AddOnce(updateTrackedBindables));

            cachedOrderedCurrentMods = DifficultyCacheLookup.OrderModsSnapshot(currentMods.Value);

            currentMods.BindValueChanged(mods =>
            {
                // A change in bindable here doesn't guarantee that mods have actually changed.
                // However, we *do* want to make sure that the mod *references* are the same;
                // `SequenceEqual()` without a comparer would fall back to `IEquatable`.
                // Failing to ensure reference equality can cause setting change tracking to fail later.
                if (mods.OldValue.SequenceEqual(mods.NewValue, ReferenceEqualityComparer.Instance))
                    return;

                modSettingChangeTracker?.Dispose();
                modSettingChangeTracker = null;

                cachedOrderedCurrentMods = DifficultyCacheLookup.OrderModsSnapshot(mods.NewValue);
                Scheduler.AddOnce(updateTrackedBindables);

                if (mods.NewValue.Count > 0)
                {
                    modSettingChangeTracker = new ModSettingChangeTracker(mods.NewValue);
                    modSettingChangeTracker.SettingChanged += _ =>
                    {
                        lock (bindableUpdateLock)
                        {
                            debouncedModSettingsChange?.Cancel();
                            debouncedModSettingsChange = Scheduler.AddDelayed(updateTrackedBindables, 100);
                        }
                    };
                }
            }, true);
        }

        /// <summary>
        /// Notify this cache that a beatmap has been invalidated/updated.
        /// </summary>
        /// <param name="oldBeatmap">The old beatmap model.</param>
        /// <param name="newBeatmap">The updated beatmap model.</param>
        public void Invalidate(IBeatmapInfo oldBeatmap, IBeatmapInfo newBeatmap)
        {
            Invalidate(lookup => lookup.BeatmapInfo.Equals(oldBeatmap));

            lock (bindableUpdateLock)
            {
                bool trackedBindablesRefreshRequired = false;

                foreach (var bsd in trackedBindables)
                {
                    if (bsd.BeatmapInfo.Equals(oldBeatmap))
                    {
                        bsd.BeatmapInfo = newBeatmap;
                        trackedBindablesRefreshRequired = true;
                    }
                }

                if (trackedBindablesRefreshRequired)
                    Scheduler.AddOnce(updateTrackedBindables);
            }
        }

        /// <summary>
        /// Retrieves a bindable containing the star difficulty of a <see cref="BeatmapInfo"/> that follows the currently-selected ruleset and mods.
        /// </summary>
        /// <param name="beatmapInfo">The <see cref="BeatmapInfo"/> to get the difficulty of.</param>
        /// <param name="cancellationToken">An optional <see cref="CancellationToken"/> which stops updating the star difficulty for the given <see cref="BeatmapInfo"/>.</param>
        /// <param name="computationDelay">A delay in milliseconds before performing the </param>
        /// <returns>A bindable that is updated to contain the star difficulty when it becomes available. May be an approximation while in an initial calculating state.</returns>
        public IBindable<StarDifficulty> GetBindableDifficulty(IBeatmapInfo beatmapInfo, CancellationToken cancellationToken = default, int computationDelay = 0)
        {
            var bindable = new BindableStarDifficulty(beatmapInfo, cancellationToken)
            {
                // Start with an approximate known value instead of zero.
                Value = new StarDifficulty(beatmapInfo.StarRating, 0)
            };

            lock (bindableUpdateLock)
            {
                if (tryApplyCachedDifficulty(bindable, currentRuleset.Value, cachedOrderedCurrentMods))
                {
                    trackedBindables.Add(bindable);
                    return bindable;
                }

                var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(trackedUpdateCancellationSource.Token, cancellationToken);
                linkedCancellationSources.Add(linkedSource);

                updateBindable(bindable, currentRuleset.Value, cachedOrderedCurrentMods, linkedSource, computationDelay);

                trackedBindables.Add(bindable);
            }

            return bindable;
        }

        private bool tryApplyCachedDifficulty(BindableStarDifficulty bindable, IRulesetInfo? rulesetInfo, IReadOnlyList<Mod>? mods)
        {
            if (bindable.CancellationToken.IsCancellationRequested)
                return true;

            rulesetInfo ??= bindable.BeatmapInfo.Ruleset;

            var localBeatmapInfo = bindable.BeatmapInfo as BeatmapInfo;
            var localRulesetInfo = rulesetInfo as RulesetInfo;

            if (localBeatmapInfo == null || localRulesetInfo == null)
            {
                bindable.Value = new StarDifficulty(bindable.BeatmapInfo.StarRating, (bindable.BeatmapInfo as IBeatmapOnlineInfo)?.MaxCombo ?? 0);
                return true;
            }

            var lookup = new DifficultyCacheLookup(localBeatmapInfo, localRulesetInfo, mods, cloneMods: false);

            if (TryGetCachedValue(lookup, out var existing))
            {
                if (existing != null)
                    bindable.Value = existing.Value;

                return true;
            }

            return false;
        }

        /// <summary>
        /// Retrieves the difficulty of a <see cref="IBeatmapInfo"/>.
        /// </summary>
        /// <param name="beatmapInfo">The <see cref="IBeatmapInfo"/> to get the difficulty of.</param>
        /// <param name="rulesetInfo">The <see cref="IRulesetInfo"/> to get the difficulty with.</param>
        /// <param name="mods">The <see cref="Mod"/>s to get the difficulty with.</param>
        /// <param name="cancellationToken">An optional <see cref="CancellationToken"/> which stops computing the star difficulty.</param>
        /// <param name="computationDelay">In the case a cached lookup was not possible, a value in milliseconds of to wait until performing potentially intensive lookup.</param>
        /// <returns>
        /// The requested <see cref="StarDifficulty"/>, if non-<see langword="null"/>.
        /// A <see langword="null"/> return value indicates that the difficulty process failed or was interrupted early,
        /// and as such there is no usable star difficulty value to be returned.
        /// </returns>
        public virtual Task<StarDifficulty?> GetDifficultyAsync(IBeatmapInfo beatmapInfo, IRulesetInfo? rulesetInfo = null, IEnumerable<Mod>? mods = null,
                                                                CancellationToken cancellationToken = default, int computationDelay = 0)
        {
            // In the case that the user hasn't given us a ruleset, use the beatmap's default ruleset.
            rulesetInfo ??= beatmapInfo.Ruleset;

            var localBeatmapInfo = beatmapInfo as BeatmapInfo;
            var localRulesetInfo = rulesetInfo as RulesetInfo;

            // Difficulty can only be computed if the beatmap and ruleset are locally available.
            if (localBeatmapInfo == null || localRulesetInfo == null)
            {
                // If not, fall back to the existing star difficulty (e.g. from an online source).
                return Task.FromResult<StarDifficulty?>(new StarDifficulty(beatmapInfo.StarRating, (beatmapInfo as IBeatmapOnlineInfo)?.MaxCombo ?? 0));
            }

            var lookup = new DifficultyCacheLookup(localBeatmapInfo, localRulesetInfo, mods, cloneMods: false);
            if (TryGetCachedValue(lookup, out var existing))
                return Task.FromResult(existing);

            return GetAsync(lookup.CloneMods(), cancellationToken, computationDelay);
        }

        protected override Task<StarDifficulty?> ComputeValueAsync(DifficultyCacheLookup lookup, CancellationToken cancellationToken = default)
        {
            return Task.Factory.StartNew(() =>
            {
                if (CheckExists(lookup, out var existing))
                    return existing;

                return computeDifficulty(lookup, cancellationToken);
            }, cancellationToken, TaskCreationOptions.HideScheduler | TaskCreationOptions.RunContinuationsAsynchronously, updateScheduler);
        }

        protected override bool CacheNullValues => false;

        public Task<List<TimedDifficultyAttributes>> GetTimedDifficultyAttributesAsync(IWorkingBeatmap beatmap, Ruleset ruleset, Mod[] mods, CancellationToken cancellationToken = default)
        {
            return Task.Factory.StartNew(() => ruleset.CreateDifficultyCalculator(beatmap).CalculateTimed(mods, cancellationToken),
                cancellationToken,
                TaskCreationOptions.HideScheduler | TaskCreationOptions.RunContinuationsAsynchronously,
                updateScheduler);
        }

        /// <summary>
        /// Updates all tracked <see cref="BindableStarDifficulty"/> using the current ruleset and mods.
        /// </summary>
        private void updateTrackedBindables()
        {
            lock (bindableUpdateLock)
            {
                cancelTrackedBindableUpdate();

                foreach (var b in trackedBindables)
                {
                    if (b.CancellationToken.IsCancellationRequested)
                        continue;

                    if (tryApplyCachedDifficulty(b, currentRuleset.Value, cachedOrderedCurrentMods))
                        continue;

                    CancellationTokenSource linkedSource;

                    try
                    {
                        linkedSource = CancellationTokenSource.CreateLinkedTokenSource(trackedUpdateCancellationSource.Token, b.CancellationToken);
                    }
                    catch (ObjectDisposedException)
                    {
                        continue;
                    }

                    linkedCancellationSources.Add(linkedSource);

                    updateBindable(b, currentRuleset.Value, cachedOrderedCurrentMods, linkedSource);
                }
            }
        }

        /// <summary>
        /// Cancels the existing update of all tracked <see cref="BindableStarDifficulty"/> via <see cref="updateTrackedBindables"/>.
        /// </summary>
        private void cancelTrackedBindableUpdate()
        {
            lock (bindableUpdateLock)
            {
                debouncedModSettingsChange?.Cancel();
                debouncedModSettingsChange = null;

                trackedUpdateCancellationSource.Cancel();
                trackedUpdateCancellationSource = new CancellationTokenSource();

                foreach (var c in linkedCancellationSources)
                    c.Dispose();

                linkedCancellationSources.Clear();
            }
        }

        /// <summary>
        /// Updates the value of a <see cref="BindableStarDifficulty"/> with a given ruleset + mods.
        /// </summary>
        /// <param name="bindable">The <see cref="BindableStarDifficulty"/> to update.</param>
        /// <param name="rulesetInfo">The <see cref="IRulesetInfo"/> to update with.</param>
        /// <param name="mods">The <see cref="Mod"/>s to update with.</param>
        /// <param name="linkedCancellationTokenSource">
        /// A cancellation token source that may be used to cancel this update.
        /// This token will be cancelled in one of two scenarios:
        /// <list type="bullet">
        /// <item>The owner of the bindable has requested the cancellation.</item>
        /// <item>An <see cref="Invalidate"/> call has been issued, and as such ongoing calculations must be aborted to avoid stale values being potentially written to bindables.</item>
        /// </list>
        /// </param>
        /// <param name="computationDelay">In the case a cached lookup was not possible, a value in milliseconds of to wait until performing potentially intensive lookup.</param>
        private void updateBindable(BindableStarDifficulty bindable, IRulesetInfo? rulesetInfo, IEnumerable<Mod>? mods, CancellationTokenSource linkedCancellationTokenSource, int computationDelay = 0)
        {
            // GetDifficultyAsync will fall back to existing data from IBeatmapInfo if not locally available
            // (contrary to GetAsync)
            var task = GetDifficultyAsync(bindable.BeatmapInfo, rulesetInfo, mods, linkedCancellationTokenSource.Token, computationDelay);

            if (task.IsCompletedSuccessfully)
            {
                if (!linkedCancellationTokenSource.IsCancellationRequested)
                {
                    StarDifficulty? starDifficulty = task.GetResultSafely();

                    if (starDifficulty != null)
                        bindable.Value = starDifficulty.Value;
                }

                lock (bindableUpdateLock)
                {
                    linkedCancellationSources.Remove(linkedCancellationTokenSource);
                    linkedCancellationTokenSource.Dispose();
                }

                return;
            }

            task.ContinueWith(t =>
                {
                    // We're on a threadpool thread, but we should exit back to the update thread so consumers can safely handle value-changed events.
                    Schedule(() =>
                    {
                        if (!linkedCancellationTokenSource.IsCancellationRequested)
                        {
                            StarDifficulty? starDifficulty = t.GetResultSafely();

                            if (starDifficulty != null)
                                bindable.Value = starDifficulty.Value;
                        }

                        // Once the linked cancellation token source is of no remaining use to anybody, clean it up.
                        lock (bindableUpdateLock)
                        {
                            linkedCancellationSources.Remove(linkedCancellationTokenSource);
                            linkedCancellationTokenSource.Dispose();
                        }
                    });
                },
                // This continuation MUST run even if the antecedent `GetDifficultyAsync()` call was canceled in order to clean up `linkedCancellationTokenSource`.
                // Due to this, `ContinueWith()` CANNOT accept `linkedCancellationTokenSource.Token` here, because if it did, then in an event of a cancellation,
                // the continuation would never be scheduled for execution.
                CancellationToken.None);
        }

        /// <summary>
        /// Computes the difficulty defined by a <see cref="DifficultyCacheLookup"/> key, and stores it to the timed cache.
        /// </summary>
        /// <param name="key">The <see cref="DifficultyCacheLookup"/> that defines the computation parameters.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The <see cref="StarDifficulty"/>.</returns>
        private StarDifficulty? computeDifficulty(in DifficultyCacheLookup key, CancellationToken cancellationToken = default)
        {
            // In the case that the user hasn't given us a ruleset, use the beatmap's default ruleset.
            var beatmapInfo = key.BeatmapInfo;
            var rulesetInfo = key.Ruleset;

            try
            {
                var ruleset = rulesetInfo.GetCachedInstance() ?? rulesetInfo.CreateInstance();
                Debug.Assert(ruleset != null);

                PlayableCachedWorkingBeatmap workingBeatmap = new PlayableCachedWorkingBeatmap(beatmapManager.GetWorkingBeatmap(key.BeatmapInfo));
                IBeatmap playableBeatmap = workingBeatmap.GetPlayableBeatmap(ruleset, key.OrderedMods, cancellationToken);

                var difficulty = ruleset.CreateDifficultyCalculator(workingBeatmap).Calculate(key.OrderedMods, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                var performanceCalculator = ruleset.CreatePerformanceCalculator();
                if (performanceCalculator == null)
                    return new StarDifficulty(difficulty, new PerformanceAttributes());

                ScoreProcessor scoreProcessor = ruleset.CreateScoreProcessor();
                scoreProcessor.Mods.Value = key.OrderedMods;
                scoreProcessor.ApplyBeatmap(playableBeatmap);
                cancellationToken.ThrowIfCancellationRequested();

                var maximumStatistics = scoreProcessor.MaximumStatistics;

                ScoreInfo perfectScore = new ScoreInfo(key.BeatmapInfo, ruleset.RulesetInfo)
                {
                    Passed = true,
                    Accuracy = 1,
                    Mods = key.OrderedMods,
                    MaxCombo = scoreProcessor.MaximumCombo,
                    Combo = scoreProcessor.MaximumCombo,
                    TotalScore = scoreProcessor.MaximumTotalScore,
                    Statistics = maximumStatistics,
                    MaximumStatistics = maximumStatistics
                };

                var performance = performanceCalculator.Calculate(perfectScore, difficulty);
                cancellationToken.ThrowIfCancellationRequested();

                return new StarDifficulty(difficulty, performance);
            }
            catch (OperationCanceledException)
            {
                // no need to log, cancellations are expected as part of normal operation.
                return null;
            }
            catch (BeatmapInvalidForRulesetException invalidForRuleset)
            {
                if (rulesetInfo.Equals(beatmapInfo.Ruleset))
                    Logger.Error(invalidForRuleset, $"Failed to convert {beatmapInfo.OnlineID} to the beatmap's default ruleset ({beatmapInfo.Ruleset}).");

                return null;
            }
            catch (Exception unknownException)
            {
                Logger.Error(unknownException, "Failed to calculate beatmap difficulty");

                return null;
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            modSettingChangeTracker?.Dispose();

            cancelTrackedBindableUpdate();
            updateScheduler.Dispose();
        }

        public readonly struct DifficultyCacheLookup : IEquatable<DifficultyCacheLookup>
        {
            public readonly BeatmapInfo BeatmapInfo;
            public readonly RulesetInfo Ruleset;
            public readonly Mod[] OrderedMods;

            public DifficultyCacheLookup(BeatmapInfo beatmapInfo, RulesetInfo? ruleset, IEnumerable<Mod>? mods)
                : this(beatmapInfo, ruleset, mods, cloneMods: true)
            {
            }

            internal DifficultyCacheLookup(BeatmapInfo beatmapInfo, RulesetInfo? ruleset, IEnumerable<Mod>? mods, bool cloneMods)
            {
                BeatmapInfo = beatmapInfo;
                // In the case that the user hasn't given us a ruleset, use the beatmap's default ruleset.
                Ruleset = ruleset ?? BeatmapInfo.Ruleset;
                OrderedMods = orderMods(mods, cloneMods);
            }

            private DifficultyCacheLookup(BeatmapInfo beatmapInfo, RulesetInfo ruleset, Mod[] orderedMods)
            {
                BeatmapInfo = beatmapInfo;
                Ruleset = ruleset;
                OrderedMods = orderedMods;
            }

            internal DifficultyCacheLookup CloneMods()
            {
                if (OrderedMods.Length == 0)
                    return this;

                var cloned = new Mod[OrderedMods.Length];
                for (int i = 0; i < OrderedMods.Length; i++)
                    cloned[i] = OrderedMods[i].DeepClone();

                return new DifficultyCacheLookup(BeatmapInfo, Ruleset, cloned);
            }

            internal static Mod[] OrderModsSnapshot(IReadOnlyList<Mod>? mods)
                => orderMods(mods, cloneMods: false);

            private static Mod[] orderMods(IEnumerable<Mod>? mods, bool cloneMods)
            {
                if (mods == null)
                    return Array.Empty<Mod>();

                if (mods is IReadOnlyList<Mod> list)
                {
                    int count = list.Count;

                    if (count == 0)
                        return Array.Empty<Mod>();

                    if (!cloneMods && mods is Mod[] existingArray && isSortedByAcronym(existingArray))
                        return existingArray;

                    if (count == 1)
                        return new[] { cloneMods ? list[0].DeepClone() : list[0] };

                    if (count == 2)
                    {
                        var mod0 = list[0];
                        var mod1 = list[1];

                        if (string.CompareOrdinal(mod0.Acronym, mod1.Acronym) <= 0)
                            return new[] { cloneMods ? mod0.DeepClone() : mod0, cloneMods ? mod1.DeepClone() : mod1 };

                        return new[] { cloneMods ? mod1.DeepClone() : mod1, cloneMods ? mod0.DeepClone() : mod0 };
                    }

                    var ordered = new Mod[count];
                    for (int i = 0; i < count; i++)
                        ordered[i] = cloneMods ? list[i].DeepClone() : list[i];

                    Array.Sort(ordered, static (a, b) => string.CompareOrdinal(a.Acronym, b.Acronym));
                    return ordered;
                }

                var fallbackList = mods.ToList();
                if (fallbackList.Count == 0)
                    return Array.Empty<Mod>();

                var result = new Mod[fallbackList.Count];
                for (int i = 0; i < fallbackList.Count; i++)
                    result[i] = cloneMods ? fallbackList[i].DeepClone() : fallbackList[i];

                Array.Sort(result, static (a, b) => string.CompareOrdinal(a.Acronym, b.Acronym));
                return result;
            }

            private static bool isSortedByAcronym(Mod[] mods)
            {
                for (int i = 1; i < mods.Length; i++)
                {
                    if (string.CompareOrdinal(mods[i - 1].Acronym, mods[i].Acronym) > 0)
                        return false;
                }

                return true;
            }

            public bool Equals(DifficultyCacheLookup other)
            {
                if (BeatmapInfo.ID != other.BeatmapInfo.ID)
                    return false;

                if (!BeatmapInfo.Equals(other.BeatmapInfo) || !Ruleset.Equals(other.Ruleset))
                    return false;

                if (OrderedMods.Length != other.OrderedMods.Length)
                    return false;

                for (int i = 0; i < OrderedMods.Length; i++)
                {
                    if (!OrderedMods[i].Equals(other.OrderedMods[i]))
                        return false;
                }

                return true;
            }

            public override int GetHashCode()
            {
                var hashCode = new HashCode();

                hashCode.Add(BeatmapInfo.ID);
                hashCode.Add(Ruleset.ShortName);

                for (int i = 0; i < OrderedMods.Length; i++)
                    hashCode.Add(OrderedMods[i]);

                return hashCode.ToHashCode();
            }
        }

        private class BindableStarDifficulty : Bindable<StarDifficulty>
        {
            public IBeatmapInfo BeatmapInfo;
            public readonly CancellationToken CancellationToken;

            public BindableStarDifficulty(IBeatmapInfo beatmapInfo, CancellationToken cancellationToken)
            {
                BeatmapInfo = beatmapInfo;
                CancellationToken = cancellationToken;
            }
        }

        /// <summary>
        /// A working beatmap that caches its playable representation.
        /// This is intended as single-use for when it is guaranteed that the playable beatmap can be reused.
        /// </summary>
        private class PlayableCachedWorkingBeatmap : IWorkingBeatmap
        {
            private readonly IWorkingBeatmap working;
            private IBeatmap? playable;

            public PlayableCachedWorkingBeatmap(IWorkingBeatmap working)
            {
                this.working = working;
            }

            public IBeatmap GetPlayableBeatmap(IRulesetInfo ruleset, IReadOnlyList<Mod>? mods = null)
                => playable ??= working.GetPlayableBeatmap(ruleset, mods);

            public IBeatmap GetPlayableBeatmap(IRulesetInfo ruleset, IReadOnlyList<Mod> mods, CancellationToken cancellationToken)
                => playable ??= working.GetPlayableBeatmap(ruleset, mods, cancellationToken);

            public IBeatmap GetPlayableBeatmap(Ruleset ruleset, IReadOnlyList<Mod>? mods = null)
                => playable ??= working.GetPlayableBeatmap(ruleset, mods);

            public IBeatmap GetPlayableBeatmap(Ruleset ruleset, IReadOnlyList<Mod> mods, CancellationToken cancellationToken)
                => playable ??= working.GetPlayableBeatmap(ruleset, mods, cancellationToken);

            IBeatmapInfo IWorkingBeatmap.BeatmapInfo => working.BeatmapInfo;
            bool IWorkingBeatmap.BeatmapLoaded => working.BeatmapLoaded;
            bool IWorkingBeatmap.TrackLoaded => working.TrackLoaded;
            bool IWorkingBeatmap.BackgroundLoaded => working.BackgroundLoaded;
            IBeatmap IWorkingBeatmap.Beatmap => working.Beatmap;
            Texture IWorkingBeatmap.GetBackground() => working.GetBackground();
            System.Threading.Tasks.Task<Texture> IWorkingBeatmap.GetBackgroundAsync(System.Threading.CancellationToken cancellationToken) => working.GetBackgroundAsync(cancellationToken);
            Texture IWorkingBeatmap.GetPanelBackground() => working.GetPanelBackground();
            Waveform IWorkingBeatmap.Waveform => working.Waveform;
            Storyboard IWorkingBeatmap.Storyboard => working.Storyboard;
            ISkin IWorkingBeatmap.Skin => working.Skin;
            Track IWorkingBeatmap.Track => working.Track;
            Track IWorkingBeatmap.LoadTrack() => working.LoadTrack();
            Stream IWorkingBeatmap.GetStream(string storagePath) => working.GetStream(storagePath);
            void IWorkingBeatmap.BeginAsyncLoad() => working.BeginAsyncLoad();
            void IWorkingBeatmap.CancelAsyncLoad() => working.CancelAsyncLoad();
            void IWorkingBeatmap.PrepareTrackForPreview(bool looping, double? offsetFromPreviewPoint) => working.PrepareTrackForPreview(looping, offsetFromPreviewPoint);
            IEnumerable<BeatmapStatistic> IWorkingBeatmap.GetStatistics(IRulesetInfo ruleset) => working.GetStatistics(ruleset);
        }
    }
}
