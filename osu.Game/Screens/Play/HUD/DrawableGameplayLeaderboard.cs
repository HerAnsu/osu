// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Game.Configuration;
using osu.Game.Graphics.Containers;
using osu.Game.Localisation.SkinComponents;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Play.HUD
{
    public partial class DrawableGameplayLeaderboard : CompositeDrawable, ISerialisableDrawable
    {
        protected readonly FillFlowContainer<DrawableGameplayLeaderboardScore> Flow;

        private bool requiresScroll;
        private bool lastRequiresScroll;
        private bool allPanelsWhite;
        private double lastScrollTarget = double.NaN;
        private double lastScrollCurrent = double.NaN;
        private float lastScrollDrawHeight = float.NaN;
        private float lastFlowDrawHeight = float.NaN;
        private int lastFlowCount = -1;
        private float[] lastChildDrawY = Array.Empty<float>();
        private readonly OsuScrollContainer scroll;

        public DrawableGameplayLeaderboardScore? TrackedScore { get; private set; }

        public bool AlwaysShown { get; init; }

        [SettingSource(typeof(SkinnableComponentStrings), nameof(SkinnableComponentStrings.CollapseDuringGameplay), nameof(SkinnableComponentStrings.CollapseDuringGameplayDescription))]
        public Bindable<bool> CollapseDuringGameplay { get; } = new BindableBool(true);

        private readonly Bindable<bool> expanded = new BindableBool();

        [Resolved]
        private Player? player { get; set; }

        [Resolved]
        private IGameplayLeaderboardProvider leaderboardProvider { get; set; } = null!;

        private readonly IBindableList<GameplayLeaderboardScore> scores = new BindableList<GameplayLeaderboardScore>();
        private readonly Bindable<bool> configVisibility = new Bindable<bool>();
        private readonly IBindable<LocalUserPlayingState> userPlayingState = new Bindable<LocalUserPlayingState>();
        private readonly IBindable<bool> holdingForHUD = new Bindable<bool>();

        /// <summary>
        /// Create a new leaderboard.
        /// </summary>
        public DrawableGameplayLeaderboard()
        {
            // Extra lenience is applied so the scores don't get cut off from the left due to elastic easing transforms.
            float xOffset = DrawableGameplayLeaderboardScore.SHEAR_WIDTH + DrawableGameplayLeaderboardScore.ELASTIC_WIDTH_LENIENCE;

            Width = 260 + xOffset;
            Height = 300;

            InternalChildren = new Drawable[]
            {
                scroll = new InputDisabledScrollContainer
                {
                    ClampExtension = 0,
                    RelativeSizeAxes = Axes.Both,
                    Child = Flow = new FillFlowContainer<DrawableGameplayLeaderboardScore>
                    {
                        Alpha = 0f,
                        RelativeSizeAxes = Axes.X,
                        X = xOffset,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(2.5f),
                        LayoutDuration = 450,
                        LayoutEasing = Easing.OutQuint,
                    }
                }
            };
        }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config, GameplayState? gameplayState, HUDOverlay? hudOverlay)
        {
            config.BindWith(OsuSetting.GameplayLeaderboard, configVisibility);

            if (gameplayState != null)
                userPlayingState.BindTo(gameplayState.PlayingState);

            if (hudOverlay != null)
                holdingForHUD.BindTo(hudOverlay.HoldingForHUD);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            scores.BindTo(leaderboardProvider.Scores);
            scores.BindCollectionChanged((_, _) =>
            {
                Clear();
                foreach (var score in scores)
                    Add(score);
            }, true);

            configVisibility.BindValueChanged(_ => Scheduler.AddOnce(updateState));
            userPlayingState.BindValueChanged(_ => Scheduler.AddOnce(updateState));
            holdingForHUD.BindValueChanged(_ => Scheduler.AddOnce(updateState));
            CollapseDuringGameplay.BindValueChanged(_ => Scheduler.AddOnce(updateState));
            updateState();
        }

        private void updateState()
        {
            // prevents weird delay in the flow correctly appearing when toggling the leaderboard on.
            if (Flow.Alpha < 1)
            {
                scroll.ScrollToStart(false);
                lastScrollTarget = double.NaN;
            }

            Flow.FadeTo(player?.Configuration.ShowLeaderboard != false && (configVisibility.Value || AlwaysShown) ? 1 : 0, 100, Easing.OutQuint);
            expanded.Value = !CollapseDuringGameplay.Value || userPlayingState.Value != LocalUserPlayingState.Playing || holdingForHUD.Value;
        }

        /// <summary>
        /// Adds a player to the leaderboard.
        /// </summary>
        public void Add(GameplayLeaderboardScore score)
        {
            var drawable = CreateLeaderboardScoreDrawable(score);

            if (score.Tracked)
            {
                if (TrackedScore != null)
                    throw new InvalidOperationException("Cannot track more than one score.");

                TrackedScore = drawable;
            }

            drawable.Expanded.BindTo(expanded);

            Flow.Add(drawable);
            allPanelsWhite = false;
            lastFlowCount = -1;
            drawable.ScorePosition.BindValueChanged(_ => Scheduler.AddOnce(sort));
            drawable.DisplayOrder.BindValueChanged(_ => Scheduler.AddOnce(sort), true);
        }

        public void Clear()
        {
            Flow.Clear();
            TrackedScore = null;
            allPanelsWhite = false;
            lastScrollTarget = double.NaN;
            lastFlowCount = -1;
            scroll.ScrollToStart(false);
        }

        protected virtual DrawableGameplayLeaderboardScore CreateLeaderboardScoreDrawable(GameplayLeaderboardScore score) =>
            new DrawableGameplayLeaderboardScore(score);

        protected override void Update()
        {
            base.Update();

            // limit leaderboard dimensions to a sane minimum.
            float minWidth = Flow.X + DrawableGameplayLeaderboardScore.MIN_WIDTH;
            if (Width < minWidth)
                Width = minWidth;

            if (Height < DrawableGameplayLeaderboardScore.PANEL_HEIGHT)
                Height = DrawableGameplayLeaderboardScore.PANEL_HEIGHT;

            requiresScroll = Flow.DrawHeight > Height;

            if (requiresScroll && TrackedScore != null)
            {
                double scrollTarget = scroll.GetChildPosInContent(TrackedScore) + TrackedScore.DrawHeight / 2 - scroll.DrawHeight / 2;

                if (double.IsNaN(lastScrollTarget) || Math.Abs(scrollTarget - lastScrollTarget) > 0.01)
                {
                    lastScrollTarget = scrollTarget;
                    scroll.ScrollTo(scrollTarget);
                }
            }
            else
            {
                lastScrollTarget = double.NaN;
            }

            int flowCount = Flow.Count;

            if (!requiresScroll)
            {
                if (!allPanelsWhite || lastRequiresScroll)
                {
                    ColourInfo white = Color4.White;
                    for (int i = 0; i < flowCount; i++)
                    {
                        var c = Flow[i];
                        if (!c.Colour.Equals(white))
                            c.Colour = white;
                    }

                    allPanelsWhite = true;
                    lastRequiresScroll = false;
                    lastFlowCount = flowCount;
                }

                return;
            }

            double scrollCurrent = scroll.Current;
            float scrollDrawHeight = scroll.DrawHeight;
            float flowDrawHeight = Flow.DrawHeight;

            bool layoutChanged = !lastRequiresScroll
                                 || scrollCurrent != lastScrollCurrent
                                 || scrollDrawHeight != lastScrollDrawHeight
                                 || flowDrawHeight != lastFlowDrawHeight
                                 || flowCount != lastFlowCount
                                 || lastChildDrawY.Length < flowCount;

            if (!layoutChanged)
            {
                for (int i = 0; i < flowCount; i++)
                {
                    if (Flow[i].DrawPosition.Y != lastChildDrawY[i])
                    {
                        layoutChanged = true;
                        break;
                    }
                }

                if (!layoutChanged)
                    return;
            }

            lastRequiresScroll = true;
            allPanelsWhite = false;
            lastScrollCurrent = scrollCurrent;
            lastScrollDrawHeight = scrollDrawHeight;
            lastFlowDrawHeight = flowDrawHeight;
            lastFlowCount = flowCount;

            if (lastChildDrawY.Length < flowCount)
                lastChildDrawY = new float[flowCount];

            const float panel_height = DrawableGameplayLeaderboardScore.PANEL_HEIGHT;

            float fadeBottom = (float)(scrollCurrent + scrollDrawHeight);
            float fadeTop = (float)(scrollCurrent + panel_height);

            if (scroll.IsScrolledToStart()) fadeTop -= panel_height;
            if (!scroll.IsScrolledToEnd()) fadeBottom -= panel_height;

            // logic is mostly shared with Leaderboard, copied here for simplicity.
            for (int i = 0; i < flowCount; i++)
            {
                var c = Flow[i];
                lastChildDrawY[i] = c.DrawPosition.Y;

                float topY = c.ToSpaceOfOtherDrawable(Vector2.Zero, Flow).Y;
                float bottomY = topY + panel_height;

                bool requireTopFade = topY <= fadeTop;
                bool requireBottomFade = bottomY >= fadeBottom;

                ColourInfo targetColour;

                if (!requireTopFade && !requireBottomFade)
                    targetColour = Color4.White;
                else if (topY > fadeBottom + panel_height || bottomY < fadeTop - panel_height)
                    targetColour = Color4.Transparent;
                else if (requireBottomFade)
                {
                    targetColour = ColourInfo.GradientVertical(
                        Color4.White.Opacity(Math.Min(1 - (topY - fadeBottom) / panel_height, 1)),
                        Color4.White.Opacity(Math.Min(1 - (bottomY - fadeBottom) / panel_height, 1)));
                }
                else
                {
                    targetColour = ColourInfo.GradientVertical(
                        Color4.White.Opacity(Math.Min(1 - (fadeTop - topY) / panel_height, 1)),
                        Color4.White.Opacity(Math.Min(1 - (fadeTop - bottomY) / panel_height, 1)));
                }

                if (!c.Colour.Equals(targetColour))
                    c.Colour = targetColour;
            }
        }

        private void sort()
        {
            for (int i = 0; i < Flow.Count; i++)
            {
                var score = Flow[i];
                Flow.SetLayoutPosition(score, score.DisplayOrder.Value);
            }
        }

        private partial class InputDisabledScrollContainer : OsuScrollContainer
        {
            public InputDisabledScrollContainer()
            {
                ScrollbarVisible = false;
            }

            public override bool HandlePositionalInput => false;
            public override bool HandleNonPositionalInput => false;
        }

        public bool UsesFixedAnchor { get; set; }
    }
}
