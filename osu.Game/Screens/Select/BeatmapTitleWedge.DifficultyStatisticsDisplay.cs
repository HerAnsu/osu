// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Layout;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Select
{
    public partial class BeatmapTitleWedge
    {
        public partial class DifficultyStatisticsDisplay : CompositeDrawable
        {
            private readonly bool autoSize;
            private readonly FillFlowContainer<StatisticDifficulty> statisticsFlow;
            private readonly GridContainer tinyStatisticsGrid;

            private IReadOnlyList<StatisticDifficulty.Data> statistics = Array.Empty<StatisticDifficulty.Data>();

            public IReadOnlyList<StatisticDifficulty.Data> Statistics
            {
                get => statistics;
                set
                {
                    statistics = value;

                    if (IsLoaded)
                    {
                        updateStatistics();
                        updateTinyStatistics();
                    }
                }
            }

            private Color4 accentColour;

            public Color4 AccentColour
            {
                get => accentColour;
                set
                {
                    if (accentColour == value)
                        return;

                    accentColour = value;

                    for (int i = 0; i < statisticsFlow.Count; i++)
                        statisticsFlow[i].AccentColour = value;
                }
            }

            private readonly LayoutValue drawSizeLayout = new LayoutValue(Invalidation.DrawSize);

            [Resolved]
            private OverlayColourProvider colourProvider { get; set; } = null!;

            public DifficultyStatisticsDisplay(bool autoSize = false)
            {
                this.autoSize = autoSize;

                if (autoSize)
                    AutoSizeAxes = Axes.Both;
                else
                    AutoSizeAxes = Axes.Y;

                InternalChildren = new Drawable[]
                {
                    statisticsFlow = new FillFlowContainer<StatisticDifficulty>
                    {
                        AutoSizeAxes = Axes.Both,
                        Spacing = new Vector2(8f, 0f),
                        Direction = FillDirection.Horizontal,
                        AlwaysPresent = true,
                    },
                    tinyStatisticsGrid = new GridContainer
                    {
                        Alpha = 0f,
                        AutoSizeAxes = Axes.Both,
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        ColumnDimensions = new[]
                        {
                            new Dimension(GridSizeMode.AutoSize),
                            new Dimension(GridSizeMode.Absolute, 8),
                            new Dimension(GridSizeMode.AutoSize),
                        },
                        Content = Array.Empty<Drawable[]>(),
                    },
                };

                AddLayout(drawSizeLayout);
            }

            [Resolved]
            private LocalisationManager localisations { get; set; } = null!;

            private IBindable<LocalisationParameters>? localisationParameters;

            protected override void LoadComplete()
            {
                base.LoadComplete();

                localisationParameters = localisations.CurrentParameters.GetBoundCopy();
                localisationParameters.BindValueChanged(_ => updateStatisticsSizing());

                updateStatistics();
                updateTinyStatistics();
            }

            protected override void Update()
            {
                base.Update();

                if (!drawSizeLayout.IsValid)
                {
                    updateLayout();
                    drawSizeLayout.Validate();
                }
            }

            private bool displayedTinyStatistics;
            private bool tinyStatisticsPopulated;

            private void updateLayout()
            {
                if (statisticsFlow.Count == 0)
                    return;

                float flowWidth = statisticsFlow[0].Width * statisticsFlow.Count + statisticsFlow.Spacing.X * (statisticsFlow.Count - 1);
                bool tiny = !autoSize && DrawWidth < flowWidth - 20;

                if (displayedTinyStatistics != tiny)
                {
                    displayedTinyStatistics = tiny;

                    if (tiny)
                    {
                        statisticsFlow.Hide();
                        updateTinyStatistics();
                        // Slow fade hides fill flow layout weirdness.
                        tinyStatisticsGrid.FadeIn(200, Easing.InQuint);
                    }
                    else
                    {
                        tinyStatisticsGrid.Hide();
                        // Slow fade hides fill flow layout weirdness.
                        statisticsFlow.FadeIn(200, Easing.InQuint);
                    }
                }
            }

            private void updateStatisticsSizing() => SchedulerAfterChildren.AddOnce(performUpdateStatisticsSizing);

            private void performUpdateStatisticsSizing()
            {
                if (statisticsFlow.Count == 0)
                    return;

                float statisticWidth = 65f;
                for (int i = 0; i < statisticsFlow.Count; i++)
                {
                    float w = statisticsFlow[i].LabelWidth;
                    if (w > statisticWidth)
                        statisticWidth = w;
                }

                for (int i = 0; i < statisticsFlow.Count; i++)
                {
                    var statistic = statisticsFlow[i];
                    if (statistic.Width != statisticWidth)
                        statistic.Width = statisticWidth;
                    // Slow fade hides fill flow layout weirdness.
                    statistic.FadeIn(200, Easing.InQuint);
                }

                drawSizeLayout.Invalidate();
            }

            private void updateStatistics() => Scheduler.AddOnce(performUpdateStatistics);

            private void performUpdateStatistics()
            {
                bool sequenceEqual = statisticsFlow.Count == statistics.Count;
                if (sequenceEqual)
                {
                    for (int i = 0; i < statistics.Count; i++)
                    {
                        if (!statisticsFlow[i].Value.Label.Equals(statistics[i].Label))
                        {
                            sequenceEqual = false;
                            break;
                        }
                    }
                }

                if (sequenceEqual)
                {
                    for (int i = 0; i < statistics.Count; i++)
                        statisticsFlow[i].Value = statistics[i];
                }
                else
                {
                    var children = new StatisticDifficulty[statistics.Count];
                    for (int i = 0; i < statistics.Count; i++)
                    {
                        children[i] = new StatisticDifficulty
                        {
                            Alpha = 0,
                            AccentColour = accentColour,
                            Value = statistics[i]
                        };
                    }
                    statisticsFlow.Children = children;
                    updateStatisticsSizing();
                }
            }

            private void updateTinyStatistics()
            {
                if (!displayedTinyStatistics || statistics.Count == 0)
                {
                    if (tinyStatisticsPopulated)
                    {
                        tinyStatisticsGrid.RowDimensions = Array.Empty<Dimension>();
                        tinyStatisticsGrid.Content = Array.Empty<Drawable[]>();
                        tinyStatisticsPopulated = false;
                    }
                    return;
                }

                var currentContent = tinyStatisticsGrid.Content;
                if (tinyStatisticsPopulated && currentContent != null && currentContent.Count == statistics.Count)
                {
                    for (int i = 0; i < statistics.Count; i++)
                    {
                        var s = statistics[i];
                        var row = currentContent[i];
                        if (row.Count >= 3)
                        {
                            if (row[0] is OsuSpriteText label)
                                label.Text = s.Label;
                            if (row[2] is OsuSpriteText valText)
                                valText.Text = s.Content ?? StatisticDifficulty.FormatValue(s.Value);
                        }
                    }
                    return;
                }

                tinyStatisticsPopulated = true;

                var rowDimensions = new Dimension[statistics.Count];
                var content = new Drawable[statistics.Count][];

                for (int i = 0; i < statistics.Count; i++)
                {
                    rowDimensions[i] = new Dimension(GridSizeMode.AutoSize);
                    var s = statistics[i];
                    content[i] = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Text = s.Label,
                            Font = OsuFont.Style.Caption2.With(weight: FontWeight.SemiBold),
                            Colour = colourProvider.Content2,
                        },
                        Empty(),
                        new OsuSpriteText
                        {
                            Font = OsuFont.Style.Caption2.With(weight: FontWeight.SemiBold),
                            Text = s.Content ?? StatisticDifficulty.FormatValue(s.Value),
                            Colour = colourProvider.Content1,
                        },
                    };
                }

                tinyStatisticsGrid.RowDimensions = rowDimensions;
                tinyStatisticsGrid.Content = content;
            }
        }
    }
}
