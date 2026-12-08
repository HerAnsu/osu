// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using osu.Game.Beatmaps.Formats;
using osuTK.Graphics;

namespace osu.Game.Skinning
{
    public class LegacySkinEncoder
    {
        private static readonly string[] combo_keys = ["Combo1", "Combo2", "Combo3", "Combo4", "Combo5", "Combo6", "Combo7", "Combo8"];

        private readonly Skin skin;

        public LegacySkinEncoder(Skin skin)
        {
            this.skin = skin;
        }

        public void Encode(TextWriter textWriter)
        {
            // https://github.com/peppy/osu-stable-reference/blob/0b8b19af621dbb282773c22b36cc0453942b98d8/osu!/Graphics/Skinning/SkinOsu.cs#L147-L192

            var config = skin.Configuration;
            var configDict = config.ConfigDictionary;

            textWriter.WriteLine(@"[General]");
            writeValue(textWriter, @"Name", config.SkinInfo.Name);
            writeValue(textWriter, @"Author", config.SkinInfo.Creator);

            // the reason why the keys are manually enumerated here rather than just iterating over `skin.Configuration.ConfigDictionary`
            // is that the skin decoder generally just dumps anything and everything that looks like a variable, from *any* section, into `ConfigDictionary`.
            // therefore, there is no way to tell what data came from which section, unless:
            // (a) the keys are manually enumerated, or
            // (b) the information about the originating section is somehow added to `ConfigDictionary`.
            writeGenericValue(textWriter, configDict, @"SliderBallFlip");
            writeGenericValue(textWriter, configDict, @"CursorRotate");
            writeGenericValue(textWriter, configDict, @"CursorExpand");
            writeGenericValue(textWriter, configDict, @"CursorCentre");
            writeGenericValue(textWriter, configDict, @"SliderBallFrames");
            writeGenericValue(textWriter, configDict, @"HitCircleOverlayAboveNumber");
            writeGenericValue(textWriter, configDict, @"HitCircleOverlayAboveNumer");
            writeGenericValue(textWriter, configDict, @"SpinnerFrequencyModulate");
            writeGenericValue(textWriter, configDict, @"LayeredHitSounds");
            writeGenericValue(textWriter, configDict, @"SpinnerFadePlayfield");
            writeGenericValue(textWriter, configDict, @"SpinnerNoBlink");
            writeGenericValue(textWriter, configDict, @"AllowSliderBallTint");
            writeGenericValue(textWriter, configDict, @"AnimationFramerate");
            writeGenericValue(textWriter, configDict, @"CursorTrailRotate");
            writeGenericValue(textWriter, configDict, @"CustomComboBurstSounds");
            writeGenericValue(textWriter, configDict, @"ComboBurstRandom");
            writeGenericValue(textWriter, configDict, @"SliderStyle");

            if (config.IsLatestVersion)
                writeValue(textWriter, @"Version", @"latest");
            else if (config.LegacyVersion is decimal legacyVersion)
                writeDecimalValue(textWriter, @"Version", legacyVersion);

            textWriter.WriteLine();
            textWriter.WriteLine(@"[Colours]");

            var comboColours = config.CustomComboColours;
            int comboCount = Math.Min(comboColours.Count, LegacyDecoder<SkinConfiguration>.MAX_COMBO_COLOUR_COUNT);

            for (int i = 0; i < comboCount; ++i)
                writeColour(textWriter, combo_keys[i], comboColours[i], allowTransparency: false);

            foreach (var (key, customColour) in config.CustomColours)
                writeColour(textWriter, key, customColour, allowTransparency: false);

            textWriter.WriteLine();
            textWriter.WriteLine(@"[Fonts]");
            writeGenericValue(textWriter, configDict, @"HitCirclePrefix");
            writeGenericValue(textWriter, configDict, @"HitCircleOverlap");
            writeGenericValue(textWriter, configDict, @"ScorePrefix");
            writeGenericValue(textWriter, configDict, @"ComboPrefix");
            writeGenericValue(textWriter, configDict, @"ScoreOverlap");
            writeGenericValue(textWriter, configDict, @"ComboOverlap");

            // https://github.com/peppy/osu-stable-reference/blob/0b8b19af621dbb282773c22b36cc0453942b98d8/osu!/Graphics/Skinning/SkinFruits.cs#L41-L44
            textWriter.WriteLine();
            textWriter.WriteLine(@"[CatchTheBeat]");
            writeGenericColour(textWriter, config.CustomColours, @"HyperDash");
            writeGenericColour(textWriter, config.CustomColours, @"HyperDashAfterImage");
            writeGenericColour(textWriter, config.CustomColours, @"HyperDashFruit");

            // https://github.com/peppy/osu-stable-reference/blob/0b8b19af621dbb282773c22b36cc0453942b98d8/osu!/Graphics/Skinning/SkinMania.cs#L201-L230
            if (skin is LegacySkin legacySkin && legacySkin.ManiaConfigurations.Count > 0)
            {
                foreach (var (keys, maniaConfig) in legacySkin.ManiaConfigurations)
                {
                    textWriter.WriteLine();
                    textWriter.WriteLine(@"[Mania]");
                    writeIntValue(textWriter, @"Keys", keys);
                    writeScaledFloatList(textWriter, @"ColumnWidth", maniaConfig.ColumnWidth, defaultItem: 30, defaultCount: keys);
                    writeFloatList(textWriter, @"ColumnLineWidth", maniaConfig.ColumnLineWidth, defaultItem: 2, defaultCount: keys + 1);
                    writeScaledFloatList(textWriter, @"ColumnSpacing", maniaConfig.ColumnSpacing, defaultItem: 0, defaultCount: keys - 1);
                    writeScaledFloatList(textWriter, @"LightingNWidth", maniaConfig.ExplosionWidth, defaultItem: 0, defaultCount: keys);
                    writeScaledFloatList(textWriter, @"LightingLWidth", maniaConfig.HoldNoteLightWidth, defaultItem: 0, defaultCount: keys);

                    if (maniaConfig.SpecialStyle is { } specialStyle)
                        writeIntValue(textWriter, @"SpecialStyle", (int)specialStyle);

                    writeFloatValue(textWriter, @"ColumnStart", maniaConfig.ColumnStart, defaultValue: 136f);
                    writeFloatValue(textWriter, @"ColumnRight", maniaConfig.ColumnRight, defaultValue: 19f);
                    writeValue(textWriter, @"JudgementLine", maniaConfig.ShowJudgementLine ? @"1" : @"0");
                    writeFloatValue(textWriter, @"BarlineHeight", maniaConfig.BarLineHeight, defaultValue: 1.2f);

                    float hitPosition = 480 - (maniaConfig.HitPosition / LegacySkin.STABLE_MAGIC_SCALE_FACTOR);
                    writeFloatValue(textWriter, @"HitPosition", hitPosition, defaultValue: 402f);

                    float lightPosition = 480 - (maniaConfig.LightPosition / LegacySkin.STABLE_MAGIC_SCALE_FACTOR);
                    writeFloatValue(textWriter, @"LightPosition", lightPosition, defaultValue: 413f);

                    writeFloatValue(textWriter, @"ComboPosition", undoPositionScaleFactor(maniaConfig.ComboPosition), defaultValue: 111f);
                    // NOTE: default is 325 in stable and 300 in lazer. 300 is supplied here so that all lines in the original .ini are written out as they were.
                    writeFloatValue(textWriter, @"ScorePosition", undoPositionScaleFactor(maniaConfig.ScorePosition), defaultValue: 300f);
                    writeValue(textWriter, @"UpsideDown", maniaConfig.UpsideDown ? @"1" : @"0", defaultValue: @"0");
                    writeIntValue(textWriter, @"LightFramePerSecond", maniaConfig.LightFramePerSecond, defaultValue: 60);
                    writeValue(textWriter, @"SeparateScore", maniaConfig.SeparateScore ? @"1" : @"0", defaultValue: @"1");
                    writeValue(textWriter, @"KeysUnderNotes", maniaConfig.KeysUnderNotes ? @"1" : @"0", defaultValue: @"0");
                    writeValue(textWriter, @"SplitStages", maniaConfig.SplitStages ? @"1" : @"0", defaultValue: @"0");
                    writeFloatValue(textWriter, @"StageSeparation", maniaConfig.StageSeparation, defaultValue: 40f);
                    writeFloatValue(textWriter, @"WidthForNoteHeightScale", undoPositionScaleFactor(maniaConfig.WidthForNoteHeightScale), defaultValue: 0f);

                    if (maniaConfig.ComboBurstStyle is { } comboBurstStyle)
                        writeIntValue(textWriter, @"ComboBurstStyle", (int)comboBurstStyle);

                    // https://github.com/peppy/osu-stable-reference/blob/0b8b19af621dbb282773c22b36cc0453942b98d8/osu!/Graphics/Skinning/SkinMania.cs#L92-L117
                    foreach (var (key, value) in maniaConfig.ImageLookups)
                        writeValue(textWriter, key, value);

                    // https://github.com/peppy/osu-stable-reference/blob/0b8b19af621dbb282773c22b36cc0453942b98d8/osu!/Graphics/Skinning/SkinMania.cs#L119-L132
                    foreach (var (key, colour) in maniaConfig.CustomColours)
                        writeColour(textWriter, key, colour);

                    // https://github.com/peppy/osu-stable-reference/blob/0b8b19af621dbb282773c22b36cc0453942b98d8/osu!/Graphics/Skinning/SkinMania.cs#L134-L142
                    foreach (var (key, value) in maniaConfig.FlipSettings)
                        writeValue(textWriter, key, value);

                    // https://github.com/peppy/osu-stable-reference/blob/0b8b19af621dbb282773c22b36cc0453942b98d8/osu!/Graphics/Skinning/SkinMania.cs#L144-L151
                    if (maniaConfig.NoteBodyStyle is { } noteBodyStyle)
                        writeIntValue(textWriter, @"NoteBodyStyle", (int)noteBodyStyle);

                    for (int i = 0; i < keys; ++i)
                    {
                        if (maniaConfig.ColumnNoteBodyStyles[i] is { } colStyle)
                        {
                            textWriter.Write(@"NoteBodyStyle");
                            writeIntSpan(textWriter, i);
                            textWriter.Write(@": ");
                            writeIntSpan(textWriter, (int)colStyle);
                            textWriter.WriteLine();
                        }
                    }
                }
            }
        }

