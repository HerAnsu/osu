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
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Components
{
    /// <summary>
    /// Interactive collapsible header for generator categories (Basic, Intermediate, Advanced, Custom)
    /// displaying category icon, title, active count badge, and animated collapse chevron.
    /// </summary>
    public partial class CategoryHeader : OsuClickableContainer
    {
        public bool IsExpanded { get; private set; } = true;
        public event Action<bool>? OnExpandedChanged;

        private static readonly Colour4 background_base_colour = Colour4.FromHex("151e24");
        private static readonly Colour4 chevron_colour = Colour4.FromHex("94a3b8");

        private readonly Box hoverOverlay;
        private readonly OsuSpriteText titleText;
        private readonly OsuSpriteText countText;
        private readonly SpriteIcon chevronIcon;
        private int lastActive;
        private int lastTotal;

        public CategoryHeader(string title, IconUsage icon, Colour4 color)
            : base(HoverSampleSet.Button)
        {
            RelativeSizeAxes = Axes.X;
            Height = 28;
            Margin = new MarginPadding { Top = 6, Bottom = 2 };
            CornerRadius = 6;
            Masking = true;

            Children =
            [
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = background_base_colour.Opacity(0.85f)
                },
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = color.Opacity(0.08f)
                },
                hoverOverlay = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = color.Opacity(0.12f),
                    Alpha = 0
                },
                // Left category color strip
                new Box
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    RelativeSizeAxes = Axes.Y,
                    Width = 3.5f,
                    Colour = color
                },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Left = 10, Right = 10 },
                    Children =
                    [
                        new FillFlowContainer
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(7, 0),
                            Children =
                            [
                                new SpriteIcon
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Icon = icon,
                                    Size = new Vector2(11),
                                    Colour = color
                                },
                                titleText = new OsuSpriteText
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Text = title,
                                    Font = OsuFont.GetFont(size: 11.5f, weight: FontWeight.Bold),
                                    Colour = Colour4.White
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
                            Children =
                            [
                                new Container
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    AutoSizeAxes = Axes.Both,
                                    Masking = true,
                                    CornerRadius = 8,
                                    Children =
                                    [
                                        new Box
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Colour = color.Opacity(0.20f)
                                        },
                                        countText = new OsuSpriteText
                                        {
                                            Anchor = Anchor.Centre,
                                            Origin = Anchor.Centre,
                                            Font = OsuFont.GetFont(size: 10, weight: FontWeight.SemiBold),
                                            Colour = color,
                                            Padding = new MarginPadding { Horizontal = 7, Vertical = 2 }
                                        }
                                    ]
                                },
                                new Container
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Size = new Vector2(14, 14),
                                    Child = chevronIcon = new SpriteIcon
                                    {
                                        Anchor = Anchor.Centre,
                                        Origin = Anchor.Centre,
                                        Icon = FontAwesome.Solid.ChevronDown,
                                        Size = new Vector2(9),
                                        Colour = chevron_colour,
                                        Rotation = 0
                                    }
                                }
                            ]
                        }
                    ]
                }
            ];

            Action = () =>
            {
                IsExpanded = !IsExpanded;
                chevronIcon.RotateTo(IsExpanded ? 0 : -90, 200, Easing.OutQuint);
                OnExpandedChanged?.Invoke(IsExpanded);
            };
        }

        public void SetExpanded(bool expanded, bool notify = true)
        {
            if (IsExpanded == expanded) return;

            IsExpanded = expanded;
            chevronIcon.RotateTo(IsExpanded ? 0 : -90, 200, Easing.OutQuint);

            if (notify)
                OnExpandedChanged?.Invoke(IsExpanded);
        }

        protected override bool OnHover(HoverEvent e)
        {
            hoverOverlay.FadeIn(120);
            chevronIcon.FadeColour(Colour4.White, 120);
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            hoverOverlay.FadeOut(120);
            chevronIcon.FadeColour(chevron_colour, 120);
            base.OnHoverLost(e);
        }

        public void UpdateCount(int active, int total)
        {
            lastActive = active;
            lastTotal = total;
            countText.Text = GeometryDashboardStrings.CategoryCount(active, total);
        }

        public void UpdateTitle(string newTitle) => RefreshLanguage(newTitle);

        public void RefreshLanguage(string newTitle)
        {
            titleText.Text = newTitle;
            UpdateCount(lastActive, lastTotal);
        }
    }
}
