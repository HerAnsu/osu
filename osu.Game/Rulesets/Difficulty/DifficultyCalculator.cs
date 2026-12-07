// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using JetBrains.Annotations;
using osu.Framework.Extensions.IEnumerableExtensions;
using osu.Framework.Lists;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Timing;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Rulesets.Difficulty
{
    public abstract class DifficultyCalculator
    {
        /// <summary>
        /// The beatmap for which difficulty will be calculated.
        /// </summary>
        protected IBeatmap Beatmap { get; private set; }

        /// <summary>
        /// The working beatmap for which difficulty will be calculated.
        /// </summary>
        protected readonly IWorkingBeatmap WorkingBeatmap;

        private Mod[] playableMods;

        private readonly IRulesetInfo ruleset;

        /// <summary>
        /// A yymmdd version which is used to discern when reprocessing is required.
        /// </summary>
        public virtual int Version => 0;

        protected DifficultyCalculator(IRulesetInfo ruleset, IWorkingBeatmap beatmap)
        {
            this.ruleset = ruleset;
            WorkingBeatmap = beatmap;
        }

        /// <summary>
        /// Calculates the difficulty of the beatmap with no mods applied.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A structure describing the difficulty of the beatmap.</returns>
        public DifficultyAttributes Calculate(CancellationToken cancellationToken = default)
            => Calculate(Array.Empty<Mod>(), cancellationToken);

        /// <summary>
        /// Calculates the difficulty of the beatmap using a specific mod combination.
        /// </summary>
        /// <param name="mods">The mods that should be applied to the beatmap.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A structure describing the difficulty of the beatmap.</returns>
        public DifficultyAttributes Calculate([NotNull] IEnumerable<Mod> mods, CancellationToken cancellationToken = default)
        {
            using var timedCancellationSource = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            if (!cancellationToken.CanBeCanceled)
                cancellationToken = timedCancellationSource.Token;

            cancellationToken.ThrowIfCancellationRequested();
            // ReSharper disable once PossiblyMistakenUseOfCancellationToken
            preProcess(mods, cancellationToken);

            var skills = CreateSkills(Beatmap, playableMods);

            if (Beatmap.HitObjects.Count == 0)
                return CreateDifficultyAttributes(Beatmap, playableMods, skills);

            var diffObjects = getDifficultyHitObjects();

            int expectedCount = diffObjects is ICollection<DifficultyHitObject> col ? col.Count : Beatmap.HitObjects.Count;
            for (int i = 0; i < skills.Length; i++)
                skills[i].EnsureCapacity(expectedCount);

            if (diffObjects is List<DifficultyHitObject> diffList)
            {
                var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(diffList);
                for (int j = 0; j < span.Length; j++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var hitObject = span[j];

                    for (int i = 0; i < skills.Length; i++)
                        skills[i].Process(hitObject);
                }
            }
            else
            {
                foreach (var hitObject in diffObjects)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    for (int i = 0; i < skills.Length; i++)
                        skills[i].Process(hitObject);
                }
            }

            return CreateDifficultyAttributes(Beatmap, playableMods, skills);
        }

        /// <summary>
        /// Determines whether a skill should contribute to the strain waveform visualisation.
        /// </summary>
        protected virtual bool ShouldIncludeSkillForStrainWaveform(Skill skill) => true;

        /// <summary>
        /// Calculates chronological strain peaks across the beatmap duration for visualisation purposes.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>An array of strain peak values recorded across the beatmap.</returns>
        public double[] CalculateStrainPeaks(CancellationToken cancellationToken)
            => CalculateStrainPeaks(0, 300, cancellationToken);

        /// <summary>
        /// Calculates chronological strain peaks across the beatmap duration for visualisation purposes.
        /// </summary>
        /// <param name="duration">The total track duration in milliseconds to sample across. If non-positive, beatmap playable duration is used.</param>
        /// <param name="granularity">The number of discrete samples across the timeline.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>An array of chronological strain peak values binned across the beatmap.</returns>
        public double[] CalculateStrainPeaks(double duration = 0, int granularity = 300, CancellationToken cancellationToken = default)
        {
            using var timedCancellationSource = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            if (!cancellationToken.CanBeCanceled)
                cancellationToken = timedCancellationSource.Token;

            cancellationToken.ThrowIfCancellationRequested();
            // ReSharper disable once PossiblyMistakenUseOfCancellationToken
            preProcess(Array.Empty<Mod>(), cancellationToken);

            if (Beatmap.HitObjects.Count == 0)
                return Array.Empty<double>();

            var skills = CreateSkills(Beatmap, playableMods);
            var diffObjects = getDifficultyHitObjects();
            var diffList = diffObjects as List<DifficultyHitObject> ?? diffObjects.ToList();

            if (diffList.Count == 0)
                return Array.Empty<double>();

            for (int i = 0; i < skills.Length; i++)
                skills[i].EnsureCapacity(diffList.Count);

            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(diffList);
            for (int j = 0; j < span.Length; j++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var hitObject = span[j];

                for (int i = 0; i < skills.Length; i++)
                    skills[i].Process(hitObject);
            }

            if (duration <= 0)
                duration = Beatmap.HitObjects[^1].GetEndTime();

            if (duration <= 0)
                duration = 60000;

            if (granularity <= 0)
                granularity = 300;

            var includedSkillDiffs = new List<IReadOnlyList<double>>(skills.Length);
            for (int s = 0; s < skills.Length; s++)
            {
                if (ShouldIncludeSkillForStrainWaveform(skills[s]))
                    includedSkillDiffs.Add(skills[s].GetObjectDifficulties());
            }

            double[] result = new double[granularity];
            double windowMs = duration / granularity;
            double decayPerBin = Math.Pow(0.3, windowMs / 1000.0);

            int hitIndex = 0;
            double currentStrain = 0;

            for (int b = 0; b < granularity; b++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                double binEnd = (b + 1) * windowMs;
                double maxStrainInBin = 0;
                bool hasObjectsInBin = false;

                while (hitIndex < span.Length && span[hitIndex].StartTime < binEnd)
                {
                    double hitStrain = 0;

                    for (int s = 0; s < includedSkillDiffs.Count; s++)
                    {
                        var diffs = includedSkillDiffs[s];
                        if (hitIndex < diffs.Count)
                            hitStrain += diffs[hitIndex];
                    }

                    hasObjectsInBin = true;
                    if (hitStrain > maxStrainInBin)
                        maxStrainInBin = hitStrain;

                    hitIndex++;
                }

                if (hasObjectsInBin)
                {
                    currentStrain = maxStrainInBin;
                }
                else
                {
                    currentStrain *= decayPerBin;
                    if (currentStrain < 0.001)
                        currentStrain = 0;
                }

                result[b] = currentStrain;
            }

            return result;
        }

        /// <summary>
        /// Calculates the difficulty of the beatmap with no mods applied and returns a set of <see cref="TimedDifficultyAttributes"/> representing the difficulty at every relevant time value in the beatmap.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The set of <see cref="TimedDifficultyAttributes"/>.</returns>
        public List<TimedDifficultyAttributes> CalculateTimed(CancellationToken cancellationToken = default)
            => CalculateTimed(Array.Empty<Mod>(), cancellationToken);

        /// <summary>
        /// Calculates the difficulty of the beatmap using a specific mod combination and returns a set of <see cref="TimedDifficultyAttributes"/> representing the difficulty at every relevant time value in the beatmap.
        /// </summary>
        /// <param name="mods">The mods that should be applied to the beatmap.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The set of <see cref="TimedDifficultyAttributes"/>.</returns>
        public List<TimedDifficultyAttributes> CalculateTimed([NotNull] IEnumerable<Mod> mods, CancellationToken cancellationToken = default)
        {
            using var timedCancellationSource = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            if (!cancellationToken.CanBeCanceled)
                cancellationToken = timedCancellationSource.Token;

            cancellationToken.ThrowIfCancellationRequested();
            // ReSharper disable once PossiblyMistakenUseOfCancellationToken
            preProcess(mods, cancellationToken);

            var attribs = new List<TimedDifficultyAttributes>(Beatmap.HitObjects.Count);

            if (Beatmap.HitObjects.Count == 0)
                return attribs;

            var skills = CreateSkills(Beatmap, playableMods);
            var progressiveBeatmap = new ProgressiveCalculationBeatmap(Beatmap);
            var rawDiffObjects = getDifficultyHitObjects();
            var difficultyObjects = rawDiffObjects as IReadOnlyList<DifficultyHitObject> ?? rawDiffObjects.ToArray();

            for (int s = 0; s < skills.Length; s++)
                skills[s].EnsureCapacity(difficultyObjects.Count);

            int currentIndex = 0;

            foreach (var obj in Beatmap.HitObjects)
            {
                progressiveBeatmap.HitObjects.Add(obj);

                while (currentIndex < difficultyObjects.Count && difficultyObjects[currentIndex].BaseObject.GetEndTime() <= obj.GetEndTime())
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    for (int s = 0; s < skills.Length; s++)
                        skills[s].Process(difficultyObjects[currentIndex]);

                    currentIndex++;
                }

                attribs.Add(new TimedDifficultyAttributes(obj.GetEndTime(), CreateDifficultyAttributes(progressiveBeatmap, playableMods, skills)));
            }

            return attribs;
        }

        /// <summary>
        /// Calculates the difficulty of the beatmap using all mod combinations applicable to the beatmap.
        /// </summary>
        /// <remarks>
        /// This can only be used to compute difficulties for legacy mod combinations.
        /// </remarks>
        /// <returns>A collection of structures describing the difficulty of the beatmap for each mod combination.</returns>
        public IEnumerable<DifficultyAttributes> CalculateAllLegacyCombinations(CancellationToken cancellationToken = default)
        {
            var rulesetInstance = (ruleset as RulesetInfo)?.GetCachedInstance() ?? ruleset.CreateInstance();
            Mod classicMod = rulesetInstance.CreateMod<ModClassic>();

            foreach (var combination in CreateDifficultyAdjustmentModCombinations())
            {
                var finalCombination = ModUtils.FlattenMod(combination);
                if (classicMod != null)
                    finalCombination = finalCombination.Append(classicMod);

                yield return Calculate(finalCombination.ToArray(), cancellationToken);
            }
        }

        /// <summary>
        /// Retrieves the <see cref="DifficultyHitObject"/>s to calculate against.
        /// </summary>
        private IEnumerable<DifficultyHitObject> getDifficultyHitObjects() => SortObjects(CreateDifficultyHitObjects(Beatmap, playableMods));

        /// <summary>
        /// Performs required tasks before every calculation.
        /// </summary>
        /// <param name="mods">The original list of <see cref="Mod"/>s.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        private void preProcess([NotNull] IEnumerable<Mod> mods, CancellationToken cancellationToken)
        {
            if (mods is Mod[] { Length: 0 } or ICollection<Mod> { Count: 0 })
            {
                playableMods = Array.Empty<Mod>();
            }
            else if (mods is IReadOnlyList<Mod> modList)
            {
                var cloned = new Mod[modList.Count];
                for (int i = 0; i < modList.Count; i++)
                    cloned[i] = modList[i].DeepClone();
                playableMods = cloned;
            }
            else
            {
                playableMods = mods.Select(m => m.DeepClone()).ToArray();
            }

            Beatmap = WorkingBeatmap.GetPlayableBeatmap(ruleset, playableMods, cancellationToken);
        }

        /// <summary>
        /// Sorts a given set of <see cref="DifficultyHitObject"/>s.
        /// </summary>
        /// <param name="input">The <see cref="DifficultyHitObject"/>s to sort.</param>
        /// <returns>The sorted <see cref="DifficultyHitObject"/>s.</returns>
        protected virtual IEnumerable<DifficultyHitObject> SortObjects(IEnumerable<DifficultyHitObject> input)
        {
            if (input is List<DifficultyHitObject> concreteList)
            {
                var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(concreteList);
                bool isSorted = true;
                for (int i = 1; i < span.Length; i++)
                {
                    if (span[i].BaseObject.StartTime < span[i - 1].BaseObject.StartTime)
                    {
                        isSorted = false;
                        break;
                    }
                }

                if (isSorted)
                    return concreteList;

                concreteList.Sort(static (a, b) => a.BaseObject.StartTime.CompareTo(b.BaseObject.StartTime));
                return concreteList;
            }

            if (input is IReadOnlyList<DifficultyHitObject> list)
            {
                bool isSorted = true;
                for (int i = 1; i < list.Count; i++)
                {
                    if (list[i].BaseObject.StartTime < list[i - 1].BaseObject.StartTime)
                    {
                        isSorted = false;
                        break;
                    }
                }

                if (isSorted)
                    return list;
            }

            return input.OrderBy(h => h.BaseObject.StartTime);
        }

        /// <summary>
        /// Creates all <see cref="Mod"/> combinations which adjust the <see cref="Beatmaps.Beatmap"/> difficulty.
        /// </summary>
        public Mod[] CreateDifficultyAdjustmentModCombinations()
        {
            var combinations = new List<Mod>();
            var currentSet = new List<Mod>();
            collectDifficultyAdjustmentModCombinations(DifficultyAdjustmentMods, currentSet, combinations);
            return combinations.ToArray();

            static void collectDifficultyAdjustmentModCombinations(ReadOnlyMemory<Mod> remainingMods, List<Mod> currentSet, List<Mod> results)
            {
                // Return the current set.
                switch (currentSet.Count)
                {
                    case 0:
                        // Initial-case: Empty current set
                        results.Add(new ModNoMod());
                        break;

                    case 1:
                        results.Add(currentSet[0]);
                        break;

                    default:
                        results.Add(new MultiMod(currentSet.ToArray()));
                        break;
                }

                // Apply the rest of the remaining mods recursively.
                for (int i = 0; i < remainingMods.Length; i++)
                {
                    Mod[] nextSet = flatten(remainingMods.Span[i]);

                    // Check if any mods in the next set are incompatible with any of the current set.
                    bool incompatible = false;
                    for (int c = 0; c < currentSet.Count; c++)
                    {
                        var cur = currentSet[c];
                        for (int n = 0; n < nextSet.Length; n++)
                        {
                            var nxt = nextSet[n];
                            if (cur.GetType() == nxt.GetType())
                            {
                                incompatible = true;
                                break;
                            }

                            var incomp = cur.IncompatibleMods;
                            for (int k = 0; k < incomp.Length; k++)
                            {
                                if (incomp[k].IsInstanceOfType(nxt))
                                {
                                    incompatible = true;
                                    break;
                                }
                            }

                            if (incompatible)
                                break;
                        }

                        if (incompatible)
                            break;
                    }

                    if (incompatible)
                        continue;

                    // If all's good, attach the next set to the current set and recurse further.
                    currentSet.AddRange(nextSet);
                    collectDifficultyAdjustmentModCombinations(remainingMods.Slice(i + 1), currentSet, results);
                    currentSet.RemoveRange(currentSet.Count - nextSet.Length, nextSet.Length);
                }
            }

            // Flattens a mod hierarchy (through MultiMod) as a Mod[]
            static Mod[] flatten(Mod mod)
            {
                if (mod is not MultiMod multi)
                    return new[] { mod };

                var list = new List<Mod>();
                flattenRecursive(multi, list);
                return list.ToArray();

                static void flattenRecursive(MultiMod m, List<Mod> dest)
                {
                    for (int i = 0; i < m.Mods.Length; i++)
                    {
                        if (m.Mods[i] is MultiMod nested)
                            flattenRecursive(nested, dest);
                        else
                            dest.Add(m.Mods[i]);
                    }
                }
            }
        }

        /// <summary>
        /// Retrieves all <see cref="Mod"/>s which adjust the <see cref="Beatmaps.Beatmap"/> difficulty.
        /// </summary>
        protected virtual Mod[] DifficultyAdjustmentMods => Array.Empty<Mod>();

        /// <summary>
        /// Creates <see cref="DifficultyAttributes"/> to describe beatmap's calculated difficulty.
        /// </summary>
        /// <param name="beatmap">The <see cref="IBeatmap"/> whose difficulty was calculated.
        /// This may differ from <see cref="Beatmap"/> in the case of timed calculation.</param>
        /// <param name="mods">The <see cref="Mod"/>s that difficulty was calculated with.</param>
        /// <param name="skills">The skills which processed the beatmap.</param>
        protected abstract DifficultyAttributes CreateDifficultyAttributes(IBeatmap beatmap, Mod[] mods, Skill[] skills);

        /// <summary>
        /// Enumerates <see cref="DifficultyHitObject"/>s to be processed from <see cref="HitObject"/>s in the <see cref="IBeatmap"/>.
        /// </summary>
        /// <param name="beatmap">The <see cref="IBeatmap"/> providing the <see cref="HitObject"/>s to enumerate.</param>
        /// <param name="mods">Mods to create difficulty objects with.</param>
        /// <returns>The enumerated <see cref="DifficultyHitObject"/>s.</returns>
        protected abstract IEnumerable<DifficultyHitObject> CreateDifficultyHitObjects(IBeatmap beatmap, Mod[] mods);

        /// <summary>
        /// Creates the <see cref="Skill"/>s to calculate the difficulty of an <see cref="IBeatmap"/>.
        /// </summary>
        /// <param name="beatmap">The <see cref="IBeatmap"/> whose difficulty will be calculated.
        /// This may differ from <see cref="Beatmap"/> in the case of timed calculation.</param>
        /// <param name="mods">Mods to calculate difficulty with.</param>
        /// <returns>The <see cref="Skill"/>s.</returns>
        protected abstract Skill[] CreateSkills(IBeatmap beatmap, Mod[] mods);

        /// <summary>
        /// Used to calculate timed difficulty attributes, where only a subset of hitobjects should be visible at any point in time.
        /// </summary>
        private class ProgressiveCalculationBeatmap : IBeatmap
        {
            private readonly IBeatmap baseBeatmap;

            public ProgressiveCalculationBeatmap(IBeatmap baseBeatmap)
            {
                this.baseBeatmap = baseBeatmap;
            }

            public readonly List<HitObject> HitObjects = new List<HitObject>();

            IReadOnlyList<HitObject> IBeatmap.HitObjects => HitObjects;

            #region Delegated IBeatmap implementation

            public BeatmapInfo BeatmapInfo
            {
                get => baseBeatmap.BeatmapInfo;
                set => baseBeatmap.BeatmapInfo = value;
            }

            public ControlPointInfo ControlPointInfo
            {
                get => baseBeatmap.ControlPointInfo;
                set => baseBeatmap.ControlPointInfo = value;
            }

            public BeatmapMetadata Metadata => baseBeatmap.Metadata;

            public BeatmapDifficulty Difficulty
            {
                get => baseBeatmap.Difficulty;
                set => baseBeatmap.Difficulty = value;
            }

            public SortedList<BreakPeriod> Breaks
            {
                get => baseBeatmap.Breaks;
                set => baseBeatmap.Breaks = value;
            }

            public double TotalBreakTime => baseBeatmap.TotalBreakTime;
            public IEnumerable<BeatmapStatistic> GetStatistics() => baseBeatmap.GetStatistics();
            public double GetMostCommonBeatLength() => baseBeatmap.GetMostCommonBeatLength();
            public int BeatmapVersion => baseBeatmap.BeatmapVersion;
            public IBeatmap Clone() => new ProgressiveCalculationBeatmap(baseBeatmap.Clone());

            public double AudioLeadIn
            {
                get => baseBeatmap.AudioLeadIn;
                set => baseBeatmap.AudioLeadIn = value;
            }

            public float StackLeniency
            {
                get => baseBeatmap.StackLeniency;
                set => baseBeatmap.StackLeniency = value;
            }

            public bool SpecialStyle
            {
                get => baseBeatmap.SpecialStyle;
                set => baseBeatmap.SpecialStyle = value;
            }

            public bool LetterboxInBreaks
            {
                get => baseBeatmap.LetterboxInBreaks;
                set => baseBeatmap.LetterboxInBreaks = value;
            }

            public bool WidescreenStoryboard
            {
                get => baseBeatmap.WidescreenStoryboard;
                set => baseBeatmap.WidescreenStoryboard = value;
            }

            public bool EpilepsyWarning
            {
                get => baseBeatmap.EpilepsyWarning;
                set => baseBeatmap.EpilepsyWarning = value;
            }

            public bool SamplesMatchPlaybackRate
            {
                get => baseBeatmap.SamplesMatchPlaybackRate;
                set => baseBeatmap.SamplesMatchPlaybackRate = value;
            }

            public double DistanceSpacing
            {
                get => baseBeatmap.DistanceSpacing;
                set => baseBeatmap.DistanceSpacing = value;
            }

            public int GridSize
            {
                get => baseBeatmap.GridSize;
                set => baseBeatmap.GridSize = value;
            }

            public PositionSnapGridType GridType
            {
                get => baseBeatmap.GridType;
                set => baseBeatmap.GridType = value;
            }

            public Vector2 GridOffset
            {
                get => baseBeatmap.GridOffset;
                set => baseBeatmap.GridOffset = value;
            }

            public float GridRotation
            {
                get => baseBeatmap.GridRotation;
                set => baseBeatmap.GridRotation = value;
            }

            public double TimelineZoom
            {
                get => baseBeatmap.TimelineZoom;
                set => baseBeatmap.TimelineZoom = value;
            }

            public CountdownType Countdown
            {
                get => baseBeatmap.Countdown;
                set => baseBeatmap.Countdown = value;
            }

            public int CountdownOffset
            {
                get => baseBeatmap.CountdownOffset;
                set => baseBeatmap.CountdownOffset = value;
            }

            public int[] Bookmarks
            {
                get => baseBeatmap.Bookmarks;
                set => baseBeatmap.Bookmarks = value;
            }

            public double[] SliderVelocityPresets
            {
                get => baseBeatmap.SliderVelocityPresets;
                set => baseBeatmap.SliderVelocityPresets = value;
            }

            #endregion
        }
    }
}
