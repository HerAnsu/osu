// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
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
    /// Compact interactive toggle chip used for generator input filter predicates
    /// (e.g. Selected only, Locked only, By this generator, By others).
    /// </summary>
    public partial class FilterToggleChip : OsuClickableContainer
    {
        private readonly Box background;
        private readonly SpriteIcon icon;
        private readonly OsuSpriteText text;
        private readonly BindableBool current = new BindableBool();

        public override LocalisableString TooltipText { get; set; }

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        public FilterToggleChip(string label, IconUsage iconUsage, BindableBool bindTarget, LocalisableString tooltip = default, float height = 24)
            : base(HoverSampleSet.Button)
        {
            current.BindTo(bindTarget);
            TooltipText = tooltip;

            RelativeSizeAxes = Axes.X;
            Height = height;
            CornerRadius = 4;
            Masking = true;

            Children =
            [
                background = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Colour4.Transparent
                },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Horizontal = 6 },
                    Children =
                    [
                        new FillFlowContainer
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(4, 0),
                            Children =
                            [
                                icon = new SpriteIcon
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Icon = iconUsage,
                                    Size = new Vector2(9)
                                },
                                text = new OsuSpriteText
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Text = label,
                                    Font = OsuFont.GetFont(size: 9.5f, weight: FontWeight.SemiBold)
                                }
                            ]
                        }
                    ]
                }
            ];

            Action = () => current.Value = !current.Value;
        }

        public void UpdateLabel(string newLabel) => text.Text = newLabel;

        public void UpdateTexts(string newLabel, LocalisableString newTooltip)
        {
            text.Text = newLabel;
            TooltipText = newTooltip;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            current.BindValueChanged(_ => updateState(), true);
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
            if (!IsLoaded) return;

            bool active = current.Value;

            if (active)
            {
                background.FadeColour(colourProvider.Highlight1.Opacity(IsHovered ? 0.35f : 0.22f), 120);
                text.FadeColour(colourProvider.Highlight1, 120);
                icon.FadeColour(colourProvider.Highlight1, 120);
            }
            else
            {
                background.FadeColour(colourProvider.Background5.Opacity(IsHovered ? 0.6f : 0.35f), 120);
                text.FadeColour(IsHovered ? colourProvider.Light2 : colourProvider.Light3, 120);
                icon.FadeColour(IsHovered ? colourProvider.Light2 : colourProvider.Light4, 120);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            current.UnbindAll();
        }
    }
}
