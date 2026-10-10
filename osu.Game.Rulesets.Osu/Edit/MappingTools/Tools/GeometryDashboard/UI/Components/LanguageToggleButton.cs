// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Components
{
    /// <summary>
    /// Interactive language switch button (RU / EN) with globe icon and dynamic tooltip.
    /// </summary>
    public partial class LanguageToggleButton : OsuClickableContainer
    {
        private readonly Box background;
        private readonly OsuSpriteText text;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        public override LocalisableString TooltipText => GeometryDashboardStrings.IsRussian
            ? "Switch language to English / Сменить язык"
            : "Сменить язык на русский / Switch language";

        public LanguageToggleButton()
            : base(HoverSampleSet.Button)
        {
            Size = new Vector2(48, 22);
            CornerRadius = 4;
            Masking = true;

            Children =
            [
                background = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Alpha = 0.5f
                },
                new FillFlowContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(4, 0),
                    Children =
                    [
                        new SpriteIcon
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Icon = FontAwesome.Solid.Globe,
                            Size = new Vector2(11)
                        },
                        text = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                            Text = GeometryDashboardStrings.IsRussian ? "RU" : "EN"
                        }
                    ]
                }
            ];
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            background.Colour = colourProvider.Background4;
            text.Colour = colourProvider.Content1;
        }

        public void UpdateDisplay() => text.Text = GeometryDashboardStrings.IsRussian ? "RU" : "EN";

        protected override bool OnHover(HoverEvent e)
        {
            background.FadeColour(colourProvider.Background3, 100);
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            background.FadeColour(colourProvider.Background4, 100);
            base.OnHoverLost(e);
        }
    }
}
