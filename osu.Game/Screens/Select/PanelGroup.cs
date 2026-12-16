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
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osuTK;
using osuTK.Graphics;
using WebCommonStrings = osu.Game.Resources.Localisation.Web.CommonStrings;

namespace osu.Game.Screens.Select
{
    public partial class PanelGroup : Panel
    {
        public const float HEIGHT = CarouselItem.DEFAULT_HEIGHT * 1.2f;
        private const float right_margin = 30f;

        private Drawable iconContainer = null!;
        private OsuSpriteText titleText = null!;
        private TrianglesV2 triangles = null!;
        private CircularContainer countPill = null!;
        private OsuSpriteText countText = null!;
        private Box glow = null!;

        private ColourInfo expandedTrianglesColour;
        private ColourInfo collapsedTrianglesColour;
        private Action? triggerClickAction;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        [BackgroundDependencyLoader]
        private void load()
        {
            Height = HEIGHT;

            expandedTrianglesColour = ColourInfo.GradientHorizontal(colourProvider.Highlight1.Opacity(0.25f), colourProvider.Highlight1.Opacity(0f));
            collapsedTrianglesColour = ColourInfo.GradientHorizontal(colourProvider.Background6, colourProvider.Background5);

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
                    Colour = colourProvider.Background3,
                },
            };

            Background = new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = colourProvider.Highlight1,
            };

            AccentColour = colourProvider.Highlight1;
            Content.Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = colourProvider.Background5,
                },
                triangles = new TrianglesV2
                {
                    RelativeSizeAxes = Axes.Both,
                    Thickness = 0.02f,
                    SpawnRatio = 0.6f,
                    Colour = collapsedTrianglesColour,
                },
                glow = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Width = 0.5f,
                    Colour = ColourInfo.GradientHorizontal(colourProvider.Highlight1, colourProvider.Highlight1.Opacity(0f)),
                },
                titleText = new TruncatingSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Font = OsuFont.Style.Heading2,
                    UseFullGlyphHeight = false,
                    Padding = new MarginPadding { Horizontal = 10f },
                },
                countPill = new CircularContainer
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    Size = new Vector2(50f, 14f),
                    Margin = new MarginPadding { Right = right_margin },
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
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            Expanded.BindValueChanged(_ => onExpanded(animated: true), false);
            onExpanded(animated: false);
        }

        private void onExpanded(bool animated = true)
        {
            float targetWidth = Expanded.Value ? 20f : 5f;
            float targetAlpha = Expanded.Value ? 1f : 0f;
            ColourInfo targetTrianglesColour = Expanded.Value ? expandedTrianglesColour : collapsedTrianglesColour;
            float targetGlowAlpha = Expanded.Value ? 0.4f : 0f;

            if (!animated)
            {
                iconContainer.FinishTransforms();
                iconContainer.Width = targetWidth;
                iconContainer.Alpha = targetAlpha;

                triangles.FinishTransforms();
                triangles.Colour = targetTrianglesColour;

                glow.FinishTransforms();
                glow.Alpha = targetGlowAlpha;
                return;
            }

            const float duration = 500;

            if (iconContainer.Width != targetWidth)
                iconContainer.ResizeWidthTo(targetWidth, duration, Easing.OutQuint);

            if (iconContainer.Alpha != targetAlpha)
                iconContainer.FadeTo(targetAlpha, duration, Easing.OutQuint);

            if (!triangles.Colour.Equals(targetTrianglesColour))
                triangles.FadeColour(targetTrianglesColour, duration, Easing.OutQuint);

            if (glow.Alpha != targetGlowAlpha)
                glow.FadeTo(targetGlowAlpha, duration, Easing.OutQuint);
        }

        protected override void PrepareForUse()
        {
            base.PrepareForUse();

            Debug.Assert(Item != null);

            GroupDefinition group = (GroupDefinition)Item.Model;

            if (!titleText.Text.Equals(group.Title))
                titleText.Text = group.Title;

            string formattedCount = PanelGroupFormatting.FormatCount(Item.NestedItemCount);
            if (!countText.Text.Equals(formattedCount))
                countText.Text = formattedCount;

            onExpanded(animated: false);

            float targetX = -TopLevelContent.X;
            if (countPill.X != targetX)
                countPill.X = targetX;
        }

        protected override void FreeAfterUse()
        {
            base.FreeAfterUse();

            triangles.Paused = false;
            iconContainer.FinishTransforms();
            triangles.FinishTransforms();
            glow.FinishTransforms();
        }

        protected override void Update()
        {
            base.Update();
            triangles.Paused = carousel?.IsScrollingFast == true;
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();

            // Move the count pill in the opposite direction to keep it pinned to the screen regardless of the X position of TopLevelContent.
            float targetX = -TopLevelContent.X;
            if (countPill.X != targetX)
                countPill.X = targetX;

            float targetTitleWidth = Content.DrawWidth - TopLevelContent.X - countPill.DrawWidth - right_margin;
            if (titleText.Width != targetTitleWidth)
                titleText.Width = targetTitleWidth;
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

    internal static class PanelGroupFormatting
    {
        private const int CACHED_COUNT_LIMIT = 1000;
        private static readonly string[] cached_counts = new string[CACHED_COUNT_LIMIT + 1];

        static PanelGroupFormatting()
        {
            for (int i = 0; i <= CACHED_COUNT_LIMIT; i++)
                cached_counts[i] = i.ToString("N0");
        }

        public static string FormatCount(int count)
        {
            if ((uint)count <= CACHED_COUNT_LIMIT)
                return cached_counts[count];

            return count.ToString("N0");
        }
    }
}
