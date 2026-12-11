// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;

namespace osu.Game.Beatmaps.Formats
{
    /// <summary>
    /// A <see cref="LegacyBeatmapDecoder"/> built for difficulty calculation of legacy <see cref="Beatmap"/>s
    /// <remarks>
    /// To use this, the decoder must be registered by the application through <see cref="Register"/>.
    /// Doing so will override any existing <see cref="Beatmap"/> decoders.
    /// </remarks>
    /// </summary>
    public class LegacyDifficultyCalculatorBeatmapDecoder : LegacyBeatmapDecoder
    {
        public LegacyDifficultyCalculatorBeatmapDecoder(int version = LATEST_VERSION)
            : base(version)
        {
            ApplyOffsets = false;
        }

        public new static void Register()
        {
            AddDecoder<Beatmap>(@"osu file format v",
                m => createFromVersionSpan(m),
                m => createFromVersionSpan(m));
            SetFallbackDecoder<Beatmap>(() => new LegacyDifficultyCalculatorBeatmapDecoder());
        }

        private static LegacyDifficultyCalculatorBeatmapDecoder createFromVersionSpan(ReadOnlySpan<char> magic)
        {
            int lastV = magic.LastIndexOf('v');
            return new LegacyDifficultyCalculatorBeatmapDecoder(lastV >= 0 ? Parsing.ParseInt(magic[(lastV + 1)..]) : LATEST_VERSION);
        }
    }
}
