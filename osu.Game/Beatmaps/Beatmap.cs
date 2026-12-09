// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Newtonsoft.Json;
using osu.Framework.Lists;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.Beatmaps.Timing;
using osu.Game.IO.Serialization.Converters;
using osu.Game.Rulesets.Objects;
using osuTK;

namespace osu.Game.Beatmaps
{
    public class Beatmap<T> : IBeatmap<T>, IHitObjectSpanProvider, IBeatmapDrainLengthCache
        where T : HitObject
    {
        private BeatmapDifficulty? difficulty;

        public BeatmapDifficulty Difficulty
        {
            get => difficulty ??= ensureBeatmapInfo().Difficulty;
            set
            {
                difficulty = value;

                ensureBeatmapInfo().Difficulty = difficulty.Clone();
            }
        }

        private BeatmapInfo? beatmapInfo;

        public BeatmapInfo BeatmapInfo
        {
            get => ensureBeatmapInfo();
            set
            {
                beatmapInfo = value;

                difficulty = beatmapInfo.Difficulty.Clone();
            }
        }

        private BeatmapInfo ensureBeatmapInfo()
        {
            if (beatmapInfo == null)
            {
                var diff = difficulty ??= new BeatmapDifficulty();
                beatmapInfo = new BeatmapInfo
                {
                    Metadata = new BeatmapMetadata
                    {
                        Artist = @"Unknown",
                        Title = @"Unknown",
                        Author = { Username = @"Unknown Creator" },
                    },
                    DifficultyName = @"Normal",
                    Difficulty = diff,
                };
            }

            return beatmapInfo;
        }

        public Beatmap()
        {
        }

        [JsonIgnore]
        public BeatmapMetadata Metadata => BeatmapInfo.Metadata;

        private ControlPointInfo? controlPointInfo;

        public ControlPointInfo ControlPointInfo
        {
            get => controlPointInfo ??= new ControlPointInfo();
            set
            {
                controlPointInfo = value;
                cachedMostCommonBeatLength = null;
            }
        }

        private SortedList<BreakPeriod>? breaks;

        public SortedList<BreakPeriod> Breaks
        {
            get => breaks ??= new SortedList<BreakPeriod>(Comparer<BreakPeriod>.Default);
            set
            {
                breaks = value;
                cachedDrainLength = null;
            }
        }

        [JsonIgnore]
        public double TotalBreakTime
        {
            get
            {
                var currentBreaks = breaks;
                if (currentBreaks == null || currentBreaks.Count == 0)
                    return 0;

                double total = 0;
                for (int i = 0; i < currentBreaks.Count; i++)
                    total += currentBreaks[i].Duration;
                return total;
            }
        }

        private List<T>? hitObjects;

        [JsonConverter(typeof(TypedListConverter<HitObject>))]
        public List<T> HitObjects
        {
            get => hitObjects ??= new List<T>();
            set
            {
                hitObjects = value;
                cachedDrainLength = null;
                cachedMostCommonBeatLength = null;
            }
        }

        IReadOnlyList<T> IBeatmap<T>.HitObjects => HitObjects;

        IReadOnlyList<HitObject> IBeatmap.HitObjects => HitObjects;

        public virtual IEnumerable<BeatmapStatistic> GetStatistics() => Enumerable.Empty<BeatmapStatistic>();

        private double? cachedDrainLength;

        public double CalculateDrainLength()
        {
            if (cachedDrainLength.HasValue)
                return cachedDrainLength.Value;

            var span = CollectionsMarshal.AsSpan(HitObjects);
            if (span.Length == 0)
                return (cachedDrainLength = 0).Value;

            double firstObjectTime = span[0].StartTime;
            double lastObjectTime = double.MinValue;
            for (int i = 0; i < span.Length; i++)
            {
                double endTime = span[i].GetEndTime();
                if (endTime > lastObjectTime)
                    lastObjectTime = endTime;
            }

            double playableLength = lastObjectTime - firstObjectTime;
            return (cachedDrainLength = Math.Max(playableLength - TotalBreakTime, 0)).Value;
        }

        private double? cachedMostCommonBeatLength;

        public double GetMostCommonBeatLength()
        {
            if (cachedMostCommonBeatLength.HasValue)
                return cachedMostCommonBeatLength.Value;

            return (cachedMostCommonBeatLength = calculateMostCommonBeatLength()).Value;
        }

        private double calculateMostCommonBeatLength()
        {
            var timingPoints = ControlPointInfo.TimingPoints;
            int count = timingPoints.Count;

            if (count == 0)
                return TimingControlPoint.DEFAULT_BEAT_LENGTH;

            if (count == 1)
            {
                double beatLength = timingPoints[0].BeatLength;
                return beatLength == 0 ? TimingControlPoint.DEFAULT_BEAT_LENGTH : beatLength;
            }

            double lastTime;

            // The last playable time in the beatmap - the last timing point extends to this time.
            // Note: This is more accurate and may present different results because osu-stable didn't have the ability to calculate slider durations in this context.
            if (HitObjects.Count == 0)
                lastTime = timingPoints[^1].Time;
            else
                lastTime = this.GetLastObjectTime();

            double minBeatLength = double.PositiveInfinity;
            double maxBeatLength = double.NegativeInfinity;
            bool allSame = true;
            double firstBeatLength = timingPoints[0].BeatLength;

            for (int i = 0; i < count; i++)
            {
                double bl = timingPoints[i].BeatLength;

                if (bl < minBeatLength) minBeatLength = bl;
                if (bl > maxBeatLength) maxBeatLength = bl;

                if (bl != firstBeatLength)
                    allSame = false;
            }

            if (allSame)
                return firstBeatLength == 0 ? TimingControlPoint.DEFAULT_BEAT_LENGTH : firstBeatLength;

            var durations = BeatmapCalculationHelper.GetDurationsCache();
            durations.Clear();

            for (int i = 0; i < count; i++)
            {
                var t = timingPoints[i];
                double duration;

                if (t.Time > lastTime)
                {
                    duration = 0;
                }
                else
                {
                    // osu-stable forced the first control point to start at 0.
                    // This is reproduced here to maintain compatibility around osu!mania scroll speed and song select display.
                    double currentTime = i == 0 ? 0 : t.Time;
                    double nextTime = i == count - 1 ? lastTime : timingPoints[i + 1].Time;
                    duration = nextTime - currentTime;
                }

                // Aggregate durations into a set of (beatLength, duration) tuples for each beat length
                // Rounding is applied here (to 1e-3 milliseconds) to neutralise potential effects of floating point inaccuracies
                double roundedBeatLength = Math.Round(t.BeatLength * 1000) / 1000;
                ref double totalDuration = ref CollectionsMarshal.GetValueRefOrAddDefault(durations, roundedBeatLength, out _);
                totalDuration += duration;
            }

            double maxDuration = -1;
            double mostCommonBeatLength = 0;

            foreach (var kvp in durations)
            {
                if (kvp.Value > maxDuration)
                {
                    maxDuration = kvp.Value;
                    mostCommonBeatLength = kvp.Key;
                }
            }

            if (mostCommonBeatLength == 0)
                return TimingControlPoint.DEFAULT_BEAT_LENGTH;

            // Because of the rounding applied to the beat length above, it is possible for the "most common" beat length as determined by the linq query above
            // to actually be less or more than the raw range of unrounded beat lengths present in the map
            // To ensure this does not become a problem anywhere else further, clamp the result to the known raw range
            return Math.Clamp(mostCommonBeatLength, minBeatLength, maxBeatLength);
        }

        public double AudioLeadIn { get; set; }

        public float StackLeniency { get; set; } = 0.7f;

        public bool SpecialStyle { get; set; }

        public bool LetterboxInBreaks { get; set; }

        public bool WidescreenStoryboard { get; set; } = true;

        public bool EpilepsyWarning { get; set; }

        public bool SamplesMatchPlaybackRate { get; set; }

        public double DistanceSpacing { get; set; } = 1.0;

        public int GridSize { get; set; } = 4;

        public PositionSnapGridType GridType { get; set; } = PositionSnapGridType.Square;

        public Vector2 GridOffset { get; set; } = Vector2.Zero;

        public float GridRotation { get; set; }

        public double TimelineZoom { get; set; } = 1.0;

        public CountdownType Countdown { get; set; } = CountdownType.None;

        public int CountdownOffset { get; set; }

        public int[] Bookmarks { get; set; } = Array.Empty<int>();

        public double[] SliderVelocityPresets { get; set; } = [0.75, 1, 1.5];

        public int BeatmapVersion { get; set; } = LegacyBeatmapEncoder.FIRST_LAZER_VERSION;

        IBeatmap IBeatmap.Clone() => Clone();

        void IHitObjectSpanProvider.ApplyDefaults(ControlPointInfo controlPointInfo, IBeatmapDifficultyInfo difficulty, System.Threading.CancellationToken token)
        {
            bool canCancel = token.CanBeCanceled;
            var span = CollectionsMarshal.AsSpan(HitObjects);
            for (int i = 0; i < span.Length; i++)
            {
                if (canCancel)
                    token.ThrowIfCancellationRequested();
                span[i].ApplyDefaults(controlPointInfo, difficulty, token);
            }
        }

        void IHitObjectSpanProvider.ApplyHitObjectMod(Rulesets.Mods.IApplicableToHitObject mod, System.Threading.CancellationToken token)
        {
            bool canCancel = token.CanBeCanceled;
            var span = CollectionsMarshal.AsSpan(HitObjects);
            for (int i = 0; i < span.Length; i++)
            {
                if (canCancel)
                    token.ThrowIfCancellationRequested();
                mod.ApplyToHitObject(span[i]);
            }
        }

        public Beatmap<T> Clone() => (Beatmap<T>)MemberwiseClone();

        public override string ToString() => BeatmapInfo.ToString();
    }

    internal interface IHitObjectSpanProvider
    {
        void ApplyDefaults(ControlPointInfo controlPointInfo, IBeatmapDifficultyInfo difficulty, System.Threading.CancellationToken token);
        void ApplyHitObjectMod(Rulesets.Mods.IApplicableToHitObject mod, System.Threading.CancellationToken token);
    }

    public class Beatmap : Beatmap<HitObject>
    {
    }

    internal static class BeatmapCalculationHelper
    {
        [ThreadStatic]
        private static Dictionary<double, double>? durationsCache;

        public static Dictionary<double, double> GetDurationsCache() => durationsCache ??= new Dictionary<double, double>();
    }
}
