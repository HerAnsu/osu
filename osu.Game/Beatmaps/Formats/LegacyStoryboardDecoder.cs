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

        private readonly Dictionary<string, string> variables = new Dictionary<string, string>();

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

        protected override Storyboard CreateTemplateObject()
        {
            var sb = base.CreateTemplateObject();

            var beatmap = new Beatmap();
            LegacyBeatmapDecoder.ApplyLegacyDefaults(beatmap);
            sb.Beatmap = beatmap;

            return sb;
        }

        protected override void ParseStreamInto(LineBufferedReader stream, bool isPrimaryStream, Storyboard storyboard)
        {
            this.storyboard = storyboard;
            base.ParseStreamInto(stream, isPrimaryStream, storyboard);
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
                            string path = CleanFilename(content[split[2]].ToString());

                            // See handling in LegacyBeatmapDecoder for the special case where a video type is used but
                            // the file extension is not a valid video.
                            //
                            // This avoids potential weird crashes when ffmpeg attempts to parse an image file as a video
                            // (see https://github.com/ppy/osu/issues/22829#issuecomment-1465552451).
                            if (!SupportedExtensions.IsVideoExtension(Path.GetExtension(path.AsSpan())))
                                break;

                            storyboard.GetLayer("Video").Add(storyboardSprite = new StoryboardVideo(source, path, offset));
                            break;
                        }

                        case LegacyEventType.Sprite:
                        {
                            string layer = parseLayer(content[split[1]]);
                            var origin = parseOrigin(content[split[2]]);
                            string path = CleanFilename(content[split[3]].ToString());
                            float x = Parsing.ParseFloat(content[split[4]], Parsing.MAX_COORDINATE_VALUE);
                            float y = Parsing.ParseFloat(content[split[5]], Parsing.MAX_COORDINATE_VALUE);
                            storyboardSprite = new StoryboardSprite(source, path, origin, new Vector2(x, y));
                            storyboard.GetLayer(layer).Add(storyboardSprite);
                            break;
                        }

                        case LegacyEventType.Animation:
                        {
                            string layer = parseLayer(content[split[1]]);
                            var origin = parseOrigin(content[split[2]]);
                            string path = CleanFilename(content[split[3]].ToString());
                            float x = Parsing.ParseFloat(content[split[4]], Parsing.MAX_COORDINATE_VALUE);
                            float y = Parsing.ParseFloat(content[split[5]], Parsing.MAX_COORDINATE_VALUE);
                            int frameCount = Parsing.ParseInt(content[split[6]]);
                            double frameDelay = Parsing.ParseDouble(content[split[7]]);

                            if (FormatVersion < 6)
                                // this is random as hell but taken straight from osu-stable.
                                frameDelay = Math.Round(0.015 * frameDelay) * 1.186 * (1000 / 60f);

                            var loopType = splitCount > 8 ? parseAnimationLoopType(content[split[8]]) : AnimationLoopType.LoopForever;
                            storyboardSprite = new StoryboardAnimation(source, path, origin, new Vector2(x, y), frameCount, frameDelay, loopType);
                            storyboard.GetLayer(layer).Add(storyboardSprite);
                            break;
                        }

                        case LegacyEventType.Sample:
                        {
                            double time = Parsing.ParseDouble(content[split[1]]);
                            string layer = parseLayer(content[split[2]]);
                            string path = CleanFilename(content[split[3]].ToString());
                            float volume = splitCount > 4 ? Parsing.ParseFloat(content[split[4]]) : 100;
                            storyboard.GetLayer(layer).Add(new StoryboardSampleInfo(source, path, time, (int)volume));
                            break;
                        }
                    }
                }
                else
                {
                    if (depth < 2)
                        currentCommandsGroup = storyboardSprite?.Commands;

                    ReadOnlySpan<char> commandType = content[split[0]];

                    if (commandType.SequenceEqual("T"))
                    {
                        string triggerName = content[split[1]].ToString();
                        double startTime = splitCount > 2 ? Parsing.ParseDouble(content[split[2]]) : double.MinValue;
                        double endTime = splitCount > 3 ? Parsing.ParseDouble(content[split[3]]) : double.MaxValue;
                        // negation as per https://github.com/peppy/osu-stable-reference/blob/c34a74fb61c17c5667486a12548485d1f03baa2e/osu!/GameplayElements/HitObjectManager_LoadSave.cs#L736
                        int groupNumber = splitCount > 4 ? -Parsing.ParseInt(content[split[4]]) : 0;
                        currentCommandsGroup = storyboardSprite?.AddTriggerGroup(triggerName, startTime, endTime, groupNumber);
                    }
                    else if (commandType.SequenceEqual("L"))
                    {
                        double startTime = Parsing.ParseDouble(content[split[1]]);
                        int repeatCount = Parsing.ParseInt(content[split[2]]);
                        currentCommandsGroup = storyboardSprite?.AddLoopingGroup(startTime, Math.Max(0, repeatCount - 1));
                    }
                    else
                    {
                        ReadOnlySpan<char> endTimeSpan = content[split[3]];
                        if (endTimeSpan.IsEmpty)
                            endTimeSpan = content[split[2]];

                        var easing = (Easing)Parsing.ParseInt(content[split[1]]);
                        double startTime = Parsing.ParseDouble(content[split[2]]);
                        double endTime = Parsing.ParseDouble(endTimeSpan);

                        if (commandType.SequenceEqual("F"))
                        {
                            float startValue = Parsing.ParseFloat(content[split[4]]);
                            float endValue = splitCount > 5 ? Parsing.ParseFloat(content[split[5]]) : startValue;
                            currentCommandsGroup?.AddAlpha(easing, startTime, endTime, startValue, endValue);
                        }
                        else if (commandType.SequenceEqual("S"))
                        {
                            float startValue = Parsing.ParseFloat(content[split[4]]);
                            float endValue = splitCount > 5 ? Parsing.ParseFloat(content[split[5]]) : startValue;
                            currentCommandsGroup?.AddScale(easing, startTime, endTime, startValue, endValue);
                        }
                        else if (commandType.SequenceEqual("V"))
                        {
                            float startX = Parsing.ParseFloat(content[split[4]]);
                            float startY = Parsing.ParseFloat(content[split[5]]);
                            float endX = splitCount > 6 ? Parsing.ParseFloat(content[split[6]]) : startX;
                            float endY = splitCount > 7 ? Parsing.ParseFloat(content[split[7]]) : startY;
                            currentCommandsGroup?.AddVectorScale(easing, startTime, endTime, new Vector2(startX, startY), new Vector2(endX, endY));
                        }
                        else if (commandType.SequenceEqual("R"))
                        {
                            float startValue = Parsing.ParseFloat(content[split[4]]);
                            float endValue = splitCount > 5 ? Parsing.ParseFloat(content[split[5]]) : startValue;
                            currentCommandsGroup?.AddRotation(easing, startTime, endTime, float.RadiansToDegrees(startValue), float.RadiansToDegrees(endValue));
                        }
                        else if (commandType.SequenceEqual("M"))
                        {
                            float startX = Parsing.ParseFloat(content[split[4]]);
                            float startY = Parsing.ParseFloat(content[split[5]]);
                            float endX = splitCount > 6 ? Parsing.ParseFloat(content[split[6]]) : startX;
                            float endY = splitCount > 7 ? Parsing.ParseFloat(content[split[7]]) : startY;
                            currentCommandsGroup?.AddX(easing, startTime, endTime, startX, endX);
                            currentCommandsGroup?.AddY(easing, startTime, endTime, startY, endY);
                        }
                        else if (commandType.SequenceEqual("MX"))
                        {
                            float startValue = Parsing.ParseFloat(content[split[4]]);
                            float endValue = splitCount > 5 ? Parsing.ParseFloat(content[split[5]]) : startValue;
                            currentCommandsGroup?.AddX(easing, startTime, endTime, startValue, endValue);
                        }
                        else if (commandType.SequenceEqual("MY"))
                        {
                            float startValue = Parsing.ParseFloat(content[split[4]]);
                            float endValue = splitCount > 5 ? Parsing.ParseFloat(content[split[5]]) : startValue;
                            currentCommandsGroup?.AddY(easing, startTime, endTime, startValue, endValue);
                        }
                        else if (commandType.SequenceEqual("C"))
                        {
                            float startRed = Parsing.ParseFloat(content[split[4]]);
                            float startGreen = Parsing.ParseFloat(content[split[5]]);
                            float startBlue = Parsing.ParseFloat(content[split[6]]);
                            float endRed = splitCount > 7 ? Parsing.ParseFloat(content[split[7]]) : startRed;
                            float endGreen = splitCount > 8 ? Parsing.ParseFloat(content[split[8]]) : startGreen;
                            float endBlue = splitCount > 9 ? Parsing.ParseFloat(content[split[9]]) : startBlue;
                            currentCommandsGroup?.AddColour(easing, startTime, endTime,
                                new Color4(startRed / 255f, startGreen / 255f, startBlue / 255f, 1),
                                new Color4(endRed / 255f, endGreen / 255f, endBlue / 255f, 1));
                        }
                        else if (commandType.SequenceEqual("P"))
                        {
                            ReadOnlySpan<char> type = content[split[4]];

                            if (type.SequenceEqual("A"))
                            {
                                currentCommandsGroup?.AddBlendingParameters(easing, startTime, endTime, BlendingParameters.Additive,
                                    startTime == endTime ? BlendingParameters.Additive : BlendingParameters.Inherit);
                            }
                            else if (type.SequenceEqual("H"))
                            {
                                currentCommandsGroup?.AddFlipH(easing, startTime, endTime, true, startTime == endTime);
                            }
                            else if (type.SequenceEqual("V"))
                            {
                                currentCommandsGroup?.AddFlipV(easing, startTime, endTime, true, startTime == endTime);
                            }
                        }
                        else
                        {
                            throw new InvalidDataException($@"Unknown command type: {commandType}");
                        }
                    }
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
            variables[pair.Key] = pair.Value;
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
            if (variables.Count == 0 || !line.Contains('$'))
                return;

            foreach (var v in variables)
                line = line.Replace(v.Key, v.Value);
        }
    }
}
