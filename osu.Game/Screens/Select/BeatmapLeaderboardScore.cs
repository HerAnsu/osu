// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Extensions;
using osu.Game.Graphics;
using osu.Game.Graphics.Backgrounds;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Users;
using osu.Game.Users.Drawables;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;
using CommonStrings = osu.Game.Localisation.CommonStrings;

namespace osu.Game.Screens.Select
{
    public sealed partial class BeatmapLeaderboardScore : OsuClickableContainer, IHasContextMenu, IHasCustomTooltip<ScoreInfo>
    {
        public const int HEIGHT = 50;
        public const int CORNER_RADIUS = 10;
        public const int TRANSITION_DURATION = 200;

        public static readonly Color4 PERSONAL_BEST_GRADIENT_LEFT = Color4Extensions.FromHex("#66FFCC");
        public static readonly Color4 PERSONAL_BEST_GRADIENT_RIGHT = Color4Extensions.FromHex("#51A388");

        public ScoreInfo Score { get; private set; }

        public Bindable<IReadOnlyList<Mod>> SelectedMods = new Bindable<IReadOnlyList<Mod>>();

        private static readonly Func<Mod, bool> always_valid_mod = static _ => true;

        /// <summary>
        /// A function determining whether each mod in the score can be selected.
        /// A return value of <see langword="true"/> means that the mod can be selected in the current context.
        /// A return value of <see langword="false"/> means that the mod cannot be selected in the current context.
        /// </summary>
        public Func<Mod, bool> IsValidMod { get; set; } = always_valid_mod;

        public int? Rank { get; set; }
        public HighlightType? Highlight { get; set; }
        public Action<ScoreInfo>? ShowReplay { get; set; }

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        [Resolved]
        private IDialogOverlay? dialogOverlay { get; set; }

        [Resolved]
        private ScoreManager scoreManager { get; set; } = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private OsuGame? game { get; set; }

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        private const float expanded_right_content_width = 200;
        private const float grade_width = 35;
        private const float username_min_width = 120;
        private const float statistics_regular_min_width = 165;
        private const float statistics_compact_min_width = 90;
        private const float rank_label_width = 40;

        private static readonly MarginPadding positional_input_margin = new MarginPadding { Vertical = BeatmapLeaderboardWedge.SPACING_BETWEEN_SCORES / 2f };
        private static readonly LocalisableString header_combo = BeatmapsetsStrings.ShowScoreboardHeadersCombo.ToUpper();
        private static readonly LocalisableString header_accuracy = BeatmapsetsStrings.ShowScoreboardHeadersAccuracy.ToUpper();
        private static readonly ColourInfo cover_background_gradient = ColourInfo.GradientHorizontal(Colour4.White.Opacity(0.5f), Colour4.FromHex(@"222A27").Opacity(1));

        private static readonly string[] cached_rank_strings = new string[101];

        static BeatmapLeaderboardScore()
        {
            for (int i = 1; i <= 100; i++)
                cached_rank_strings[i] = $"#{i}";
        }

        private static string formatRankText(int? rank)
        {
            if (rank == null)
                return "-";

            int val = rank.Value;
            if ((uint)val <= 100 && val > 0)
                return cached_rank_strings[val];

            return $"#{val.FormatRank()}";
        }
        private Colour4 foregroundColour;
        private Colour4 foregroundHoverColour;
        private Colour4 backgroundColour;
        private Colour4 backgroundHoverColour;
        private ColourInfo totalScoreBackgroundGradient;
        private ColourInfo totalScoreHoverGradient;
        private ColourInfo highlightNormalColour;
        private ColourInfo highlightHoverColour;

        private IBindable<ScoringMode> scoringMode { get; set; } = null!;

        private Box background = null!;
        private Box foreground = null!;

        private ClickableAvatar innerAvatar = null!;

        private Container centreContent = null!;
        private Container rightContent = null!;

        private FillFlowContainer<Drawable> modsContainer = null!;

        private Box totalScoreBackground = null!;

        private FillFlowContainer statisticsContainer = null!;
        private Container highlightGradient = null!;
        private Container rankLabelStandalone = null!;
        private Container rankLabelOverlay = null!;
        private TrianglesV2 triangles = null!;

        private ColourInfo totalScoreRankGradient;
        private Box rightBoxGradientBox = null!;
        private Box gradeBox = null!;
        private Box totalScoreRankGradientBox = null!;
        private OsuSpriteText rankLetterText = null!;
        private OsuSpriteText totalScoreText = null!;
        private Bindable<string>? totalScoreBindable;

