// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using osu.Game.Audio;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Skinning;
using osu.Game.Storyboards;
using osuTK;

namespace osu.Game.Beatmaps.Formats
{
    public class LegacyBeatmapEncoder
    {
        public const int FIRST_LAZER_VERSION = 128;

        private readonly IBeatmap beatmap;
        private readonly ISkin? skin;
        private readonly LegacyStoryboardEncoder? storyboardEncoder;

        private readonly int onlineRulesetID;

        /// <summary>
        /// Creates a new <see cref="LegacyBeatmapEncoder"/>.
        /// </summary>
        /// <param name="beatmap">The beatmap to encode.</param>
        public LegacyBeatmapEncoder(IBeatmap beatmap)
            : this(beatmap, null, null)
        {
        }

        /// <summary>
        /// Creates a new <see cref="LegacyBeatmapEncoder"/>.
        /// </summary>
        /// <param name="beatmap">The beatmap to encode.</param>
        /// <param name="skin">The beatmap's skin, used for encoding combo colours.</param>
        /// <param name="storyboard">
        /// The combined storyboard, loaded from both the <c>.osu</c> and the <c>.osz</c>.
        /// Only elements from the <c>.osu</c> (marked via <see cref="StoryboardElementSource.Beatmap"/>) will be encoded to the beatmap.
        /// </param>
        public LegacyBeatmapEncoder(IBeatmap beatmap, ISkin? skin, Storyboard? storyboard)
        {
            this.beatmap = beatmap;
            this.skin = skin;

            if (storyboard != null)
                storyboardEncoder = new LegacyStoryboardEncoder(storyboard);

            onlineRulesetID = beatmap.BeatmapInfo.Ruleset.OnlineID;

            if (onlineRulesetID < 0 || onlineRulesetID > 3)
                throw new ArgumentException("Only beatmaps in the osu, taiko, catch, or mania rulesets can be encoded to the legacy beatmap format.", nameof(beatmap));
        }

        public void Encode(TextWriter writer)
        {
            writer.WriteLine("osu file format v" + FIRST_LAZER_VERSION);

            writer.WriteLine();
            handleGeneral(writer);

            writer.WriteLine();
            handleEditor(writer);

            writer.WriteLine();
            handleMetadata(writer);

            writer.WriteLine();
            handleDifficulty(writer);

            writer.WriteLine();
            handleEvents(writer);

            writer.WriteLine();
            handleControlPoints(writer);

            writer.WriteLine();
            handleColours(writer);

            writer.WriteLine();
            handleHitObjects(writer);
        }

        private void handleGeneral(TextWriter writer)
        {
            writer.WriteLine("[General]");

            if (!string.IsNullOrEmpty(beatmap.Metadata.AudioFile))
            {
                writer.Write("AudioFilename: ");
                writer.WriteLine(Path.GetFileName(beatmap.Metadata.AudioFile));
            }

            writer.Write("AudioLeadIn: ");
            writeDouble(writer, beatmap.AudioLeadIn);
            writer.WriteLine();

            writer.Write("PreviewTime: ");
            writeInt(writer, beatmap.Metadata.PreviewTime);
            writer.WriteLine();

            writer.Write("Countdown: ");
            writeInt(writer, (int)beatmap.Countdown);
            writer.WriteLine();

            writer.Write("SampleSet: ");
            var legacyControlPointInfo = beatmap.ControlPointInfo as LegacyControlPointInfo;
            SampleControlPoint initialSamplePoint = legacyControlPointInfo != null && legacyControlPointInfo.SamplePoints.Count > 0
                ? legacyControlPointInfo.SamplePoints[0]
                : SampleControlPoint.DEFAULT;

            switch (toLegacySampleBank(initialSamplePoint.SampleBank))
            {
                case LegacySampleBank.Normal:
                    writer.WriteLine("Normal");
                    break;

                case LegacySampleBank.Soft:
                    writer.WriteLine("Soft");
                    break;

                case LegacySampleBank.Drum:
                    writer.WriteLine("Drum");
                    break;

                default:
                    writer.WriteLine("None");
                    break;
            }

            writer.Write("StackLeniency: ");
            writeFloat(writer, beatmap.StackLeniency);
            writer.WriteLine();

            writer.Write("Mode: ");
            writeInt(writer, onlineRulesetID);
            writer.WriteLine();

            writer.WriteLine(beatmap.LetterboxInBreaks ? "LetterboxInBreaks: 1" : "LetterboxInBreaks: 0");

            if (beatmap.EpilepsyWarning)
                writer.WriteLine("EpilepsyWarning: 1");

            if (beatmap.CountdownOffset > 0)
            {
                writer.Write("CountdownOffset: ");
                writeInt(writer, beatmap.CountdownOffset);
                writer.WriteLine();
            }

            if (onlineRulesetID == 3)
                writer.WriteLine(beatmap.SpecialStyle ? "SpecialStyle: 1" : "SpecialStyle: 0");

            if (storyboardEncoder != null)
                storyboardEncoder.EncodeGeneralToBeatmap(writer);
            else
                writer.WriteLine(beatmap.WidescreenStoryboard ? "WidescreenStoryboard: 1" : "WidescreenStoryboard: 0");

            if (beatmap.SamplesMatchPlaybackRate)
                writer.WriteLine("SamplesMatchPlaybackRate: 1");
        }