        private static void writeValue(TextWriter textWriter, string key, string? value, string? defaultValue = null)
        {
            if (value != null && (defaultValue == null || value != defaultValue))
            {
                textWriter.Write(key);
                textWriter.Write(@": ");
                textWriter.WriteLine(value);
            }
        }

        private static void writeIntValue(TextWriter textWriter, string key, int value, int? defaultValue = null)
        {
            if (defaultValue != null && value == defaultValue.Value)
                return;

            textWriter.Write(key);
            textWriter.Write(@": ");
            writeIntSpan(textWriter, value);
            textWriter.WriteLine();
        }

        private static void writeFloatValue(TextWriter textWriter, string key, float value, float? defaultValue = null)
        {
            if (defaultValue != null && value == defaultValue.Value)
                return;

            Span<char> buf = stackalloc char[32];
            if (value.TryFormat(buf, out int written, default, CultureInfo.InvariantCulture))
            {
                textWriter.Write(key);
                textWriter.Write(@": ");
                textWriter.WriteLine(buf[..written]);
            }
            else
            {
                writeValue(textWriter, key, value.ToString(CultureInfo.InvariantCulture));
            }
        }

        private static void writeDecimalValue(TextWriter textWriter, string key, decimal value)
        {
            Span<char> buf = stackalloc char[32];
            if (value.TryFormat(buf, out int written, default, CultureInfo.InvariantCulture))
            {
                textWriter.Write(key);
                textWriter.Write(@": ");
                textWriter.WriteLine(buf[..written]);
            }
            else
            {
                writeValue(textWriter, key, value.ToString(CultureInfo.InvariantCulture));
            }
        }

