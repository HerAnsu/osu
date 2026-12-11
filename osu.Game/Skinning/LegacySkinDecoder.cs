// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Globalization;
using osu.Game.Beatmaps.Formats;

namespace osu.Game.Skinning
{
    public class LegacySkinDecoder : LegacyDecoder<SkinConfiguration>
    {
        public LegacySkinDecoder()
            : base(1)
        {
        }

        protected override bool UsesSpanLineParsing => true;

        protected override bool ShouldSkipSection(Section section) =>
            section is Section.HitObjects or Section.TimingPoints or Section.Difficulty or Section.Editor or Section.Metadata or Section.Events or Section.Variables;

        protected override void ParseLine(SkinConfiguration skin, Section section, string line, bool isPrimaryStream)
            => ParseLine(skin, section, line.AsSpan(), isPrimaryStream);

        protected override void ParseLine(SkinConfiguration skin, Section section, ReadOnlySpan<char> line, bool isPrimaryStream)
        {
            if (section != Section.Colours)
            {
                var (key, val) = SplitKeyVal(line);

                switch (section)
                {
                    case Section.General:
                        switch (key)
                        {
                            case @"Name":
                                skin.SkinInfo.Name = val.ToString();
                                return;

                            case @"Author":
                                skin.SkinInfo.Creator = val.ToString();
                                return;

                            case @"Version":
                                if (val.SequenceEqual("latest"))
                                {
                                    skin.LegacyVersion = SkinConfiguration.LATEST_VERSION;
                                    skin.IsLatestVersion = true;
                                }
                                else if (decimal.TryParse(val, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal version))
                                {
                                    skin.LegacyVersion = version;
                                    skin.IsLatestVersion = false;
                                }

                                return;
                        }

                        break;

                    // osu!catch section only has colour settings
                    // so no harm in handling the entire section
                    case Section.CatchTheBeat:
                        HandleColours(skin, line, true);
                        return;

                    case Section.Fonts:
                    case Section.Mania:
                        break;

                    default:
                        return;
                }

                if (!key.IsEmpty)
                    skin.ConfigDictionary[key.ToString()] = val.ToString();
            }

            base.ParseLine(skin, section, line, isPrimaryStream);
        }

        public override SkinConfiguration CreateTemplateObject()
        {
            var config = base.CreateTemplateObject();
            config.LegacyVersion = 1.0m;
            config.IsLatestVersion = false;
            return config;
        }
    }
}