        private CoverBackground coverBackground = null!;
        private UpdateableFlag countryFlag = null!;
        private UpdateableTeamFlag teamFlag = null!;
        private DateLabel dateLabel = null!;
        private TruncatingSpriteText usernameText = null!;
        private ScoreComponentLabel comboLabel = null!;
        private ScoreComponentLabel accuracyLabel = null!;
        private RankLabel standaloneRankLabel = null!;
        private RankLabel overlayRankLabel = null!;

        private readonly List<ModIcon> pooledModIcons = new List<ModIcon>();
        private ScoreRank? lastAppliedGrade;
        private bool modsLoaded;
        private bool modsDirty = true;
        private bool isPaused;

        public BeatmapLeaderboardScore(bool sheared = true)
            : this(new ScoreInfo { BeatmapInfo = new BeatmapInfo(), Ruleset = new RulesetInfo(), User = new APIUser() }, sheared)
        {
        }

        private readonly bool sheared;
        private readonly Vector2 invertedShear;

        public bool Paused
        {
            get => isPaused;
            set
            {
                if (isPaused == value) return;

                isPaused = value;
                if (triangles != null)
                    triangles.Paused = value;
            }
        }

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos)
        {
            var inputRectangle = DrawRectangle.Inflate(positional_input_margin);
            return inputRectangle.Contains(ToLocalSpace(screenSpacePos));
        }

