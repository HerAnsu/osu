// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Graphics;
using osu.Game.Graphics.Backgrounds;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osuTK;

namespace osu.Game.Screens.Select
{
    public partial class PanelBeatmap : Panel
    {
        public const float HEIGHT = CarouselItem.DEFAULT_HEIGHT;

        private StarCounter starCounter = null!;
        private ConstrainedIconContainer difficultyIcon = null!;
        private OsuSpriteText variantText = null!;
        private StarRatingDisplay starRatingDisplay = null!;
        private PanelLocalRankDisplay localRank = null!;
        private OsuSpriteText difficultyText = null!;
        private OsuSpriteText authorText = null!;
        private FillFlowContainer mainFill = null!;

        private IBindable<StarDifficulty>? starDifficultyBindable;
        private CancellationTokenSource? starDifficultyCancellationSource;
        private Action<ValueChangedEvent<StarDifficulty>>? starDifficultyChangedCallback;

        private Box backgroundBorder = null!;
        private Box backgroundDifficultyTint = null!;

        private TrianglesV2 triangles = null!;

        [Resolved]
        private IRulesetStore rulesets { get; set; } = null!;

        [Resolved]
        private BeatmapDifficultyCache difficultyCache { get; set; } = null!;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        [Resolved]
        private ISongSelect? songSelect { get; set; }

        private BeatmapInfo beatmap => ((GroupedBeatmap)Item!.Model).Beatmap;

        public PanelBeatmap()
        {
            PanelXOffset = 60;
        }

        [BackgroundDependencyLoader]
        private void load(OverlayColourProvider colourProvider)
        {
            Height = HEIGHT;

            Icon = difficultyIcon = new ConstrainedIconContainer
            {
                Size = new Vector2(9f),
                Margin = new MarginPadding { Left = 2.5f, Right = 1.5f },
                Colour = colourProvider.Background5,
            };

            Background = backgroundBorder = new Box
            {
                RelativeSizeAxes = Axes.Both,
            };

            Content.Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = ColourInfo.GradientHorizontal(colourProvider.Background3, colourProvider.Background4),
                },
                backgroundDifficultyTint = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                },
                triangles = new TrianglesV2
                {
                    ScaleAdjust = 1.2f,
                    Thickness = 0.01f,
                    Velocity = 0.3f,
                    RelativeSizeAxes = Axes.Both,
                },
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
                            AutoSizeAxes = Axes.Both,
                            Padding = new MarginPadding { Bottom = 3.5f },
                            Children = new Drawable[]
                            {
                                new FillFlowContainer
                                {
                                    Direction = FillDirection.Horizontal,
                                    AutoSizeAxes = Axes.Both,
                                    Padding = new MarginPadding { Bottom = 4 },
                                    Children = new Drawable[]
                                    {
                                        variantText = new OsuSpriteText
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
                                        starCounter = new StarCounter
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                            Scale = new Vector2(0.4f)
                                        }
                                    },
                                }
                            }
                        }
                    }
                }
            };
        }

        private static readonly Dictionary<LocalisableString, LocalisableString> cached_variant_strings = new Dictionary<LocalisableString, LocalisableString>();

        public static LocalisableString GetCachedVariantString(LocalisableString variantName)
        {
            lock (cached_variant_strings)
            {
                if (!cached_variant_strings.TryGetValue(variantName, out var formatted))
                    cached_variant_strings[variantName] = formatted = LocalisableString.Interpolate($"[{variantName}] ");

                return formatted;
            }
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
                        starCounter.Current = (float)beatmap.StarRating;
                    }
                }
            }, true);
        }

        protected override void PrepareForUse()
        {
            base.PrepareForUse();

            updateRulesetIcon(beatmap.Ruleset);

            localRank.Beatmap = beatmap;
            difficultyText.Text = beatmap.DifficultyName;
            authorText.Text = beatmap.Metadata.GetRomanisedStrings().MappedBy;

            starRatingDisplay.Current.Value = new StarDifficulty(beatmap.StarRating, 0);
            starCounter.Current = (float)beatmap.StarRating;

            if (needsDifficultyCalculation && carousel?.IsScrollingFast != true)
                computeStarRating();

            updateKeyCount();
        }

        private void updateRulesetIcon(RulesetInfo rulesetInfo)
        {
            if (currentRulesetShortName == rulesetInfo.ShortName && difficultyIcon.HasIcon)
                return;

            difficultyIcon.Icon = getRulesetIcon(rulesetInfo);
            currentRulesetShortName = rulesetInfo.ShortName;
        }

        private Drawable getRulesetIcon(RulesetInfo rulesetInfo)
        {
            var ruleset = rulesets.GetRuleset(rulesetInfo.ShortName);

            if (ruleset is null)
                return new SpriteIcon { Icon = FontAwesome.Regular.QuestionCircle };

            return ruleset.CreateIcon();
        }

        private bool? lastHasRank;

        protected override void FreeAfterUse()
        {
            base.FreeAfterUse();

            localRank.Beatmap = null;

            starDifficultyBindable?.UnbindAll();
            starDifficultyBindable = null;

            if (starDifficultyCancellationSource != null)
            {
                starDifficultyCancellationSource.Cancel();
                starDifficultyCancellationSource.Dispose();
                starDifficultyCancellationSource = null;
            }

            triangles.Paused = false;
            lastHasRank = null;
            starCounter.StopAnimation();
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
            starCounter.Current = (float)starDifficulty.NewValue.Stars;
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

            triangles.Paused = carousel?.IsScrollingFast == true;

            var diffColour = starRatingDisplay.DisplayedDifficultyColour;

            if (AccentColour != diffColour)
            {
                AccentColour = diffColour;
                starCounter.Colour = diffColour;

                backgroundBorder.Colour = diffColour;
                backgroundDifficultyTint.Colour = ColourInfo.GradientHorizontal(diffColour.Opacity(0.25f), diffColour.Opacity(0f));

                triangles.Colour = ColourInfo.GradientVertical(diffColour.Opacity(0.25f), diffColour.Opacity(0f));
            }

            var textColour = starRatingDisplay.DisplayedDifficultyTextColour;
            if (difficultyIcon.Colour != textColour)
                difficultyIcon.Colour = textColour;
        }

        private void updateKeyCount()
        {
            if (Item == null)
                return;

            if (!currentRulesetHasMultipleVariants)
            {
                variantText.Alpha = 0;
                return;
            }

            var rulesetInstance = ruleset.Value.GetCachedInstance();
            if (rulesetInstance == null)
                return;

            int variant = rulesetInstance.GetVariantForBeatmap(beatmap, mods.Value);
            var variantName = rulesetInstance.GetVariantName(variant);

            variantText.Alpha = 1;
            variantText.Text = GetCachedVariantString(variantName);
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
