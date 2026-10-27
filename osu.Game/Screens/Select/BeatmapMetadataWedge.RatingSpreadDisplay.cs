// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Utils;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Resources.Localisation.Web;
using osuTK;

namespace osu.Game.Screens.Select
{
    public partial class BeatmapMetadataWedge
    {
        public partial class RatingSpreadDisplay : CompositeDrawable
        {
            private const float min_height = 4f;
            private const float max_height = 32f;

            private const int rating_range = 10;

            private readonly GraphBar[] graph;
            private int[]? lastData;

            public int[] Data
            {
                set
                {
                    if (ReferenceEquals(lastData, value))
                        return;

                    lastData = value;

                    if (value == null || value.Length <= 1)
                    {
                        for (int i = 0; i < graph.Length; i++)
                            graph[i].ResizeHeightTo(min_height, 300, Easing.OutQuint);
                        return;
                    }

                    int available = Math.Min(rating_range, value.Length - 1);
                    int maxRating = 0;

                    for (int i = 1; i <= available; i++)
                    {
                        if (value[i] > maxRating)
                            maxRating = value[i];
                    }

                    float invMax = maxRating > 0 ? 1f / maxRating : 0f;
                    float heightRange = max_height - min_height;

                    for (int i = 0; i < graph.Length; i++)
                    {
                        int rating = (i < available) ? value[i + 1] : 0;
                        float targetHeight = min_height + heightRange * (rating * invMax);
                        graph[i].ResizeHeightTo(targetHeight, 300, Easing.OutQuint);
                    }
                }
            }

            public RatingSpreadDisplay()
            {
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;

                graph = new GraphBar[rating_range];
                for (int i = 0; i < rating_range; i++)
                    graph[i] = new GraphBar();

                var columnDimensions = new Dimension[rating_range * 2 - 1];
                var rowContent = new Drawable[rating_range * 2 - 1];

                for (int i = 0; i < rating_range; i++)
                {
                    int col = i * 2;
                    columnDimensions[col] = new Dimension();
                    rowContent[col] = graph[i];

                    if (i < rating_range - 1)
                    {
                        columnDimensions[col + 1] = new Dimension(GridSizeMode.Absolute, 1f);
                        rowContent[col + 1] = Empty();
                    }
                }

                InternalChildren = new[]
                {
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0f, 1f),
                        Children = new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Text = BeatmapsetsStrings.ShowStatsRatingSpread,
                                Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold),
                            },
                            new GridContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = max_height,
                                RowDimensions = new[] { new Dimension(GridSizeMode.Absolute, max_height) },
                                ColumnDimensions = columnDimensions,
                                Content = new[] { rowContent },
                            }
                        },
                    }
                };
            }

            [BackgroundDependencyLoader]
            private void load(OsuColour colours)
            {
                for (int i = 0; i < rating_range; i++)
                {
                    var left = Interpolation.ValueAt(i, colours.Blue4, colours.Blue0, 0, rating_range);
                    var right = Interpolation.ValueAt(i + 1, colours.Blue4, colours.Blue0, 0, rating_range);
                    graph[i].Colour = ColourInfo.GradientHorizontal(left, right);
                }
            }

            private partial class GraphBar : CompositeDrawable
            {
                [BackgroundDependencyLoader]
                private void load()
                {
                    Anchor = Anchor.BottomLeft;
                    Origin = Anchor.BottomLeft;

                    RelativeSizeAxes = Axes.X;
                    CornerRadius = 2f;
                    Masking = true;

                    InternalChild = new Box { RelativeSizeAxes = Axes.Both };
                }
            }
        }
    }
}