        public BeatmapLeaderboardScore(ScoreInfo score, bool sheared = true)
        {
            Score = score;

            this.sheared = sheared;
            invertedShear = sheared ? -OsuGame.SHEAR : Vector2.Zero;

            Shear = sheared ? OsuGame.SHEAR : Vector2.Zero;
            RelativeSizeAxes = Axes.X;
            Height = HEIGHT;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            foregroundColour = colourProvider.Background5;
            foregroundHoverColour = foregroundColour.Lighten(0.2f);

            backgroundColour = colourProvider.Background3;
            backgroundHoverColour = backgroundColour.Lighten(0.2f);

            var backgroundTransparent = backgroundColour.Opacity(0);
            totalScoreBackgroundGradient = ColourInfo.GradientHorizontal(backgroundTransparent, backgroundColour);
            totalScoreHoverGradient = ColourInfo.GradientHorizontal(backgroundTransparent.Lighten(0.2f), backgroundColour.Lighten(0.2f));

            highlightNormalColour = getHighlightColour(Highlight, 0);
            highlightHoverColour = getHighlightColour(Highlight, 0.2f);

            Child = new Container
            {
                Masking = true,
                CornerRadius = CORNER_RADIUS,
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    background = new Box
                    {
                        Alpha = 0.4f,
                        RelativeSizeAxes = Axes.Both,
                        Colour = backgroundColour
                    },
                    rankLabelStandalone = new Container
                    {
                        Width = rank_label_width,
                        RelativeSizeAxes = Axes.Y,
                        Children = new Drawable[]
                        {
                            highlightGradient = new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Right = -10f },
                                Alpha = Highlight != null ? 1 : 0,
                                Colour = highlightNormalColour,
                                Child = new Box { RelativeSizeAxes = Axes.Both },
                            },
                            standaloneRankLabel = new RankLabel(Rank, sheared, darkText: Highlight == HighlightType.Own)
                            {
                                RelativeSizeAxes = Axes.Both,
                            }
                        },
                    },
                    centreContent = new Container
                    {
                        Name = @"Centre container",
                        RelativeSizeAxes = Axes.Both,
                        Child = new Container
                        {
                            Masking = true,
                            CornerRadius = CORNER_RADIUS,
                            RelativeSizeAxes = Axes.Both,
                            Children = new Drawable[]
                            {
                                foreground = new Box
                                {
                                    Alpha = 0.4f,
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = foregroundColour
                                },
                                coverBackground = new CoverBackground
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Model = Score.User,
                                    Shear = invertedShear,
                                    Anchor = Anchor.BottomLeft,
                                    Origin = Anchor.BottomLeft,
                                    Colour = cover_background_gradient,
                                },
                                new GridContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    ColumnDimensions = new[]
                                    {
                                        new Dimension(GridSizeMode.AutoSize),
                                        new Dimension(),
                                        new Dimension(GridSizeMode.AutoSize),
                                    },
                                    Content = new[]
                                    {
                                        new Drawable[]
                                        {
                                            new Container
                                            {
                                                AutoSizeAxes = Axes.Both,
                                                CornerRadius = CORNER_RADIUS,
                                                Masking = true,
                                                Children = new Drawable[]
                                                {
                                                    new DelayedLoadWrapper(innerAvatar = new ClickableAvatar(Score.User)
                                                    {
                                                        Anchor = Anchor.Centre,
                                                        Origin = Anchor.Centre,
                                                        Scale = new Vector2(1.1f),
                                                        Shear = invertedShear,
                                                        RelativeSizeAxes = Axes.Both,
                                                    })
                                                    {
                                                        RelativeSizeAxes = Axes.None,
                                                        Size = new Vector2(HEIGHT)
                                                    },
                                                    rankLabelOverlay = new Container
                                                    {
                                                        RelativeSizeAxes = Axes.Both,
                                                        Alpha = 0,
                                                        Children = new Drawable[]
                                                        {
                                                            new Box
                                                            {
                                                                RelativeSizeAxes = Axes.Both,
                                                                Colour = Colour4.Black.Opacity(0.5f),
                                                            },
                                                            overlayRankLabel = new RankLabel(Rank, sheared, false)
                                                            {
                                                                AutoSizeAxes = Axes.Both,
                                                                Anchor = Anchor.Centre,
                                                                Origin = Anchor.Centre,
                                                            },
                                                        }
                                                    }
                                                },
                                            },
                                            new FillFlowContainer
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                                Direction = FillDirection.Vertical,
                                                Padding = new MarginPadding { Horizontal = CORNER_RADIUS },
                                                Children = new Drawable[]
                                                {
                                                    new FillFlowContainer
                                                    {
                                                        Shear = invertedShear,
                                                        Direction = FillDirection.Horizontal,
                                                        Spacing = new Vector2(5),
                                                        AutoSizeAxes = Axes.Both,
                                                        Masking = true,
                                                        Children = new Drawable[]
                                                        {
                                                            countryFlag = new UpdateableFlag(Score.User.CountryCode)
                                                            {
                                                                Anchor = Anchor.CentreLeft,
                                                                Origin = Anchor.CentreLeft,
                                                                Size = new Vector2(20, 14),
                                                            },
                                                            teamFlag = new UpdateableTeamFlag(Score.User.Team)
                                                            {
                                                                Anchor = Anchor.CentreLeft,
                                                                Origin = Anchor.CentreLeft,
                                                                Size = new Vector2(30, 15),
                                                            },
                                                            dateLabel = new DateLabel(Score.Date)
                                                            {
                                                                Anchor = Anchor.CentreLeft,
                                                                Origin = Anchor.CentreLeft,
                                                                Colour = colourProvider.Content2,
                                                                UseFullGlyphHeight = false,
                                                            }
                                                        }
                                                    },
                                                    usernameText = new TruncatingSpriteText
                                                    {
                                                        RelativeSizeAxes = Axes.X,
                                                        Shear = invertedShear,
                                                        Text = Score.User.Username,
                                                        Font = OsuFont.Style.Heading2,
                                                    }
                                                }
                                            },
                                            new Container
                                            {
                                                AutoSizeAxes = Axes.Both,
                                                Anchor = Anchor.CentreRight,
                                                Origin = Anchor.CentreRight,
                                                Child = statisticsContainer = new FillFlowContainer
                                                {
                                                    Name = @"Statistics container",
                                                    Padding = new MarginPadding { Right = 10 },
                                                    Spacing = new Vector2(20, 0),
                                                    Shear = invertedShear,
                                                    Anchor = Anchor.CentreRight,
                                                    Origin = Anchor.CentreRight,
                                                    AutoSizeAxes = Axes.Both,
                                                    Direction = FillDirection.Horizontal,
                                                    Children = new Drawable[]
                                                    {
                                                        comboLabel = new ScoreComponentLabel(header_combo, $"{Score.MaxCombo}x",
                                                            Score.IsPerfect(), 60),
                                                        accuracyLabel = new ScoreComponentLabel(header_accuracy, Score.DisplayAccuracy, Score.Accuracy == 1,
                                                            55),
                                                    },
                                                    Alpha = 0,
                                                }
                                            }
                                        }
                                    }
                                },
                            },
                        },
                    },
                    rightContent = new Container
                    {
                        Anchor = Anchor.TopRight,
                        Origin = Anchor.TopRight,
                        Name = @"Right content",
                        RelativeSizeAxes = Axes.Y,
                        Child = new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            Anchor = Anchor.TopRight,
                            Origin = Anchor.TopRight,
                            Children = new Drawable[]
                            {
                                new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Padding = new MarginPadding { Right = grade_width },
                                    Child = rightBoxGradientBox = new Box
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                    },
                                },
                                gradeBox = new Box
                                {
                                    RelativeSizeAxes = Axes.Y,
                                    Width = grade_width,
                                    Anchor = Anchor.TopRight,
                                    Origin = Anchor.TopRight,
                                },
                                triangles = new TrianglesV2
                                {
                                    Shear = invertedShear,
                                    RelativeSizeAxes = Axes.Both,
                                    Anchor = Anchor.TopRight,
                                    Origin = Anchor.TopRight,
                                    SpawnRatio = 2,
                                    Velocity = 0.7f,
                                },
                                new Container
                                {
                                    Shear = invertedShear,
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    RelativeSizeAxes = Axes.Y,
                                    Width = grade_width,
                                    Child = rankLetterText = new OsuSpriteText
                                    {
                                        Anchor = Anchor.Centre,
                                        Origin = Anchor.Centre,
                                        Spacing = new Vector2(-2),
                                        Font = OsuFont.Numeric.With(size: 14),
                                        ShadowColour = Color4.Black.Opacity(0.3f),
                                        ShadowOffset = new Vector2(0, 0.08f),
                                        Shadow = true,
                                        UseFullGlyphHeight = false,
                                    },
                                },
                                new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Padding = new MarginPadding { Right = grade_width },
                                    Child = new Container
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Masking = true,
                                        CornerRadius = CORNER_RADIUS,
                                        Children = new Drawable[]
                                        {
                                            totalScoreBackground = new Box
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                                Colour = totalScoreBackgroundGradient,
                                            },
                                            totalScoreRankGradientBox = new Box
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                            },
                                            new FillFlowContainer
                                            {
                                                AutoSizeAxes = Axes.Both,
                                                Anchor = Anchor.CentreRight,
                                                Origin = Anchor.CentreRight,
                                                Direction = FillDirection.Vertical,
                                                Padding = new MarginPadding { Horizontal = CORNER_RADIUS },
                                                Spacing = new Vector2(0f, -2f),
                                                Children = new Drawable[]
                                                {
                                                    totalScoreText = new OsuSpriteText
                                                    {
                                                        Anchor = Anchor.TopRight,
                                                        Origin = Anchor.TopRight,
                                                        UseFullGlyphHeight = false,
                                                        Current = totalScoreBindable = scoreManager.GetBindableTotalScoreString(Score),
                                                        Spacing = new Vector2(-1.5f),
                                                        Font = OsuFont.Style.Subtitle.With(weight: FontWeight.Light, fixedWidth: true),
                                                        Shear = invertedShear,
                                                    },
                                                    modsContainer = new FillFlowContainer<Drawable>
                                                    {
                                                        Anchor = Anchor.TopRight,
                                                        Origin = Anchor.TopRight,
                                                        AutoSizeAxes = Axes.Both,
                                                        Direction = FillDirection.Horizontal,
                                                        Spacing = new Vector2(-10, 0),
                                                        Shear = invertedShear,
                                                    },
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        },
                    }
                }
            };

            applyGradeColours();
            innerAvatar.OnLoadComplete += fadeInAvatar;
        }

        public void SetScore(ScoreInfo score, int? rank, HighlightType? highlight, IBindable<IReadOnlyList<Mod>> modsTarget, Func<Mod, bool>? isValidMod = null, Action? action = null, Action<ScoreInfo>? showReplay = null)
        {
            clearCardTransforms();
            SelectedMods.UnbindBindings();
            SelectedMods.Disabled = false;
            SelectedMods.BindTarget = modsTarget;

            IsValidMod = isValidMod ?? always_valid_mod;
            Action = action;
            ShowReplay = showReplay;

            bool sameScoreRef = ReferenceEquals(Score, score);
            Score = score;
            Rank = rank;
            Highlight = highlight;
            modsDirty = true;

            if (LoadState < LoadState.Ready)
                return;

            highlightNormalColour = getHighlightColour(Highlight, 0);
            highlightHoverColour = getHighlightColour(Highlight, 0.2f);

            highlightGradient.Alpha = Highlight != null ? 1 : 0;
            highlightGradient.Colour = IsHovered ? highlightHoverColour : highlightNormalColour;
            foreground.Colour = IsHovered ? foregroundHoverColour : foregroundColour;
            background.Colour = IsHovered ? backgroundHoverColour : backgroundColour;
            totalScoreBackground.Colour = IsHovered ? totalScoreHoverGradient : totalScoreBackgroundGradient;
            rankLabelOverlay.Alpha = IsHovered && currentMode != DisplayMode.Full ? 1 : 0;

            standaloneRankLabel.UpdateRank(Rank, Highlight == HighlightType.Own);
            overlayRankLabel.UpdateRank(Rank, false);

            applyGradeColours();

            coverBackground.Model = Score.User;
            innerAvatar.User = Score.User;
            countryFlag.CountryCode = Score.User.CountryCode;
            teamFlag.Team = Score.User.Team;
            dateLabel.Date = Score.Date;
            usernameText.Text = Score.User.Username;

            comboLabel.UpdateValue($"{Score.MaxCombo}x", Score.IsPerfect());
            accuracyLabel.UpdateValue(Score.DisplayAccuracy, Score.Accuracy == 1);

            if (!sameScoreRef)
            {
                var previousBindable = totalScoreBindable;
                totalScoreBindable = scoreManager.GetBindableTotalScoreString(Score);
                totalScoreText.Current = totalScoreBindable;
                previousBindable?.UnbindAll();
            }

            if (modsLoaded)
                updateModDisplay();
        }

        public void ResetForPool()
        {
            clearCardTransforms();
            SelectedMods.UnbindBindings();
            SelectedMods.Disabled = false;
            Action = null;
            ShowReplay = null;
            IsValidMod = always_valid_mod;
            Paused = false;
            Alpha = 1;
            X = 0;
            Colour = Colour4.White;

            if (LoadState >= LoadState.Ready)
            {
                foreground.Colour = foregroundColour;
                background.Colour = backgroundColour;
                totalScoreBackground.Colour = totalScoreBackgroundGradient;
                rankLabelOverlay.Alpha = 0;
            }
        }

        private void clearCardTransforms()
        {
            ClearTransforms();

            if (LoadState < LoadState.Ready)
                return;

            highlightGradient.ClearTransforms();
            foreground.ClearTransforms();
            background.ClearTransforms();
            totalScoreBackground.ClearTransforms();
            rankLabelOverlay.ClearTransforms();
        }

        private void applyGradeColours()
        {
            if (lastAppliedGrade == Score.Rank)
                return;

            lastAppliedGrade = Score.Rank;

            var backgroundTransparent = backgroundColour.Opacity(0);
            var rankColour = OsuColour.ForRank(Score.Rank);
            var rankColourDarkened = rankColour.Darken(0.2f);
            var rankColourSemiTransparent = rankColour.Opacity(0.5f);

            rightBoxGradientBox.Colour = ColourInfo.GradientHorizontal(backgroundTransparent, rankColour);
            gradeBox.Colour = rankColour;
            triangles.Colour = ColourInfo.GradientHorizontal(backgroundTransparent, rankColourDarkened);
            totalScoreRankGradient = ColourInfo.GradientHorizontal(backgroundTransparent, rankColourSemiTransparent);
            totalScoreRankGradientBox.Colour = totalScoreRankGradient;

            rankLetterText.Colour = DrawableRank.GetRankLetterColour(Score.Rank);
            rankLetterText.Text = DrawableRank.GetRankLetter(Score.Rank);
        }

        private static void fadeInAvatar(Drawable d) => d.FadeInFromZero(200);

        private ColourInfo getHighlightColour(HighlightType? highlightType, float lightenAmount = 0)
        {
            switch (highlightType)
            {
                case HighlightType.Own:
                    return ColourInfo.GradientHorizontal(PERSONAL_BEST_GRADIENT_LEFT.Lighten(lightenAmount), PERSONAL_BEST_GRADIENT_RIGHT.Lighten(lightenAmount));

                case HighlightType.Friend:
                    return ColourInfo.GradientHorizontal(colours.Pink1.Lighten(lightenAmount), colours.Pink3.Lighten(lightenAmount));

                default:
                    return Colour4.White;
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            scoringMode = config.GetBindable<ScoringMode>(OsuSetting.ScoreDisplayMode);
            scoringMode.BindValueChanged(onScoringModeChanged, true);

            // Pre-initialize padding and display mode so children don't jump on the first frame or when unpaused
            float initialRightPadding = rightContent.Width > 0 ? rightContent.Width : 170;
            float initialLeftPadding = rank_label_width;
            lastLeftPadding = initialLeftPadding;
            lastRightPadding = initialRightPadding;
            centreContent.Padding = new MarginPadding
            {
                Left = initialLeftPadding,
                Right = initialRightPadding,
            };

            updateDisplayMode(DisplayMode.Full);
        }

        private void onScoringModeChanged(ValueChangedEvent<ScoringMode> s)
        {
            switch (s.NewValue)
            {
                case ScoringMode.Standardised:
                    rightContent.Width = 170;
                    break;

                case ScoringMode.Classic:
                    rightContent.Width = expanded_right_content_width;
                    break;
            }

            updateModDisplay();
        }

        private void updateModDisplay()
        {
            if (modsLoaded && !modsDirty)
                return;

            modsLoaded = true;
            modsDirty = false;

            var mods = Score.Mods;
            if (mods.Length == 0)
            {
                modsContainer.Padding = new MarginPadding();
                for (int i = 0; i < pooledModIcons.Count; i++)
                    pooledModIcons[i].Alpha = 0;
                return;
            }

            modsContainer.Padding = new MarginPadding { Top = 4f };

            int iconIndex = 0;

            if (mods.Length == 1)
            {
                applyModIcon(mods[0], iconIndex++);
            }
            else
            {
                foreach (var mod in mods.AsOrdered())
                    applyModIcon(mod, iconIndex++);
            }

            for (int i = iconIndex; i < pooledModIcons.Count; i++)
                pooledModIcons[i].Alpha = 0;
        }

        private void applyModIcon(IMod mod, int index)
        {
            ModIcon icon;
            if (index < pooledModIcons.Count)
            {
                icon = pooledModIcons[index];
                icon.Mod = mod;
                icon.Alpha = 1;
            }
            else
            {
                icon = new ModIcon(mod)
                {
                    Scale = new Vector2(0.3f),
                    // trim mod icon height down to its true height for alignment purposes.
                    Height = ModIcon.MOD_ICON_SIZE.Y * 3 / 4f,
                };
                pooledModIcons.Add(icon);
                modsContainer.Add(icon);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            totalScoreBindable?.UnbindAll();
            totalScoreBindable = null;
            base.Dispose(isDisposing);
        }

        protected override bool OnHover(HoverEvent e)
        {
            updateState();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            updateState();
            base.OnHoverLost(e);
        }

        private void updateState()
        {
            foreground.FadeColour(IsHovered ? foregroundHoverColour : foregroundColour, TRANSITION_DURATION, Easing.OutQuint);
            background.FadeColour(IsHovered ? backgroundHoverColour : backgroundColour, TRANSITION_DURATION, Easing.OutQuint);
            totalScoreBackground.FadeColour(IsHovered ? totalScoreHoverGradient : totalScoreBackgroundGradient, TRANSITION_DURATION, Easing.OutQuint);
            highlightGradient.FadeColour(IsHovered ? highlightHoverColour : highlightNormalColour, TRANSITION_DURATION, Easing.OutQuint);

            if (IsHovered && currentMode != DisplayMode.Full)
                rankLabelOverlay.FadeIn(TRANSITION_DURATION, Easing.OutQuint);
            else
                rankLabelOverlay.FadeOut(TRANSITION_DURATION, Easing.OutQuint);
        }

        private const float full_threshold = username_min_width + statistics_regular_min_width + expanded_right_content_width + rank_label_width;
        private const float regular_threshold = username_min_width + statistics_regular_min_width + expanded_right_content_width;
        private const float compact_threshold = username_min_width + statistics_compact_min_width + expanded_right_content_width;

        private DisplayMode? currentMode;
        private float lastDrawWidth = -1;
        private float lastLeftPadding = -1;
        private float lastRightPadding = -1;

        protected override void Update()
        {
            base.Update();

            if (isPaused)
                return;

            float drawWidth = DrawWidth;
            bool widthChanged = drawWidth != lastDrawWidth;

            if (widthChanged)
            {
                lastDrawWidth = drawWidth;
                DisplayMode mode = getCurrentDisplayMode(drawWidth);

                if (currentMode != mode)
                    updateDisplayMode(mode);
            }

            if (widthChanged || rankLabelStandalone.LatestTransformEndTime > Time.Current || rightContent.LatestTransformEndTime > Time.Current)
            {
                float leftPadding = rankLabelStandalone.DrawWidth;
                float rightPadding = rightContent.DrawWidth;

                if (lastLeftPadding != leftPadding || lastRightPadding != rightPadding)
                {
                    lastLeftPadding = leftPadding;
                    lastRightPadding = rightPadding;

                    centreContent.Padding = new MarginPadding
                    {
                        Left = leftPadding,
                        Right = rightPadding,
                    };
                }
            }
        }

        private void updateDisplayMode(DisplayMode mode)
        {
            if (currentMode == null)
            {
                if (mode >= DisplayMode.Full)
                {
                    rankLabelStandalone.Alpha = 1f;
                    rankLabelStandalone.Width = rank_label_width;
                }
                else
                {
                    rankLabelStandalone.Alpha = 0f;
                    rankLabelStandalone.Width = 0f;
                }

                if (mode >= DisplayMode.Regular)
                {
                    statisticsContainer.Alpha = 1f;
                    statisticsContainer.X = 0f;
                    statisticsContainer.Direction = FillDirection.Horizontal;
                    statisticsContainer.Scale = Vector2.One;
                }
                else if (mode >= DisplayMode.Compact)
                {
                    statisticsContainer.Alpha = 1f;
                    statisticsContainer.X = 0f;
                    statisticsContainer.Direction = FillDirection.Vertical;
                    statisticsContainer.Scale = new Vector2(0.8f);
                }
                else
                {
                    statisticsContainer.Alpha = 0f;
                    statisticsContainer.X = statisticsContainer.DrawWidth;
                }

                currentMode = mode;
                return;
            }

            const double duration = TRANSITION_DURATION;
            if (mode >= DisplayMode.Full)
                rankLabelStandalone.FadeIn(duration, Easing.OutQuint).ResizeWidthTo(rank_label_width, duration, Easing.OutQuint);
            else
                rankLabelStandalone.FadeOut(duration, Easing.OutQuint).ResizeWidthTo(0, duration, Easing.OutQuint);

            if (mode >= DisplayMode.Regular)
            {
                statisticsContainer.FadeIn(duration, Easing.OutQuint).MoveToX(0, duration, Easing.OutQuint);
                statisticsContainer.Direction = FillDirection.Horizontal;
                statisticsContainer.ScaleTo(1, duration, Easing.OutQuint);
            }
            else if (mode >= DisplayMode.Compact)
            {
                statisticsContainer.FadeIn(duration, Easing.OutQuint).MoveToX(0, duration, Easing.OutQuint);
                statisticsContainer.Direction = FillDirection.Vertical;
                statisticsContainer.ScaleTo(0.8f, duration, Easing.OutQuint);
            }
            else
                statisticsContainer.FadeOut(duration, Easing.OutQuint).MoveToX(statisticsContainer.DrawWidth, duration, Easing.OutQuint);

            currentMode = mode;
        }

        private static DisplayMode getCurrentDisplayMode(float drawWidth)
        {
            if (drawWidth >= full_threshold)
                return DisplayMode.Full;

            if (drawWidth >= regular_threshold)
                return DisplayMode.Regular;

            if (drawWidth >= compact_threshold)
                return DisplayMode.Compact;

            return DisplayMode.Minimal;
        }

        ITooltip<ScoreInfo> IHasCustomTooltip<ScoreInfo>.GetCustomTooltip() => new LeaderboardScoreTooltip(colourProvider);

        ScoreInfo IHasCustomTooltip<ScoreInfo>.TooltipContent => Score;

        MenuItem[] IHasContextMenu.ContextMenuItems
        {
            get
            {
                List<MenuItem> items = new List<MenuItem>();

                // system mods should never be copied across regardless of anything.
                var mods = Score.Mods;
                var copyableMods = new List<Mod>(mods.Length);
                for (int i = 0; i < mods.Length; i++)
                {
                    var m = mods[i];
                    if (m.Type != ModType.System && IsValidMod.Invoke(m))
                        copyableMods.Add(m);
                }

                if (copyableMods.Count > 0)
                {
                    var copyableModsArray = copyableMods.ToArray();
                    items.Add(new OsuMenuItem(SongSelectStrings.UseTheseMods, MenuItemType.Highlighted, () => SelectedMods.Value = copyableModsArray));
                }

                if (Score.OnlineID > 0)
                    items.Add(new OsuMenuItem(CommonStrings.CopyLink, MenuItemType.Standard, () => game?.CopyToClipboard($@"{api.Endpoints.WebsiteUrl}/scores/{Score.OnlineID}")));

                if (Score.Files.Count <= 0) return items.ToArray();

                if (items.Count > 0)
                    items.Add(new OsuMenuItemSpacer());

                if (ShowReplay != null)
                    items.Add(new OsuMenuItem(SongSelectStrings.WatchReplay, MenuItemType.Standard, () => ShowReplay.Invoke(Score)));
                items.Add(new OsuMenuItem(CommonStrings.Export, MenuItemType.Standard, () => scoreManager.Export(Score)));
                items.Add(new OsuMenuItem(Resources.Localisation.Web.CommonStrings.ButtonsDelete, MenuItemType.Destructive, () => dialogOverlay?.Push(new LocalScoreDeleteDialog(Score))));

                return items.ToArray();
            }
        }

        private enum DisplayMode
        {
            Minimal,
            Compact,
            Regular,
            Full
        }

        private partial class DateLabel : DrawableDate
        {
            public DateLabel(DateTimeOffset date)
                : base(date)
            {
                Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold);
            }

            protected override LocalisableString Format() => Date.ToShortRelativeTime(TimeSpan.FromSeconds(30));
        }

        public partial class ScoreComponentLabel : Container
        {
            private readonly LocalisableString name;
            private LocalisableString initialValue;
            private bool initialPerfect;
            private readonly float minWidth;

            private OsuColour colours = null!;
            private FillFlowContainer content = null!;
            private OsuSpriteText valueText = null!;
            public override bool Contains(Vector2 screenSpacePos) => content.Contains(screenSpacePos);

            public Color4? PerfectColour { get; init; }

            public ScoreComponentLabel(LocalisableString name, LocalisableString value, bool perfect, float minWidth)
            {
                this.name = name;
                initialValue = value;
                initialPerfect = perfect;
                this.minWidth = minWidth;
            }

            [BackgroundDependencyLoader]
            private void load(OsuColour colours, OverlayColourProvider colourProvider)
            {
                this.colours = colours;
                AutoSizeAxes = Axes.Both;
                Child = content = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Children = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Colour = colourProvider.Content2,
                            Text = name,
                            Font = OsuFont.Style.Caption2.With(weight: FontWeight.SemiBold),
                        },
                        valueText = new OsuSpriteText
                        {
                            // We don't want the value setting the horizontal size, since it leads to wonky accuracy container length,
                            // since the accuracy is sometimes longer than its name.
                            BypassAutoSizeAxes = Axes.X,
                            Text = initialValue,
                            Font = OsuFont.Style.Body,
                            Colour = initialPerfect ? (PerfectColour ?? colours.Lime1) : Color4.White,
                        },
                        new Container { Width = minWidth },
                    }
                };
            }

            public void UpdateValue(LocalisableString value, bool perfect)
            {
                if (LoadState < LoadState.Ready)
                {
                    initialValue = value;
                    initialPerfect = perfect;
                    return;
                }

                valueText.Text = value;
                valueText.Colour = perfect ? (PerfectColour ?? colours.Lime1) : Color4.White;
            }
        }

        public partial class RankLabel : Container, IHasTooltip
        {
            private bool darkText;
            private int? currentRank;
            private OverlayColourProvider colourProvider = null!;
            private readonly OsuSpriteText text;

            public RankLabel(int? rank, bool sheared, bool darkText)
            {
                this.darkText = darkText;
                currentRank = rank;
                TooltipText = rank >= 1000 ? $"#{rank:N0}" : string.Empty;

                Child = text = new OsuSpriteText
                {
                    Shear = sheared ? -OsuGame.SHEAR : Vector2.Zero,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Font = OsuFont.Style.Heading2,
                    Text = formatRankText(rank),
                    Shadow = !darkText,
                };
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider)
            {
                this.colourProvider = colourProvider;
                text.Colour = darkText ? colourProvider.Background3 : colourProvider.Content1;
            }

            public void UpdateRank(int? rank, bool useDarkText)
            {
                if (currentRank != rank)
                {
                    currentRank = rank;
                    text.Text = formatRankText(rank);
                    TooltipText = rank >= 1000 ? $"#{rank:N0}" : string.Empty;
                }

                if (darkText != useDarkText)
                {
                    darkText = useDarkText;
                    text.Shadow = !darkText;
                    if (LoadState >= LoadState.Ready)
                        text.Colour = darkText ? colourProvider.Background3 : colourProvider.Content1;
                }
            }

            public LocalisableString TooltipText { get; private set; }
        }

        public enum HighlightType
        {
            Own,
            Friend,
        }
    }
}
