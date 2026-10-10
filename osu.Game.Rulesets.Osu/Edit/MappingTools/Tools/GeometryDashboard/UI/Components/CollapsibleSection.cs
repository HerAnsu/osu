// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Extensions.Color4Extensions;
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
    /// An expandable / collapsible card section with animated chevron, colored accent strip, icon, and summary text.
    /// </summary>
    public partial class CollapsibleSection : CompositeDrawable
    {
        private readonly Container contentContainer;
        private readonly SpriteIcon chevron;
        private readonly Box headerBackground;
        private readonly OsuSpriteText titleText;
        private readonly SpriteIcon headerIcon;
        private readonly OsuSpriteText summaryText;
        private readonly Func<string>? summaryProvider;
        private bool isExpanded;

        public CollapsibleSection(
            string title,
            IconUsage icon,
            Drawable content,
            OverlayColourProvider colourProvider,
            Colour4 accentColour,
            Func<string>? summaryProvider = null,
            bool startExpanded = false)
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
            isExpanded = startExpanded;
            this.summaryProvider = summaryProvider;

            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                CornerRadius = 6,
                Masking = true,
                Children =
                [
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = colourProvider.Background5.Opacity(0.35f)
                    },
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Children =
                        [
                            new ClickableSectionHeader
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 30,
                                Action = toggle,
                                OnHoverChanged = isHovered =>
                                {
                                    headerBackground.FadeColour(
                                        colourProvider.Background4.Opacity(isHovered ? 0.95f : 0.65f),
                                        120
                                    );
                                },
                                Children =
                                [
                                    headerBackground = new Box
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Colour = colourProvider.Background4.Opacity(0.65f)
                                    },
                                    new Container
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Size = new Vector2(3, 14),
                                        Margin = new MarginPadding { Left = 6 },
                                        CornerRadius = 1.5f,
                                        Masking = true,
                                        Child = new Box
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Colour = accentColour
                                        }
                                    },
                                    new FillFlowContainer
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(7, 0),
                                        Padding = new MarginPadding { Left = 16 },
                                        Children =
                                        [
                                            headerIcon = new SpriteIcon
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Icon = icon,
                                                Size = new Vector2(11),
                                                Colour = accentColour
                                            },
                                            titleText = new OsuSpriteText
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Text = title,
                                                Font = OsuFont.GetFont(size: 10.5f, weight: FontWeight.SemiBold),
                                                Colour = colourProvider.Content1
                                            }
                                        ]
                                    },
                                    new FillFlowContainer
                                    {
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(8, 0),
                                        Margin = new MarginPadding { Right = 10 },
                                        Children =
                                        [
                                            summaryText = new OsuSpriteText
                                            {
                                                Anchor = Anchor.CentreRight,
                                                Origin = Anchor.CentreRight,
                                                Font = OsuFont.GetFont(size: 9.5f, weight: FontWeight.Medium),
                                                Colour = colourProvider.Light3,
                                                Alpha = summaryProvider != null ? 1 : 0
                                            },
                                            chevron = new SpriteIcon
                                            {
                                                Anchor = Anchor.CentreRight,
                                                Origin = Anchor.CentreRight,
                                                Icon = FontAwesome.Solid.ChevronDown,
                                                Size = new Vector2(10),
                                                Colour = colourProvider.Light3,
                                                Rotation = startExpanded ? 180 : 0
                                            }
                                        ]
                                    }
                                ]
                            },
                            contentContainer = new Container
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Alpha = startExpanded ? 1 : 0,
                                BypassAutoSizeAxes = startExpanded ? Axes.None : Axes.Both,
                                Padding = new MarginPadding { Horizontal = 6, Vertical = 6 },
                                Child = content
                            }
                        ]
                    }
                ]
            };

            UpdateSummary();
        }

        public void UpdateTitle(string newTitle) => titleText.Text = newTitle;

        public void UpdateSummary()
        {
            if (summaryProvider != null)
                summaryText.Text = summaryProvider();
        }

        private void toggle()
        {
            isExpanded = !isExpanded;
            contentContainer.FadeTo(isExpanded ? 1 : 0, 180, Easing.OutQuint);
            contentContainer.BypassAutoSizeAxes = isExpanded ? Axes.None : Axes.Both;
            chevron.RotateTo(isExpanded ? 180 : 0, 200, Easing.OutQuint);
        }

        private partial class ClickableSectionHeader : OsuClickableContainer
        {
            public Action<bool>? OnHoverChanged;

            public ClickableSectionHeader()
                : base(HoverSampleSet.Button)
            {
            }

            protected override bool OnHover(HoverEvent e)
            {
                OnHoverChanged?.Invoke(true);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                OnHoverChanged?.Invoke(false);
                base.OnHoverLost(e);
            }
        }
    }
}
