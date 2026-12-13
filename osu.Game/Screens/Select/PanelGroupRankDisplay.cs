// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Diagnostics;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Game.Graphics;
using osu.Game.Graphics.Backgrounds;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Scoring;
using osuTK;
using osuTK.Graphics;
using WebCommonStrings = osu.Game.Resources.Localisation.Web.CommonStrings;

namespace osu.Game.Screens.Select
{
    public partial class PanelGroupRankDisplay : Panel
    {
        public const float HEIGHT = PanelGroup.HEIGHT;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        private Drawable iconContainer = null!;
        private Box backgroundBorder = null!;
        private Box contentBackground = null!;
        private OsuSpriteText starRatingText = null!;
        private CircularContainer countPill = null!;
        private OsuSpriteText countText = null!;
        private TrianglesV2 triangles = null!;
        private Box glow = null!;
        private Action? triggerClickAction;

        [BackgroundDependencyLoader]
        private void load()
        {
            Height = PanelGroup.HEIGHT;

            Icon = iconContainer = new Container
            {
                AlwaysPresent = true,
                RelativeSizeAxes = Axes.Y,
                Alpha = 0f,
                Child = new SpriteIcon
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Icon = FontAwesome.Solid.ChevronDown,
                    Size = new Vector2(12),
                },
            };

            Background = backgroundBorder = new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = colourProvider.Highlight1,
            };

            AccentColour = colourProvider.Highlight1;
            Content.Children = new Drawable[]
            {
                contentBackground = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                },
                triangles = new TrianglesV2
                {
                    RelativeSizeAxes = Axes.Both,
                    Thickness = 0.02f,
                    SpawnRatio = 0.6f,
                    Colour = ColourInfo.GradientHorizontal(colourProvider.Background6, colourProvider.Background5)
                },
                glow = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Width = 0.5f,
                    Colour = ColourInfo.GradientHorizontal(colourProvider.Highlight1, colourProvider.Highlight1.Opacity(0f)),
                },
                new FillFlowContainer
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    AutoSizeAxes = Axes.Both,
                    Spacing = new Vector2(10f, 0f),
                    Margin = new MarginPadding { Left = 10f },
                    Children = new Drawable[]
                    {
                        starRatingText = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            UseFullGlyphHeight = false,
                            Font = OsuFont.Style.Heading2,
                        }
                    }
                },
                countPill = new CircularContainer
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    Size = new Vector2(50f, 14f),
                    Margin = new MarginPadding { Right = 30f },
                    Masking = true,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Color4.Black.Opacity(0.7f),
                        },
                        countText = new OsuSpriteText
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Font = OsuFont.Style.Caption1.With(weight: FontWeight.Bold),
                            UseFullGlyphHeight = false,
                        }
                    },
                }
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            Expanded.BindValueChanged(_ => onExpanded(animated: true), false);
            onExpanded(animated: false);
        }

        private Color4 rankColour;

        protected override void PrepareForUse()
        {
            base.PrepareForUse();

            Debug.Assert(Item != null);

            var group = (RankDisplayGroupDefinition)Item.Model;
            ScoreRank rank = group.Rank;

            rankColour = OsuColour.ForRank(rank);

            AccentColour = rankColour;
            backgroundBorder.Colour = rankColour;
            contentBackground.Colour = rankColour.Darken(1f);
            glow.Colour = ColourInfo.GradientHorizontal(rankColour, rankColour.Opacity(0f));

            switch (rank)
            {
                case ScoreRank.SH:
                case ScoreRank.XH:
                    starRatingText.Colour = DrawableRank.GetRankLetterColour(rank);
                    iconContainer.Colour = colourProvider.Background5;
                    break;

                case ScoreRank.X:
                case ScoreRank.S:
                    starRatingText.Colour = DrawableRank.GetRankLetterColour(rank);
                    iconContainer.Colour = colourProvider.Background5;
                    break;

                case ScoreRank.F:
                    starRatingText.Colour = DrawableRank.GetRankLetterColour(rank);
                    iconContainer.Colour = colourProvider.Content1;
                    break;

                default:
                    starRatingText.Colour = Color4.White;
                    iconContainer.Colour = colourProvider.Background5;
                    break;
            }

            if (!starRatingText.Text.Equals(group.Title))
                starRatingText.Text = group.Title;

            ColourInfo colour = ColourInfo.GradientHorizontal(rankColour.Darken(0.6f), rankColour.Darken(0.8f));

            triangles.Colour = colour;

            string formattedCount = PanelGroupFormatting.FormatCount(Item.NestedItemCount);
            if (!countText.Text.Equals(formattedCount))
                countText.Text = formattedCount;

            onExpanded(animated: false);
        }

        private void onExpanded(bool animated = true)
        {
            float targetWidth = Expanded.Value ? 20f : 5f;
            float targetAlpha = Expanded.Value ? 1f : 0f;
            float targetGlowAlpha = Expanded.Value ? 0.4f : 0f;

            if (!animated)
            {
                iconContainer.FinishTransforms();
                iconContainer.Width = targetWidth;
                iconContainer.Alpha = targetAlpha;

                glow.FinishTransforms();
                glow.Alpha = targetGlowAlpha;
                return;
            }

            const float duration = 500;

            if (iconContainer.Width != targetWidth)
                iconContainer.ResizeWidthTo(targetWidth, duration, Easing.OutQuint);

            if (iconContainer.Alpha != targetAlpha)
                iconContainer.FadeTo(targetAlpha, duration, Easing.OutQuint);

            if (glow.Alpha != targetGlowAlpha)
                glow.FadeTo(targetGlowAlpha, duration, Easing.OutQuint);
        }

        protected override void FreeAfterUse()
        {
            base.FreeAfterUse();

            iconContainer.FinishTransforms();
            triangles.Paused = false;
            glow.FinishTransforms();
        }

        protected override void Update()
        {
            base.Update();

            triangles.Paused = carousel?.IsScrollingFast == true;

            // Move the count pill in the opposite direction to keep it pinned to the screen regardless of the X position of TopLevelContent.
            float targetX = -TopLevelContent.X;
            if (countPill.X != targetX)
                countPill.X = targetX;
        }

        public override MenuItem[] ContextMenuItems
        {
            get
            {
                if (Item == null)
                    return Array.Empty<MenuItem>();

                return new MenuItem[]
                {
                    new OsuMenuItem(Expanded.Value ? WebCommonStrings.ButtonsCollapse.ToSentence() : WebCommonStrings.ButtonsExpand.ToSentence(), MenuItemType.Highlighted, triggerClickAction ??= () => TriggerClick())
                };
            }
        }
    }
}