        private void handleEditor(TextWriter writer)
        {
            writer.WriteLine("[Editor]");

            if (beatmap.Bookmarks != null && beatmap.Bookmarks.Length > 0)
            {
                writer.Write("Bookmarks: ");
                for (int i = 0; i < beatmap.Bookmarks.Length; i++)
                {
                    if (i > 0)
                        writer.Write(',');
                    writeInt(writer, beatmap.Bookmarks[i]);
                }
                writer.WriteLine();
            }

            writer.Write("DistanceSpacing: ");
            writeDouble(writer, beatmap.DistanceSpacing);
            writer.WriteLine();

            writer.Write("BeatDivisor: ");
            writeInt(writer, beatmap.BeatmapInfo.BeatDivisor);
            writer.WriteLine();

            writer.Write("GridSize: ");
            writeInt(writer, beatmap.GridSize);
            writer.WriteLine();

            if (beatmap.GridType != PositionSnapGridType.Square)
            {
                writer.Write("GridType: ");
                writer.WriteLine(beatmap.GridType.ToString());
            }

            if (beatmap.GridOffset != Vector2.Zero)
            {
                writer.Write("GridOffset: ");
                writeFloat(writer, beatmap.GridOffset.X, ',');
                writeFloat(writer, beatmap.GridOffset.Y);
                writer.WriteLine();
            }

            if (beatmap.GridRotation != 0)
            {
                writer.Write("GridRotation: ");
                writeFloat(writer, beatmap.GridRotation);
                writer.WriteLine();
            }

            writer.Write("TimelineZoom: ");
            writeDouble(writer, beatmap.TimelineZoom);
            writer.WriteLine();

            writer.Write("VelocityPresets: ");
            if (beatmap.SliderVelocityPresets != null)
            {
                for (int i = 0; i < beatmap.SliderVelocityPresets.Length; i++)
                {
                    if (i > 0)
                        writer.Write(',');
                    writeDouble(writer, beatmap.SliderVelocityPresets[i]);
                }
            }
            writer.WriteLine();
        }

        private void handleMetadata(TextWriter writer)
        {
            writer.WriteLine("[Metadata]");

            writer.Write("Title: ");
            writer.WriteLine(beatmap.Metadata.Title);
            if (!string.IsNullOrEmpty(beatmap.Metadata.TitleUnicode))
            {
                writer.Write("TitleUnicode: ");
                writer.WriteLine(beatmap.Metadata.TitleUnicode);
            }

            writer.Write("Artist: ");
            writer.WriteLine(beatmap.Metadata.Artist);
            if (!string.IsNullOrEmpty(beatmap.Metadata.ArtistUnicode))
            {
                writer.Write("ArtistUnicode: ");
                writer.WriteLine(beatmap.Metadata.ArtistUnicode);
            }

            writer.Write("Creator: ");
            writer.WriteLine(beatmap.Metadata.Author.Username);

            writer.Write("Version: ");
            writer.WriteLine(beatmap.BeatmapInfo.DifficultyName);

            if (!string.IsNullOrEmpty(beatmap.Metadata.Source))
            {
                writer.Write("Source: ");
                writer.WriteLine(beatmap.Metadata.Source);
            }

            if (!string.IsNullOrEmpty(beatmap.Metadata.Tags))
            {
                writer.Write("Tags: ");
                writer.WriteLine(beatmap.Metadata.Tags);
            }

            if (beatmap.BeatmapInfo.OnlineID > 0)
            {
                writer.Write("BeatmapID: ");
                writeInt(writer, beatmap.BeatmapInfo.OnlineID);
                writer.WriteLine();
            }

            if (beatmap.BeatmapInfo.BeatmapSet?.OnlineID > 0)
            {
                writer.Write("BeatmapSetID: ");
                writeInt(writer, beatmap.BeatmapInfo.BeatmapSet.OnlineID);
                writer.WriteLine();
            }
        }

