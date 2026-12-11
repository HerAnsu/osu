// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using osu.Game.Beatmaps.Formats;

namespace osu.Game.Skinning
{
    public class LegacyManiaSkinDecoder : LegacyDecoder<List<LegacyManiaSkinConfiguration>>
    {
        public LegacyManiaSkinDecoder()
            : base(1)
        {
        }

        protected override bool UsesSpanLineParsing => true;

        protected override bool ShouldSkipSection(Section section) => section != Section.Mania;

        private readonly List<string> pendingLines = new List<string>();
        private LegacyManiaSkinConfiguration currentConfig;

        protected override void OnBeginNewSection(Section section)
        {
            base.OnBeginNewSection(section);

            // If a new section is reached with pending lines remaining, they can all be discarded as there isn't a valid configuration to parse them into.
            pendingLines.Clear();
            currentConfig = null;
        }

        protected override void ParseLine(List<LegacyManiaSkinConfiguration> output, Section section, string line, bool isPrimaryStream)
            => ParseLine(output, section, line.AsSpan(), isPrimaryStream);

        protected override void ParseLine(List<LegacyManiaSkinConfiguration> output, Section section, ReadOnlySpan<char> line, bool isPrimaryStream)
        {
            switch (section)
            {
                case Section.Mania:
                    var (key, val) = SplitKeyVal(line);

                    switch (key)
                    {
                        case "Keys":
                            currentConfig = new LegacyManiaSkinConfiguration(int.Parse(val, CultureInfo.InvariantCulture));

                            // Silently ignore duplicate configurations.
                            bool exists = false;
                            for (int i = 0; i < output.Count; i++)
                            {
                                if (output[i].Keys == currentConfig.Keys)
                                {
                                    exists = true;
                                    break;
                                }
                            }

                            if (!exists)
                                output.Add(currentConfig);

                            // All existing lines can be flushed now that we have a valid configuration.
                            if (pendingLines.Count > 0)
                                flushPendingLines();
                            break;

                        default:
                            if (currentConfig != null)
                                parseManiaLine(line, key, val);
                            else
                                pendingLines.Add(line.ToString());
                            break;
                    }

                    break;
            }
        }

        private void flushPendingLines()
        {
            Debug.Assert(currentConfig != null);

            for (int i = 0; i < pendingLines.Count; i++)
            {
                ReadOnlySpan<char> line = pendingLines[i].AsSpan();
                var (key, val) = SplitKeyVal(line);
                parseManiaLine(line, key, val);
            }

            pendingLines.Clear();
        }

