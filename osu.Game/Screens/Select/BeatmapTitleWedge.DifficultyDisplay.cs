// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Localisation;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Online;
using osu.Game.Online.Chat;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osuTK.Graphics;

namespace osu.Game.Screens.Select
{
    public partial class BeatmapTitleWedge
    {
        public partial class DifficultyDisplay : CompositeDrawable
        {
            private const float border_weight = 2;

            [Resolved]
            private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

            [Resolved]
            private IBindable<RulesetInfo> ruleset { get; set; } = null!;

            [Resolved]
            private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

            private ModSettingChangeTracker? settingChangeTracker;

            [Resolved]
            private BeatmapDifficultyCache difficultyCache { get; set; } = null!;

            private StarRatingDisplay starRatingDisplay = null!;
            private FillFlowContainer nameLine = null!;
            private OsuSpriteText difficultyText = null!;
            private OsuSpriteText mappedByText = null!;
            private OsuHoverContainer mapperLink = null!;
            private OsuSpriteText mapperText = null!;

            private GridContainer ratingAndNameContainer = null!;
            private DifficultyStatisticsDisplay countStatisticsDisplay = null!;
            private DifficultyStatisticsDisplay difficultyStatisticsDisplay = null!;

            private readonly Bindable<StarDifficulty> cachedStarRating = new Bindable<StarDifficulty>();
            private readonly List<StatisticDifficulty.Data> countStatsBuffer = new List<StatisticDifficulty.Data>(8);
            private readonly List<StatisticDifficulty.Data> difficultyStatsBuffer = new List<StatisticDifficulty.Data>(4);
            private ScheduledDelegate? countStatsScheduledDelegate;
            private CancellationTokenSource? cancellationSource;
            private Color4? lastDifficultyColour;