        private void handleDifficulty(TextWriter writer)
        {
            writer.WriteLine("[Difficulty]");

            writer.Write("HPDrainRate: ");
            writeFloat(writer, beatmap.Difficulty.DrainRate);
            writer.WriteLine();

            writer.Write("CircleSize: ");
            writeFloat(writer, beatmap.Difficulty.CircleSize);
            writer.WriteLine();

            writer.Write("OverallDifficulty: ");
            writeFloat(writer, beatmap.Difficulty.OverallDifficulty);
            writer.WriteLine();

            writer.Write("ApproachRate: ");
            writeFloat(writer, beatmap.Difficulty.ApproachRate);
            writer.WriteLine();

            writer.Write("SliderMultiplier: ");
            writeDouble(writer, beatmap.Difficulty.SliderMultiplier);
            writer.WriteLine();

            writer.Write("SliderTickRate: ");
            writeDouble(writer, beatmap.Difficulty.SliderTickRate);
            writer.WriteLine();
        }

        private void handleEvents(TextWriter writer)
        {
            writer.WriteLine("[Events]");

            if (storyboardEncoder != null)
            {
                storyboardEncoder.EncodeEventsToBeatmap(writer);
            }
            else
            {
                if (!string.IsNullOrEmpty(beatmap.BeatmapInfo.Metadata.BackgroundFile))
                {
                    writer.Write("0,0,\"");
                    writer.Write(beatmap.BeatmapInfo.Metadata.BackgroundFile);
                    writer.WriteLine("\",0,0");
                }
            }

            writer.WriteLine("// Break Periods");
            foreach (var b in beatmap.Breaks)
            {
                writer.Write("2,");
                writeDouble(writer, sanitizeTime(b.StartTime), ',');
                writeDouble(writer, sanitizeTime(b.EndTime));
                writer.WriteLine();
            }
        }

