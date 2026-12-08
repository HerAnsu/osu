// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using osu.Framework.Graphics;
using osu.Game.Beatmaps.Legacy;
using osu.Game.IO;
using osu.Game.Storyboards;
using osu.Game.Storyboards.Commands;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Beatmaps.Formats
{
    public class LegacyStoryboardDecoder : LegacyDecoder<Storyboard>
    {
        private StoryboardSprite? storyboardSprite;
        private StoryboardCommandGroup? currentCommandsGroup;

        private Storyboard storyboard = null!;
        private string? lastLayerName;
        private StoryboardLayer? lastLayer;

        private readonly List<(string Key, string Value)> variableList = new List<(string Key, string Value)>();
        private readonly Dictionary<string, int> variableIndices = new Dictionary<string, int>();
        private bool allVariablesStartWithDollar = true;

        private readonly Dictionary<string, string> cleanedPathCache = new Dictionary<string, string>();
        private readonly Dictionary<string, string> triggerNameCache = new Dictionary<string, string>();

        public LegacyStoryboardDecoder(int version = LATEST_VERSION)
            : base(version)
        {
        }

        public static void Register()
        {
            // note that this isn't completely correct
            AddDecoder<Storyboard>(@"osu file format v", m =>
            {
                int lastV = m.LastIndexOf('v');
                return new LegacyStoryboardDecoder(lastV >= 0 ? Parsing.ParseInt(m.AsSpan(lastV + 1)) : LATEST_VERSION);
            });
            AddDecoder<Storyboard>(@"[Events]", _ => new LegacyStoryboardDecoder());
            SetFallbackDecoder<Storyboard>(() => new LegacyStoryboardDecoder());
        }

        public override Storyboard CreateTemplateObject()
        {
            var sb = base.CreateTemplateObject();

            if (sb.Beatmap is Beatmap beatmap)
                LegacyBeatmapDecoder.ApplyLegacyDefaults(beatmap);

            return sb;
        }

        protected override void ParseStreamInto(LineBufferedReader stream, bool isPrimaryStream, Storyboard storyboard)
        {
            this.storyboard = storyboard;
            lastLayerName = null;
            lastLayer = null;
            base.ParseStreamInto(stream, isPrimaryStream, storyboard);
        }

        private StoryboardLayer getLayerCached(string layerName)
        {
            if (ReferenceEquals(lastLayerName, layerName) || lastLayerName == layerName)
                return lastLayer!;

            lastLayerName = layerName;
            return lastLayer = storyboard.GetLayer(layerName);
        }

        private string cleanFilenameCached(ReadOnlySpan<char> rawSpan)
        {
            var lookup = cleanedPathCache.GetAlternateLookup<ReadOnlySpan<char>>();

            if (lookup.TryGetValue(rawSpan, out string? cached))
                return cached;

            string raw = rawSpan.ToString();
            string cleaned = CleanFilename(raw);
            cleanedPathCache[raw] = cleaned;
            return cleaned;
        }

        private string internTriggerName(ReadOnlySpan<char> span)
        {
            var lookup = triggerNameCache.GetAlternateLookup<ReadOnlySpan<char>>();

            if (lookup.TryGetValue(span, out string? cached))
                return cached;

            string value = span.ToString();
            triggerNameCache[value] = value;
            return value;
        }

        protected override bool ShouldSkipSection(Section section) =>
            section is not (Section.General or Section.Events or Section.Variables);

        protected override void ParseLine(Storyboard storyboard, Section section, string line, bool isPrimaryStream)
        {
            switch (section)
            {
                case Section.General:
                    handleGeneral(storyboard, line);
                    return;

                case Section.Events:
                    handleEvents(line, isPrimaryStream);
                    return;

                case Section.Variables:
                    handleVariables(line);
                    return;
            }

            base.ParseLine(storyboard, section, line, isPrimaryStream);
        }

        private void handleGeneral(Storyboard storyboard, string line)
        {
            var (key, val) = SplitKeyVal(line.AsSpan());

            switch (key)
            {
                case "UseSkinSprites":
                    storyboard.UseSkinSprites = val is "1";
                    break;

                case @"WidescreenStoryboard":
                    storyboard.Beatmap.WidescreenStoryboard = Parsing.ParseInt(val) == 1;
                    break;
            }
        }

        private void handleEvents(string line, bool isPrimaryStream)
        {
            decodeVariables(ref line);

            ReadOnlySpan<char> span = line.AsSpan();
            int depth = 0;

            while (depth < span.Length && (span[depth] == ' ' || span[depth] == '_'))
                depth++;

            ReadOnlySpan<char> content = span[depth..];

            Span<Range> split = stackalloc Range[16];
            int splitCount = content.Split(split, ',');
            Range[]? rentedSplit = null;

            if (splitCount > 16)
            {
                rentedSplit = ArrayPool<Range>.Shared.Rent(splitCount);
                content.Split(rentedSplit.AsSpan(0, splitCount), ',');
                split = rentedSplit.AsSpan(0, splitCount);
            }

            try
            {
                if (depth == 0)
                {
                    storyboardSprite = null;

                    ReadOnlySpan<char> eventTypeSpan = content[split[0]];
                    LegacyEventType type;

                    if (eventTypeSpan.Length == 1 && (uint)(eventTypeSpan[0] - '0') <= 6)
                        type = (LegacyEventType)(eventTypeSpan[0] - '0');
                    else if (!Enum.TryParse(eventTypeSpan, out type))
                        throw new InvalidDataException($@"Unknown event type: {eventTypeSpan}");

                    var source = isPrimaryStream ? StoryboardElementSource.Beatmap : StoryboardElementSource.Shared;

                    switch (type)
                    {
                        case LegacyEventType.Background:
                        {
                            // the actual filename is handled in `LegacyBeatmapDecoder`.
                            // this only handles the background offset, because it does not logically belong in `Beatmap` or related classes.
                            if (splitCount > 4)
                            {
                                float x = Parsing.ParseFloat(content[split[3]]);
                                float y = Parsing.ParseFloat(content[split[4]]);
                                storyboard.BackgroundOffset = new Vector2(x, y);
                            }

                            break;
                        }

                        case LegacyEventType.Video:
                        {
                            int offset = Parsing.ParseInt(content[split[1]]);
                            string path = cleanFilenameCached(content[split[2]]);

                            // See handling in LegacyBeatmapDecoder for the special case where a video type is used but
                            // the file extension is not a valid video.
                            //
                            // This avoids potential weird crashes when ffmpeg attempts to parse an image file as a video
                            // (see https://github.com/ppy/osu/issues/22829#issuecomment-1465552451).
                            if (!SupportedExtensions.IsVideoExtension(Path.GetExtension(path.AsSpan())))
                                break;

                            getLayerCached("Video").Add(storyboardSprite = new StoryboardVideo(source, path, offset));
                            break;
                        }

                        case LegacyEventType.Sprite:
                        {
                            string layer = parseLayer(content[split[1]]);
                            var origin = parseOrigin(content[split[2]]);
                            string path = cleanFilenameCached(content[split[3]]);
                            float x = Parsing.ParseFloat(content[split[4]], Parsing.MAX_COORDINATE_VALUE);
                            float y = Parsing.ParseFloat(content[split[5]], Parsing.MAX_COORDINATE_VALUE);
                            storyboardSprite = new StoryboardSprite(source, path, origin, new Vector2(x, y));
                            getLayerCached(layer).Add(storyboardSprite);
                            break;
                        }

                        case LegacyEventType.Animation:
                        {
                            string layer = parseLayer(content[split[1]]);
                            var origin = parseOrigin(content[split[2]]);
                            string path = cleanFilenameCached(content[split[3]]);
                            float x = Parsing.ParseFloat(content[split[4]], Parsing.MAX_COORDINATE_VALUE);
                            float y = Parsing.ParseFloat(content[split[5]], Parsing.MAX_COORDINATE_VALUE);
                            int frameCount = Parsing.ParseInt(content[split[6]]);
                            double frameDelay = Parsing.ParseDouble(content[split[7]]);

                            if (FormatVersion < 6)
                                // this is random as hell but taken straight from osu-stable.
                                frameDelay = Math.Round(0.015 * frameDelay) * 1.186 * (1000 / 60f);

                            var loopType = splitCount > 8 ? parseAnimationLoopType(content[split[8]]) : AnimationLoopType.LoopForever;
                            storyboardSprite = new StoryboardAnimation(source, path, origin, new Vector2(x, y), frameCount, frameDelay, loopType);
                            getLayerCached(layer).Add(storyboardSprite);
                            break;
                        }

                        case LegacyEventType.Sample:
                        {
                            double time = Parsing.ParseDouble(content[split[1]]);
                            string layer = parseLayer(content[split[2]]);
                            string path = cleanFilenameCached(content[split[3]]);
                            float volume = splitCount > 4 ? Parsing.ParseFloat(content[split[4]]) : 100;
                            getLayerCached(layer).Add(new StoryboardSampleInfo(source, path, time, (int)volume));
                            break;
                        }
                    }
                }
                else
                {
                    if (depth < 2)
                        currentCommandsGroup = storyboardSprite?.Commands;

                    ReadOnlySpan<char> commandType = content[split[0]];

                    if (commandType.Length == 1)
                    {
                        switch (commandType[0])
                        {
                            case 'T':
                            {
                                string triggerName = internTriggerName(content[split[1]]);
                                double startTime = splitCount > 2 ? Parsing.ParseDouble(content[split[2]]) : double.MinValue;
                                double endTime = splitCount > 3 ? Parsing.ParseDouble(content[split[3]]) : double.MaxValue;
                                // negation as per https://github.com/peppy/osu-stable-reference/blob/c34a74fb61c17c5667486a12548485d1f03baa2e/osu!/GameplayElements/HitObjectManager_LoadSave.cs#L736
                                int groupNumber = splitCount > 4 ? -Parsing.ParseInt(content[split[4]]) : 0;
                                currentCommandsGroup = storyboardSprite?.AddTriggerGroup(triggerName, startTime, endTime, groupNumber);
                                return;
                            }

                            case 'L':
                            {
                                double startTime = Parsing.ParseDouble(content[split[1]]);
                                int repeatCount = Parsing.ParseInt(content[split[2]]);
                                currentCommandsGroup = storyboardSprite?.AddLoopingGroup(startTime, Math.Max(0, repeatCount - 1));
                                return;
                            }
                        }
                    }

                    if (currentCommandsGroup == null)
                        return;

                    ReadOnlySpan<char> endTimeSpan = content[split[3]];
                    if (endTimeSpan.IsEmpty)
                        endTimeSpan = content[split[2]];

                    var easing = (Easing)Parsing.ParseInt(content[split[1]]);
                    double cmdStartTime = Parsing.ParseDouble(content[split[2]]);
                    double cmdEndTime = Parsing.ParseDouble(endTimeSpan);

                    if (commandType.Length == 1)
                    {
                        switch (commandType[0])
                        {
                            case 'F':
                            {
                                float startValue = Parsing.ParseFloat(content[split[4]]);
                                float endValue = splitCount > 5 ? Parsing.ParseFloat(content[split[5]]) : startValue;
                                currentCommandsGroup.AddAlpha(easing, cmdStartTime, cmdEndTime, startValue, endValue);
                                return;
                            }

                            case 'S':
                            {
                                float startValue = Parsing.ParseFloat(content[split[4]]);
                                float endValue = splitCount > 5 ? Parsing.ParseFloat(content[split[5]]) : startValue;
                                currentCommandsGroup.AddScale(easing, cmdStartTime, cmdEndTime, startValue, endValue);
                                return;
                            }

                            case 'V':
                            {
                                float startX = Parsing.ParseFloat(content[split[4]]);
                                float startY = Parsing.ParseFloat(content[split[5]]);
                                float endX = splitCount > 6 ? Parsing.ParseFloat(content[split[6]]) : startX;
                                float endY = splitCount > 7 ? Parsing.ParseFloat(content[split[7]]) : startY;
                                currentCommandsGroup.AddVectorScale(easing, cmdStartTime, cmdEndTime, new Vector2(startX, startY), new Vector2(endX, endY));
                                return;
                            }

                            case 'R':
                            {
                                float startValue = Parsing.ParseFloat(content[split[4]]);
                                float endValue = splitCount > 5 ? Parsing.ParseFloat(content[split[5]]) : startValue;
                                currentCommandsGroup.AddRotation(easing, cmdStartTime, cmdEndTime, float.RadiansToDegrees(startValue), float.RadiansToDegrees(endValue));
                                return;
                            }

                            case 'M':
                            {
                                float startX = Parsing.ParseFloat(content[split[4]]);
                                float startY = Parsing.ParseFloat(content[split[5]]);
                                float endX = splitCount > 6 ? Parsing.ParseFloat(content[split[6]]) : startX;
                                float endY = splitCount > 7 ? Parsing.ParseFloat(content[split[7]]) : startY;
                                currentCommandsGroup.AddX(easing, cmdStartTime, cmdEndTime, startX, endX);
                                currentCommandsGroup.AddY(easing, cmdStartTime, cmdEndTime, startY, endY);
                                return;
                            }

                            case 'C':
                            {
                                float startRed = Parsing.ParseFloat(content[split[4]]);
                                float startGreen = Parsing.ParseFloat(content[split[5]]);
                                float startBlue = Parsing.ParseFloat(content[split[6]]);
                                float endRed = splitCount > 7 ? Parsing.ParseFloat(content[split[7]]) : startRed;
                                float endGreen = splitCount > 8 ? Parsing.ParseFloat(content[split[8]]) : startGreen;
                                float endBlue = splitCount > 9 ? Parsing.ParseFloat(content[split[9]]) : startBlue;
                                currentCommandsGroup.AddColour(easing, cmdStartTime, cmdEndTime,
                                    new Color4(startRed / 255f, startGreen / 255f, startBlue / 255f, 1),
                                    new Color4(endRed / 255f, endGreen / 255f, endBlue / 255f, 1));
                                return;
                            }

                            case 'P':
                            {
                                ReadOnlySpan<char> type = content[split[4]];

                                if (type.Length == 1)
                                {
                                    switch (type[0])
                                    {
                                        case 'A':
                                            currentCommandsGroup.AddBlendingParameters(easing, cmdStartTime, cmdEndTime, BlendingParameters.Additive,
                                                cmdStartTime == cmdEndTime ? BlendingParameters.Additive : BlendingParameters.Inherit);
                                            return;

                                        case 'H':
                                            currentCommandsGroup.AddFlipH(easing, cmdStartTime, cmdEndTime, true, cmdStartTime == cmdEndTime);
                                            return;

                                        case 'V':
                                            currentCommandsGroup.AddFlipV(easing, cmdStartTime, cmdEndTime, true, cmdStartTime == cmdEndTime);
                                            return;
                                    }
                                }

                                return;
                            }
                        }
                    }
                    else if (commandType.Length == 2 && commandType[0] == 'M')
                    {
                        if (commandType[1] == 'X')
                        {
                            float startValue = Parsing.ParseFloat(content[split[4]]);
                            float endValue = splitCount > 5 ? Parsing.ParseFloat(content[split[5]]) : startValue;
                            currentCommandsGroup.AddX(easing, cmdStartTime, cmdEndTime, startValue, endValue);
                            return;
                        }

                        if (commandType[1] == 'Y')
                        {
                            float startValue = Parsing.ParseFloat(content[split[4]]);
                            float endValue = splitCount > 5 ? Parsing.ParseFloat(content[split[5]]) : startValue;
                            currentCommandsGroup.AddY(easing, cmdStartTime, cmdEndTime, startValue, endValue);
                            return;
                        }
                    }

                    throw new InvalidDataException($@"Unknown command type: {commandType}");
                }
            }
            finally
            {
                if (rentedSplit != null)
                    ArrayPool<Range>.Shared.Return(rentedSplit);
            }
        }

        private static string parseLayer(ReadOnlySpan<char> value)
        {
            if (value.Length == 1 && (uint)(value[0] - '0') <= 4)
            {
                return (value[0] - '0') switch
                {
                    0 => "Background",
                    1 => "Fail",
                    2 => "Pass",
                    3 => "Foreground",
                    _ => "Overlay"
                };
            }

            if (value.SequenceEqual("Background")) return "Background";
            if (value.SequenceEqual("Fail")) return "Fail";
            if (value.SequenceEqual("Pass")) return "Pass";
            if (value.SequenceEqual("Foreground")) return "Foreground";
            if (value.SequenceEqual("Overlay")) return "Overlay";

            if (Enum.TryParse(value, out LegacyStoryLayer layer))
            {
                return layer switch
                {
                    LegacyStoryLayer.Background => "Background",
                    LegacyStoryLayer.Fail => "Fail",
                    LegacyStoryLayer.Pass => "Pass",
                    LegacyStoryLayer.Foreground => "Foreground",
                    LegacyStoryLayer.Overlay => "Overlay",
                    _ => layer.ToString()
                };
            }

            return value.ToString();
        }

        private static Anchor parseOrigin(ReadOnlySpan<char> value)
        {
            if (value.Length == 1 && (uint)(value[0] - '0') <= 9)
            {
                return (value[0] - '0') switch
                {
                    0 => Anchor.TopLeft,
                    1 => Anchor.Centre,
                    2 => Anchor.CentreLeft,
                    3 => Anchor.TopRight,
                    4 => Anchor.BottomCentre,
                    5 => Anchor.TopCentre,
                    6 => Anchor.TopLeft,
                    7 => Anchor.CentreRight,
                    8 => Anchor.BottomLeft,
                    _ => Anchor.BottomRight
                };
            }

            if (!Enum.TryParse(value, out LegacyOrigins origin))
                return Anchor.TopLeft;

            switch (origin)
            {
                case LegacyOrigins.TopLeft:
                    return Anchor.TopLeft;

                case LegacyOrigins.TopCentre:
                    return Anchor.TopCentre;

                case LegacyOrigins.TopRight:
                    return Anchor.TopRight;

                case LegacyOrigins.CentreLeft:
                    return Anchor.CentreLeft;

                case LegacyOrigins.Centre:
                    return Anchor.Centre;

                case LegacyOrigins.CentreRight:
                    return Anchor.CentreRight;

                case LegacyOrigins.BottomLeft:
                    return Anchor.BottomLeft;

                case LegacyOrigins.BottomCentre:
                    return Anchor.BottomCentre;

                case LegacyOrigins.BottomRight:
                    return Anchor.BottomRight;

                default:
                    return Anchor.TopLeft;
            }
        }

        private static AnimationLoopType parseAnimationLoopType(ReadOnlySpan<char> value)
        {
            if (Enum.TryParse(value, out AnimationLoopType parsed) && (uint)parsed <= (uint)AnimationLoopType.LoopOnce)
                return parsed;

            return AnimationLoopType.LoopForever;
        }

        private void handleVariables(string line)
        {
            var pair = SplitKeyVal(line, '=', false);

            if (pair.Key.Length == 0 || pair.Key[0] != '$')
                allVariablesStartWithDollar = false;

            if (variableIndices.TryGetValue(pair.Key, out int existingIndex))
            {
                variableList[existingIndex] = (pair.Key, pair.Value);
            }
            else
            {
                variableIndices[pair.Key] = variableList.Count;
                variableList.Add((pair.Key, pair.Value));
            }
        }

        /// <summary>
        /// Decodes any beatmap variables present in a line into their real values.
        /// </summary>
        /// <remarks>
        /// Each defined variable is substituted a single time. Storyboard variables are plain text
        /// substitutions and are not expected to reference other variables, so a single pass resolves
        /// every well-formed reference. This intentionally avoids repeatedly re-scanning the line,
        /// which would otherwise never terminate for a self-referential definition (e.g. <c>$a=x$a</c>).
        /// </remarks>
        /// <seealso href="https://github.com/peppy/osu-stable-reference/blob/c34a74fb61c17c5667486a12548485d1f03baa2e/osu!/GameplayElements/HitObjectManager_LoadSave.cs#L1105-L1110"/>
        /// <param name="line">The line which may contains variables.</param>
        private void decodeVariables(ref string line)
        {
            int count = variableList.Count;
            if (count == 0)
                return;

            int dollarIdx = line.IndexOf('$');
            if (dollarIdx < 0)
                return;

            for (int i = 0; i < count; i++)
            {
                var (key, value) = variableList[i];

                if (allVariablesStartWithDollar)
                {
                    if (line.IndexOf(key, dollarIdx, StringComparison.Ordinal) < 0)
                        continue;

                    line = line.Replace(key, value, StringComparison.Ordinal);

                    dollarIdx = line.IndexOf('$');
                    if (dollarIdx < 0)
                        return;
                }
                else
                {
                    if (line.IndexOf(key, StringComparison.Ordinal) < 0)
                        continue;

                    line = line.Replace(key, value, StringComparison.Ordinal);
                }
            }
        }
    }
}
