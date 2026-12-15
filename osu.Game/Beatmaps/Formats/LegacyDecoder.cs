// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using osu.Framework.Extensions;
using osu.Framework.Logging;
using osu.Game.Audio;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.IO;
using osu.Game.Rulesets.Objects.Legacy;
using osuTK.Graphics;

namespace osu.Game.Beatmaps.Formats
{
    public abstract class LegacyDecoder<T> : Decoder<T>
        where T : new()
    {
        // If this is updated, a new release of `osu-server-beatmap-submission` is required with updated packages.
        // See usage at https://github.com/ppy/osu-server-beatmap-submission/blob/master/osu.Server.BeatmapSubmission/Services/BeatmapPackageParser.cs#L96-L97.
        public const int LATEST_VERSION = 14;

        public const int MAX_COMBO_COLOUR_COUNT = 8;

        /// <summary>
        /// The .osu format (beatmap) version.
        ///
        /// osu!stable's versions end at <see cref="LATEST_VERSION"/>.
        /// osu!lazer's versions starts at <see cref="LegacyBeatmapEncoder.FIRST_LAZER_VERSION"/>.
        /// </summary>
        protected readonly int FormatVersion;

        protected LegacyDecoder(int version)
        {
            FormatVersion = version;
        }

        /// <summary>
        /// Whether this decoder overrides <see cref="ParseLine(T, Section, ReadOnlySpan{char}, bool)"/> to avoid per-line string allocations.
        /// </summary>
        protected virtual bool UsesSpanLineParsing => false;

        protected override void ParseBytesInto(ReadOnlySpan<byte> utf8Bytes, bool isPrimaryStream, T output)
        {
            if (!UsesSpanLineParsing)
            {
                base.ParseBytesInto(utf8Bytes, isPrimaryStream, output);
                return;
            }

            LineBufferedReader.SpanLineReader lineReader = LineBufferedReader.CreateSpanLineReader(utf8Bytes);
            try
            {
                parseSpanReaderInto(ref lineReader, isPrimaryStream, output);
            }
            finally
            {
                lineReader.Dispose();
            }
        }

        protected override void ParseStreamInto(LineBufferedReader stream, bool isPrimaryStream, T output)
        {
            if (UsesSpanLineParsing)
            {
                LineBufferedReader.SpanLineReader lineReader = stream.CreateSpanLineReader();
                try
                {
                    parseSpanReaderInto(ref lineReader, isPrimaryStream, output);
                }
                finally
                {
                    lineReader.Dispose();
                }

                return;
            }

            Section section = Section.General;
            bool skipSection = ShouldSkipSection(section);
            int lineNumber = 0;
            string? strLine;

            while ((strLine = stream.ReadLine()) != null)
            {
                lineNumber++;

                if (ShouldSkipLine(strLine))
                    continue;

                if (skipSection)
                {
                    if (strLine.Length > 0 && strLine[0] != '[' && !char.IsWhiteSpace(strLine[0]))
                        continue;

                    ReadOnlySpan<char> trimmedStart = strLine.AsSpan().TrimStart();
                    if (!trimmedStart.StartsWith('['))
                        continue;
                }

                if (section != Section.Metadata)
                {
                    // comments should not be stripped from metadata lines, as the song metadata may contain "//" as valid data.
                    strLine = StripComments(strLine);
                }

                if (strLine.Length > 0 && char.IsWhiteSpace(strLine[^1]))
                    strLine = strLine.TrimEnd();

                if (strLine.Length >= 2 && strLine[0] == '[' && strLine[^1] == ']')
                {
                    var sectionSpan = strLine.AsSpan(1, strLine.Length - 2);
                    if (!parseSection(sectionSpan, out section))
                        Logger.Log($"Unknown section \"{strLine}\" in \"{output}\"");

                    skipSection = ShouldSkipSection(section);
                    OnBeginNewSection(section);
                    continue;
                }

                if (skipSection)
                    continue;

                try
                {
                    ParseLine(output, section, strLine, isPrimaryStream);
                }
                catch (Exception e)
                {
                    const int line_length_limit = 50;
                    Logger.Log($"Failed to process line {lineNumber} \"{(strLine.Length <= line_length_limit ? strLine : string.Concat(strLine.AsSpan(0, line_length_limit), "…"))}\" into \"{output}\": {e.Message}");
                }
            }
        }

        private void parseSpanReaderInto(ref LineBufferedReader.SpanLineReader lineReader, bool isPrimaryStream, T output)
        {
            Section section = Section.General;
            bool skipSection = ShouldSkipSection(section);
            int lineNumber = 0;

            while (lineReader.TryReadLine(out ReadOnlySpan<char> line))
            {
                lineNumber++;

                if (ShouldSkipLineSpan(line))
                    continue;

                if (skipSection)
                {
                    if (line.Length > 0 && line[0] != '[' && !char.IsWhiteSpace(line[0]))
                        continue;

                    ReadOnlySpan<char> trimmedStart = line.TrimStart();
                    if (!trimmedStart.StartsWith('['))
                        continue;
                }

                if (section != Section.Metadata)
                {
                    // comments should not be stripped from metadata lines, as the song metadata may contain "//" as valid data.
                    line = StripComments(line);
                }

                if (line.Length > 0 && char.IsWhiteSpace(line[^1]))
                    line = line.TrimEnd();

                if (line.Length >= 2 && line[0] == '[' && line[^1] == ']')
                {
                    var sectionSpan = line.Slice(1, line.Length - 2);
                    if (!parseSection(sectionSpan, out section))
                        Logger.Log($"Unknown section \"{line.ToString()}\" in \"{output}\"");

                    skipSection = ShouldSkipSection(section);
                    OnBeginNewSection(section);
                    continue;
                }

                if (skipSection)
                    continue;

                try
                {
                    ParseLine(output, section, line, isPrimaryStream);
                }
                catch (Exception e)
                {
                    const int line_length_limit = 50;
                    Logger.Log($"Failed to process line {lineNumber} \"{(line.Length <= line_length_limit ? line.ToString() : string.Concat(line.Slice(0, line_length_limit), "…"))}\" into \"{output}\": {e.Message}");
                }
            }
        }

        /// <summary>
        /// Whether the specified <see cref="Section"/> should have its lines skipped during parsing.
        /// </summary>
        /// <param name="section">The current section.</param>
        /// <returns><c>true</c> if lines in this section should be skipped; otherwise, <c>false</c>.</returns>
        protected virtual bool ShouldSkipSection(Section section) => false;

        protected virtual bool ShouldSkipLine(string line) => ShouldSkipLineSpan(line.AsSpan());

        protected static bool ShouldSkipLineSpan(ReadOnlySpan<char> line)
        {
            if (line.Length == 0)
                return true;

            char first = line[0];
            if (first == '/' && line.Length >= 2 && line[1] == '/')
                return true;

            if (char.IsWhiteSpace(first))
            {
                ReadOnlySpan<char> span = line.TrimStart();
                return span.IsEmpty || span.StartsWith("//");
            }

            return false;
        }

        /// <summary>
        /// Invoked when a new <see cref="Section"/> has been entered.
        /// </summary>
        /// <param name="section">The entered <see cref="Section"/>.</param>
        protected virtual void OnBeginNewSection(Section section)
        {
        }

        protected virtual void ParseLine(T output, Section section, ReadOnlySpan<char> line, bool isPrimaryStream)
        {
            switch (section)
            {
                case Section.Colours:
                    HandleColours(output, line, false);
                    return;
            }
        }

        protected virtual void ParseLine(T output, Section section, string line, bool isPrimaryStream)
        {
            switch (section)
            {
                case Section.Colours:
                    HandleColours(output, line.AsSpan(), false);
                    return;
            }
        }

        protected static ReadOnlySpan<char> StripComments(ReadOnlySpan<char> line)
        {
            int index = line.IndexOf('/');
            while (index >= 0 && index + 1 < line.Length)
            {
                if (line[index + 1] == '/')
                    return index > 0 ? line[..index] : line;

                int next = line[(index + 1)..].IndexOf('/');
                if (next < 0)
                    break;

                index += 1 + next;
            }

            return line;
        }

        protected string StripComments(string line)
        {
            int index = line.IndexOf("//", StringComparison.Ordinal);
            if (index > 0)
                return line[..index];

            return line;
        }

        private Color4 convertSettingStringToColor4(ReadOnlySpan<char> valSpan, bool allowAlpha, ReadOnlySpan<char> originalValue)
        {
            Span<Range> split = stackalloc Range[5];
            int count = valSpan.Split(split, ',');

            if (count != 3 && count != 4)
                throw new InvalidOperationException($@"Color specified in incorrect format (should be R,G,B or R,G,B,A): {originalValue.ToString()}");

            Color4 colour;

            try
            {
                byte alpha = allowAlpha && count == 4 ? byte.Parse(valSpan[split[3]].Trim(), CultureInfo.InvariantCulture) : (byte)255;
                colour = new Color4(
                    byte.Parse(valSpan[split[0]].Trim(), CultureInfo.InvariantCulture),
                    byte.Parse(valSpan[split[1]].Trim(), CultureInfo.InvariantCulture),
                    byte.Parse(valSpan[split[2]].Trim(), CultureInfo.InvariantCulture),
                    alpha);
            }
            catch
            {
                throw new InvalidOperationException(@"Color must be specified with 8-bit integer components");
            }

            return colour;
        }

        public readonly ref struct KeyValueSpan
        {
            public readonly ReadOnlySpan<char> Key;
            public readonly ReadOnlySpan<char> Value;

            public KeyValueSpan(ReadOnlySpan<char> key, ReadOnlySpan<char> value)
            {
                Key = key;
                Value = value;
            }

            public void Deconstruct(out ReadOnlySpan<char> key, out ReadOnlySpan<char> value)
            {
                key = Key;
                value = Value;
            }
        }

        protected void HandleColours<TModel>(TModel output, string line, bool allowAlpha) => HandleColours(output, line.AsSpan(), allowAlpha);

        protected void HandleColours<TModel>(TModel output, ReadOnlySpan<char> line, bool allowAlpha)
        {
            var (key, val) = SplitKeyVal(line);

            Color4 colour = convertSettingStringToColor4(val, allowAlpha, line);

            bool isCombo = key.StartsWith(@"Combo", StringComparison.Ordinal)
                           && int.TryParse(key.Length > 5 ? key[5..] : default, CultureInfo.InvariantCulture, out int comboIndex)
                           && comboIndex >= 1 && comboIndex <= MAX_COMBO_COLOUR_COUNT;

            if (isCombo)
            {
                if (!(output is IHasComboColours tHasComboColours)) return;

                tHasComboColours.CustomComboColours.Add(colour);
            }
            else
            {
                if (!(output is IHasCustomColours tHasCustomColours)) return;

                tHasCustomColours.CustomColours[key.ToString()] = colour;
            }
        }

        protected static KeyValueSpan SplitKeyVal(ReadOnlySpan<char> line, char separator = ':', bool shouldTrim = true)
        {
            int sepIndex = line.IndexOf(separator);

            if (sepIndex < 0)
            {
                var singleKey = shouldTrim ? line.Trim() : line;
                return new KeyValueSpan(singleKey, ReadOnlySpan<char>.Empty);
            }

            var key = shouldTrim ? line.Slice(0, sepIndex).Trim() : line.Slice(0, sepIndex);
            var val = shouldTrim ? line.Slice(sepIndex + 1).Trim() : line.Slice(sepIndex + 1);

            return new KeyValueSpan(key, val);
        }

        protected KeyValuePair<string, string> SplitKeyVal(string line, char separator = ':', bool shouldTrim = true)
        {
            int sepIndex = line.IndexOf(separator);

            if (sepIndex < 0)
            {
                string singleKey = shouldTrim ? line.Trim() : line;
                return new KeyValuePair<string, string>(singleKey, string.Empty);
            }

            string key = shouldTrim ? line.AsSpan(0, sepIndex).Trim().ToString() : line.Substring(0, sepIndex);
            string val = shouldTrim ? line.AsSpan(sepIndex + 1).Trim().ToString() : line.Substring(sepIndex + 1);

            return new KeyValuePair<string, string>(key, val);
        }

        protected string CleanFilename(string path) => CleanFilename(path.AsSpan());

        protected static string CleanFilename(ReadOnlySpan<char> path)
        {
            ReadOnlySpan<char> trimmed = path.Trim('"');
            if (trimmed.IsEmpty)
                return string.Empty;

            if (trimmed.IndexOf('\\') < 0)
                return trimmed.ToString();

            // User error which is supported by stable (https://github.com/ppy/osu/issues/21204)
            char[]? rented = null;
            Span<char> buffer = trimmed.Length <= 256 ? stackalloc char[trimmed.Length] : (rented = System.Buffers.ArrayPool<char>.Shared.Rent(trimmed.Length));

            try
            {
                int written = 0;

                for (int i = 0; i < trimmed.Length; i++)
                {
                    char c = trimmed[i];

                    if (c == '\\')
                    {
                        if (i + 1 < trimmed.Length && trimmed[i + 1] == '\\')
                            i++;

                        buffer[written++] = '/';
                    }
                    else
                    {
                        buffer[written++] = c;
                    }
                }

                return new string(buffer[..written]);
            }
            finally
            {
                if (rented != null)
                    System.Buffers.ArrayPool<char>.Shared.Return(rented);
            }
        }

        private static bool parseSection(ReadOnlySpan<char> span, out Section section)
        {
            switch (span)
            {
                case "HitObjects":
                    section = Section.HitObjects;
                    return true;

                case "TimingPoints":
                    section = Section.TimingPoints;
                    return true;

                case "Events":
                    section = Section.Events;
                    return true;

                case "Difficulty":
                    section = Section.Difficulty;
                    return true;

                case "General":
                    section = Section.General;
                    return true;

                case "Metadata":
                    section = Section.Metadata;
                    return true;

                case "Editor":
                    section = Section.Editor;
                    return true;

                case "Colours":
                    section = Section.Colours;
                    return true;

                case "Variables":
                    section = Section.Variables;
                    return true;

                case "Fonts":
                    section = Section.Fonts;
                    return true;

                case "CatchTheBeat":
                    section = Section.CatchTheBeat;
                    return true;

                case "Mania":
                    section = Section.Mania;
                    return true;

                default:
                    return Enum.TryParse(span, out section);
            }
        }

        public enum Section
        {
            General,
            Editor,
            Metadata,
            Difficulty,
            Events,
            TimingPoints,
            Colours,
            HitObjects,
            Variables,
            Fonts,
            CatchTheBeat,
            Mania,
        }

        internal class LegacySampleControlPoint : SampleControlPoint, IEquatable<LegacySampleControlPoint>
        {
            public int CustomSampleBank;

            private HitSampleInfo? cachedAppliedNormal;
            private HitSampleInfo? cachedAppliedLayeredNormal;
            private HitSampleInfo? cachedAppliedFinish;
            private HitSampleInfo? cachedAppliedWhistle;
            private HitSampleInfo? cachedAppliedClap;
            private Dictionary<ConvertHitObjectParser.LegacyHitSampleInfo, HitSampleInfo>? cachedAppliedCustom;

            public override HitSampleInfo ApplyTo(HitSampleInfo hitSampleInfo)
            {
                if (hitSampleInfo is ConvertHitObjectParser.LegacyHitSampleInfo legacy)
                {
                    if (ReferenceEquals(legacy, ConvertHitObjectParser.default_normal_sample))
                        return cachedAppliedNormal ??= applyToInternal(legacy);

                    if (ReferenceEquals(legacy, ConvertHitObjectParser.default_layered_normal_sample))
                        return cachedAppliedLayeredNormal ??= applyToInternal(legacy);

                    if (ReferenceEquals(legacy, ConvertHitObjectParser.default_finish_sample))
                        return cachedAppliedFinish ??= applyToInternal(legacy);

                    if (ReferenceEquals(legacy, ConvertHitObjectParser.default_whistle_sample))
                        return cachedAppliedWhistle ??= applyToInternal(legacy);

                    if (ReferenceEquals(legacy, ConvertHitObjectParser.default_clap_sample))
                        return cachedAppliedClap ??= applyToInternal(legacy);

                    cachedAppliedCustom ??= new Dictionary<ConvertHitObjectParser.LegacyHitSampleInfo, HitSampleInfo>(4, ReferenceEqualityComparer.Instance);
                    if (!cachedAppliedCustom.TryGetValue(legacy, out var applied))
                    {
                        applied = applyToInternal(legacy);
                        cachedAppliedCustom[legacy] = applied;
                    }

                    return applied;
                }

                return base.ApplyTo(hitSampleInfo);
            }

            private HitSampleInfo applyToInternal(ConvertHitObjectParser.LegacyHitSampleInfo legacy)
            {
                int targetCustomSampleBank = legacy.CustomSampleBank > 0 ? legacy.CustomSampleBank : CustomSampleBank;
                int targetVolume = legacy.Volume > 0 ? legacy.Volume : SampleVolume;
                string targetBank = legacy.BankSpecified ? legacy.Bank : SampleBank;

                if (legacy.BankSpecified && targetCustomSampleBank == legacy.CustomSampleBank && targetVolume == legacy.Volume && targetBank == legacy.Bank)
                    return legacy;

                return legacy.With(
                    newCustomSampleBank: targetCustomSampleBank,
                    newVolume: targetVolume,
                    newBank: targetBank
                );
            }

            public override ControlPoint DeepClone()
            {
                var copy = new LegacySampleControlPoint
                {
                    SampleBank = SampleBank,
                    SampleVolume = SampleVolume,
                    CustomSampleBank = CustomSampleBank,
                };
                copy.SetTimeDirect(Time);
                return copy;
            }

            public override bool IsRedundant(ControlPoint? existing)
                => base.IsRedundant(existing)
                   && existing is LegacySampleControlPoint existingSample
                   && CustomSampleBank == existingSample.CustomSampleBank;

            public override void CopyFrom(ControlPoint other)
            {
                base.CopyFrom(other);

                CustomSampleBank = ((LegacySampleControlPoint)other).CustomSampleBank;
                ResetAppliedCache();
            }

            internal void ClearCustomAppliedCache()
            {
                cachedAppliedCustom = null;
            }

            internal void ResetAppliedCache()
            {
                cachedAppliedNormal = null;
                cachedAppliedLayeredNormal = null;
                cachedAppliedFinish = null;
                cachedAppliedWhistle = null;
                cachedAppliedClap = null;
                cachedAppliedCustom?.Clear();
            }

            public override bool Equals(ControlPoint? other)
                => other is LegacySampleControlPoint otherLegacySampleControlPoint
                   && Equals(otherLegacySampleControlPoint);

            public bool Equals(LegacySampleControlPoint? other)
                => base.Equals(other)
                   && CustomSampleBank == other.CustomSampleBank;

            // ReSharper disable once NonReadonlyMemberInGetHashCode
            public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), CustomSampleBank);
        }
    }
}