        private void handleControlPoints(TextWriter writer)
        {
            var legacyControlPoints = new LegacyControlPointInfo();
            var controlPointGroups = beatmap.ControlPointInfo.Groups;
            for (int i = 0; i < controlPointGroups.Count; i++)
            {
                var cps = controlPointGroups[i].ControlPoints;
                for (int j = 0; j < cps.Count; j++)
                {
                    var point = cps[j];
                    legacyControlPoints.Add(sanitizeTime(point.Time), point.DeepClone());
                }
            }

            writer.WriteLine("[TimingPoints]");

            LegacyBeatmapDecoder.LegacySampleControlPoint? lastRelevantSamplePoint = null;
            DifficultyControlPoint? lastRelevantDifficultyPoint = null;

            // In osu!taiko and osu!mania, a scroll speed is stored as "slider velocity" in legacy formats.
            // In that case, a scrolling speed change is a global effect and per-hit object difficulty control points are ignored.
            bool scrollSpeedEncodedAsSliderVelocity = onlineRulesetID == 1 || onlineRulesetID == 3;

            // iterate over hitobjects and pull out all required sample and difficulty changes
            extractDifficultyControlPoints(beatmap.HitObjects);
            extractSampleControlPoints(beatmap.HitObjects);

            if (scrollSpeedEncodedAsSliderVelocity)
            {
                foreach (var point in legacyControlPoints.EffectPoints)
                {
                    legacyControlPoints.Add(point.Time, new DifficultyControlPoint
                    {
                        SliderVelocityBindable =
                        {
                            MinValue = point.ScrollSpeedBindable.MinValue,
                            MaxValue = point.ScrollSpeedBindable.MaxValue,
                            Value = point.ScrollSpeedBindable.Value,
                        }
                    });
                }
            }

            LegacyControlPointProperties lastControlPointProperties = new LegacyControlPointProperties();

            foreach (var group in legacyControlPoints.Groups)
            {
                TimingControlPoint? groupTimingPoint = null;
                for (int i = 0; i < group.ControlPoints.Count; i++)
                {
                    if (group.ControlPoints[i] is TimingControlPoint tcp)
                    {
                        groupTimingPoint = tcp;
                        break;
                    }
                }

                var controlPointProperties = getLegacyControlPointProperties(group);

                // If the group contains a timing control point, it needs to be output separately.
                if (groupTimingPoint != null)
                {
                    writeDouble(writer, sanitizeTime(groupTimingPoint.Time), ',');
                    writeDouble(writer, groupTimingPoint.BeatLength, ',');

                    // `LegacyControlPointProperties` is a struct, thus it has by-value semantics,
                    // thus assigning `controlPointProperties` to a local creates a copy.
                    var timingPointProperties = controlPointProperties;

                    // Slider velocity cannot be encoded in a timing point,
                    // as the legacy format writes it out as "negative beat length".
                    // Setting it to the default value of 1 ensures that any non-default slider velocity
                    // will not be subject to the `IsRedundant()` guard lower down and thus still be output correctly.
                    timingPointProperties.SliderVelocity = 1;

                    // Kiai flag cannot be specified on the first timing point in the beatmap:
                    // https://github.com/peppy/osu-stable-reference/blob/0b8b19af621dbb282773c22b36cc0453942b98d8/osu!/GameModes/Edit/Forms/TimingEntry.cs#L492-L495
                    // That fact is also codified in the ranking criteria (https://osu.ppy.sh/wiki/en/Ranking_criteria#rules.2).
                    // This is doing a thing slightly different from that in two major aspects:
                    // - It applies to only groups with timing points, not to any control point groups.
                    // - It applies to all groups with timing points that specify kiai time, not only the first one.
                    // However, the two above conditions are acceptable, because:
                    // - The ranking criteria also specifies that an inherited timing point cannot precede an uninherited timing point.
                    //   Thus, the case of "first timing point group of beatmap does not have timing point" is fundamentally unsound,
                    //   and guarded against via other measures such as preventing placement of objects before the first timing point.
                    //   Therefore, checking only groups with timing points is sufficient.
                    // - It's fine to enforce this for all uninherited timing points because an inherited point will be emitted below if necessary for kiai anyway.
                    //   At worst doing so will result in some extra inherited points being output.
                    timingPointProperties.EffectFlags &= ~LegacyEffectFlags.Kiai;

                    outputControlPointAt(timingPointProperties, true);
                    lastControlPointProperties = timingPointProperties;
                }

                if (controlPointProperties.IsRedundant(lastControlPointProperties))
                    continue;

                // Output any remaining effects as secondary non-timing control point.
                writeDouble(writer, sanitizeTime(group.Time), ',');
                writeDouble(writer, -100 / controlPointProperties.SliderVelocity, ',');
                outputControlPointAt(controlPointProperties, false);
                lastControlPointProperties = controlPointProperties;
            }

            LegacyControlPointProperties getLegacyControlPointProperties(ControlPointGroup group)
            {
                var timingPoint = legacyControlPoints.TimingPointAt(group.Time);
                var difficultyPoint = legacyControlPoints.DifficultyPointAt(group.Time);
                var samplePoint = legacyControlPoints.SamplePointAt(group.Time);
                var effectPoint = legacyControlPoints.EffectPointAt(group.Time);

                // Legacy sample control point retains custom sample bank if available
                int customSampleBank = samplePoint is LegacyBeatmapDecoder.LegacySampleControlPoint legacySamplePoint ? legacySamplePoint.CustomSampleBank : 0;

                // Convert effect flags to the legacy format
                LegacyEffectFlags effectFlags = LegacyEffectFlags.None;
                if (effectPoint.KiaiMode)
                    effectFlags |= LegacyEffectFlags.Kiai;
                if (timingPoint.OmitFirstBarLine)
                    effectFlags |= LegacyEffectFlags.OmitFirstBarLine;

                return new LegacyControlPointProperties
                {
                    SliderVelocity = difficultyPoint.SliderVelocity,
                    TimingSignature = timingPoint.TimeSignature.Numerator,
                    SampleBank = toLegacySampleBank(samplePoint.SampleBank) is LegacySampleBank bank && bank > 0 ? (int)bank : lastControlPointProperties.SampleBank,
                    // Inherit the previous custom sample bank if the current custom sample bank is not set
                    CustomSampleBank = customSampleBank >= 0 ? customSampleBank : lastControlPointProperties.CustomSampleBank,
                    SampleVolume = samplePoint.SampleVolume,
                    EffectFlags = effectFlags
                };
            }

            void outputControlPointAt(LegacyControlPointProperties controlPoint, bool isTimingPoint)
            {
                writeInt(writer, controlPoint.TimingSignature, ',');
                writeInt(writer, controlPoint.SampleBank, ',');
                writeInt(writer, controlPoint.CustomSampleBank, ',');
                writeInt(writer, controlPoint.SampleVolume, ',');
                writer.Write(isTimingPoint ? "1," : "0,");
                writeInt(writer, (int)controlPoint.EffectFlags);
                writer.WriteLine();
            }

            void collectDifficultyControlPoints(IReadOnlyList<HitObject> hitObjects, List<DifficultyPointCandidate> list)
            {
                for (int i = 0; i < hitObjects.Count; i++)
                {
                    var hitObject = hitObjects[i];
                    if (hitObject is IHasSliderVelocity hasSliderVelocity)
                        list.Add(new DifficultyPointCandidate(sanitizeTime(hitObject.StartTime), hasSliderVelocity.SliderVelocityMultiplier, list.Count));
                }
            }

            void extractDifficultyControlPoints(IReadOnlyList<HitObject> hitObjects)
            {
                if (scrollSpeedEncodedAsSliderVelocity)
                    return;

                var difficultyPoints = new List<DifficultyPointCandidate>();
                collectDifficultyControlPoints(hitObjects, difficultyPoints);

                difficultyPoints.Sort(static (a, b) =>
                {
                    int cmp = a.Time.CompareTo(b.Time);
                    return cmp != 0 ? cmp : a.Index.CompareTo(b.Index);
                });

                for (int i = 0; i < difficultyPoints.Count; i++)
                {
                    var candidate = difficultyPoints[i];
                    if (lastRelevantDifficultyPoint != null
                        && lastRelevantDifficultyPoint.GenerateTicks
                        && lastRelevantDifficultyPoint.SliderVelocity == candidate.SliderVelocity)
                    {
                        continue;
                    }

                    var hDifficultyPoint = new DifficultyControlPoint { Time = candidate.Time, SliderVelocity = candidate.SliderVelocity };
                    legacyControlPoints.Add(hDifficultyPoint.Time, hDifficultyPoint);
                    lastRelevantDifficultyPoint = hDifficultyPoint;
                }
            }

            void collectSampleControlPoints(IReadOnlyList<HitObject> hitObjects, List<SamplePointCandidate> targetList)
            {
                for (int idx = 0; idx < hitObjects.Count; idx++)
                {
                    var hitObject = hitObjects[idx];
                    if (hitObject is IHasRepeats hasNodeSamples)
                    {
                        double spanDuration = hasNodeSamples.Duration / hasNodeSamples.SpanCount();

                        for (int i = 0; i < hasNodeSamples.NodeSamples.Count; ++i)
                        {
                            double nodeTime = sanitizeTime(hitObject.StartTime + i * spanDuration);

                            if (hasNodeSamples.NodeSamples[i].Count > 0)
                                targetList.Add(createSamplePointCandidateFor(nodeTime, hasNodeSamples.NodeSamples[i], targetList.Count));

                            if (spanDuration > LegacyBeatmapDecoder.CONTROL_POINT_LENIENCY + 1 && hitObject.Samples.Count > 0 && i < hasNodeSamples.NodeSamples.Count - 1)
                                targetList.Add(createSamplePointCandidateFor(nodeTime + LegacyBeatmapDecoder.CONTROL_POINT_LENIENCY + 1, hitObject.Samples, targetList.Count));
                        }
                    }
                    else if (hitObject.Samples.Count > 0)
                    {
                        targetList.Add(createSamplePointCandidateFor(sanitizeTime(hitObject.GetEndTime()), hitObject.Samples, targetList.Count));
                    }

                    if (hitObject.NestedHitObjects.Count > 0)
                        collectSampleControlPoints(hitObject.NestedHitObjects, targetList);
                }
            }

            SamplePointCandidate createSamplePointCandidateFor(double time, IList<HitSampleInfo> samples, int index)
            {
                int volume = int.MinValue;
                string? normalBank = null;
                string? firstBank = null;
                int customIndex = int.MinValue;

                for (int i = 0; i < samples.Count; i++)
                {
                    HitSampleInfo s = samples[i];
                    if (s.Volume > volume)
                        volume = s.Volume;

                    firstBank ??= s.Bank;

                    if (normalBank == null && s.Name == HitSampleInfo.HIT_NORMAL)
                        normalBank = s.Bank;

                    int sCustomIndex;
                    switch (s)
                    {
                        case ConvertHitObjectParser.LegacyHitSampleInfo legacy:
                            sCustomIndex = legacy.CustomSampleBank;
                            break;

                        default:
                            if (int.TryParse(s.Suffix, out int customIdx))
                                sCustomIndex = customIdx;
                            else
                                sCustomIndex = s.UseBeatmapSamples ? 1 : -1;
                            break;
                    }

                    if (sCustomIndex > customIndex)
                        customIndex = sCustomIndex;
                }

                string bank = normalBank ?? firstBank ?? string.Empty;

                return new SamplePointCandidate(time, volume, bank, customIndex, index);
            }

            void extractSampleControlPoints(IReadOnlyList<HitObject> hitObjects)
            {
                var samplePoints = new List<SamplePointCandidate>();
                collectSampleControlPoints(hitObjects, samplePoints);

                samplePoints.Sort(static (a, b) =>
                {
                    int cmp = a.Time.CompareTo(b.Time);
                    return cmp != 0 ? cmp : a.Index.CompareTo(b.Index);
                });

                for (int i = 0; i < samplePoints.Count; i++)
                {
                    var candidate = samplePoints[i];
                    if (lastRelevantSamplePoint != null
                        && lastRelevantSamplePoint.SampleVolume == candidate.Volume
                        && string.Equals(lastRelevantSamplePoint.SampleBank, candidate.Bank, StringComparison.Ordinal)
                        && lastRelevantSamplePoint.CustomSampleBank == candidate.CustomSampleBank)
                    {
                        continue;
                    }

                    var hSamplePoint = new LegacyBeatmapDecoder.LegacySampleControlPoint
                    {
                        Time = candidate.Time,
                        SampleVolume = candidate.Volume,
                        SampleBank = candidate.Bank,
                        CustomSampleBank = candidate.CustomSampleBank
                    };
                    legacyControlPoints.Add(hSamplePoint.Time, hSamplePoint);
                    lastRelevantSamplePoint = hSamplePoint;
                }
            }
        }