            public DifficultyDisplay()
            {
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider)
            {
                Masking = true;
                CornerRadius = 10;
                Shear = OsuGame.SHEAR;

                InternalChildren = new Drawable[]
                {
                    new WedgeBackground(),
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Children = new Drawable[]
                        {
                            new ShearAligningWrapper(ratingAndNameContainer = new GridContainer
                            {
                                Shear = -OsuGame.SHEAR,
                                AlwaysPresent = true,
                                RelativeSizeAxes = Axes.X,
                                Height = 20,
                                Margin = new MarginPadding { Vertical = 5f },
                                Padding = new MarginPadding { Left = SongSelect.WEDGE_CONTENT_MARGIN },
                                RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                ColumnDimensions = new[]
                                {
                                    new Dimension(GridSizeMode.AutoSize),
                                    new Dimension(GridSizeMode.Absolute, 6),
                                    new Dimension(),
                                },
                                Content = new[]
                                {
                                    new[]
                                    {
                                        starRatingDisplay = new StarRatingDisplay(default, animated: true)
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                        },
                                        Empty(),
                                        nameLine = new FillFlowContainer
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Direction = FillDirection.Horizontal,
                                            Margin = new MarginPadding { Bottom = 2f },
                                            Children = new Drawable[]
                                            {
                                                difficultyText = new TruncatingSpriteText
                                                {
                                                    Anchor = Anchor.BottomLeft,
                                                    Origin = Anchor.BottomLeft,
                                                    Font = OsuFont.Style.Body.With(weight: FontWeight.SemiBold),
                                                },
                                                mappedByText = new OsuSpriteText
                                                {
                                                    Anchor = Anchor.BottomLeft,
                                                    Origin = Anchor.BottomLeft,
                                                    Text = " mapped by ",
                                                    Font = OsuFont.Style.Body,
                                                },
                                                mapperLink = new MapperLinkContainer
                                                {
                                                    AutoSizeAxes = Axes.Both,
                                                    Anchor = Anchor.BottomLeft,
                                                    Origin = Anchor.BottomLeft,
                                                    Action = openMapperProfile,
                                                    Child = mapperText = new TruncatingSpriteText
                                                    {
                                                        Shadow = true,
                                                        Font = OsuFont.Style.Body.With(weight: FontWeight.SemiBold),
                                                    },
                                                },
                                            },
                                        },
                                    }
                                },
                            }),
                            new ShearAligningWrapper(new Container
                            {
                                Shear = -OsuGame.SHEAR,
                                RelativeSizeAxes = Axes.X,
                                Height = 53,
                                Padding = new MarginPadding { Bottom = border_weight, Right = border_weight },
                                Child = new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Masking = true,
                                    CornerRadius = 10 - border_weight,
                                    Shear = OsuGame.SHEAR,
                                    Children = new Drawable[]
                                    {
                                        new Box
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Colour = colourProvider.Background5.Opacity(0.8f),
                                        },
                                        new GridContainer
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Padding = new MarginPadding { Left = SongSelect.WEDGE_CONTENT_MARGIN, Right = 20f, Vertical = 7.5f },
                                            Shear = -OsuGame.SHEAR,
                                            RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                            ColumnDimensions = new[]
                                            {
                                                new Dimension(),
                                                new Dimension(GridSizeMode.Absolute, 30),
                                                new Dimension(GridSizeMode.AutoSize),
                                            },
                                            Content = new[]
                                            {
                                                new[]
                                                {
                                                    countStatisticsDisplay = new DifficultyStatisticsDisplay
                                                    {
                                                        RelativeSizeAxes = Axes.X,
                                                    },
                                                    Empty(),
                                                    difficultyStatisticsDisplay = new DifficultyStatisticsDisplay(autoSize: true),
                                                }
                                            },
                                        }
                                    },
                                }
                            }),
                        }
                    },
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                // it is not uncommon for the beatmap and the ruleset to change in conjunction during a single update frame.
                // in that process, it is possible for the global bindable triad (beatmap / ruleset / mods) to briefly be partially invalid in combination (e.g. mods invalid for given ruleset).
                // `updateDisplay()` will initiate a difficulty calculation, and if it is allowed to run in that invalid intermediate state, it will loudly fail.
                // therefore, all changes that may initiate a difficulty calculation are debounced until the next frame to ensure the global bindable state is fully consistent -
                // and it's what you'd want to do anyway for performance reasons.
                beatmap.BindValueChanged(_ => Scheduler.AddOnce(updateDisplay));
                ruleset.BindValueChanged(_ => Scheduler.AddOnce(updateDisplay));

                mods.BindValueChanged(m =>
                {
                    settingChangeTracker?.Dispose();

                    Scheduler.AddOnce(updateDisplay);

                    if (m.NewValue.Count > 0)
                    {
                        settingChangeTracker = new ModSettingChangeTracker(m.NewValue);
                        settingChangeTracker.SettingChanged += onModSettingChanged;
                    }
                }, true);
            }

            private void onModSettingChanged(Mod _) => Scheduler.AddOnce(updateDisplay);

            private void openMapperProfile()
            {
                if (!beatmap.IsDefault)
                    linkHandler?.HandleLink(new LinkDetails(LinkAction.OpenUserProfile, beatmap.Value.Metadata.Author));
            }

            [Resolved]
            private ILinkHandler? linkHandler { get; set; }

            private CancellationToken getCancellationToken() => (cancellationSource ??= new CancellationTokenSource()).Token;

            private void updateDisplay()
            {
                countStatsScheduledDelegate?.Cancel();
                countStatsScheduledDelegate = null;
                cancellationSource?.Cancel();
                cancellationSource?.Dispose();
                cancellationSource = null;

                if (beatmap.IsDefault)
                {
                    ratingAndNameContainer.FadeOut(300, Easing.OutQuint);
                    countStatisticsDisplay.FadeOut(300, Easing.OutQuint);
                }
                else
                {
                    ratingAndNameContainer.FadeIn(300, Easing.OutQuint);
                    difficultyText.Text = beatmap.Value.BeatmapInfo.DifficultyName;
                    mapperText.Text = beatmap.Value.Metadata.Author.Username;
                }

                updateStarRating();

                updateCountStatistics();
                updateDifficultyStatistics();
            }

            private void updateStarRating()
            {
                if (beatmap.IsDefault)
                    return;

                var currentBeatmap = beatmap.Value.BeatmapInfo;
                if (mods.Value.Count == 0 && currentBeatmap.Ruleset.Equals(ruleset.Value) && currentBeatmap.StarRating > 0)
                {
                    cachedStarRating.Value = new StarDifficulty(currentBeatmap.StarRating, 0);
                    if (starRatingDisplay.Current != cachedStarRating)
                        starRatingDisplay.Current = cachedStarRating;
                }
                else
                {
                    starRatingDisplay.Current = (Bindable<StarDifficulty>)difficultyCache.GetBindableDifficulty(currentBeatmap, getCancellationToken(), SongSelect.DIFFICULTY_CALCULATION_DEBOUNCE);
                }
            }

            private void applyCountStatistics(IEnumerable<BeatmapStatistic> rawStats, CancellationToken cancellationToken)
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                countStatsBuffer.Clear();
                if (rawStats is BeatmapStatistic[] arr)
                {
                    var statsSpan = arr.AsSpan();
                    for (int i = 0; i < statsSpan.Length; i++)
                    {
                        var s = statsSpan[i];
                        countStatsBuffer.Add(new StatisticDifficulty.Data(s.Name, s.BarDisplayLength ?? 0, s.BarDisplayLength ?? 0, 1, s.Content));
                    }
                }
                else
                {
                    foreach (var s in rawStats)
                        countStatsBuffer.Add(new StatisticDifficulty.Data(s.Name, s.BarDisplayLength ?? 0, s.BarDisplayLength ?? 0, 1, s.Content));
                }

                countStatisticsDisplay.FadeIn(200, Easing.OutQuint);
                countStatisticsDisplay.Statistics = countStatsBuffer;
            }

            private void updateCountStatistics()
            {
                countStatsScheduledDelegate?.Cancel();
                countStatsScheduledDelegate = null;

                var targetWorking = beatmap.Value;
                var targetRuleset = ruleset.Value;

                if (beatmap.IsDefault || targetRuleset == null)
                {
                    countStatisticsDisplay.FadeOut(300, Easing.OutQuint);
                    return;
                }

                if (mods.Value.Count == 0)
                {
                    if (targetWorking.TryGetCachedStatistics(targetRuleset, out var cachedStats))
                    {
                        applyCountStatistics(cachedStats, CancellationToken.None);
                        return;
                    }

                    // Debounce async beatmap decode + statistics conversion during rapid map scrolling.
                    countStatsScheduledDelegate = Scheduler.AddDelayed(() =>
                    {
                        if (!ReferenceEquals(beatmap.Value, targetWorking) || !targetRuleset.Equals(ruleset.Value))
                            return;

                        var cancellationToken = getCancellationToken();

                        targetWorking.GetStatisticsAsync(targetRuleset, cancellationToken).ContinueWith(t =>
                        {
                            if (cancellationToken.IsCancellationRequested)
                                return;

                            var rawStats = t.GetResultSafely();

                            Schedule(() =>
                            {
                                if (cancellationToken.IsCancellationRequested || !ReferenceEquals(beatmap.Value, targetWorking))
                                    return;

                                applyCountStatistics(rawStats, cancellationToken);
                            });
                        }, CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
                    }, 50);
                }
                else
                {
                    // Debounce async playable beatmap statistics conversion with mods during rapid map scrolling.
                    countStatsScheduledDelegate = Scheduler.AddDelayed(() =>
                    {
                        if (!ReferenceEquals(beatmap.Value, targetWorking) || !targetRuleset.Equals(ruleset.Value))
                            return;

                        var cancellationToken = getCancellationToken();
                        var currentMods = mods.Value;
                        var clonedMods = new Mod[currentMods.Count];
                        for (int i = 0; i < currentMods.Count; i++)
                            clonedMods[i] = currentMods[i].DeepClone();

                        Task.Run(() =>
                        {
                            if (cancellationToken.IsCancellationRequested)
                                return;

                            var playableBeatmap = targetWorking.GetPlayableBeatmap(targetRuleset, clonedMods);
                            var rawStats = playableBeatmap.GetStatistics();

                            Schedule(() =>
                            {
                                if (cancellationToken.IsCancellationRequested || !ReferenceEquals(beatmap.Value, targetWorking))
                                    return;

                                applyCountStatistics(rawStats, cancellationToken);
                            });
                        }, cancellationToken);
                    }, 50);
                }
            }

            private void updateDifficultyStatistics() => Scheduler.AddOnce(performUpdateDifficultyStatistics);

            private void performUpdateDifficultyStatistics()
            {
                if (beatmap.IsDefault || ruleset.Value == null)
                {
                    difficultyStatisticsDisplay.Statistics = Array.Empty<StatisticDifficulty.Data>();
                    return;
                }

                Ruleset rulesetInstance = ruleset.Value.GetCachedInstance() ?? ruleset.Value.CreateInstance();

                var displayAttributes = rulesetInstance.GetBeatmapAttributesForDisplay(beatmap.Value.BeatmapInfo, mods.Value);
                difficultyStatsBuffer.Clear();

                if (displayAttributes is RulesetBeatmapAttribute[] arr)
                {
                    for (int i = 0; i < arr.Length; i++)
                        difficultyStatsBuffer.Add(new StatisticDifficulty.Data(arr[i]));
                }
                else
                {
                    foreach (var a in displayAttributes)
                        difficultyStatsBuffer.Add(new StatisticDifficulty.Data(a));
                }

                difficultyStatisticsDisplay.Statistics = difficultyStatsBuffer;
            }

            protected override void Update()
            {
                base.Update();

                float targetMaxWidth = Math.Max(nameLine.DrawWidth - mappedByText.DrawWidth - mapperText.DrawWidth - 20, 0);
                if (difficultyText.MaxWidth != targetMaxWidth)
                    difficultyText.MaxWidth = targetMaxWidth;

                // Use difficulty colour until it gets too dark to be visible against dark backgrounds.
                Color4 col = starRatingDisplay.ForegroundTextColour;

                if (lastDifficultyColour != col)
                {
                    lastDifficultyColour = col;
                    difficultyText.Colour = col;
                    mappedByText.Colour = col;
                    countStatisticsDisplay.AccentColour = col;
                    difficultyStatisticsDisplay.AccentColour = col;
                }
            }

            protected override void Dispose(bool isDisposing)
            {
                countStatsScheduledDelegate?.Cancel();
                countStatsScheduledDelegate = null;
                cancellationSource?.Cancel();
                cancellationSource?.Dispose();
                cancellationSource = null;
                base.Dispose(isDisposing);
            }

            private partial class MapperLinkContainer : OsuHoverContainer
            {
                [BackgroundDependencyLoader]
                private void load(OverlayColourProvider? overlayColourProvider, OsuColour colours)
                {
                    TooltipText = ContextMenuStrings.ViewProfile;
                    IdleColour = overlayColourProvider?.Light2 ?? colours.Blue;
                }
            }
        }
    }
}
