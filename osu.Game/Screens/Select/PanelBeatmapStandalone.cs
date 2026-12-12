// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Graphics;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osuTK;

namespace osu.Game.Screens.Select
{
    public partial class PanelBeatmapStandalone : Panel
    {
        public const float HEIGHT = CarouselItem.DEFAULT_HEIGHT * 1.6f;

        [Resolved]
        private IRulesetStore rulesets { get; set; } = null!;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        [Resolved]
        private ISongSelect? songSelect { get; set; }

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved]
        private BeatmapDifficultyCache difficultyCache { get; set; } = null!;

        private IBindable<StarDifficulty>? starDifficultyBindable;
        private CancellationTokenSource? starDifficultyCancellationSource;
        private Action<ValueChangedEvent<StarDifficulty>>? starDifficultyChangedCallback;

        private PanelSetBackground beatmapBackground = null!;

        private OsuSpriteText titleText = null!;
        private OsuSpriteText artistText = null!;
        private FillFlowContainer statusFlow = null!;
        private BeatmapSetOnlineStatusPill statusPill = null!;

        private ConstrainedIconContainer difficultyIcon = null!;
        private StarRatingDisplay starRatingDisplay = null!;
        private SpreadDisplay spreadDisplay = null!;
        private PanelLocalRankDisplay localRank = null!;
        private OsuSpriteText keyCountText = null!;
        private OsuSpriteText difficultyText = null!;
        private OsuSpriteText authorText = null!;
        private FillFlowContainer mainFill = null!;

        private Box backgroundBorder = null!;

        private BeatmapInfo beatmap => ((GroupedBeatmap)Item!.Model).Beatmap;