        private static void writeIntSpan(TextWriter textWriter, int value)
        {
            Span<char> buf = stackalloc char[16];
            if (value.TryFormat(buf, out int written, default, CultureInfo.InvariantCulture))
                textWriter.Write(buf[..written]);
            else
                textWriter.Write(value.ToString(CultureInfo.InvariantCulture));
        }

        private static void writeFloatSpan(TextWriter textWriter, float value)
        {
            Span<char> buf = stackalloc char[32];
            if (value.TryFormat(buf, out int written, default, CultureInfo.InvariantCulture))
                textWriter.Write(buf[..written]);
            else
                textWriter.Write(value.ToString(CultureInfo.InvariantCulture));
        }

        private static void writeScaledFloatList(TextWriter textWriter, string key, float[] values, float defaultItem, int defaultCount)
        {
            if (values.Length == defaultCount)
            {
                bool allDefault = true;
                for (int i = 0; i < values.Length; i++)
                {
                    if (undoPositionScaleFactor(values[i]) != defaultItem)
                    {
                        allDefault = false;
                        break;
                    }
                }

                if (allDefault)
                    return;
            }

            textWriter.Write(key);
            textWriter.Write(@": ");

            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0)
                    textWriter.Write(',');
                writeFloatSpan(textWriter, undoPositionScaleFactor(values[i]));
            }