        private void handleColours(TextWriter writer)
        {
            writer.WriteLine(@"[Colours]");

            var comboColours = (skin as IHasComboColours)?.ComboColours;

            if (comboColours != null)
            {
                for (int i = 0; i < Math.Min(comboColours.Count, LegacyBeatmapDecoder.MAX_COMBO_COLOUR_COUNT); i++)
                {
                    var comboColour = comboColours[i];

                    writer.Write("Combo");
                    writeInt(writer, 1 + i);
                    writer.Write(": ");
                    writeInt(writer, (byte)(comboColour.R * byte.MaxValue), ',');
                    writeInt(writer, (byte)(comboColour.G * byte.MaxValue), ',');
                    writeInt(writer, (byte)(comboColour.B * byte.MaxValue), ',');
                    writeInt(writer, (byte)(comboColour.A * byte.MaxValue));
                    writer.WriteLine();
                }
            }

            var customColours = (skin as IHasCustomColours)?.CustomColours;

            if (customColours != null)
            {
                foreach ((string key, var colour) in customColours)
                {
                    writer.Write(key);
                    writer.Write(": ");
                    writeInt(writer, (byte)(colour.R * byte.MaxValue), ',');
                    writeInt(writer, (byte)(colour.G * byte.MaxValue), ',');
                    writeInt(writer, (byte)(colour.B * byte.MaxValue), ',');
                    writeInt(writer, (byte)(colour.A * byte.MaxValue));
                    writer.WriteLine();
                }
            }
        }

