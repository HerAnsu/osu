// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using osu.Framework.Utils;
using osu.Game.Audio;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Skinning;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Rulesets.Objects.Legacy
{
    /// <summary>
    /// A HitObjectParser to parse legacy Beatmaps.
    /// </summary>
    public class ConvertHitObjectParser : HitObjectParser
    {
        /// <summary>
        /// The offset to apply to all time values.
        /// </summary>
        private readonly double offset;

        /// <summary>
        /// The .osu format (beatmap) version.
        /// </summary>
        private readonly int formatVersion;

        /// <summary>
        /// Whether the current hitobject is the first hitobject in the beatmap.
        /// </summary>
        private bool firstObject = true;

        /// <summary>
        /// The last parsed hitobject.
        /// </summary>
        private ConvertHitObject? lastObject;

        private Dictionary<LegacySampleKey, LegacyHitSampleInfo>? sampleCache;

        private readonly record struct LegacySampleKey(string Name, string? Bank, int Volume, int CustomSampleBank, bool EditorAutoBank, bool IsLayered);

        private LegacyHitSampleInfo getOrCreateLegacySample(string name, string? bank, int volume, bool editorAutoBank, int customSampleBank, bool isLayered = false)
        {
            var key = new LegacySampleKey(name, bank, volume, customSampleBank, editorAutoBank, isLayered);
            sampleCache ??= new Dictionary<LegacySampleKey, LegacyHitSampleInfo>(16);

            if (!sampleCache.TryGetValue(key, out var cached))
            {
                cached = new LegacyHitSampleInfo(name, bank, volume, editorAutoBank, customSampleBank, isLayered);
                sampleCache[key] = cached;
            }

            return cached;
        }

        internal ConvertHitObjectParser(double offset, int formatVersion)
        {
            this.offset = offset;
            this.formatVersion = formatVersion;
        }

        public override HitObject Parse(string text) => Parse(text.AsSpan());

        [SkipLocalsInit]
        public override HitObject Parse(ReadOnlySpan<char> text)
        {
            Span<Range> split = stackalloc Range[16];
            int splitCount = text.Split(split, ',');

            // compare: https://github.com/peppy/osu-stable-reference/blob/baa8705f782c0de2b10a7387d78014c61c8b17fb/osu!/GameplayElements/HitObjectManager_LoadSave.cs#L837-L838
            float x = Math.Clamp(Parsing.ParseFloat(text[split[0]], Parsing.MAX_COORDINATE_VALUE), 0, 512);
            float y = Math.Clamp(Parsing.ParseFloat(text[split[1]], Parsing.MAX_COORDINATE_VALUE), 0, 512);

            Vector2 pos = formatVersion >= LegacyBeatmapEncoder.FIRST_LAZER_VERSION
                ? new Vector2(x, y)
                : new Vector2((int)x, (int)y);

            double startTime = Parsing.ParseDouble(text[split[2]]) + offset;

            LegacyHitObjectType type = (LegacyHitObjectType)parseSmallInt(text[split[3]]);

            int comboOffset = (int)(type & LegacyHitObjectType.ComboOffset) >> 4;
            type &= ~LegacyHitObjectType.ComboOffset;

            bool combo = (type & LegacyHitObjectType.NewCombo) != 0;
            type &= ~LegacyHitObjectType.NewCombo;

            var soundType = (LegacyHitSoundType)parseSmallInt(text[split[4]]);
            SampleBankInfo bankInfo = new SampleBankInfo { EditorAutoBank = true };

            ConvertHitObject? result = null;

            if ((type & LegacyHitObjectType.Circle) != 0)
            {
                result = createHitCircle(pos, combo, comboOffset);

                if (splitCount > 5)
                    readCustomSampleBanks(text[split[5]], ref bankInfo);
            }
            else if ((type & LegacyHitObjectType.Slider) != 0)
            {
                double? length = null;

                int repeatCount = parseSmallInt(text[split[6]]);

                if (repeatCount > 9000)
                    throw new FormatException(@"Repeat count is way too high");

                // osu-stable treated the first span of the slider as a repeat, but no repeats are happening
                repeatCount = Math.Max(0, repeatCount - 1);

                if (splitCount > 7)
                {
                    length = Math.Max(0, Parsing.ParseDouble(text[split[7]], Parsing.MAX_COORDINATE_VALUE));
                    if (length == 0)
                        length = null;
                }

                if (splitCount > 10)
                    readCustomSampleBanks(text[split[10]], ref bankInfo, true);

                // One node for each repeat + the start and end nodes
                int nodes = repeatCount + 2;

                bool hasCustomNodeBanks = splitCount > 9 && !text[split[9]].IsEmpty;
                bool hasCustomNodeSounds = splitCount > 8 && !text[split[8]].IsEmpty;

                // osu-stable routinely writes explicit default edge fields (e.g. "0|0" and "0:0|0:0") even when
                // every node uses default normal samples. Detect those common patterns to avoid per-node allocations.
                bool allZeroNodeSounds = hasCustomNodeSounds && isAllZeroEdgeSounds(text[split[8]], nodes);
                bool allDefaultNodeBanks = hasCustomNodeBanks && isAllDefaultEdgeBanks(text[split[9]], nodes);

                IList<IList<HitSampleInfo>> nodeSamples;

                if ((!hasCustomNodeBanks || allDefaultNodeBanks) && (!hasCustomNodeSounds || allZeroNodeSounds))
                {
                    LegacyHitSoundType effectiveSoundType = allZeroNodeSounds ? LegacyHitSoundType.None : soundType;
                    SampleBankInfo effectiveBank = allDefaultNodeBanks ? new SampleBankInfo { EditorAutoBank = true } : bankInfo;
                    bool hasAdditions = (effectiveSoundType & (LegacyHitSoundType.Finish | LegacyHitSoundType.Whistle | LegacyHitSoundType.Clap)) != 0;

                    if (!hasAdditions)
                    {
                        var normalSample = createNormalSample(effectiveSoundType, in effectiveBank);
                        nodeSamples = new UniformNodeSamplesList(normalSample, nodes);
                    }
                    else
                    {
                        var list = new List<IList<HitSampleInfo>>(nodes);
                        var template = convertSoundType(effectiveSoundType, in effectiveBank);
                        list.Add(template);

                        for (int i = 1; i < nodes; i++)
                            list.Add(new List<HitSampleInfo>(template));

                        nodeSamples = list;
                    }
                }
                else
                {
                    var list = new List<IList<HitSampleInfo>>(nodes);
                    InlineSampleBanks inlineBanks = default;
                    SampleBankInfo[]? rentedBanks = null;
                    Span<SampleBankInfo> nodeBankInfos = hasCustomNodeBanks
                        ? (nodes <= 16 ? inlineBanks[..nodes] : (rentedBanks = ArrayPool<SampleBankInfo>.Shared.Rent(nodes)).AsSpan(0, nodes))
                        : default;

                    if (hasCustomNodeBanks)
                    {
                        nodeBankInfos.Fill(bankInfo);

                        ReadOnlySpan<char> setsSpan = text[split[9]];
                        int nodeIdx = 0;

                        while (!setsSpan.IsEmpty && nodeIdx < nodes)
                        {
                            int nextPipe = setsSpan.IndexOf('|');
                            ReadOnlySpan<char> setPart = nextPipe >= 0 ? setsSpan[..nextPipe] : setsSpan;
                            setsSpan = nextPipe >= 0 ? setsSpan[(nextPipe + 1)..] : default;

                            readCustomSampleBanks(setPart, ref nodeBankInfos[nodeIdx++]);
                        }
                    }

                    Span<LegacyHitSoundType> nodeSoundTypes = nodes <= 16 ? stackalloc LegacyHitSoundType[nodes] : new LegacyHitSoundType[nodes];
                    nodeSoundTypes.Fill(soundType);

                    if (hasCustomNodeSounds)
                    {
                        ReadOnlySpan<char> addsSpan = text[split[8]];
                        int nodeIdx = 0;

                        while (!addsSpan.IsEmpty && nodeIdx < nodes)
                        {
                            int nextPipe = addsSpan.IndexOf('|');
                            ReadOnlySpan<char> addPart = nextPipe >= 0 ? addsSpan[..nextPipe] : addsSpan;
                            addsSpan = nextPipe >= 0 ? addsSpan[(nextPipe + 1)..] : default;

                            if (int.TryParse(addPart, CultureInfo.InvariantCulture, out int sound))
                                nodeSoundTypes[nodeIdx] = (LegacyHitSoundType)sound;
                            nodeIdx++;
                        }
                    }

                    try
                    {
                        for (int i = 0; i < nodes; i++)
                        {
                            if (hasCustomNodeBanks)
                                list.Add(convertSoundType(nodeSoundTypes[i], in nodeBankInfos[i]));
                            else
                                list.Add(convertSoundType(nodeSoundTypes[i], in bankInfo));
                        }
                    }
                    finally
                    {
                        if (rentedBanks != null)
                            ArrayPool<SampleBankInfo>.Shared.Return(rentedBanks, clearArray: true);
                    }

                    nodeSamples = list;
                }

                result = createSlider(pos, combo, comboOffset, convertPathString(text[split[5]], pos), length, repeatCount, nodeSamples);
            }
            else if ((type & LegacyHitObjectType.Spinner) != 0)
            {
                double duration = Math.Max(0, Parsing.ParseDouble(text[split[5]]) + offset - startTime);

                result = createSpinner(new Vector2(512, 384) / 2, combo, duration);

                if (splitCount > 6)
                    readCustomSampleBanks(text[split[6]], ref bankInfo);
            }
            else if ((type & LegacyHitObjectType.Hold) != 0)
            {
                // Note: Hold is generated by BMS converts

                double endTime = Math.Max(startTime, Parsing.ParseDouble(text[split[2]]));

                if (splitCount > 5 && !text[split[5]].IsEmpty)
                {
                    ReadOnlySpan<char> holdSpan = text[split[5]];
                    int colonIdx = holdSpan.IndexOf(':');

                    if (colonIdx >= 0)
                    {
                        endTime = Math.Max(startTime, Parsing.ParseDouble(holdSpan[..colonIdx]));
                        readCustomSampleBanks(holdSpan[(colonIdx + 1)..], ref bankInfo);
                    }
                    else
                    {
                        endTime = Math.Max(startTime, Parsing.ParseDouble(holdSpan));
                    }
                }

                result = createHold(pos, endTime + offset - startTime);
            }

            if (result == null)
                throw new InvalidDataException($"Unknown hit object type: {text[split[3]].ToString()}");

            result.StartTime = startTime;
            result.LegacyType = type;

            if (!result.HasSamples)
                populateHitObjectSamples(result, soundType, in bankInfo);

            firstObject = false;

            return result;
        }

        [SkipLocalsInit]
        private void readCustomSampleBanks(ReadOnlySpan<char> str, ref SampleBankInfo bankInfo, bool banksOnly = false)
        {
            if (str.IsEmpty || str.SequenceEqual("0:0:0:0:") || str.SequenceEqual("0:0:0:0") || (banksOnly && str.SequenceEqual("0:0")))
                return;

            Span<Range> split = stackalloc Range[6];
            int count = str.Split(split, ':');

            string? stringBank = parseBankString(str[split[0]]);
            string? stringAddBank = parseBankString(str[split[1]]);

            if (stringAddBank == null)
            {
                bankInfo.EditorAutoBank = true;
                stringAddBank = null;
            }
            else
                bankInfo.EditorAutoBank = false;

            bankInfo.BankForNormal = stringBank;
            bankInfo.BankForAdditions = stringAddBank ?? stringBank;

            if (banksOnly) return;

            if (count > 2)
            {
                ReadOnlySpan<char> customSpan = str[split[2]];
                bankInfo.CustomSampleBank = customSpan.Length == 1 && (uint)(customSpan[0] - '0') <= 9
                    ? customSpan[0] - '0'
                    : Parsing.ParseInt(customSpan);
            }

            if (count > 3)
            {
                ReadOnlySpan<char> volSpan = str[split[3]];
                bankInfo.Volume = volSpan.Length == 1 && (uint)(volSpan[0] - '0') <= 9
                    ? volSpan[0] - '0'
                    : Math.Max(0, Parsing.ParseInt(volSpan));
            }

            bankInfo.Filename = count > 4 && !str[split[4]].IsEmpty ? str[split[4]].ToString() : null;
        }

        private static string? parseBankString(ReadOnlySpan<char> span)
        {
            if (span.Length == 1)
            {
                return span[0] switch
                {
                    '1' => HitSampleInfo.BANK_NORMAL,
                    '2' => HitSampleInfo.BANK_SOFT,
                    '3' => HitSampleInfo.BANK_DRUM,
                    _ => null
                };
            }

            var bank = (LegacySampleBank)Parsing.ParseInt(span);
            if ((uint)bank > (uint)LegacySampleBank.Drum)
                bank = LegacySampleBank.Normal;

            return sampleBankToString(bank);
        }

        private static string? sampleBankToString(LegacySampleBank bank) => bank switch
        {
            LegacySampleBank.Normal => HitSampleInfo.BANK_NORMAL,
            LegacySampleBank.Soft => HitSampleInfo.BANK_SOFT,
            LegacySampleBank.Drum => HitSampleInfo.BANK_DRUM,
            _ => null
        };

        private PathType convertPathType(ReadOnlySpan<char> input)
        {
            switch (input[0])
            {
                default:
                case 'C':
                    return PathType.CATMULL;

                case 'B':
                    if (input.Length > 1 && int.TryParse(input.Slice(1), CultureInfo.InvariantCulture, out int degree) && degree > 0)
                        return PathType.BSpline(degree);

                    return PathType.BEZIER;

                case 'L':
                    return PathType.LINEAR;

                case 'P':
                    return PathType.PERFECT_CURVE;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool isAllZeroEdgeSounds(ReadOnlySpan<char> span, int nodes)
        {
            if (nodes == 2)
                return span.SequenceEqual("0|0");

            if (nodes == 3)
                return span.SequenceEqual("0|0|0");

            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool isAllDefaultEdgeBanks(ReadOnlySpan<char> span, int nodes)
        {
            if (nodes == 2)
                return span.SequenceEqual("0:0|0:0");

            if (nodes == 3)
                return span.SequenceEqual("0:0|0:0|0:0");

            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int parseSmallInt(ReadOnlySpan<char> span)
        {
            if (span.Length == 1)
            {
                uint d = (uint)(span[0] - '0');
                if (d <= 9)
                    return (int)d;
            }
            else if (span.Length == 2)
            {
                uint d0 = (uint)(span[0] - '0');
                uint d1 = (uint)(span[1] - '0');
                if (d0 <= 9 && d1 <= 9)
                    return (int)(d0 * 10 + d1);
            }

            return Parsing.ParseInt(span);
        }

        /// <summary>
        /// Converts a given point string into a set of path control points.
        /// </summary>
        /// <remarks>
        /// A point string takes the form: X|1:1|2:2|2:2|3:3|Y|1:1|2:2.
        /// This has three segments:
        /// <list type="number">
        ///     <item>
        ///         <description>X: { (1,1), (2,2) } (implicit segment)</description>
        ///     </item>
        ///     <item>
        ///         <description>X: { (2,2), (3,3) } (implicit segment)</description>
        ///     </item>
        ///     <item>
        ///         <description>Y: { (3,3), (1,1), (2, 2) } (explicit segment)</description>
        ///     </item>
        /// </list>
        /// </remarks>
        /// <param name="pointString">The point string.</param>
        /// <param name="offset">The positional offset to apply to the control points.</param>
        /// <returns>All control points in the resultant path.</returns>
        [SkipLocalsInit]
        private SliderPath.PointSnapshot[] convertPathString(ReadOnlySpan<char> pointString, Vector2 offset)
        {
            // Fast path for the common 2-point straight slider ("L|x:y"): skips stack buffers and segment scanning.
            if (pointString.Length >= 4 && pointString[0] == 'L' && pointString[1] == '|')
            {
                ReadOnlySpan<char> ptSpan = pointString[2..];
                if (ptSpan.IndexOf('|') < 0 && !char.IsLetter(ptSpan[0]))
                {
                    return
                    [
                        new SliderPath.PointSnapshot(Vector2.Zero, PathType.LINEAR),
                        new SliderPath.PointSnapshot(readPoint(ptSpan, offset), null)
                    ];
                }
            }

            // This code takes on the responsibility of handling explicit segments of the path ("X" & "Y" from above). Implicit segments are handled by calls to convertPoints().
            const int stack_limit = 32;
            int pipeCount = pointString.Length < stack_limit ? stack_limit : pointString.Count('|') + 1;

            Vector2[]? rentedPoints = null;
            (PathType Type, int StartIndex)[]? rentedSegments = null;
            SliderPath.PointSnapshot[]? rentedSnapshots = null;

            Span<Vector2> pointsBuffer = pipeCount <= stack_limit
                ? stackalloc Vector2[stack_limit]
                : (rentedPoints = ArrayPool<Vector2>.Shared.Rent(pipeCount));
            Span<(PathType Type, int StartIndex)> segmentsBuffer = pipeCount <= stack_limit
                ? stackalloc (PathType, int)[stack_limit]
                : (rentedSegments = ArrayPool<(PathType, int)>.Shared.Rent(pipeCount));

            int currentPointsIndex = 0;
            int currentSegmentsIndex = 0;

            try
            {
                ReadOnlySpan<char> remaining = pointString;

                while (!remaining.IsEmpty)
                {
                    int nextPipe = remaining.IndexOf('|');
                    ReadOnlySpan<char> s = nextPipe >= 0 ? remaining[..nextPipe] : remaining;
                    remaining = nextPipe >= 0 ? remaining[(nextPipe + 1)..] : default;

                    if (s.IsEmpty)
                        continue;

                    if (char.IsLetter(s[0]))
                    {
                        // The start of a new segment(indicated by having an alpha character at position 0).
                        var pathType = convertPathType(s);
                        segmentsBuffer[currentSegmentsIndex++] = (pathType, currentPointsIndex);

                        // First segment is prepended by an extra zero point
                        if (currentPointsIndex == 0)
                            pointsBuffer[currentPointsIndex++] = Vector2.Zero;
                    }
                    else
                    {
                        pointsBuffer[currentPointsIndex++] = readPoint(s, offset);
                    }
                }

                int pointsCount = currentPointsIndex;
                int segmentsCount = currentSegmentsIndex;
                if (pointsCount == 0 || segmentsCount == 0)
                    return Array.Empty<SliderPath.PointSnapshot>();

                Span<SliderPath.PointSnapshot> snapshotBuffer = pointsCount <= stack_limit
                    ? stackalloc SliderPath.PointSnapshot[stack_limit]
                    : (rentedSnapshots = ArrayPool<SliderPath.PointSnapshot>.Shared.Rent(pointsCount));
                int outCount = 0;

                ReadOnlySpan<Vector2> allPoints = pointsBuffer[..pointsCount];

                for (int i = 0; i < segmentsCount; i++)
                {
                    if (i < segmentsCount - 1)
                    {
                        int startIndex = segmentsBuffer[i].StartIndex;
                        int endIndex = segmentsBuffer[i + 1].StartIndex;
                        convertPoints(segmentsBuffer[i].Type, allPoints.Slice(startIndex, endIndex - startIndex), pointsBuffer[endIndex], snapshotBuffer, ref outCount);
                    }
                    else
                    {
                        int startIndex = segmentsBuffer[i].StartIndex;
                        convertPoints(segmentsBuffer[i].Type, allPoints.Slice(startIndex), null, snapshotBuffer, ref outCount);
                    }
                }

                if (outCount == 0)
                    return Array.Empty<SliderPath.PointSnapshot>();

                var result = new SliderPath.PointSnapshot[outCount];
                snapshotBuffer[..outCount].CopyTo(result);
                return result;
            }
            finally
            {
                if (rentedSnapshots != null)
                    ArrayPool<SliderPath.PointSnapshot>.Shared.Return(rentedSnapshots);
                if (rentedPoints != null)
                    ArrayPool<Vector2>.Shared.Return(rentedPoints);
                if (rentedSegments != null)
                    ArrayPool<(PathType, int)>.Shared.Return(rentedSegments);
            }

            Vector2 readPoint(ReadOnlySpan<char> value, Vector2 startPos)
            {
                int colonIdx = value.IndexOf(':');
                if (colonIdx < 0)
                    return Vector2.Zero;

                ReadOnlySpan<char> xSpan = value[..colonIdx];
                ReadOnlySpan<char> ySpan = value[(colonIdx + 1)..];

                float parsedX = Parsing.ParseFloat(xSpan, Parsing.MAX_COORDINATE_VALUE);
                float parsedY = Parsing.ParseFloat(ySpan, Parsing.MAX_COORDINATE_VALUE);

                Vector2 pos = formatVersion >= LegacyBeatmapEncoder.FIRST_LAZER_VERSION
                    ? new Vector2(parsedX, parsedY)
                    : new Vector2((int)parsedX, (int)parsedY);

                pos -= startPos;
                return pos;
            }
        }

        /// <summary>
        /// Converts a given point list into a set of path segments as lightweight <see cref="SliderPath.PointSnapshot"/> values.
        /// </summary>
        private void convertPoints(PathType type, ReadOnlySpan<Vector2> points, Vector2? endPoint, Span<SliderPath.PointSnapshot> outBuffer, ref int outCount)
        {
            int length = points.Length;
            if (length == 0)
                return;

            // Edge-case rules (to match stable).
            if (type == PathType.PERFECT_CURVE)
            {
                int endPointLength = endPoint == null ? 0 : 1;

                if (formatVersion < LegacyBeatmapEncoder.FIRST_LAZER_VERSION)
                {
                    if (length + endPointLength != 3)
                        type = PathType.BEZIER;
                    else if (isLinear(points[0], points[1], endPoint ?? points[2]))
                    {
                        // osu-stable special-cased colinear perfect curves to a linear path
                        type = PathType.LINEAR;
                    }
                }
                else if (length + endPointLength > 3)
                    // Lazer supports perfect curves with less than 3 points and colinear points
                    type = PathType.BEZIER;
            }

            // A path can have multiple implicit segments of the same type if there are two sequential control points with the same position.
            // To handle such cases, this code emits multiple path segments with the final control point in each segment having a non-null type.
            int startIndex = 0;
            int endIndex = 0;

            while (++endIndex < length)
            {
                // Keep incrementing while an implicit segment doesn't need to be started.
                if (points[endIndex] != points[endIndex - 1])
                    continue;

                // Legacy CATMULL sliders don't support multiple segments, so adjacent CATMULL segments should be treated as a single one.
                // Importantly, this is not applied to the first control point, which may duplicate the slider path's position
                // resulting in a duplicate (0,0) control point in the resultant list.
                if (type == PathType.CATMULL && endIndex > 1 && formatVersion < LegacyBeatmapEncoder.FIRST_LAZER_VERSION)
                    continue;

                // The last control point of each segment is not allowed to start a new implicit segment.
                if (endIndex == length - 1)
                    continue;

                // Force a type on the last point, and emit the current control point set as a segment.
                for (int k = startIndex; k < endIndex; k++)
                {
                    PathType? pt = (k == 0 || k == endIndex - 1) ? type : null;
                    outBuffer[outCount++] = new SliderPath.PointSnapshot(points[k], pt);
                }

                // Skip the current control point - as it's the same as the one that's just been returned.
                startIndex = endIndex + 1;
            }

            if (startIndex < endIndex)
            {
                for (int k = startIndex; k < endIndex; k++)
                {
                    PathType? pt = k == 0 ? type : null;
                    outBuffer[outCount++] = new SliderPath.PointSnapshot(points[k], pt);
                }
            }

            static bool isLinear(Vector2 p0, Vector2 p1, Vector2 p2)
                => Precision.AlmostEquals(0, (p1.Y - p0.Y) * (p2.X - p0.X)
                                             - (p1.X - p0.X) * (p2.Y - p0.Y));
        }

        /// <summary>
        /// Creates a legacy Hit-type hit object.
        /// </summary>
        /// <param name="position">The position of the hit object.</param>
        /// <param name="newCombo">Whether the hit object creates a new combo.</param>
        /// <param name="comboOffset">When starting a new combo, the offset of the new combo relative to the current one.</param>
        /// <returns>The hit object.</returns>
        private ConvertHitObject createHitCircle(Vector2 position, bool newCombo, int comboOffset)
        {
            return lastObject = new ConvertHitCircle
            {
                Position = position,
                NewCombo = firstObject || lastObject is ConvertSpinner || newCombo,
                ComboOffset = newCombo ? comboOffset : 0
            };
        }

        /// <summary>
        /// Creats a legacy Slider-type hit object.
        /// </summary>
        /// <param name="position">The position of the hit object.</param>
        /// <param name="newCombo">Whether the hit object creates a new combo.</param>
        /// <param name="comboOffset">When starting a new combo, the offset of the new combo relative to the current one.</param>
        /// <param name="controlPoints">The slider control points.</param>
        /// <param name="length">The slider length.</param>
        /// <param name="repeatCount">The slider repeat count.</param>
        /// <param name="nodeSamples">The samples to be played when the slider nodes are hit. This includes the head and tail of the slider.</param>
        /// <returns>The hit object.</returns>
        private ConvertHitObject createSlider(Vector2 position, bool newCombo, int comboOffset, SliderPath.PointSnapshot[] controlPoints, double? length, int repeatCount,
                                              IList<IList<HitSampleInfo>> nodeSamples)
        {
            var path = new SliderPath(controlPoints, length);

            // there are known instances of beatmaps (https://osu.ppy.sh/beatmapsets/594828#osu/1258033) which contain zero-length sliders with non-zero numbers of repeats.
            // this was exploiting a bug in stable in which the slider repeats would be generated as objects but never actually judged as a hit *or* miss during gameplay,
            // therefore increasing the theoretical possible max combo to be gained from a slider while in practice never giving that extra combo.
            // due to lazer ensuring that an object has its nested part fully judged, this would result in broken behaviours
            // (either the zero-length slider giving hundreds of combo for nothing if the repeats are judged as hit, or insta-failing the player due to HP if judged as miss).
            // to remedy this in a way that seems least damaging, detect this situation via a heuristic and reset the number of repeats to zero.
            // this technically *does not* match stable beatmap parsing or conversion, *does not* match in-gameplay behaviour of such broken sliders,
            // and *will* fail conversion mapping tests, but again, this is supposed to be a least-worst measure to prevent exploits.
            // it is also applied centrally to all rulesets rather than in specific ruleset converters because this failure scenario
            // translates across rulesets (osu! and catch are both affected).
            if (repeatCount > 0 && path.IsAlmostZeroLength())
            {
                repeatCount = 0;

                if (nodeSamples is UniformNodeSamplesList uniformNodes)
                    uniformNodes.TruncateToTwo();
                else
                    nodeSamples = [nodeSamples[0], nodeSamples[^1]];
            }

            return lastObject = new ConvertSlider
            {
                Position = position,
                NewCombo = firstObject || lastObject is ConvertSpinner || newCombo,
                ComboOffset = newCombo ? comboOffset : 0,
                Path = path,
                NodeSamples = nodeSamples,
                RepeatCount = repeatCount
            };
        }

        /// <summary>
        /// Creates a legacy Spinner-type hit object.
        /// </summary>
        /// <param name="position">The position of the hit object.</param>
        /// <param name="newCombo">Whether the hit object creates a new combo.</param>
        /// <param name="duration">The spinner duration.</param>
        /// <returns>The hit object.</returns>
        private ConvertHitObject createSpinner(Vector2 position, bool newCombo, double duration)
        {
            return lastObject = new ConvertSpinner
            {
                Position = position,
                Duration = duration,
                NewCombo = newCombo
                // Spinners cannot have combo offset.
            };
        }

        /// <summary>
        /// Creates a legacy Hold-type hit object.
        /// </summary>
        /// <param name="position">The position of the hit object.</param>
        /// <param name="duration">The hold duration.</param>
        private ConvertHitObject createHold(Vector2 position, double duration)
        {
            return lastObject = new ConvertHold
            {
                Position = position,
                Duration = duration
            };
        }

        internal static readonly LegacyHitSampleInfo default_normal_sample = new LegacyHitSampleInfo(HitSampleInfo.HIT_NORMAL, null, 0, true, 0, false);
        internal static readonly LegacyHitSampleInfo default_layered_normal_sample = new LegacyHitSampleInfo(HitSampleInfo.HIT_NORMAL, null, 0, true, 0, true);
        internal static readonly LegacyHitSampleInfo default_finish_sample = new LegacyHitSampleInfo(HitSampleInfo.HIT_FINISH, null, 0, true, 0, false);
        internal static readonly LegacyHitSampleInfo default_whistle_sample = new LegacyHitSampleInfo(HitSampleInfo.HIT_WHISTLE, null, 0, true, 0, false);
        internal static readonly LegacyHitSampleInfo default_clap_sample = new LegacyHitSampleInfo(HitSampleInfo.HIT_CLAP, null, 0, true, 0, false);

        private HitSampleInfo createNormalSample(LegacyHitSoundType type, in SampleBankInfo bankInfo)
        {
            if (string.IsNullOrEmpty(bankInfo.Filename))
            {
                bool isLayered = type != LegacyHitSoundType.None && (type & LegacyHitSoundType.Normal) == 0;

                if (bankInfo.BankForNormal == null && bankInfo.Volume == 0 && bankInfo.CustomSampleBank == 0)
                    return isLayered ? default_layered_normal_sample : default_normal_sample;

                return getOrCreateLegacySample(HitSampleInfo.HIT_NORMAL, bankInfo.BankForNormal, bankInfo.Volume, true, bankInfo.CustomSampleBank, isLayered);
            }

            return new FileHitSampleInfo(bankInfo.Filename, bankInfo.Volume);
        }

        private void populateHitObjectSamples(HitObject target, LegacyHitSoundType type, in SampleBankInfo bankInfo)
        {
            bool hasFinish = (type & LegacyHitSoundType.Finish) != 0;
            bool hasWhistle = (type & LegacyHitSoundType.Whistle) != 0;
            bool hasClap = (type & LegacyHitSoundType.Clap) != 0;

            if (!hasFinish && !hasWhistle && !hasClap)
            {
                target.SetSingleSampleInternal(createNormalSample(type, in bankInfo));
                return;
            }

            int capacity = 1 + (hasFinish ? 1 : 0) + (hasWhistle ? 1 : 0) + (hasClap ? 1 : 0);
            var list = new List<HitSampleInfo>(capacity);
            populateSamples(list, type, in bankInfo);
            target.SetSamplesDirect(list);
        }

        private IList<HitSampleInfo> convertSoundType(LegacyHitSoundType type, in SampleBankInfo bankInfo)
        {
            bool hasFinish = (type & LegacyHitSoundType.Finish) != 0;
            bool hasWhistle = (type & LegacyHitSoundType.Whistle) != 0;
            bool hasClap = (type & LegacyHitSoundType.Clap) != 0;

            if (!hasFinish && !hasWhistle && !hasClap)
                return new SingleSampleList(createNormalSample(type, in bankInfo));

            int capacity = 1 + (hasFinish ? 1 : 0) + (hasWhistle ? 1 : 0) + (hasClap ? 1 : 0);
            var soundTypes = new List<HitSampleInfo>(capacity);
            populateSamples(soundTypes, type, in bankInfo);
            return soundTypes;
        }

        private void populateSamples(ICollection<HitSampleInfo> soundTypes, LegacyHitSoundType type, in SampleBankInfo bankInfo)
        {
            soundTypes.Add(createNormalSample(type, in bankInfo));

            if ((type & LegacyHitSoundType.Finish) != 0)
            {
                if (bankInfo.BankForAdditions == null && bankInfo.Volume == 0 && bankInfo.EditorAutoBank && bankInfo.CustomSampleBank == 0)
                    soundTypes.Add(default_finish_sample);
                else
                    soundTypes.Add(getOrCreateLegacySample(HitSampleInfo.HIT_FINISH, bankInfo.BankForAdditions, bankInfo.Volume, bankInfo.EditorAutoBank, bankInfo.CustomSampleBank));
            }

            if ((type & LegacyHitSoundType.Whistle) != 0)
            {
                if (bankInfo.BankForAdditions == null && bankInfo.Volume == 0 && bankInfo.EditorAutoBank && bankInfo.CustomSampleBank == 0)
                    soundTypes.Add(default_whistle_sample);
                else
                    soundTypes.Add(getOrCreateLegacySample(HitSampleInfo.HIT_WHISTLE, bankInfo.BankForAdditions, bankInfo.Volume, bankInfo.EditorAutoBank, bankInfo.CustomSampleBank));
            }

            if ((type & LegacyHitSoundType.Clap) != 0)
            {
                if (bankInfo.BankForAdditions == null && bankInfo.Volume == 0 && bankInfo.EditorAutoBank && bankInfo.CustomSampleBank == 0)
                    soundTypes.Add(default_clap_sample);
                else
                    soundTypes.Add(getOrCreateLegacySample(HitSampleInfo.HIT_CLAP, bankInfo.BankForAdditions, bankInfo.Volume, bankInfo.EditorAutoBank, bankInfo.CustomSampleBank));
            }
        }

        /// <summary>
        /// Compact mutable <see cref="IList{T}"/> for default sliders where every node starts with the same single
        /// <see cref="HitSampleInfo"/> (1 allocation instead of 1 List + backing array + N <see cref="SingleSampleList"/>s).
        /// Lazily materialises a full <see cref="List{T}"/> of <see cref="SingleSampleList"/>s on indexed/structural access.
        /// </summary>
        internal sealed class UniformNodeSamplesList : IList<IList<HitSampleInfo>>
        {
            private HitSampleInfo? sample;
            private int count;
            private List<IList<HitSampleInfo>>? list;

            public UniformNodeSamplesList(HitSampleInfo sample, int count)
            {
                this.sample = sample;
                this.count = count;
            }

            public void TruncateToTwo()
            {
                if (list != null)
                {
                    if (list.Count > 2)
                        list = [list[0], list[^1]];
                    return;
                }

                if (count > 2)
                    count = 2;
            }

            public void ApplyConstantSamplePoint(SampleControlPoint sampleControlPoint)
            {
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var node = list[i];
                        if (node is SingleSampleList singleNode)
                            singleNode.ApplySamplePoint(sampleControlPoint);
                        else
                        {
                            for (int j = 0; j < node.Count; j++)
                                node[j] = sampleControlPoint.ApplyTo(node[j]);
                        }
                    }

                    return;
                }

                if (sample != null)
                    sample = sampleControlPoint.ApplyTo(sample);
            }

            private List<IList<HitSampleInfo>> ensureList()
            {
                if (list == null)
                {
                    var materialized = new List<IList<HitSampleInfo>>(count);
                    if (sample != null)
                    {
                        for (int i = 0; i < count; i++)
                            materialized.Add(new SingleSampleList(sample));
                    }

                    list = materialized;
                    sample = null;
                }

                return list;
            }

            public IList<HitSampleInfo> this[int index]
            {
                get => ensureList()[index];
                set => ensureList()[index] = value;
            }

            public int Count => list?.Count ?? count;
            public bool IsReadOnly => false;

            public void Add(IList<HitSampleInfo> item) => ensureList().Add(item);
            public void Clear()
            {
                if (list != null)
                    list.Clear();
                else
                {
                    count = 0;
                    sample = null;
                }
            }

            public bool Contains(IList<HitSampleInfo> item) => ensureList().Contains(item);
            public void CopyTo(IList<HitSampleInfo>[] array, int arrayIndex) => ensureList().CopyTo(array, arrayIndex);
            public int IndexOf(IList<HitSampleInfo> item) => ensureList().IndexOf(item);
            public void Insert(int index, IList<HitSampleInfo> item) => ensureList().Insert(index, item);
            public bool Remove(IList<HitSampleInfo> item) => ensureList().Remove(item);
            public void RemoveAt(int index) => ensureList().RemoveAt(index);
            public IEnumerator<IList<HitSampleInfo>> GetEnumerator() => ensureList().GetEnumerator();
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        /// <summary>
        /// Compact mutable <see cref="IList{T}"/> optimised for the common single-sample slider node case
        /// (32 bytes vs 64 bytes for a 1-element <see cref="List{T}"/> plus backing array), lazily promoting to a
        /// <see cref="List{T}"/> if structural edits occur (e.g. in the editor).
        /// </summary>
        internal sealed class SingleSampleList : IList<HitSampleInfo>
        {
            private HitSampleInfo? single;
            private List<HitSampleInfo>? list;

            public SingleSampleList(HitSampleInfo sample)
            {
                single = sample;
            }

            public void ApplySamplePoint(SampleControlPoint sampleControlPoint)
            {
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                        list[i] = sampleControlPoint.ApplyTo(list[i]);
                }
                else if (single != null)
                {
                    single = sampleControlPoint.ApplyTo(single);
                }
            }

            private List<HitSampleInfo> ensureList()
            {
                if (list == null)
                {
                    list = single != null ? new List<HitSampleInfo>(2) { single } : new List<HitSampleInfo>(2);
                    single = null;
                }

                return list;
            }

            public HitSampleInfo this[int index]
            {
                get
                {
                    if (list != null)
                        return list[index];

                    if (index == 0 && single != null)
                        return single;

                    throw new ArgumentOutOfRangeException(nameof(index));
                }
                set
                {
                    if (list != null)
                    {
                        list[index] = value;
                        return;
                    }

                    if (index == 0 && single != null)
                    {
                        single = value;
                        return;
                    }

                    throw new ArgumentOutOfRangeException(nameof(index));
                }
            }

            public int Count => list?.Count ?? (single != null ? 1 : 0);
            public bool IsReadOnly => false;

            public void Add(HitSampleInfo item)
            {
                if (list == null && single == null)
                {
                    single = item;
                    return;
                }

                ensureList().Add(item);
            }

            public void Clear()
            {
                if (list != null)
                    list.Clear();
                else
                    single = null;
            }

            public bool Contains(HitSampleInfo item) => list != null ? list.Contains(item) : single != null && EqualityComparer<HitSampleInfo>.Default.Equals(single, item);

            public void CopyTo(HitSampleInfo[] array, int arrayIndex)
            {
                if (list != null)
                {
                    list.CopyTo(array, arrayIndex);
                    return;
                }

                if (single != null)
                    array[arrayIndex] = single;
            }

            public int IndexOf(HitSampleInfo item)
            {
                if (list != null)
                    return list.IndexOf(item);

                return single != null && EqualityComparer<HitSampleInfo>.Default.Equals(single, item) ? 0 : -1;
            }

            public void Insert(int index, HitSampleInfo item) => ensureList().Insert(index, item);

            public bool Remove(HitSampleInfo item)
            {
                if (list != null)
                    return list.Remove(item);

                if (single != null && EqualityComparer<HitSampleInfo>.Default.Equals(single, item))
                {
                    single = null;
                    return true;
                }

                return false;
            }

            public void RemoveAt(int index)
            {
                if (list != null)
                {
                    list.RemoveAt(index);
                    return;
                }

                if (index == 0 && single != null)
                {
                    single = null;
                    return;
                }

                throw new ArgumentOutOfRangeException(nameof(index));
            }

            public IEnumerator<HitSampleInfo> GetEnumerator()
            {
                if (list != null)
                    return list.GetEnumerator();

                return enumerateSingle();
            }

            private IEnumerator<HitSampleInfo> enumerateSingle()
            {
                if (single != null)
                    yield return single;
            }

            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        [System.Runtime.CompilerServices.InlineArray(16)]
        private struct InlineSampleBanks
        {
            private SampleBankInfo element0;
        }

        private struct SampleBankInfo
        {
            /// <summary>
            /// An optional overriding filename which causes all bank/sample specifications to be ignored.
            /// </summary>
            public string? Filename;

            /// <summary>
            /// The bank identifier to use for the base ("hitnormal") sample.
            /// Transferred to <see cref="HitSampleInfo.Bank"/> when appropriate.
            /// </summary>
            public string? BankForNormal;

            /// <summary>
            /// The bank identifier to use for additions ("hitwhistle", "hitfinish", "hitclap").
            /// Transferred to <see cref="HitSampleInfo.Bank"/> when appropriate.
            /// </summary>
            public string? BankForAdditions;

            /// <summary>
            /// Hit sample volume (0-100).
            /// See <see cref="HitSampleInfo.Volume"/>.
            /// </summary>
            public int Volume;

            /// <summary>
            /// The index of the custom sample bank. Is only used if 2 or above for "reasons".
            /// This will add a suffix to lookups, allowing extended bank lookups (ie. "normal-hitnormal-2").
            /// See <see cref="HitSampleInfo.Suffix"/>.
            /// </summary>
            public int CustomSampleBank;

            /// <summary>
            /// Whether the bank for additions should be inherited from the normal sample in edit.
            /// </summary>
            public bool EditorAutoBank;
        }

        public class LegacyHitSampleInfo : HitSampleInfo, IEquatable<LegacyHitSampleInfo>
        {
            private static readonly string[] custom_sample_bank_strings = Enumerable.Range(0, 64).Select(i => i.ToString()).ToArray();

            private static string? getCustomSampleBankSuffix(int customSampleBank)
            {
                if (customSampleBank < 2)
                    return null;

                if ((uint)customSampleBank < (uint)custom_sample_bank_strings.Length)
                    return custom_sample_bank_strings[customSampleBank];

                return customSampleBank.ToString();
            }

            public int CustomSampleBank { get; }

            /// <summary>
            /// Whether this hit sample is layered.
            /// </summary>
            /// <remarks>
            /// Layered hit samples are automatically added in all modes (except osu!mania), but can be disabled
            /// using the <see cref="SkinConfiguration.LegacySetting.LayeredHitSounds"/> skin config option.
            /// </remarks>
            public readonly bool IsLayered;

            /// <summary>
            /// Whether a bank was specified locally to the relevant hitobject.
            /// If <c>false</c>, a bank will be retrieved from the closest control point.
            /// </summary>
            public bool BankSpecified;

            public LegacyHitSampleInfo(string name, string? bank = null, int volume = 0, bool editorAutoBank = false, int customSampleBank = 0, bool isLayered = false)
                : base(
                    name,
                    bank ?? SampleControlPoint.DEFAULT_BANK,
                    suffix: getCustomSampleBankSuffix(customSampleBank),
                    volume,
                    editorAutoBank,
                    useBeatmapSamples: customSampleBank >= 1)
            {
                CustomSampleBank = customSampleBank;
                BankSpecified = !string.IsNullOrEmpty(bank);
                IsLayered = isLayered;
            }

            public sealed override HitSampleInfo With(Optional<string> newName = default, Optional<string> newBank = default, Optional<string?> newSuffix = default, Optional<int> newVolume = default,
                                                      Optional<bool> newEditorAutoBank = default, Optional<bool> newUseBeatmapSamples = default)
            {
                string? suffix = newSuffix.GetOr(Suffix);
                bool useBeatmapSamples = newUseBeatmapSamples.GetOr(UseBeatmapSamples);
                int newCustomSampleBank = 0;

                if (suffix != null)
                    _ = int.TryParse(suffix, out newCustomSampleBank);

                if (newCustomSampleBank == 0 && useBeatmapSamples)
                    newCustomSampleBank = 1;

                return With(newName, newBank, newVolume, newEditorAutoBank, newCustomSampleBank);
            }

            public virtual LegacyHitSampleInfo With(Optional<string> newName = default, Optional<string> newBank = default, Optional<int> newVolume = default,
                                                    Optional<bool> newEditorAutoBank = default, Optional<int> newCustomSampleBank = default, Optional<bool> newIsLayered = default)
                => new LegacyHitSampleInfo(newName.GetOr(Name), newBank.GetOr(Bank), newVolume.GetOr(Volume), newEditorAutoBank.GetOr(EditorAutoBank), newCustomSampleBank.GetOr(CustomSampleBank),
                    newIsLayered.GetOr(IsLayered));

            public bool Equals(LegacyHitSampleInfo? other)
                // The additions to equality checks here are *required* to ensure that pooling works correctly.
                // Of note, `IsLayered` may cause the usage of `SampleVirtual` instead of an actual sample (in cases playback is not required).
                // Removing it would cause samples which may actually require playback to potentially source for a `SampleVirtual` sample pool.
                => base.Equals(other) && CustomSampleBank == other.CustomSampleBank && IsLayered == other.IsLayered;

            public override bool Equals(object? obj)
                => obj is LegacyHitSampleInfo other && Equals(other);

            public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), CustomSampleBank, IsLayered);
        }

        public class FileHitSampleInfo : LegacyHitSampleInfo, IEquatable<FileHitSampleInfo>
        {
            public readonly string Filename;

            public FileHitSampleInfo(string filename, int volume)
                // Force CSS=1 to make sure that the LegacyBeatmapSkin does not fall back to the user skin.
                : base(HIT_NORMAL, SampleControlPoint.DEFAULT_BANK, customSampleBank: 1, volume: volume)
            {
                Filename = filename;
            }

            public override IEnumerable<string> LookupNames => new[]
            {
                Filename,
                Path.ChangeExtension(Filename, null)
            }.Concat(base.LookupNames);

            public sealed override LegacyHitSampleInfo With(Optional<string> newName = default, Optional<string> newBank = default, Optional<int> newVolume = default,
                                                            Optional<bool> newEditorAutoBank = default, Optional<int> newCustomSampleBank = default, Optional<bool> newIsLayered = default)
                => new FileHitSampleInfo(Filename, newVolume.GetOr(Volume));

            public bool Equals(FileHitSampleInfo? other)
                => base.Equals(other) && Filename == other.Filename;

            public override bool Equals(object? obj)
                => obj is FileHitSampleInfo other && Equals(other);

            public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Filename);
        }
    }
}
