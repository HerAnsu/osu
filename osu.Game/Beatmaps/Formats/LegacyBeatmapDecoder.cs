// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using osu.Framework.Extensions;
using osu.Framework.Lists;
using osu.Framework.Logging;
using osu.Game.Audio;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Beatmaps.Timing;
using osu.Game.Extensions;
using osu.Game.IO;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Scoring;
using osu.Game.Screens.Edit;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Beatmaps.Formats
{
    public class LegacyBeatmapDecoder : LegacyDecoder<Beatmap>
    {
        /// <summary>
        /// An offset which needs to be applied to old beatmaps (v4 and lower) to correct timing changes that were applied at a game client level.
        /// </summary>
        public const int EARLY_VERSION_TIMING_OFFSET = 24;

        /// <summary>
        /// A small adjustment to the start time of sample control points to account for rounding/precision errors.
        /// </summary>
        /// <remarks>
        /// Compare: https://github.com/peppy/osu-stable-reference/blob/master/osu!/GameplayElements/HitObjects/HitObject.cs#L319
        /// </remarks>
        public const double CONTROL_POINT_LENIENCY = 5;

        /// <summary>
        /// The maximum allowed number of keys in mania beatmaps.
        /// </summary>
        public const int MAX_MANIA_KEY_COUNT = 18;

        internal static RulesetStore? RulesetStore;

        private Beatmap beatmap = null!;
        private ConvertHitObjectParser parser = null!;

        private LegacySampleBank defaultSampleBank;
        private int defaultSampleVolume = 100;

        public static void Register()
        {
            AddDecoder<Beatmap>(@"osu file format v",
                m => createFromVersionSpan(m),
                m => createFromVersionSpan(m));
            SetFallbackDecoder<Beatmap>(() => new LegacyBeatmapDecoder());
        }

        private static LegacyBeatmapDecoder createFromVersionSpan(ReadOnlySpan<char> magic)
        {
            int lastV = magic.LastIndexOf('v');
            return new LegacyBeatmapDecoder(lastV >= 0 ? Parsing.ParseInt(magic[(lastV + 1)..]) : LATEST_VERSION);
        }

        /// <summary>
        /// Whether beatmap or runtime offsets should be applied. Defaults on; only disable for testing purposes.
        /// </summary>
        public bool ApplyOffsets = true;

        /// <summary>
        /// When <c>true</c>, skips parsing timing points, hitobject paths/samples, and control point defaults,
        /// only counting total and end-time hitobjects while populating metadata and difficulty.
        /// Used by <see cref="BeatmapImporter"/> to avoid allocating thousands of transient objects during import.
        /// </summary>
        internal bool DecodeForImport;

        internal int DecodedTotalObjectCount { get; private set; }
        internal int DecodedEndTimeObjectCount { get; private set; }

        private readonly int offset;

        public LegacyBeatmapDecoder(int version = LATEST_VERSION)
            : base(version)
        {
            if (RulesetStore == null)
            {
                Logger.Log($"A {nameof(RulesetStore)} was not provided via {nameof(Decoder)}.{nameof(RegisterDependencies)}; falling back to default {nameof(AssemblyRulesetStore)}.");
                RulesetStore = new AssemblyRulesetStore();
            }

            offset = FormatVersion < 5 ? EARLY_VERSION_TIMING_OFFSET : 0;
        }

        public override Beatmap CreateTemplateObject()
        {
            var templateBeatmap = base.CreateTemplateObject();
            templateBeatmap.ControlPointInfo = new LegacyControlPointInfo();
            return templateBeatmap;
        }

        private RulesetInfo? defaultLegacyRuleset;

        protected override void ParseStreamInto(LineBufferedReader stream, bool isPrimaryStream, Beatmap beatmap)
        {
            beginParseBeatmap(beatmap, stream.Length);
            base.ParseStreamInto(stream, isPrimaryStream, beatmap);
            finishParseBeatmap(beatmap);
        }

        protected override void ParseBytesInto(ReadOnlySpan<byte> utf8Bytes, bool isPrimaryStream, Beatmap beatmap)
        {
            beginParseBeatmap(beatmap, utf8Bytes.Length);
            base.ParseBytesInto(utf8Bytes, isPrimaryStream, beatmap);
            finishParseBeatmap(beatmap);
        }

        private void beginParseBeatmap(Beatmap beatmap, long? streamLength)
        {
            this.beatmap = beatmap;
            this.beatmap.BeatmapVersion = FormatVersion;
            DecodedTotalObjectCount = 0;
            DecodedEndTimeObjectCount = 0;
            pendingControlPointsTime = double.NaN;

            defaultLegacyRuleset = RulesetStore?.GetRuleset(0);
            ApplyLegacyDefaults(this.beatmap, defaultLegacyRuleset);

            if (!DecodeForImport)
            {
                parser = new ConvertHitObjectParser(getOffsetTime(), FormatVersion);

                if (streamLength is long length and > 0)
                {
                    int estimatedHitObjects = Math.Clamp((int)(length / 40), 64, 8192);
                    this.beatmap.HitObjects.EnsureCapacity(estimatedHitObjects);
                }
            }
        }

        private void finishParseBeatmap(Beatmap beatmap)
        {
            applyDifficultyRestrictions(beatmap.Difficulty, beatmap);

            if (DecodeForImport)
                return;

            flushPendingPoints();

            // Objects may be out of order *only* if a user has manually edited an .osu file.
            // Unfortunately there are ranked maps in this state (example: https://osu.ppy.sh/s/594828).
            // OrderBy is used to guarantee that the parsing order of hitobjects with equal start times is maintained (stably-sorted)
            // The parsing order of hitobjects matters in mania difficulty calculation
            var hitObjects = this.beatmap.HitObjects;
            var hitObjectsSpan = CollectionsMarshal.AsSpan(hitObjects);
            bool isSorted = true;

            for (int i = 1; i < hitObjectsSpan.Length; i++)
            {
                if (hitObjectsSpan[i].StartTime < hitObjectsSpan[i - 1].StartTime)
                {
                    isSorted = false;
                    break;
                }
            }

            if (!isSorted)
            {
                this.beatmap.HitObjects = hitObjects = hitObjects.OrderBy(h => h.StartTime).ToList();
                hitObjectsSpan = CollectionsMarshal.AsSpan(hitObjects);
            }

            postProcessBreaks(this.beatmap);

            var legacyControlPoints = this.beatmap.ControlPointInfo as LegacyControlPointInfo;
            var tracker = new LegacyControlPointTracker(legacyControlPoints, this.beatmap.ControlPointInfo);
            double baseScoringDistance = 100 * this.beatmap.Difficulty.SliderMultiplier;

            for (int i = 0; i < hitObjectsSpan.Length; i++)
            {
                var hitObject = hitObjectsSpan[i];
                applyDefaults(hitObject, baseScoringDistance, ref tracker);
                applySamples(hitObject, ref tracker);
            }

            if (legacyControlPoints != null)
            {
                var samplePoints = legacyControlPoints.SamplePointsList;
                for (int i = 0; i < samplePoints.Count; i++)
                {
                    if (samplePoints[i] is LegacySampleControlPoint legacySample)
                        legacySample.ClearCustomAppliedCache();
                }
            }
        }

        /// <summary>
        /// Ensures that all <see cref="BeatmapDifficulty"/> settings are within the allowed ranges.
        /// See also: https://github.com/peppy/osu-stable-reference/blob/0e425c0d525ef21353c8293c235cc0621d28338b/osu!/GameplayElements/Beatmaps/Beatmap.cs#L567-L614
        /// </summary>
        private static void applyDifficultyRestrictions(BeatmapDifficulty difficulty, Beatmap beatmap)
        {
            difficulty.DrainRate = Math.Clamp(difficulty.DrainRate, 0, 10);

            // mania uses "circle size" for key count, thus different allowable range
            difficulty.CircleSize = beatmap.BeatmapInfo.Ruleset.OnlineID != 3
                ? Math.Clamp(difficulty.CircleSize, 0, 10)
                : Math.Clamp(difficulty.CircleSize, 1, MAX_MANIA_KEY_COUNT);

            difficulty.OverallDifficulty = Math.Clamp(difficulty.OverallDifficulty, 0, 10);
            difficulty.ApproachRate = Math.Clamp(difficulty.ApproachRate, 0, 10);

            difficulty.SliderMultiplier = Math.Clamp(difficulty.SliderMultiplier, 0.4, 3.6);
            difficulty.SliderTickRate = Math.Clamp(difficulty.SliderTickRate, 0.5, 8);
        }

        /// <summary>
        /// Processes the beatmap such that a new combo is started the first hitobject following each break.
        /// </summary>
        private static void postProcessBreaks(Beatmap beatmap)
        {
            var breaks = beatmap.Breaks;
            if (breaks.Count == 0)
                return;

            int currentBreak = 0;
            bool forceNewCombo = false;
            var hitObjectsSpan = CollectionsMarshal.AsSpan(beatmap.HitObjects);

            for (int i = 0; i < hitObjectsSpan.Length; i++)
            {
                if (hitObjectsSpan[i] is ConvertHitObject h)
                {
                    while (currentBreak < breaks.Count && breaks[currentBreak].EndTime < h.StartTime)
                    {
                        forceNewCombo = true;
                        currentBreak++;
                    }

                    h.NewCombo |= forceNewCombo;
                    forceNewCombo = false;
                }
            }
        }

        private void applyDefaults(HitObject hitObject, double baseScoringDistance, ref LegacyControlPointTracker tracker)
        {
            if (hitObject is ConvertSlider slider)
            {
                DifficultyControlPoint difficultyControlPoint = tracker.DifficultyPointAt(slider.StartTime);
                slider.GenerateTicks = difficultyControlPoint.GenerateTicks;
                slider.SliderVelocityMultiplier = difficultyControlPoint.SliderVelocity;

                slider.Kiai = tracker.EffectPointAt(slider.StartTime + 1).KiaiMode;
                slider.HitWindows ??= HitWindows.Empty;

                TimingControlPoint timingPoint = tracker.TimingPointAt(slider.StartTime);
                slider.Velocity = baseScoringDistance * slider.SliderVelocityMultiplier / timingPoint.BeatLength;
                return;
            }

            if (hitObject is ConvertHitObject convertObj)
            {
                convertObj.Kiai = tracker.EffectPointAt(convertObj.StartTime + 1).KiaiMode;
                convertObj.HitWindows ??= HitWindows.Empty;
                return;
            }

            if (hitObject is IHasGenerateTicks hasGenerateTicks)
            {
                DifficultyControlPoint difficultyControlPoint = tracker.DifficultyPointAt(hitObject.StartTime);
                hasGenerateTicks.GenerateTicks = difficultyControlPoint.GenerateTicks;

                if (hitObject is IHasSliderVelocity hasSliderVelocity)
                    hasSliderVelocity.SliderVelocityMultiplier = difficultyControlPoint.SliderVelocity;
            }
            else if (hitObject is IHasSliderVelocity hasSliderVelocity)
            {
                DifficultyControlPoint difficultyControlPoint = tracker.DifficultyPointAt(hitObject.StartTime);
                hasSliderVelocity.SliderVelocityMultiplier = difficultyControlPoint.SliderVelocity;
            }

            hitObject.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);
        }

        private void applySamples(HitObject hitObject, ref LegacyControlPointTracker tracker)
        {
            if (hitObject is ConvertHitCircle)
            {
                SampleControlPoint sampleControlPoint = tracker.SamplePointAt(hitObject.StartTime + CONTROL_POINT_LENIENCY);
                hitObject.ApplySamplePoint(sampleControlPoint);
                return;
            }

            if (hitObject is ConvertSlider slider)
            {
                double startTime = slider.StartTime;
                SampleControlPoint sampleControlPoint = tracker.SamplePointAt(startTime + CONTROL_POINT_LENIENCY + 1);
                slider.ApplySamplePoint(sampleControlPoint);

                var nodeSamples = slider.NodeSamples;
                int nodeCount = nodeSamples.Count;
                if (nodeCount == 0)
                    return;

                int spanCount = slider.RepeatCount + 1;

                // When the entire [startTime, maxNodeTime] range falls inside a single sample control point,
                // every node gets the same sample point without evaluating slider.Duration (which would force
                // eager SliderPath spline approximation during decode).
                // Mathematically, SliderPath.Distance <= ExpectedDistance whenever ExpectedDistance is finite >= 0,
                // so maxSpanDuration is an exact IEEE-754 upper bound on slider.Duration / spanCount.
                double rangeStart = startTime + CONTROL_POINT_LENIENCY;

                if (slider.Path.ExpectedDistanceValue is double expectedDistance
                    && expectedDistance >= 0
                    && double.IsFinite(expectedDistance)
                    && slider.Velocity > 0
                    && double.IsFinite(slider.Velocity))
                {
                    double maxSpanDuration = spanCount > 0 ? (spanCount * expectedDistance / slider.Velocity) / spanCount : 0;
                    double maxNodeTime = startTime + (nodeCount - 1) * maxSpanDuration + CONTROL_POINT_LENIENCY;

                    if (tracker.IsSamplePointConstantInRange(rangeStart, maxNodeTime, out SampleControlPoint constantPoint))
                    {
                        if (nodeSamples is ConvertHitObjectParser.UniformNodeSamplesList uniformNodes)
                            uniformNodes.ApplyConstantSamplePoint(constantPoint);
                        else
                        {
                            for (int i = 0; i < nodeCount; i++)
                                applySamplePoint(nodeSamples[i], constantPoint);
                        }

                        return;
                    }
                }
                else if (tracker.IsSamplePointConstantFrom(rangeStart, out SampleControlPoint constantPoint))
                {
                    if (nodeSamples is ConvertHitObjectParser.UniformNodeSamplesList uniformNodes)
                        uniformNodes.ApplyConstantSamplePoint(constantPoint);
                    else
                    {
                        for (int i = 0; i < nodeCount; i++)
                            applySamplePoint(nodeSamples[i], constantPoint);
                    }

                    return;
                }

                double spanDuration = spanCount > 0 ? slider.Duration / spanCount : 0;

                for (int i = 0; i < nodeCount; i++)
                {
                    double time = startTime + i * spanDuration + CONTROL_POINT_LENIENCY;
                    var nodeSamplePoint = tracker.SamplePointAt(time);

                    applySamplePoint(nodeSamples[i], nodeSamplePoint);
                }

                return;
            }

            if (hitObject is IHasRepeats hasRepeats)
            {
                SampleControlPoint sampleControlPoint = tracker.SamplePointAt(hitObject.StartTime + CONTROL_POINT_LENIENCY + 1);
                hitObject.ApplySamplePoint(sampleControlPoint);

                int spanCount = hasRepeats.SpanCount();
                double spanDuration = spanCount > 0 ? hasRepeats.Duration / spanCount : 0;

                for (int i = 0; i < hasRepeats.NodeSamples.Count; i++)
                {
                    double time = hitObject.StartTime + i * spanDuration + CONTROL_POINT_LENIENCY;
                    var nodeSamplePoint = tracker.SamplePointAt(time);

                    applySamplePoint(hasRepeats.NodeSamples[i], nodeSamplePoint);
                }
            }
            else
            {
                double time = (hitObject is IHasDuration hasDuration ? hasDuration.EndTime : hitObject.StartTime) + CONTROL_POINT_LENIENCY;
                SampleControlPoint sampleControlPoint = tracker.SamplePointAt(time);
                hitObject.ApplySamplePoint(sampleControlPoint);
            }
        }

        private static void applySamplePoint(IList<HitSampleInfo> samples, SampleControlPoint sampleControlPoint)
        {
            if (samples is ConvertHitObjectParser.SingleSampleList singleList)
            {
                singleList.ApplySamplePoint(sampleControlPoint);
                return;
            }

            if (samples is List<HitSampleInfo> list)
            {
                var span = CollectionsMarshal.AsSpan(list);
                for (int i = 0; i < span.Length; i++)
                    span[i] = sampleControlPoint.ApplyTo(span[i]);
                return;
            }

            for (int i = 0; i < samples.Count; i++)
                samples[i] = sampleControlPoint.ApplyTo(samples[i]);
        }

        private ref struct LegacyControlPointTracker
        {
            private readonly SortedList<SampleControlPoint>? samplePoints;
            private readonly int sampleCount;
            private int sampleIndex;
            private SampleControlPoint sampleCurrent;
            private double sampleCurrentTime;
            private double sampleNextTime;

            private readonly SortedList<DifficultyControlPoint>? diffPoints;
            private readonly int diffCount;
            private int diffIndex;
            private DifficultyControlPoint diffCurrent;
            private readonly double diffFirstTime;
            private double diffCurrentTime;
            private double diffNextTime;

            private readonly SortedList<TimingControlPoint>? timingPoints;
            private readonly int timingCount;
            private int timingIndex;
            private TimingControlPoint timingCurrent;
            private double timingCurrentTime;
            private double timingNextTime;

            private readonly SortedList<EffectControlPoint>? effectPoints;
            private readonly int effectCount;
            private int effectIndex;
            private EffectControlPoint effectCurrent;
            private readonly double effectFirstTime;
            private double effectCurrentTime;
            private double effectNextTime;

            public LegacyControlPointTracker(LegacyControlPointInfo? legacyInfo, ControlPointInfo? controlPointInfo)
            {
                if (legacyInfo != null)
                {
                    samplePoints = legacyInfo.SamplePointsList;
                    sampleCount = samplePoints.Count;
                    diffPoints = legacyInfo.DifficultyPointsList;
                    diffCount = diffPoints.Count;
                }
                else
                {
                    samplePoints = null;
                    sampleCount = 0;
                    diffPoints = null;
                    diffCount = 0;
                }

                if (controlPointInfo != null)
                {
                    timingPoints = controlPointInfo.TimingPointsList;
                    timingCount = timingPoints.Count;
                    effectPoints = controlPointInfo.EffectPointsList;
                    effectCount = effectPoints.Count;
                }
                else
                {
                    timingPoints = null;
                    timingCount = 0;
                    effectPoints = null;
                    effectCount = 0;
                }

                sampleIndex = 0;
                if (sampleCount == 0 || samplePoints == null)
                {
                    sampleCurrent = SampleControlPoint.DEFAULT;
                    sampleCurrentTime = double.NegativeInfinity;
                    sampleNextTime = double.PositiveInfinity;
                }
                else
                {
                    sampleCurrent = samplePoints[0];
                    sampleCurrentTime = double.NegativeInfinity;
                    sampleNextTime = sampleCount > 1 ? samplePoints[1].Time : double.PositiveInfinity;
                }

                diffIndex = 0;
                if (diffCount == 0 || diffPoints == null)
                {
                    diffCurrent = DifficultyControlPoint.DEFAULT;
                    diffFirstTime = double.PositiveInfinity;
                    diffCurrentTime = double.NegativeInfinity;
                    diffNextTime = double.PositiveInfinity;
                }
                else
                {
                    diffCurrent = diffPoints[0];
                    diffFirstTime = diffCurrent.Time;
                    diffCurrentTime = diffFirstTime;
                    diffNextTime = diffCount > 1 ? diffPoints[1].Time : double.PositiveInfinity;
                }

                timingIndex = 0;
                if (timingCount == 0 || timingPoints == null)
                {
                    timingCurrent = TimingControlPoint.DEFAULT;
                    timingCurrentTime = double.NegativeInfinity;
                    timingNextTime = double.PositiveInfinity;
                }
                else
                {
                    timingCurrent = timingPoints[0];
                    timingCurrentTime = double.NegativeInfinity;
                    timingNextTime = timingCount > 1 ? timingPoints[1].Time : double.PositiveInfinity;
                }

                effectIndex = 0;
                if (effectCount == 0 || effectPoints == null)
                {
                    effectCurrent = EffectControlPoint.DEFAULT;
                    effectFirstTime = double.PositiveInfinity;
                    effectCurrentTime = double.NegativeInfinity;
                    effectNextTime = double.PositiveInfinity;
                }
                else
                {
                    effectCurrent = effectPoints[0];
                    effectFirstTime = effectCurrent.Time;
                    effectCurrentTime = effectFirstTime;
                    effectNextTime = effectCount > 1 ? effectPoints[1].Time : double.PositiveInfinity;
                }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public TimingControlPoint TimingPointAt(double time)
            {
                if (timingCount <= 1 || (time >= timingCurrentTime && time < timingNextTime))
                    return timingCurrent;

                while (timingIndex + 1 < timingCount && time >= timingPoints![timingIndex + 1].Time)
                    timingIndex++;

                while (timingIndex > 0 && time < timingPoints![timingIndex].Time)
                    timingIndex--;

                timingCurrent = timingPoints![timingIndex];
                timingCurrentTime = timingIndex == 0 ? double.NegativeInfinity : timingCurrent.Time;
                timingNextTime = timingIndex + 1 < timingCount ? timingPoints[timingIndex + 1].Time : double.PositiveInfinity;
                return timingCurrent;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public EffectControlPoint EffectPointAt(double time)
            {
                if (effectCount == 0)
                    return EffectControlPoint.DEFAULT;

                if (time >= effectCurrentTime && time < effectNextTime)
                    return effectCurrent;

                if (time < effectFirstTime)
                    return EffectControlPoint.DEFAULT;

                if (effectCount == 1)
                    return effectCurrent;

                while (effectIndex + 1 < effectCount && time >= effectPoints![effectIndex + 1].Time)
                    effectIndex++;

                while (effectIndex > 0 && time < effectPoints![effectIndex].Time)
                    effectIndex--;

                effectCurrent = effectPoints![effectIndex];
                effectCurrentTime = effectCurrent.Time;
                effectNextTime = effectIndex + 1 < effectCount ? effectPoints[effectIndex + 1].Time : double.PositiveInfinity;
                return effectCurrent;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public DifficultyControlPoint DifficultyPointAt(double time)
            {
                if (diffCount == 0)
                    return DifficultyControlPoint.DEFAULT;

                if (time >= diffCurrentTime && time < diffNextTime)
                    return diffCurrent;

                if (time < diffFirstTime)
                    return DifficultyControlPoint.DEFAULT;

                if (diffCount == 1)
                    return diffCurrent;

                while (diffIndex + 1 < diffCount && time >= diffPoints![diffIndex + 1].Time)
                    diffIndex++;

                while (diffIndex > 0 && time < diffPoints![diffIndex].Time)
                    diffIndex--;

                diffCurrent = diffPoints![diffIndex];
                diffCurrentTime = diffCurrent.Time;
                diffNextTime = diffIndex + 1 < diffCount ? diffPoints[diffIndex + 1].Time : double.PositiveInfinity;
                return diffCurrent;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool IsSamplePointConstantInRange(double rangeStart, double rangeEnd, out SampleControlPoint constantPoint)
            {
                if (sampleCount <= 1)
                {
                    constantPoint = sampleCurrent;
                    return true;
                }

                if (rangeStart >= sampleCurrentTime && rangeEnd < sampleNextTime)
                {
                    constantPoint = sampleCurrent;
                    return true;
                }

                SamplePointAt(rangeStart);

                if (rangeStart >= sampleCurrentTime && rangeEnd < sampleNextTime)
                {
                    constantPoint = sampleCurrent;
                    return true;
                }

                constantPoint = null!;
                return false;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool IsSamplePointConstantFrom(double time, out SampleControlPoint constantPoint)
            {
                if (sampleCount <= 1)
                {
                    constantPoint = sampleCurrent;
                    return true;
                }

                var lastPoint = samplePoints![sampleCount - 1];
                if (time >= lastPoint.Time)
                {
                    sampleIndex = sampleCount - 1;
                    sampleCurrent = lastPoint;
                    sampleCurrentTime = lastPoint.Time;
                    sampleNextTime = double.PositiveInfinity;
                    constantPoint = lastPoint;
                    return true;
                }

                constantPoint = null!;
                return false;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public SampleControlPoint SamplePointAt(double time)
            {
                if (sampleCount <= 1 || (time >= sampleCurrentTime && time < sampleNextTime))
                    return sampleCurrent;

                while (sampleIndex + 1 < sampleCount && time >= samplePoints![sampleIndex + 1].Time)
                    sampleIndex++;

                while (sampleIndex > 0 && time < samplePoints![sampleIndex].Time)
                    sampleIndex--;

                sampleCurrent = samplePoints![sampleIndex];
                sampleCurrentTime = sampleIndex == 0 ? double.NegativeInfinity : sampleCurrent.Time;
                sampleNextTime = sampleIndex + 1 < sampleCount ? samplePoints[sampleIndex + 1].Time : double.PositiveInfinity;
                return sampleCurrent;
            }
        }

        /// <summary>
        /// Some `BeatmapInfo` members have default values that differ from the default values used by stable.
        /// In addition, legacy beatmaps will sometimes not contain some configuration keys, in which case
        /// the legacy default values should be used.
        /// This method's intention is to restore those legacy defaults.
        /// See also: https://osu.ppy.sh/wiki/en/Client/File_formats/Osu_%28file_format%29
        /// </summary>
        internal static void ApplyLegacyDefaults(Beatmap beatmap)
            => ApplyLegacyDefaults(beatmap, RulesetStore?.GetRuleset(0));

        internal static void ApplyLegacyDefaults(Beatmap beatmap, RulesetInfo? defaultRuleset)
        {
            beatmap.WidescreenStoryboard = false;
            // in a perfect world this would throw if osu! ruleset couldn't be found,
            // but unfortunately there are "legitimate" cases where it's not there (i.e. ruleset test projects),
            // so attempt to trudge on with whatever it is that's in `BeatmapInfo` if the lookup fails.
            beatmap.BeatmapInfo.Ruleset = defaultRuleset ?? beatmap.BeatmapInfo.Ruleset;
        }

        protected override bool ShouldSkipSection(Section section) =>
            DecodeForImport
                ? section is Section.TimingPoints or Section.Colours or Section.Variables or Section.Fonts or Section.CatchTheBeat or Section.Mania
                : section is Section.Variables or Section.Fonts or Section.CatchTheBeat or Section.Mania;

        /// <summary>
        /// Fast metadata-only scan to extract <c>BeatmapSetID</c> without decoding events, timing points, or hitobjects.
        /// </summary>
        internal int DecodeBeatmapSetIdOnly(LineBufferedReader stream)
        {
            bool inMetadata = false;
            using var lineReader = stream.CreateSpanLineReader();

            while (lineReader.TryReadLine(out ReadOnlySpan<char> line))
            {
                if (ShouldSkipLineSpan(line))
                    continue;

                ReadOnlySpan<char> trimmed = line.Trim();
                if (trimmed.IsEmpty)
                    continue;

                if (trimmed.Length >= 2 && trimmed[0] == '[' && trimmed[^1] == ']')
                {
                    if (inMetadata)
                        return -1;

                    inMetadata = trimmed[1..^1].SequenceEqual("Metadata");
                    continue;
                }

                if (!inMetadata)
                    continue;

                var (key, val) = SplitKeyVal(trimmed);

                if (key.SequenceEqual("BeatmapSetID"))
                    return Parsing.ParseInt(val);
            }

            return -1;
        }

        protected override bool UsesSpanLineParsing => true;

        protected override void ParseLine(Beatmap beatmap, Section section, string line, bool isPrimaryStream)
            => ParseLine(beatmap, section, line.AsSpan(), isPrimaryStream);

        protected override void ParseLine(Beatmap beatmap, Section section, ReadOnlySpan<char> line, bool isPrimaryStream)
        {
            switch (section)
            {
                case Section.General:
                    handleGeneral(line);
                    return;

                case Section.Editor:
                    handleEditor(line);
                    return;

                case Section.Metadata:
                    handleMetadata(line);
                    return;

                case Section.Difficulty:
                    handleDifficulty(line);
                    return;

                case Section.Events:
                    handleEvent(line);
                    return;

                case Section.TimingPoints:
                    handleTimingPoint(line);
                    return;

                case Section.HitObjects:
                    handleHitObject(line);
                    return;
            }

            base.ParseLine(beatmap, section, line, isPrimaryStream);
        }

        private void handleGeneral(ReadOnlySpan<char> line)
        {
            var (key, val) = SplitKeyVal(line);

            var metadata = beatmap.BeatmapInfo.Metadata;

            switch (key)
            {
                case @"AudioFilename":
                    metadata.AudioFile = ModelExtensions.StandardisePath(val);
                    break;

                case @"AudioLeadIn":
                    beatmap.AudioLeadIn = Parsing.ParseInt(val);
                    break;

                case @"PreviewTime":
                    int time = Parsing.ParseInt(val);
                    metadata.PreviewTime = time == -1 ? time : getOffsetTime(time);
                    break;

                case @"SampleSet":
                    defaultSampleBank = val switch
                    {
                        "Normal" => LegacySampleBank.Normal,
                        "Soft" => LegacySampleBank.Soft,
                        "Drum" => LegacySampleBank.Drum,
                        "None" => LegacySampleBank.None,
                        _ => Enum.TryParse(val, out LegacySampleBank bank) ? bank : LegacySampleBank.None
                    };
                    break;

                case @"SampleVolume":
                    defaultSampleVolume = Parsing.ParseInt(val);
                    break;

                case @"StackLeniency":
                    beatmap.StackLeniency = Parsing.ParseFloat(val);
                    break;

                case @"Mode":
                {
                    int mode = Parsing.ParseInt(val);
                    beatmap.BeatmapInfo.Ruleset = (mode == 0 && defaultLegacyRuleset != null ? defaultLegacyRuleset : RulesetStore?.GetRuleset(mode))
                                                  ?? throw new ArgumentException("Ruleset is not available locally.");
                    break;
                }

                case @"LetterboxInBreaks":
                    beatmap.LetterboxInBreaks = Parsing.ParseInt(val) == 1;
                    break;

                case @"SpecialStyle":
                    beatmap.SpecialStyle = Parsing.ParseInt(val) == 1;
                    break;

                case @"WidescreenStoryboard":
                    beatmap.WidescreenStoryboard = Parsing.ParseInt(val) == 1;
                    break;

                case @"EpilepsyWarning":
                    beatmap.EpilepsyWarning = Parsing.ParseInt(val) == 1;
                    break;

                case @"SamplesMatchPlaybackRate":
                    beatmap.SamplesMatchPlaybackRate = Parsing.ParseInt(val) == 1;
                    break;

                case @"Countdown":
                    beatmap.Countdown = val switch
                    {
                        "None" or "0" => CountdownType.None,
                        "Normal" or "1" => CountdownType.Normal,
                        "Half" or "2" => CountdownType.HalfSpeed,
                        "Double" or "3" => CountdownType.DoubleSpeed,
                        _ => Enum.TryParse(val, out CountdownType countdown) ? countdown : CountdownType.None
                    };
                    break;

                case @"CountdownOffset":
                    beatmap.CountdownOffset = Parsing.ParseInt(val);
                    break;
            }
        }

        private void handleEditor(ReadOnlySpan<char> line)
        {
            var (key, val) = SplitKeyVal(line);

            switch (key)
            {
                case @"Bookmarks":
                {
                    if (val.IsEmpty)
                    {
                        beatmap.Bookmarks = [];
                        break;
                    }

                    int count = 1;
                    for (int i = 0; i < val.Length; i++)
                    {
                        if (val[i] == ',')
                            count++;
                    }

                    int[] bookmarks = new int[count];
                    int idx = 0;
                    int start = 0;

                    for (int i = 0; i <= val.Length; i++)
                    {
                        if (i == val.Length || val[i] == ',')
                        {
                            var piece = val.Slice(start, i - start).Trim();
                            if (int.TryParse(piece, NumberStyles.Integer, CultureInfo.InvariantCulture, out int bookmarkVal))
                                bookmarks[idx++] = bookmarkVal;

                            start = i + 1;
                        }
                    }

                    if (idx != count)
                        Array.Resize(ref bookmarks, idx);

                    beatmap.Bookmarks = bookmarks;
                    break;
                }

                case @"VelocityPresets":
                {
                    if (val.IsEmpty)
                    {
                        beatmap.SliderVelocityPresets = [];
                        break;
                    }

                    int count = 1;
                    for (int i = 0; i < val.Length; i++)
                    {
                        if (val[i] == ',')
                            count++;
                    }

                    double[] presets = new double[count];
                    int idx = 0;
                    int start = 0;

                    for (int i = 0; i <= val.Length; i++)
                    {
                        if (i == val.Length || val[i] == ',')
                        {
                            var piece = val.Slice(start, i - start).Trim();
                            if (double.TryParse(piece, NumberStyles.Float, CultureInfo.InvariantCulture, out double presetVal))
                                presets[idx++] = presetVal;

                            start = i + 1;
                        }
                    }

                    if (idx != count)
                        Array.Resize(ref presets, idx);

                    beatmap.SliderVelocityPresets = presets;
                    break;
                }

                case @"DistanceSpacing":
                    beatmap.DistanceSpacing = Math.Max(0, Parsing.ParseDouble(val));
                    break;

                case @"BeatDivisor":
                    beatmap.BeatmapInfo.BeatDivisor = Math.Clamp(Parsing.ParseInt(val), BindableBeatDivisor.MINIMUM_DIVISOR, BindableBeatDivisor.MAXIMUM_DIVISOR);
                    break;

                case @"GridSize":
                    beatmap.GridSize = Parsing.ParseInt(val);
                    break;

                case @"GridType":
                    if (Enum.TryParse<PositionSnapGridType>(val, true, out var gridType))
                        beatmap.GridType = gridType;
                    break;

                case @"GridOffset":
                {
                    int commaIdx = val.IndexOf(',');
                    if (commaIdx >= 0 &&
                        float.TryParse(val[..commaIdx].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float ox) &&
                        float.TryParse(val[(commaIdx + 1)..].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float oy))
                    {
                        beatmap.GridOffset = new Vector2(ox, oy);
                    }
                    break;
                }

                case @"GridRotation":
                    if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float rot))
                        beatmap.GridRotation = rot;
                    break;

                case @"TimelineZoom":
                    beatmap.TimelineZoom = Math.Max(0, Parsing.ParseDouble(val));
                    break;
            }
        }

        private void handleMetadata(ReadOnlySpan<char> line)
        {
            var (key, val) = SplitKeyVal(line);

            var metadata = beatmap.BeatmapInfo.Metadata;

            switch (key)
            {
                case @"Title":
                    metadata.Title = !val.IsEmpty && val.SequenceEqual(metadata.TitleUnicode) ? metadata.TitleUnicode : val.ToString();
                    break;

                case @"TitleUnicode":
                    metadata.TitleUnicode = !val.IsEmpty && val.SequenceEqual(metadata.Title) ? metadata.Title : val.ToString();
                    break;

                case @"Artist":
                    metadata.Artist = !val.IsEmpty && val.SequenceEqual(metadata.ArtistUnicode) ? metadata.ArtistUnicode : val.ToString();
                    break;

                case @"ArtistUnicode":
                    metadata.ArtistUnicode = !val.IsEmpty && val.SequenceEqual(metadata.Artist) ? metadata.Artist : val.ToString();
                    break;

                case @"Creator":
                    metadata.Author.Username = val.ToString();
                    break;

                case @"Version":
                    beatmap.BeatmapInfo.DifficultyName = val.ToString();
                    break;

                case @"Source":
                    metadata.Source = val.ToString();
                    break;

                case @"Tags":
                    metadata.Tags = val.ToString();
                    break;

                case @"BeatmapID":
                    beatmap.BeatmapInfo.OnlineID = Parsing.ParseInt(val);
                    break;

                case @"BeatmapSetID":
                    beatmap.BeatmapInfo.BeatmapSet = new BeatmapSetInfo { OnlineID = Parsing.ParseInt(val) };
                    break;
            }
        }

        private void handleDifficulty(ReadOnlySpan<char> line)
        {
            var (key, val) = SplitKeyVal(line);

            var difficulty = beatmap.Difficulty;

            switch (key)
            {
                case @"HPDrainRate":
                    difficulty.DrainRate = Parsing.ParseFloat(val);
                    break;

                case @"CircleSize":
                    difficulty.CircleSize = Parsing.ParseFloat(val);
                    break;

                case @"OverallDifficulty":
                    difficulty.OverallDifficulty = Parsing.ParseFloat(val);
                    if (!hasApproachRate)
                        difficulty.ApproachRate = difficulty.OverallDifficulty;
                    break;

                case @"ApproachRate":
                    difficulty.ApproachRate = Parsing.ParseFloat(val);
                    hasApproachRate = true;
                    break;

                case @"SliderMultiplier":
                    difficulty.SliderMultiplier = Parsing.ParseDouble(val);
                    break;

                case @"SliderTickRate":
                    difficulty.SliderTickRate = Parsing.ParseDouble(val);
                    break;
            }
        }

        private void handleEvent(ReadOnlySpan<char> lineSpan)
        {
            Span<Range> split = stackalloc Range[8];
            int splitCount = lineSpan.Split(split, ',');
            if (splitCount == 0)
                return;

            ReadOnlySpan<char> firstToken = lineSpan[split[0]];
            LegacyEventType type;

            if (firstToken.Length == 1 && (uint)(firstToken[0] - '0') <= 6)
                type = (LegacyEventType)(firstToken[0] - '0');
            else if (!Enum.TryParse(firstToken, out type))
                return;

            switch (type)
            {
                case LegacyEventType.Sprite:
                    // Generally, the background is the first thing defined in a beatmap file.
                    // In some older beatmaps, it is not present and replaced by a storyboard-level background instead.
                    // Allow the first sprite (by file order) to act as the background in such cases.
                    if (splitCount > 3 && string.IsNullOrEmpty(beatmap.BeatmapInfo.Metadata.BackgroundFile))
                    {
                        beatmap.BeatmapInfo.Metadata.BackgroundFile = CleanFilename(lineSpan[split[3]]);
                    }

                    break;

                case LegacyEventType.Video:
                    if (splitCount > 2)
                    {
                        string filename = CleanFilename(lineSpan[split[2]]);

                        // Some very old beatmaps had incorrect type specifications for their backgrounds (ie. using 1 for VIDEO
                        // instead of 0 for BACKGROUND). To handle this gracefully, check the file extension against known supported
                        // video extensions and handle similar to a background if it doesn't match.
                        if (!SupportedExtensions.IsVideoExtension(Path.GetExtension(filename.AsSpan())))
                        {
                            beatmap.BeatmapInfo.Metadata.BackgroundFile = filename;
                        }
                    }

                    break;

                case LegacyEventType.Background:
                    if (splitCount > 2)
                        beatmap.BeatmapInfo.Metadata.BackgroundFile = CleanFilename(lineSpan[split[2]]);
                    break;

                case LegacyEventType.Break:
                    if (splitCount > 2)
                    {
                        double start = getOffsetTime(Parsing.ParseDouble(lineSpan[split[1]]));
                        double end = Math.Max(start, getOffsetTime(Parsing.ParseDouble(lineSpan[split[2]])));

                        beatmap.Breaks.Add(new BreakPeriod(start, end));
                    }
                    break;
            }
        }

        [SkipLocalsInit]
        private void handleTimingPoint(ReadOnlySpan<char> lineSpan)
        {
            Span<Range> split = stackalloc Range[10];
            int splitCount = lineSpan.Split(split, ',');

            double time = getOffsetTime(Parsing.ParseDouble(lineSpan[split[0]].Trim()));

            if (time != pendingControlPointsTime)
            {
                flushPendingPoints();
                pendingControlPointsTime = time;
            }

            // beatLength is allowed to be NaN to handle an edge case in which some beatmaps use NaN slider velocity to disable slider tick generation (see LegacyDifficultyControlPoint).
            double beatLength = Parsing.ParseDouble(lineSpan[split[1]].Trim(), allowNaN: true);

            // If beatLength is NaN, speedMultiplier should still be 1 because all comparisons against NaN are false.
            double speedMultiplier = beatLength < 0 ? 100.0 / -beatLength : 1;

            TimeSignature timeSignature = TimeSignature.SimpleQuadruple;
            if (splitCount >= 3)
            {
                ReadOnlySpan<char> sigSpan = lineSpan[split[2]];
                timeSignature = (!sigSpan.IsEmpty && sigSpan[0] == '0') ? TimeSignature.SimpleQuadruple : new TimeSignature(Parsing.ParseInt(sigSpan));
            }

            LegacySampleBank sampleSet = defaultSampleBank;
            if (splitCount >= 4)
                sampleSet = (LegacySampleBank)Parsing.ParseInt(lineSpan[split[3]]);

            int customSampleBank = 0;
            if (splitCount >= 5)
                customSampleBank = Parsing.ParseInt(lineSpan[split[4]]);

            int sampleVolume = defaultSampleVolume;
            if (splitCount >= 6)
                sampleVolume = Parsing.ParseInt(lineSpan[split[5]]);

            bool timingChange = true;
            if (splitCount >= 7)
            {
                ReadOnlySpan<char> tcSpan = lineSpan[split[6]];
                timingChange = !tcSpan.IsEmpty && tcSpan[0] == '1';
            }

            bool kiaiMode = false;
            bool omitFirstBarSignature = false;

            if (splitCount >= 8)
            {
                LegacyEffectFlags effectFlags = (LegacyEffectFlags)Parsing.ParseInt(lineSpan[split[7]]);
                kiaiMode = (effectFlags & LegacyEffectFlags.Kiai) != 0;
                omitFirstBarSignature = (effectFlags & LegacyEffectFlags.OmitFirstBarLine) != 0;
            }

            string stringSampleSet = sampleSet switch
            {
                LegacySampleBank.Soft => HitSampleInfo.BANK_SOFT,
                LegacySampleBank.Drum => HitSampleInfo.BANK_DRUM,
                _ => HitSampleInfo.BANK_NORMAL
            };

            if (timingChange)
            {
                if (double.IsNaN(beatLength))
                    throw new InvalidDataException("Beat length cannot be NaN in a timing control point");

                if (pendingTimingPoint == null)
                {
                    var controlPoint = CreateTimingControlPoint();
                    controlPoint.BeatLength = beatLength;
                    controlPoint.TimeSignature = timeSignature;
                    controlPoint.OmitFirstBarLine = omitFirstBarSignature;
                    pendingTimingPoint = controlPoint;
                }

                if (!pendingHasNonTimingDifficulty && pendingDifficultyPoint == null)
                {
                    var diffPoint = takeSpareDifficultyPoint();
                    diffPoint.GenerateTicks = !double.IsNaN(beatLength);
                    diffPoint.SliderVelocity = speedMultiplier;
                    pendingDifficultyPoint = diffPoint;
                }

                if (!pendingHasNonTimingEffect && pendingEffectPoint == null)
                {
                    int onlineRulesetID = beatmap.BeatmapInfo.Ruleset.OnlineID;
                    var effectPoint = takeSpareEffectPoint();
                    effectPoint.KiaiMode = kiaiMode;
                    effectPoint.ScrollSpeed = (onlineRulesetID == 1 || onlineRulesetID == 3) ? speedMultiplier : 1;

                    pendingEffectPoint = effectPoint;
                }

                if (!pendingHasNonTimingSample && pendingSamplePoint == null)
                {
                    var samplePoint = takeSpareSamplePoint();
                    samplePoint.SampleBank = stringSampleSet;
                    samplePoint.SampleVolume = sampleVolume;
                    samplePoint.CustomSampleBank = customSampleBank;
                    pendingSamplePoint = samplePoint;
                }
            }
            else
            {
                pendingDifficultyPoint ??= takeSpareDifficultyPoint();

                pendingDifficultyPoint.GenerateTicks = !double.IsNaN(beatLength);
                pendingDifficultyPoint.SliderVelocity = speedMultiplier;
                pendingHasNonTimingDifficulty = true;

                int onlineRulesetID = beatmap.BeatmapInfo.Ruleset.OnlineID;
                pendingEffectPoint ??= takeSpareEffectPoint();

                pendingEffectPoint.KiaiMode = kiaiMode;
                pendingEffectPoint.ScrollSpeed = (onlineRulesetID == 1 || onlineRulesetID == 3) ? speedMultiplier : 1;
                pendingHasNonTimingEffect = true;

                pendingSamplePoint ??= takeSpareSamplePoint();

                pendingSamplePoint.SampleBank = stringSampleSet;
                pendingSamplePoint.SampleVolume = sampleVolume;
                pendingSamplePoint.CustomSampleBank = customSampleBank;
                pendingHasNonTimingSample = true;
            }
        }

        private TimingControlPoint? pendingTimingPoint;
        private DifficultyControlPoint? pendingDifficultyPoint;
        private EffectControlPoint? pendingEffectPoint;
        private LegacySampleControlPoint? pendingSamplePoint;
        private DifficultyControlPoint? spareDifficultyPoint;
        private EffectControlPoint? spareEffectPoint;
        private LegacySampleControlPoint? spareSamplePoint;
        private bool pendingHasNonTimingDifficulty;
        private bool pendingHasNonTimingEffect;
        private bool pendingHasNonTimingSample;
        private double pendingControlPointsTime = double.NaN;
        private bool hasApproachRate;

        private DifficultyControlPoint takeSpareDifficultyPoint()
        {
            var point = spareDifficultyPoint;
            if (point != null)
            {
                spareDifficultyPoint = null;
                return point;
            }

            return new DifficultyControlPoint();
        }

        private EffectControlPoint takeSpareEffectPoint()
        {
            var point = spareEffectPoint;
            if (point != null)
            {
                spareEffectPoint = null;
                return point;
            }

            return new EffectControlPoint();
        }

        private LegacySampleControlPoint takeSpareSamplePoint()
        {
            var point = spareSamplePoint;
            if (point != null)
            {
                spareSamplePoint = null;
                return point;
            }

            return new LegacySampleControlPoint();
        }

        private void flushPendingPoints()
        {
            ControlPointGroup? group = null;
            bool isNewGroup = false;
            var controlPointInfo = beatmap.ControlPointInfo;

            if (pendingTimingPoint != null)
            {
                controlPointInfo.TryAddToGroup(pendingControlPointsTime, pendingTimingPoint, ref group, ref isNewGroup);
                pendingTimingPoint = null;
            }

            if (pendingDifficultyPoint != null)
            {
                if (!controlPointInfo.TryAddToGroup(pendingControlPointsTime, pendingDifficultyPoint, ref group, ref isNewGroup))
                    spareDifficultyPoint = pendingDifficultyPoint;

                pendingDifficultyPoint = null;
                pendingHasNonTimingDifficulty = false;
            }

            if (pendingEffectPoint != null)
            {
                if (!controlPointInfo.TryAddToGroup(pendingControlPointsTime, pendingEffectPoint, ref group, ref isNewGroup))
                    spareEffectPoint = pendingEffectPoint;

                pendingEffectPoint = null;
                pendingHasNonTimingEffect = false;
            }

            if (pendingSamplePoint != null)
            {
                if (!controlPointInfo.TryAddToGroup(pendingControlPointsTime, pendingSamplePoint, ref group, ref isNewGroup))
                {
                    pendingSamplePoint.ResetAppliedCache();
                    spareSamplePoint = pendingSamplePoint;
                }

                pendingSamplePoint = null;
                pendingHasNonTimingSample = false;
            }
        }

        private void handleHitObject(ReadOnlySpan<char> line)
        {
            if (DecodeForImport)
            {
                countHitObjectForImport(line);
                return;
            }

            var obj = parser.Parse(line)!;
            beatmap.HitObjects.Add(obj);
        }

        private void countHitObjectForImport(ReadOnlySpan<char> text)
        {
            Span<Range> split = stackalloc Range[16];
            int splitCount = text.Split(split, ',');

            Parsing.ParseFloat(text[split[0]], Parsing.MAX_COORDINATE_VALUE);
            Parsing.ParseFloat(text[split[1]], Parsing.MAX_COORDINATE_VALUE);
            Parsing.ParseDouble(text[split[2]]);

            LegacyHitObjectType type = (LegacyHitObjectType)Parsing.ParseInt(text[split[3]]);
            type &= ~LegacyHitObjectType.ComboOffset;
            type &= ~LegacyHitObjectType.NewCombo;

            Parsing.ParseInt(text[split[4]]);

            bool hasDuration;

            if ((type & LegacyHitObjectType.Circle) != 0)
            {
                hasDuration = false;
            }
            else if ((type & LegacyHitObjectType.Slider) != 0)
            {
                int repeatCount = Parsing.ParseInt(text[split[6]]);
                if (repeatCount > 9000)
                    throw new FormatException(@"Repeat count is way too high");

                hasDuration = true;
            }
            else if ((type & LegacyHitObjectType.Spinner) != 0)
            {
                Parsing.ParseDouble(text[split[5]]);
                hasDuration = true;
            }
            else if ((type & LegacyHitObjectType.Hold) != 0)
            {
                hasDuration = true;
            }
            else
            {
                throw new InvalidDataException($"Unknown hit object type: {text[split[3]].ToString()}");
            }

            DecodedTotalObjectCount++;
            if (hasDuration)
                DecodedEndTimeObjectCount++;
        }

        private int getOffsetTime(int time) => time + (ApplyOffsets ? offset : 0);

        private double getOffsetTime() => ApplyOffsets ? offset : 0;

        private double getOffsetTime(double time) => time + (ApplyOffsets ? offset : 0);

        protected virtual TimingControlPoint CreateTimingControlPoint() => new TimingControlPoint();
    }
}