        private void handleHitObjects(TextWriter writer)
        {
            writer.WriteLine("[HitObjects]");

            var hitObjects = beatmap.HitObjects;
            if (hitObjects == null || hitObjects.Count == 0)
                return;

            for (int i = 0; i < hitObjects.Count; i++)
                handleHitObject(writer, hitObjects[i]);
        }

        private void handleHitObject(TextWriter writer, HitObject hitObject)
        {
            Vector2 position = new Vector2(256, 192);

            switch (onlineRulesetID)
            {
                case 0:
                case 2:
                    position = ((IHasPosition)hitObject).Position;
                    break;

                case 3:
                    int totalColumns = (int)Math.Max(1, beatmap.Difficulty.CircleSize);
                    // compare: https://github.com/peppy/osu-stable-reference/blob/c34a74fb61c17c5667486a12548485d1f03baa2e/osu!/GameModes/Play/Rulesets/Mania/Stage/StageMania_Calculations.cs#L159
                    position.X = (int)Math.Floor((((IHasXPosition)hitObject).X + 0.5f) * (512f / totalColumns));
                    break;
            }

            writeFloat(writer, position.X, ',');
            writeFloat(writer, position.Y, ',');
            writeDouble(writer, sanitizeTime(hitObject.StartTime), ',');
            writeInt(writer, (int)getObjectType(hitObject), ',');
            writeInt(writer, (int)toLegacyHitSoundType(hitObject.Samples), ',');

            if (hitObject is IHasPath path)
            {
                addPathData(writer, path, position);
                writeSampleBank(writer, hitObject.Samples);
            }
            else
            {
                if (hitObject is IHasDuration)
                    addEndTimeData(writer, hitObject);

                writeSampleBank(writer, hitObject.Samples);
            }

            writer.WriteLine();
        }

        private LegacyHitObjectType getObjectType(HitObject hitObject)
        {
            LegacyHitObjectType type = 0;

            if (hitObject is IHasCombo combo)
            {
                type = (LegacyHitObjectType)(combo.ComboOffset << 4);

                if (combo.NewCombo)
                    type |= LegacyHitObjectType.NewCombo;
            }

            switch (hitObject)
            {
                case IHasPath:
                    type |= LegacyHitObjectType.Slider;
                    break;

                case IHasDuration:
                    if (onlineRulesetID == 3)
                        type |= LegacyHitObjectType.Hold;
                    else
                        type |= LegacyHitObjectType.Spinner;
                    break;

                default:
                    type |= LegacyHitObjectType.Circle;
                    break;
            }

            return type;
        }

