// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Components
{
    /// <summary>
    /// Top-level navigation tab button with icon, animated active indicator underline, and hover state.
    /// </summary>
    public partial class DashboardTabButton : OsuClickableContainer
    {
        private readonly Box background;
        private readonly Box activeIndicator;
        private readonly SpriteIcon icon;
        private readonly OsuSpriteText text;
        private readonly DashboardTab tab;
        private readonly Bindable<DashboardTab> currentTab = new Bindable<DashboardTab>();

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        public DashboardTabButton(DashboardTab tab, Bindable<DashboardTab> currentTab, IconUsage iconUsage, string title)
            : base(HoverSampleSet.TabSelect)
        {
            this.tab = tab;
            this.currentTab.BindTo(currentTab);

            RelativeSizeAxes = Axes.Both;

            Children =
            [
                background = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Alpha = 0
                },
                new FillFlowContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(6, 0),
                    Children =
                    [
                        icon = new SpriteIcon
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Icon = iconUsage,
                            Size = new Vector2(13)
                        },
                        text = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Text = title,
                            Font = OsuFont.GetFont(size: 12, weight: FontWeight.Bold)
                        }
                    ]
                },
                activeIndicator = new Box
                {
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    RelativeSizeAxes = Axes.X,
                    Height = 2.5f,
                    Alpha = 0
                }
            ];

            Action = () => currentTab.Value = tab;
        }

        public void UpdateBadge(string title) => UpdateText(title);

        public void UpdateText(string title) => text.Text = title;

        [BackgroundDependencyLoader]
        private void load()
        {
            background.Colour = colourProvider.Background2;
            activeIndicator.Colour = colourProvider.Highlight1;

            currentTab.BindValueChanged(_ => updateState(), true);
        }

        protected override bool OnHover(HoverEvent e)
        {
            updateState();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            updateState();
            base.OnHoverLost(e);
        }

        private void updateState()
        {
            if (colourProvider == null) return;

            bool isActive = currentTab.Value == tab;

            if (isActive)
            {
                background.FadeTo(0.35f, 150);
                activeIndicator.FadeIn(150);
                text.FadeColour(colourProvider.Content1, 150);
                icon.FadeColour(colourProvider.Highlight1, 150);
            }
            else
            {
                background.FadeTo(IsHovered ? 0.15f : 0f, 150);
                activeIndicator.FadeOut(150);
                text.FadeColour(IsHovered ? colourProvider.Light1 : colourProvider.Light3, 150);
                icon.FadeColour(IsHovered ? colourProvider.Light2 : colourProvider.Light4, 150);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            currentTab.UnbindAll();
        }
    }
}
