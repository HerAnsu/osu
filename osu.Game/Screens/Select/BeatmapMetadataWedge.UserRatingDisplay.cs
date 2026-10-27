// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Resources.Localisation.Web;
using osuTK;

namespace osu.Game.Screens.Select
{
    public partial class BeatmapMetadataWedge
    {
        public partial class UserRatingDisplay : CompositeDrawable
        {
            private readonly OsuSpriteText negativeText;
            private readonly OsuSpriteText positiveText;
            private readonly Box backgroundBar;
            private readonly Box positiveBar;

            private int[]? lastData;

            public int[] Data
            {
                set
                {
                    if (ReferenceEquals(lastData, value))
                        return;

                    lastData = value;

                    const int rating_range = 10;

                    if (value == null || value.Length <= 1)
                    {
                        negativeText.Text = PanelGroupFormatting.FormatCount(0);
                        positiveText.Text = PanelGroupFormatting.FormatCount(0);
                        positiveBar.ResizeWidthTo(0, 300, Easing.OutQuint);
                        return;
                    }

                    int available = Math.Min(rating_range, value.Length - 1);
                    int positiveCount = 0;
                    int totalCount = 0;

                    for (int i = 1; i <= available; i++)
                    {
                        int count = value[i];
                        totalCount += count;

                        if (i > rating_range / 2)
                            positiveCount += count;
                    }

                    int negativeCount = totalCount - positiveCount;
                    negativeText.Text = PanelGroupFormatting.FormatCount(negativeCount);
                    positiveText.Text = PanelGroupFormatting.FormatCount(positiveCount);
                    positiveBar.ResizeWidthTo(totalCount == 0 ? 0 : (float)positiveCount / totalCount, 300, Easing.OutQuint);
                }
            }

            public UserRatingDisplay()
            {
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;

                InternalChildren = new[]
                {
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0f, 2f),
                        Children = new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Text = BeatmapsetsStrings.ShowStatsUserRating,
                                Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold),
                            },
                            new Container
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Margin = new MarginPadding { Top = 10f },
                                Children = new[]
                                {
                                    negativeText = new OsuSpriteText
                                    {
                                        Anchor = Anchor.TopLeft,
                                        Origin = Anchor.TopLeft,
                                        Font = OsuFont.Style.Caption1.With(fixedWidth: true),
                                    },
                                    positiveText = new OsuSpriteText
                                    {
                                        Anchor = Anchor.TopRight,
                                        Origin = Anchor.TopRight,
                                        Font = OsuFont.Style.Caption1.With(fixedWidth: true),
                                    },
                                },
                            },
                            new Container
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 4f,
                                Masking = true,
                                CornerRadius = 2f,
                                Children = new Drawable[]
                                {
                                    backgroundBar = new Box
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                    },
                                    positiveBar = new Box
                                    {
                                        Anchor = Anchor.TopRight,
                                        Origin = Anchor.TopRight,
                                        RelativeSizeAxes = Axes.Both,
                                        Width = 0f,
                                    },
                                },
                            }
                        },
                    }
                };
            }

            [BackgroundDependencyLoader]
            private void load(OsuColour colours, OverlayColourProvider colourProvider)
            {
                backgroundBar.Colour = colours.DarkOrange2;
                positiveBar.Colour = colours.Lime1;
                negativeText.Colour = colourProvider.Content2;
                positiveText.Colour = colourProvider.Content2;
            }
        }
    }
}