        private void addPathData(TextWriter writer, IHasPath pathData, Vector2 position)
        {
            var controlPoints = pathData.Path.ControlPoints;

            for (int i = 0; i < controlPoints.Count; i++)
            {
                PathControlPoint point = controlPoints[i];

                // Note that lazer's encoding format supports specifying multiple curve types for a slider path, which is not supported by stable.
                // Backwards compatibility with stable is handled by `LegacyBeatmapExporter` and `BezierConverter.ConvertToModernBezier()`.
                if (point.Type != null)
                {
                    switch (point.Type.Value.Type)
                    {
                        case SplineType.BSpline:
                            if (point.Type.Value.Degree > 0)
                            {
                                writer.Write('B');
                                writeInt(writer, point.Type.Value.Degree.Value, '|');
                            }
                            else
                            {
                                writer.Write("B|");
                            }
                            break;

                        case SplineType.Catmull:
                            writer.Write("C|");
                            break;

                        case SplineType.PerfectCurve:
                            writer.Write("P|");
                            break;

                        case SplineType.Linear:
                            writer.Write("L|");
                            break;
                    }
                }

                if (i != 0)
                {
                    writeFloat(writer, position.X + point.Position.X, ':');
                    writeFloat(writer, position.Y + point.Position.Y, i != controlPoints.Count - 1 ? '|' : ',');
                }
            }

            if (controlPoints.Count <= 1)
            {
                writeFloat(writer, position.X, ':');
                writeFloat(writer, position.Y, ',');
            }

            var curveData = pathData as IHasPathWithRepeats;

            writeInt(writer, (curveData?.RepeatCount ?? 0) + 1, ',');
            writeDouble(writer, pathData.Path.ExpectedDistance.Value ?? pathData.Path.Distance, ',');

            if (curveData != null)
            {
                int spanCount = curveData.SpanCount();
                for (int i = 0; i < spanCount + 1; i++)
                {
                    writeInt(writer, i < curveData.NodeSamples.Count ? (int)toLegacyHitSoundType(curveData.NodeSamples[i]) : 0, i != spanCount ? '|' : ',');
                }

                for (int i = 0; i < spanCount + 1; i++)
                {
                    if (i < curveData.NodeSamples.Count)
                        writeSampleBank(writer, curveData.NodeSamples[i], true);
                    else
                        writer.Write("0:0");

                    writer.Write(i != spanCount ? '|' : ',');
                }
            }
        }

        private void addEndTimeData(TextWriter writer, HitObject hitObject)
        {
            var endTimeData = (IHasDuration)hitObject;
            var type = getObjectType(hitObject);

            char suffix = (type & LegacyHitObjectType.Hold) != 0 ? ':' : ',';
            writeDouble(writer, sanitizeTime(endTimeData.EndTime), suffix);
        }

        private void writeSampleBank(TextWriter writer, IList<HitSampleInfo> samples, bool banksOnly = false)
        {
            string? normalBankName = null;
            string? addBankName = null;
            HitSampleInfo? firstNamedSample = null;
            ConvertHitObjectParser.FileHitSampleInfo? fileSample = null;
            int volume = samples.Count > 0 ? samples[0].Volume : 100;

            for (int i = 0; i < samples.Count; i++)
            {
                HitSampleInfo s = samples[i];
                if (s.Name == HitSampleInfo.HIT_NORMAL)
                {
                    normalBankName ??= s.Bank;
                }
                else if (addBankName == null && !string.IsNullOrEmpty(s.Name) && !s.EditorAutoBank)
                {
                    addBankName = s.Bank;
                }

                if (firstNamedSample == null && !string.IsNullOrEmpty(s.Name))
                    firstNamedSample = s;

                if (fileSample == null && s is ConvertHitObjectParser.FileHitSampleInfo fs)
                    fileSample = fs;
            }

            LegacySampleBank normalBank = toLegacySampleBank(normalBankName);
            LegacySampleBank addBank = toLegacySampleBank(addBankName);

            writeInt(writer, (int)normalBank, ':');
            writeInt(writer, (int)addBank);

            if (!banksOnly)
            {
                int customSampleBank = toLegacyCustomSampleBank(firstNamedSample);
                string sampleFilename = fileSample?.Filename ?? string.Empty;

                // We want to ignore custom sample banks and volume when not encoding to the mania game mode,
                // because they cause unexpected results in the editor and are already satisfied by the control points.
                if (onlineRulesetID != 3)
                {
                    customSampleBank = 0;
                    volume = 0;
                }

                writer.Write(':');
                writeInt(writer, customSampleBank, ':');
                writeInt(writer, volume, ':');
                writer.Write(sampleFilename);
            }
        }

        private static LegacyHitSoundType toLegacyHitSoundType(IList<HitSampleInfo> samples)
        {
            LegacyHitSoundType type = LegacyHitSoundType.None;

            for (int i = 0; i < samples.Count; i++)
            {
                switch (samples[i].Name)
                {
                    case HitSampleInfo.HIT_WHISTLE:
                        type |= LegacyHitSoundType.Whistle;
                        break;

                    case HitSampleInfo.HIT_FINISH:
                        type |= LegacyHitSoundType.Finish;
                        break;

                    case HitSampleInfo.HIT_CLAP:
                        type |= LegacyHitSoundType.Clap;
                        break;
                }
            }

            return type;
        }

