// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterfaceV2;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Components
{
    /// <summary>
    /// Compact rounded button with standardized font and height for dashboard cards and toolbars.
    /// </summary>
    public partial class CompactButton : RoundedButton
    {
        public CompactButton()
        {
            RelativeSizeAxes = Axes.X;
            Height = 26;
        }

        protected override SpriteText CreateText()
        {
            var t = base.CreateText();
            t.Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold);
            return t;
        }
    }
}