            textWriter.WriteLine();
        }

        private static void writeFloatList(TextWriter textWriter, string key, float[] values, float defaultItem, int defaultCount)
        {
            if (values.Length == defaultCount)
            {
                bool allDefault = true;
                for (int i = 0; i < values.Length; i++)
                {
                    if (values[i] != defaultItem)
                    {
                        allDefault = false;
                        break;
                    }
                }

                if (allDefault)
                    return;
            }

            textWriter.Write(key);
            textWriter.Write(@": ");

            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0)
                    textWriter.Write(',');
                writeFloatSpan(textWriter, values[i]);
            }

            textWriter.WriteLine();
        }

        private static void writeGenericValue(TextWriter textWriter, Dictionary<string, string> dictionary, string key, string? defaultValue = null)
        {
            if (dictionary.TryGetValue(key, out string? value))
                writeValue(textWriter, key, value, defaultValue);
        }

        private static void writeColour(TextWriter textWriter, string key, Color4? colour, Color4? defaultColour = null, bool allowTransparency = true)
        {
            if (colour == null)
                return;

            Color4 c = colour.Value;
            int r = (int)(c.R * 255);
            int g = (int)(c.G * 255);
            int b = (int)(c.B * 255);
            int a = (int)(c.A * 255);

            if (defaultColour is Color4 def)
            {
                bool same = r == (int)(def.R * 255) && g == (int)(def.G * 255) && b == (int)(def.B * 255)
                            && (!allowTransparency || a == (int)(def.A * 255));
                if (same)
                    return;
            }

            textWriter.Write(key);
            textWriter.Write(@": ");
            writeIntSpan(textWriter, r);
            textWriter.Write(',');
            writeIntSpan(textWriter, g);
            textWriter.Write(',');
            writeIntSpan(textWriter, b);

            if (allowTransparency)
            {
                textWriter.Write(',');
                writeIntSpan(textWriter, a);
            }

            textWriter.WriteLine();
        }

        private static void writeGenericColour(TextWriter textWriter, Dictionary<string, Color4> dictionary, string key, Color4? defaultColour = null)
        {
            if (dictionary.TryGetValue(key, out var col))
                writeColour(textWriter, key, col, defaultColour);
        }

        private static float undoPositionScaleFactor(float f) => f / LegacySkin.STABLE_MAGIC_SCALE_FACTOR;
    }
}