        private static LegacySampleBank toLegacySampleBank(string? sampleBank)
        {
            if (string.Equals(sampleBank, HitSampleInfo.BANK_NORMAL, StringComparison.OrdinalIgnoreCase))
                return LegacySampleBank.Normal;

            if (string.Equals(sampleBank, HitSampleInfo.BANK_SOFT, StringComparison.OrdinalIgnoreCase))
                return LegacySampleBank.Soft;

            if (string.Equals(sampleBank, HitSampleInfo.BANK_DRUM, StringComparison.OrdinalIgnoreCase))
                return LegacySampleBank.Drum;

            return LegacySampleBank.None;
        }

        private static int toLegacyCustomSampleBank(HitSampleInfo? hitSampleInfo)
        {
            if (hitSampleInfo is ConvertHitObjectParser.LegacyHitSampleInfo legacy)
                return legacy.CustomSampleBank;

            return 0;
        }

        private static double sanitizeTime(double time)
        {
            if (Math.Abs(time) < 1e-4)
                return 0;

            return Math.Abs(time - Math.Round(time)) < 1e-4 ? Math.Round(time) : time;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void writeInt(TextWriter writer, int value)
        {
            Span<char> span = stackalloc char[32];
            if (value.TryFormat(span, out int charsWritten, provider: CultureInfo.InvariantCulture))
                writer.Write(span[..charsWritten]);
            else
                writer.Write(value.ToString(CultureInfo.InvariantCulture));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void writeInt(TextWriter writer, int value, char delimiter)
        {
            Span<char> span = stackalloc char[32];
            if (value.TryFormat(span[..^1], out int charsWritten, provider: CultureInfo.InvariantCulture))
            {
                span[charsWritten] = delimiter;
                writer.Write(span[..(charsWritten + 1)]);
            }
            else
            {
                writer.Write(value.ToString(CultureInfo.InvariantCulture));
                writer.Write(delimiter);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void writeFloat(TextWriter writer, float value)
        {
            Span<char> span = stackalloc char[64];
            if (value.TryFormat(span, out int charsWritten, provider: CultureInfo.InvariantCulture))
                writer.Write(span[..charsWritten]);
            else
                writer.Write(value.ToString(CultureInfo.InvariantCulture));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void writeFloat(TextWriter writer, float value, char delimiter)
        {
            Span<char> span = stackalloc char[64];
            if (value.TryFormat(span[..^1], out int charsWritten, provider: CultureInfo.InvariantCulture))
            {
                span[charsWritten] = delimiter;
                writer.Write(span[..(charsWritten + 1)]);
            }
            else
            {
                writer.Write(value.ToString(CultureInfo.InvariantCulture));
                writer.Write(delimiter);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void writeDouble(TextWriter writer, double value)
        {
            Span<char> span = stackalloc char[64];
            if (value.TryFormat(span, out int charsWritten, provider: CultureInfo.InvariantCulture))
                writer.Write(span[..charsWritten]);
            else
                writer.Write(value.ToString(CultureInfo.InvariantCulture));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void writeDouble(TextWriter writer, double value, char delimiter)
        {
            Span<char> span = stackalloc char[64];
            if (value.TryFormat(span[..^1], out int charsWritten, provider: CultureInfo.InvariantCulture))
            {
                span[charsWritten] = delimiter;
                writer.Write(span[..(charsWritten + 1)]);
            }
            else
            {
                writer.Write(value.ToString(CultureInfo.InvariantCulture));
                writer.Write(delimiter);
            }
        }

        private readonly record struct DifficultyPointCandidate(double Time, double SliderVelocity, int Index);

        private readonly record struct SamplePointCandidate(double Time, int Volume, string Bank, int CustomSampleBank, int Index);

        private struct LegacyControlPointProperties
        {
            internal double SliderVelocity { get; set; }
            internal int TimingSignature { get; init; }
            internal int SampleBank { get; init; }
            internal int CustomSampleBank { get; init; }
            internal int SampleVolume { get; init; }
            internal LegacyEffectFlags EffectFlags { get; set; }

            internal bool IsRedundant(LegacyControlPointProperties other) =>
                SliderVelocity == other.SliderVelocity &&
                TimingSignature == other.TimingSignature &&
                SampleBank == other.SampleBank &&
                CustomSampleBank == other.CustomSampleBank &&
                SampleVolume == other.SampleVolume &&
                EffectFlags == other.EffectFlags;
        }
    }
}