        private void parseManiaLine(ReadOnlySpan<char> line, ReadOnlySpan<char> key, ReadOnlySpan<char> val)
        {
            switch (key)
            {
                case "ColumnLineWidth":
                    parseArrayValue(val, currentConfig.ColumnLineWidth, false);
                    break;

                case "ColumnSpacing":
                    parseArrayValue(val, currentConfig.ColumnSpacing);
                    break;

                case "ColumnWidth":
                    parseArrayValue(val, currentConfig.ColumnWidth);
                    break;

                case "BarlineHeight":
                    currentConfig.BarLineHeight = float.Parse(val, CultureInfo.InvariantCulture);
                    break;

                case "HitPosition":
                    currentConfig.HitPosition = (480 - Math.Clamp(float.Parse(val, CultureInfo.InvariantCulture), 240, 480)) * LegacySkin.STABLE_MAGIC_SCALE_FACTOR;
                    break;

                case "LightPosition":
                    currentConfig.LightPosition = (480 - float.Parse(val, CultureInfo.InvariantCulture)) * LegacySkin.STABLE_MAGIC_SCALE_FACTOR;
                    break;

                case "ComboPosition":
                    currentConfig.ComboPosition = float.Parse(val, CultureInfo.InvariantCulture) * LegacySkin.STABLE_MAGIC_SCALE_FACTOR;
                    break;

                case "ScorePosition":
                    currentConfig.ScorePosition = float.Parse(val, CultureInfo.InvariantCulture) * LegacySkin.STABLE_MAGIC_SCALE_FACTOR;
                    break;

                case "JudgementLine":
                    currentConfig.ShowJudgementLine = val.SequenceEqual("1");
                    break;

                case "KeysUnderNotes":
                    currentConfig.KeysUnderNotes = val.SequenceEqual("1");
                    break;

                case "LightingNWidth":
                    parseArrayValue(val, currentConfig.ExplosionWidth);
                    break;

                case "LightingLWidth":
                    parseArrayValue(val, currentConfig.HoldNoteLightWidth);
                    break;

                case "NoteBodyStyle":
                    if (Enum.TryParse<LegacyManiaSkinConfiguration.LegacyNoteBodyStyle>(val, out var style))
                        currentConfig.NoteBodyStyle = style;
                    break;

                case "WidthForNoteHeightScale":
                    currentConfig.WidthForNoteHeightScale = float.Parse(val, CultureInfo.InvariantCulture) * LegacySkin.STABLE_MAGIC_SCALE_FACTOR;
                    break;

                case "LightFramePerSecond":
                    int lightFramePerSecond = int.Parse(val, CultureInfo.InvariantCulture);
                    currentConfig.LightFramePerSecond = lightFramePerSecond > 0 ? lightFramePerSecond : 24;
                    break;

                case @"SpecialStyle":
                    if (Enum.TryParse<LegacyManiaSkinConfiguration.LegacySpecialStyle>(val, out var specialStyle))
                        currentConfig.SpecialStyle = specialStyle;
                    break;

                case @"ColumnStart":
                    currentConfig.ColumnStart = float.Parse(val, CultureInfo.InvariantCulture); // TODO: likely needs POSITION_SCALE_FACTOR
                    break;

                case @"ColumnRight":
                    currentConfig.ColumnRight = float.Parse(val, CultureInfo.InvariantCulture); // TODO: likely needs POSITION_SCALE_FACTOR
                    break;

                case @"UpsideDown":
                    currentConfig.UpsideDown = val.SequenceEqual("1");
                    break;

                case @"SeparateScore":
                    currentConfig.SeparateScore = val.SequenceEqual("1");
                    break;

                case @"SplitStages":
                    currentConfig.SplitStages = val.SequenceEqual("1");
                    break;

                case @"StageSeparation":
                    currentConfig.StageSeparation = float.Parse(val, CultureInfo.InvariantCulture);
                    break;

                case @"ComboBurstStyle":
                    if (Enum.TryParse<LegacyManiaSkinConfiguration.LegacyComboBurstStyle>(val, out var comboBurstStyle))
                        currentConfig.ComboBurstStyle = comboBurstStyle;
                    break;

                default:
                    if (key.StartsWith("Colour", StringComparison.Ordinal))
                    {
                        HandleColours(currentConfig, line, true);
                    }
                    else if (key.StartsWith("NoteImage", StringComparison.Ordinal)
                             || key.StartsWith("KeyImage", StringComparison.Ordinal)
                             || key.StartsWith("Hit", StringComparison.Ordinal)
                             || key.StartsWith("Stage", StringComparison.Ordinal)
                             || key.StartsWith("Lighting", StringComparison.Ordinal)
                             || key.SequenceEqual(@"WarningArrow"))
                    {
                        currentConfig.ImageLookups[key.ToString()] = val.ToString();
                    }
                    else if (key.StartsWith(@"KeyFlipWhenUpsideDown", StringComparison.Ordinal)
                             || key.StartsWith(@"NoteFlipWhenUpsideDown", StringComparison.Ordinal))
                    {
                        currentConfig.FlipSettings[key.ToString()] = val.ToString();
                    }

                    break;
            }
        }

        private void parseArrayValue(ReadOnlySpan<char> value, float[] output, bool applyScaleFactor = true)
        {
            int index = 0;

            while (index < output.Length)
            {
                int commaIdx = value.IndexOf(',');
                ReadOnlySpan<char> part = commaIdx >= 0 ? value[..commaIdx] : value;

                if (!float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedValue))
                    // some skins may provide incorrect entries in array values. to match stable behaviour, read such entries as zero.
                    // see: https://github.com/ppy/osu/issues/26464, stable code: https://github.com/peppy/osu-stable-reference/blob/3ea48705eb67172c430371dcfc8a16a002ed0d3d/osu!/Graphics/Skinning/Components/Section.cs#L134-L137
                    parsedValue = 0;

                if (applyScaleFactor)
                    parsedValue *= LegacySkin.STABLE_MAGIC_SCALE_FACTOR;

                output[index++] = parsedValue;

                if (commaIdx < 0)
                    break;

                value = value[(commaIdx + 1)..];
            }
        }
    }
}