        public PanelBeatmapStandalone()
        {
            PanelXOffset = 20;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Height = HEIGHT;

            Icon = difficultyIcon = new ConstrainedIconContainer
            {
                Size = new Vector2(12),
                Margin = new MarginPadding { Left = 4f, Right = 3f },
                Colour = colourProvider.Background5,
            };

            Background = backgroundBorder = new Box
            {
                RelativeSizeAxes = Axes.Both,
            };

            Content.Children = new Drawable[]
            {
                beatmapBackground = new PanelSetBackground(),
                new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Spacing = new Vector2(5),
                    Margin = new MarginPadding { Left = 6.5f },
                    Direction = FillDirection.Horizontal,
                    Children = new Drawable[]
                    {
                        localRank = new PanelLocalRankDisplay
                        {
                            Scale = new Vector2(0.8f),
                            Origin = Anchor.CentreLeft,
                            Anchor = Anchor.CentreLeft,
                        },
                        mainFill = new FillFlowContainer
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Direction = FillDirection.Vertical,
                            Padding = new MarginPadding { Bottom = 4.8f },
                            AutoSizeAxes = Axes.Both,
                            Children = new Drawable[]
                            {
                                titleText = new OsuSpriteText
                                {
                                    Font = OsuFont.Style.Heading2.With(typeface: Typeface.TorusAlternate, weight: FontWeight.Bold),
                                },
                                artistText = new OsuSpriteText
                                {
                                    Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold),
                                    Padding = new MarginPadding { Top = -2 },
                                },
                                statusFlow = new FillFlowContainer
                                {
                                    Direction = FillDirection.Horizontal,
                                    AutoSizeAxes = Axes.Both,
                                    Padding = new MarginPadding { Top = 2, Bottom = 2 },
                                    Children = new Drawable[]
                                    {
                                        statusPill = new BeatmapSetOnlineStatusPill
                                        {
                                            Animated = false,
                                            Origin = Anchor.BottomLeft,
                                            Anchor = Anchor.BottomLeft,
                                            TextSize = OsuFont.Style.Caption2.Size,
                                            Margin = new MarginPadding { Right = 4f },
                                        },
                                        keyCountText = new OsuSpriteText
                                        {
                                            Font = OsuFont.Style.Body.With(weight: FontWeight.SemiBold),
                                            Anchor = Anchor.BottomLeft,
                                            Origin = Anchor.BottomLeft,
                                            Alpha = 0,
                                        },
                                        difficultyText = new OsuSpriteText
                                        {
                                            Font = OsuFont.Style.Body.With(weight: FontWeight.SemiBold),
                                            Anchor = Anchor.BottomLeft,
                                            Origin = Anchor.BottomLeft,
                                            Margin = new MarginPadding { Right = 3f },
                                        },
                                        authorText = new OsuSpriteText
                                        {
                                            Colour = colourProvider.Content2,
                                            Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold),
                                            Anchor = Anchor.BottomLeft,
                                            Origin = Anchor.BottomLeft
                                        }
                                    }
                                },
                                new FillFlowContainer
                                {
                                    Direction = FillDirection.Horizontal,
                                    Spacing = new Vector2(3),
                                    AutoSizeAxes = Axes.Both,
                                    Children = new Drawable[]
                                    {
                                        starRatingDisplay = new StarRatingDisplay(default, StarRatingDisplaySize.Small, animated: true)
                                        {
                                            Origin = Anchor.CentreLeft,
                                            Anchor = Anchor.CentreLeft,
                                            Scale = new Vector2(0.875f),
                                        },
                                        spreadDisplay = new SpreadDisplay
                                        {
                                            Origin = Anchor.CentreLeft,
                                            Anchor = Anchor.CentreLeft,
                                            Selected = { BindTarget = Selected },
                                        }
                                    },
                                }
                            }
                        }
                    }
                }
            };

            statusFlow.SetLayoutPosition(statusPill, 0);
            statusFlow.SetLayoutPosition(keyCountText, 2);
            statusFlow.SetLayoutPosition(difficultyText, 3);
            statusFlow.SetLayoutPosition(authorText, 4);
        }

        private static bool hasMultipleVariants(Ruleset ruleset)
        {
            if (ruleset.GameplayVariants is ICollection<int> col)
                return col.Count > 1;

            using var enumerator = ruleset.GameplayVariants.GetEnumerator();
            return enumerator.MoveNext() && enumerator.MoveNext();
        }

        private string? currentRulesetShortName;
        private bool currentRulesetHasMultipleVariants;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            ruleset.BindValueChanged(r =>
            {
                var instance = r.NewValue?.GetCachedInstance();
                currentRulesetHasMultipleVariants = instance != null && hasMultipleVariants(instance);
                updateKeyCount();
            });

            var initialInstance = ruleset.Value?.GetCachedInstance();
            currentRulesetHasMultipleVariants = initialInstance != null && hasMultipleVariants(initialInstance);

            mods.BindValueChanged(_ =>
            {
                updateKeyCount();
                if (Item != null)
                {
                    if (needsDifficultyCalculation && carousel?.IsScrollingFast != true)
                    {
                        computeStarRating();
                    }
                    else if (!needsDifficultyCalculation)
                    {
                        starDifficultyBindable?.UnbindAll();
                        starDifficultyBindable = null;

                        if (starDifficultyCancellationSource != null)
                        {
                            starDifficultyCancellationSource.Cancel();
                            starDifficultyCancellationSource.Dispose();
                            starDifficultyCancellationSource = null;
                        }

                        starRatingDisplay.Current.Value = new StarDifficulty(beatmap.StarRating, 0);
                        spreadDisplay.StarDifficulty.Value = new StarDifficulty(beatmap.StarRating, 0);
                    }
                }
            }, true);

            Selected.BindValueChanged(s =>
            {
                Expanded.Value = s.NewValue;
            }, true);
        }

        protected override void PrepareForUse()
        {
            base.PrepareForUse();

            var beatmapSet = beatmap.BeatmapSet!;

            beatmapBackground.Beatmap = beatmaps.GetPanelWorkingBeatmap(beatmap);

            var strings = beatmapSet.Metadata.GetRomanisedStrings();
            titleText.Text = strings.Title;
            artistText.Text = strings.Artist;
            updateBeatmapUpdateButton(beatmapSet);
            statusPill.Status = beatmap.Status;

            updateRulesetIcon(beatmap.Ruleset);
            difficultyIcon.Show();

            localRank.Beatmap = beatmap;
            difficultyText.Text = beatmap.DifficultyName;
            authorText.Text = strings.MappedBy;

            starRatingDisplay.Current.Value = new StarDifficulty(beatmap.StarRating, 0);
            spreadDisplay.StarDifficulty.Value = new StarDifficulty(beatmap.StarRating, 0);

            if (needsDifficultyCalculation && carousel?.IsScrollingFast != true)
                computeStarRating();

            spreadDisplay.Beatmap.Value = beatmap;
            updateKeyCount();
        }

        private bool? lastHasRank;

        private void updateBeatmapUpdateButton(BeatmapSetInfo? beatmapSet) => UpdateBeatmapUpdateButton(beatmapSet, statusFlow, 1, static () => new PanelUpdateBeatmapButton
        {
            Scale = new Vector2(0.8f),
            Anchor = Anchor.BottomLeft,
            Origin = Anchor.BottomLeft,
            Margin = new MarginPadding { Right = 4f, Bottom = -1f },
        });

        protected override void FreeAfterUse()
        {
            base.FreeAfterUse();

            beatmapBackground.Beatmap = null;
            updateBeatmapUpdateButton(null);
            localRank.Beatmap = null;

            starDifficultyBindable?.UnbindAll();
            starDifficultyBindable = null;
            spreadDisplay.Beatmap.Value = null;

            if (starDifficultyCancellationSource != null)
            {
                starDifficultyCancellationSource.Cancel();
                starDifficultyCancellationSource.Dispose();
                starDifficultyCancellationSource = null;
            }

            lastHasRank = null;
        }

        private bool needsDifficultyCalculation =>
            beatmap.StarRating <= 0
            || mods.Value.Count > 0
            || (ruleset.Value != null && beatmap.Ruleset.OnlineID != ruleset.Value.OnlineID);

        private void computeStarRating()
        {
            if (starDifficultyCancellationSource != null)
            {
                starDifficultyCancellationSource.Cancel();
                starDifficultyCancellationSource.Dispose();
                starDifficultyCancellationSource = null;
            }

            if (Item == null)
                return;

            starDifficultyCancellationSource = new CancellationTokenSource();

            starDifficultyBindable?.UnbindAll();
            starDifficultyBindable = difficultyCache.GetBindableDifficulty(beatmap, starDifficultyCancellationSource.Token, SongSelect.DIFFICULTY_CALCULATION_DEBOUNCE);
            starDifficultyBindable.BindValueChanged(starDifficultyChangedCallback ??= onStarDifficultyChanged, true);
        }

        private void onStarDifficultyChanged(ValueChangedEvent<StarDifficulty> starDifficulty)
        {
            starRatingDisplay.Current.Value = starDifficulty.NewValue;
            spreadDisplay.StarDifficulty.Value = starDifficulty.NewValue;
        }

        protected override void Update()
        {
            base.Update();

            if (Item?.IsVisible != true)
            {
                if (starDifficultyCancellationSource != null)
                {
                    starDifficultyCancellationSource.Cancel();
                    starDifficultyCancellationSource.Dispose();
                    starDifficultyCancellationSource = null;
                }
            }
            else if (needsDifficultyCalculation && starDifficultyBindable == null && carousel?.IsScrollingFast != true)
            {
                computeStarRating();
            }

            // Dirty hack to make sure we don't take up spacing in parent fill flow when not displaying a rank.
            // I can't find a better way to do this.
            bool hasRank = localRank.HasRank;
            if (hasRank != lastHasRank)
            {
                lastHasRank = hasRank;
                float targetLeft = hasRank ? 0 : -3f / starRatingDisplay.Scale.X;
                mainFill.Margin = new MarginPadding { Left = targetLeft };
            }

            var diffColour = starRatingDisplay.DisplayedDifficultyColour;

            if (AccentColour != diffColour)
            {
                AccentColour = diffColour;
                spreadDisplay.Current.Colour = diffColour;
                backgroundBorder.Colour = diffColour;
            }

            var textColour = starRatingDisplay.DisplayedDifficultyTextColour;
            if (difficultyIcon.Colour != textColour)
                difficultyIcon.Colour = textColour;
        }

        private void updateRulesetIcon(RulesetInfo rulesetInfo)
        {
            if (currentRulesetShortName == rulesetInfo.ShortName && difficultyIcon.HasIcon)
                return;

            var r = rulesets.GetRuleset(rulesetInfo.ShortName);
            difficultyIcon.Icon = r != null ? r.CreateIcon() : rulesetInfo.CreateIcon();
            currentRulesetShortName = rulesetInfo.ShortName;
        }

        private void updateKeyCount()
        {
            if (Item == null)
                return;

            if (!currentRulesetHasMultipleVariants)
            {
                keyCountText.Alpha = 0;
                return;
            }

            var rulesetInstance = ruleset.Value.GetCachedInstance();
            if (rulesetInstance == null)
                return;

            int variant = rulesetInstance.GetVariantForBeatmap(beatmap, mods.Value);
            var variantName = rulesetInstance.GetVariantName(variant);

            keyCountText.Alpha = 1;
            keyCountText.Text = PanelBeatmap.GetCachedVariantString(variantName);
        }

        public override MenuItem[] ContextMenuItems
        {
            get
            {
                if (Item == null || songSelect == null)
                    return Array.Empty<MenuItem>();

                List<MenuItem> items = new List<MenuItem>(8);
                foreach (var action in songSelect.GetForwardActions(beatmap))
                    items.Add(action);

                return items.ToArray();
            }
        }
    }
}
