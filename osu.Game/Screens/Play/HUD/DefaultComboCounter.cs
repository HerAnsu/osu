// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Screens.Play.HUD
{
    public partial class DefaultComboCounter : ComboCounter
    {
        private static readonly string[] combo_strings = createComboStrings();

        private static string[] createComboStrings()
        {
            var cache = new string[2049];
            for (int i = 0; i < cache.Length; i++)
                cache[i] = $@"{i}x";
            return cache;
        }

        [BackgroundDependencyLoader]
        private void load(OsuColour colours, ScoreProcessor scoreProcessor)
        {
            Colour = colours.BlueLighter;
            Current.BindTo(scoreProcessor.Combo);
        }

        protected override OsuSpriteText CreateSpriteText()
            => base.CreateSpriteText().With(s => s.Font = s.Font.With(size: 20f));

        protected override LocalisableString FormatCount(int count)
        {
            if (count >= 0 && count < combo_strings.Length)
                return combo_strings[count];

            return $@"{count}x";
        }
    }
}
