// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.PolygonExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Threading;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Leaderboards;
using osu.Game.Online.Placeholders;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Screens.Play.Leaderboards;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Select
{
    public partial class BeatmapLeaderboardWedge : VisibilityContainer
    {
        public const float SPACING_BETWEEN_SCORES = 4;

        public IBindable<BeatmapLeaderboardScope> Scope { get; } = new Bindable<BeatmapLeaderboardScope>();

        public IBindable<LeaderboardSortMode> Sorting { get; } = new Bindable<LeaderboardSortMode>();

        public IBindable<bool> FilterBySelectedMods { get; } = new BindableBool();

        [Resolved]
        private LeaderboardManager leaderboardManager { get; set; } = null!;

        [Resolved]
        private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        [Resolved]
        private ISongSelect? songSelect { get; set; }

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        private Container<Placeholder> placeholderContainer = null!;
        private Placeholder? placeholder;

        private Container<BeatmapLeaderboardScore> scoresContainer = null!;

        private OsuScrollContainer scoresScroll = null!;
        private Container personalBestDisplay = null!;

        private Container<BeatmapLeaderboardScore> personalBestScoreContainer = null!;
        private OsuSpriteText personalBestText = null!;
        private LoadingLayer loading = null!;

        private CancellationTokenSource? cancellationTokenSource;

        private readonly IBindable<LeaderboardScores?> fetchedScores = new Bindable<LeaderboardScores?>();
        private readonly IBindableList<APIRelation> friendsList = new BindableList<APIRelation>();
        private HashSet<int>? cachedFriendUserIds;
        private bool friendIdsDirty = true;

        private IReadOnlyList<ScoreInfo>? displayedTopScores;
        private ScoreInfo? displayedUserScore;
        private int? displayedTotalCount;
        private BeatmapLeaderboardScope? displayedScope;

        private const float personal_best_height = 112;

        private double lastScrollCurrent = double.NaN;
        private double smoothedScrollVelocity;
        private double lastFastScrollTime = -10000;

        public bool IsScrollingFast { get; private set; }

        private const float scores_scroll_left_padding = 80f;

        private const float scores_scroll_top_padding = 5f;
        private const float score_stride = BeatmapLeaderboardScore.HEIGHT + SPACING_BETWEEN_SCORES;
        private const int virtualisation_buffer_cards = 2;

        internal int DisplayedScoreCount => displayedTopScores?.Count ?? 0;

        private readonly Stack<BeatmapLeaderboardScore> scorePool = new Stack<BeatmapLeaderboardScore>();
        private readonly List<(BeatmapLeaderboardScore Card, int Index)> activeVirtualScores = new List<(BeatmapLeaderboardScore, int)>();
        private readonly List<(BeatmapLeaderboardScore Card, double RecycleAtTime)> expiringScores = new List<(BeatmapLeaderboardScore, double)>();
        private BeatmapLeaderboardScore? personalBestScore;
        private int materializedFirstIndex = -1;
        private int materializedLastIndex = -1;
        private bool pendingRangeIncomplete;
        private bool canPresentActiveScores;
        private Action<ScoreInfo>? activeReplayCallback;
        private HashSet<int>? activeFriendUserIds;
        private bool isLoadingPoolExpansion;

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            // No scores, allow background preview
            if (DisplayedScoreCount == 0 && activeVirtualScores.Count == 0 && expiringScores.Count == 0)
                return base.OnMouseDown(e);

            // Block mousedown from the top left of the leaderboard list to the bottom right of the last score.
            // Note that is important to perform all of these calculations in the scroll's local space.
            // The scroll has shearing applied to it, and transforming to the scroll's local space undoes the shear.
            // Trying to do this in screen space would fail because the last score on the list has its bottom right corner shifted left compared to the first one's top right corner,
            // so inputs to the right of that last score's bottom right corner's X coordinate (in screen space, so excluding shearing effects) would be allowed to fall through.
            var mousePosition = scoresScroll.ToLocalSpace(e.ScreenSpaceMousePosition);
            float listBottomY = DisplayedScoreCount > 0
                ? scores_scroll_top_padding + DisplayedScoreCount * score_stride - SPACING_BETWEEN_SCORES
                : 0f;
            var bottomRight = scoresScroll.ToLocalSpace(scoresContainer.ToScreenSpace(new Vector2(scoresContainer.DrawWidth, listBottomY)));

            if (mousePosition.X <= bottomRight.X && mousePosition.Y <= bottomRight.Y)
                return true;

            return base.OnMouseDown(e);
        }

        private Sample? swishSample;

        private readonly List<ScheduledDelegate> scoreSfxDelegates = new List<ScheduledDelegate>();

        [BackgroundDependencyLoader]
        private void load(AudioManager audio)
        {
            RelativeSizeAxes = Axes.Both;

            Child = new OsuContextMenuContainer
            {
                RelativeSizeAxes = Axes.Both,
                Children = new Drawable[]
                {
                    scoresScroll = new OsuScrollContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        ScrollbarVisible = false,
                        Shear = OsuGame.SHEAR,
                        Child = scoresContainer = new Container<BeatmapLeaderboardScore>
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.None,
                            Height = 0,
                            Padding = new MarginPadding
                            {
                                Top = scores_scroll_top_padding,
                                // Left padding offsets the shear to create a visually appealing list display.
                                Left = scores_scroll_left_padding,
                                // Bottom padding ensures the last entry's full width is displayed
                                // (ie it is fully on screen after shear is considered).
                                Bottom = BeatmapLeaderboardScore.HEIGHT * 3
                            },
                        },
                    },
                    personalBestDisplay = new Container
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        RelativeSizeAxes = Axes.X,
                        Height = personal_best_height,
                        Shear = OsuGame.SHEAR,
                        Margin = new MarginPadding
                        {
                            Left = -40f,
                        },
                        CornerRadius = 10f,
                        Masking = true,
                        // push the personal best 1px down to hide masking issues
                        Y = 1f,
                        X = -100f,
                        Alpha = 0f,
                        Children = new Drawable[]
                        {
                            new WedgeBackground(),
                            // Required because wedge background blocks input from passing through
                            // to the main context menu container above.
                            new OsuContextMenuContainer
                            {
                                Shear = -OsuGame.SHEAR,
                                RelativeSizeAxes = Axes.Both,
                                Child = new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Padding = new MarginPadding { Top = 5f, Bottom = 5f, Left = 70f, Right = 10f },
                                    Children = new Drawable[]
                                    {
                                        personalBestText = new OsuSpriteText
                                        {
                                            Colour = colourProvider.Content2,
                                            Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold),
                                        },
                                        personalBestScoreContainer = new Container<BeatmapLeaderboardScore>
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Margin = new MarginPadding { Top = 20f },
                                        },
                                    }
                                },
                            }
                        },
                    },
                    placeholderContainer = new Container<Placeholder>
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        RelativeSizeAxes = Axes.Both,
                    },
                    loading = new LoadingLayer(),
                }
            };

            swishSample = audio.Samples.Get(@"SongSelect/leaderboard-score");

            friendsList.BindTo(api.LocalUserState.Friends);
            friendsList.BindCollectionChanged((_, _) => friendIdsDirty = true);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            lastFetchedBeatmapId = beatmap.Value.BeatmapInfo.ID;
            lastFetchedBeatmapHash = beatmap.Value.BeatmapInfo.Hash;

            Scope.BindValueChanged(_ => RefetchScores());
            Sorting.BindValueChanged(_ => RefetchScores(forceRefresh: false));
            FilterBySelectedMods.BindValueChanged(_ => RefetchScores(forceRefresh: false));
            beatmap.BindValueChanged(e =>
            {
                var beatmapInfo = e.NewValue.BeatmapInfo;
                bool beatmapIdentityChanged = beatmapInfo.ID != lastFetchedBeatmapId
                                              || !string.Equals(beatmapInfo.Hash, lastFetchedBeatmapHash, StringComparison.Ordinal);
                lastFetchedBeatmapId = beatmapInfo.ID;
                lastFetchedBeatmapHash = beatmapInfo.Hash;

                // Avoid tearing down an active local Realm subscription when Beatmap.Value is merely re-detached for the same map.
                RefetchScores(forceRefresh: beatmapIdentityChanged);
            });
            ruleset.BindValueChanged(_ => RefetchScores());
            mods.BindValueChanged(_ => refetchScoresFromMods());

            RefetchScores();
        }

        private bool needsRefetch;
        private bool pendingForceRefresh;

        protected override void PopIn()
        {
            this.FadeIn(300, Easing.OutQuint);

            if (needsRefetch)
                RefetchScores();
        }

        protected override void PopOut()
        {
            this.FadeOut(300, Easing.OutQuint);
        }

        private void refetchScoresFromMods()
        {
            if (FilterBySelectedMods.Value)
                RefetchScores(forceRefresh: false);
        }

        private bool initialFetchComplete;

        private ScheduledDelegate? refetchOperation;
        private Action? performRefetchAction;
        private Action? playSwishSampleAction;
        private Action? showLoadingAction;
        private Action<ScoreInfo>? showReplayAction;
        private Guid lastFetchedBeatmapId;
        private string? lastFetchedBeatmapHash;

        public void RefetchScores() => RefetchScores(forceRefresh: true);

        public void RefetchScores(bool forceRefresh)
        {
            pendingForceRefresh |= forceRefresh;
            refetchOperation?.Cancel();

            if (State.Value == Visibility.Hidden)
            {
                needsRefetch = true;
                return;
            }

            needsRefetch = false;

            if (beatmap.IsDefault)
            {
                SetScores(Array.Empty<ScoreInfo>());
                SetState(LeaderboardState.NoneSelected);
                return;
            }

            var fetchScope = Scope.Value;

            refetchOperation = Scheduler.AddDelayed(performRefetchAction ??= performRefetchScores, initialFetchComplete ? (fetchScope != BeatmapLeaderboardScope.Local ? 250 : 85) : 0);
        }

        private void performRefetchScores()
        {
            var fetchScope = Scope.Value;
            bool forceRefresh = pendingForceRefresh;
            pendingForceRefresh = false;

            cancellationTokenSource?.Cancel();
            scoresContainer.FadeTo(0.4f, 200, Easing.OutQuint);
            SetState(LeaderboardState.Retrieving);
            var fetchBeatmapInfo = beatmap.Value.BeatmapInfo;
            var fetchRuleset = ruleset.Value ?? fetchBeatmapInfo.Ruleset;
            var fetchSorting = fetchScope == BeatmapLeaderboardScope.Local ? Sorting.Value : LeaderboardSortMode.Score;

            // For now, we forcefully refresh when beatmap/scope/ruleset may have updated externally (e.g. gameplay exit),
            // while sorting and mod filtering reuse any active local subscription cleanly in memory.
            Mod[]? filterMods = null;
            if (FilterBySelectedMods.Value)
                filterMods = toModArray(mods.Value);

            leaderboardManager.FetchWithCriteria(new LeaderboardCriteria(fetchBeatmapInfo, fetchRuleset, fetchScope, filterMods, fetchSorting),
                forceRefresh: forceRefresh);

            if (!initialFetchComplete)
            {
                // only bind this after the first fetch to avoid reading stale scores.
                fetchedScores.BindTo(leaderboardManager.Scores);

                // Schedule is important here to avoid handling changes after this drawable is disposed.
                fetchedScores.BindValueChanged(_ => Schedule(updateScores), true);
                initialFetchComplete = true;
            }
        }

        private static Mod[] toModArray(IReadOnlyList<Mod> mods)
        {
            if (mods.Count == 0)
                return Array.Empty<Mod>();

            if (mods is Mod[] array)
                return array;

            var result = new Mod[mods.Count];
            for (int i = 0; i < mods.Count; i++)
                result[i] = mods[i];
            return result;
        }

        private void playSwishSample()
        {
            var chan = swishSample?.GetChannel();
            if (chan == null) return;

            chan.Balance.Value = -OsuGameBase.SFX_STEREO_STRENGTH / 2;
            chan.Frequency.Value = 0.98f + RNG.NextDouble(0.04f);
            chan.Play();
        }

        private void onShowReplay(ScoreInfo info) => songSelect?.PresentScore(info, ScorePresentType.Gameplay);

        private void updateScores()
        {
            var scores = fetchedScores.Value;

            if (scores == null) return;

            // because leaderboard refetches are debounced, it is technically possible for the global leaderboard manager
            // to contain scores for a different beatmap than the ones the wedge is currently on.
            // in this case, ignore the incoming scores to avoid briefly flashing the wrong leaderboard.
            if (leaderboardManager.CurrentCriteria?.Beatmap?.Equals(beatmap.Value.BeatmapInfo) != true)
                return;

            if (scores.FailState != null)
                SetState((LeaderboardState)scores.FailState);
            else
                SetScores(scores.TopScores, scores.UserScore, scores.TotalScores);
        }

        protected void SetScores(IEnumerable<ScoreInfo> scores, ScoreInfo? userScore = null, int? totalCount = null)
        {
            var scoreList = scores as IReadOnlyList<ScoreInfo> ?? new List<ScoreInfo>(scores);

            if (isIdenticalToDisplayed(scoreList, userScore, totalCount))
            {
                cancellationTokenSource?.Cancel();
                cancellationTokenSource?.Dispose();
                cancellationTokenSource = null;

                SetState(LeaderboardState.Success);
                scoresContainer.FadeTo(1f, 200, Easing.OutQuint);
                if (userScore != null)
                    personalBestDisplay.FadeTo(1f, 200, Easing.OutQuint);
                return;
            }

            cancellationTokenSource?.Cancel();
            cancellationTokenSource?.Dispose();
            cancellationTokenSource = null;

            SetState(LeaderboardState.Success);

            if (userScore != null)
            {
                if (personalBestDisplay.Alpha < 0.1f)
                {
                    personalBestDisplay.MoveToX(0, 400, Easing.OutQuint);
                    personalBestDisplay.FadeIn(400, Easing.OutQuint);
                    scoresScroll.TransformTo(nameof(scoresScroll.Padding), new MarginPadding { Bottom = personal_best_height }, 300, Easing.OutQuint);
                }
                else
                {
                    personalBestDisplay.MoveToX(0, 250, Easing.OutQuint);
                    personalBestDisplay.FadeTo(1f, 250, Easing.OutQuint);
                    scoresScroll.Padding = new MarginPadding { Bottom = personal_best_height };
                }

                if (personalBestScore == null)
                {
                    var newPbScore = new BeatmapLeaderboardScore(userScore)
                    {
                        Highlight = BeatmapLeaderboardScore.HighlightType.Own,
                        Rank = userScore.Position,
                        SelectedMods = { BindTarget = mods },
                        Action = () => onLeaderboardScoreClicked(userScore),
                        Alpha = 0,
                    };
                    personalBestScore = newPbScore;
                    personalBestScoreContainer.Child = newPbScore;
                    newPbScore.FadeInFromZero(250, Easing.OutQuint);
                }
                else
                {
                    personalBestScore.SetScore(
                        userScore,
                        userScore.Position,
                        BeatmapLeaderboardScore.HighlightType.Own,
                        mods,
                        action: () => onLeaderboardScoreClicked(userScore));
                    personalBestScore.FadeInFromZero(250, Easing.OutQuint);
                }

                if (totalCount != null && userScore.Position != null)
                    personalBestText.Text = BeatmapLeaderboardWedgeStrings.PersonalBestWithPosition(userScore.Position.Value, totalCount.Value);
                else
                    personalBestText.Text = BeatmapLeaderboardWedgeStrings.PersonalBest;
            }
            else
            {
                if (personalBestDisplay.Alpha > 0)
                {
                    personalBestDisplay.MoveToX(-100, 300, Easing.OutQuint);
                    personalBestDisplay.FadeOut(300, Easing.OutQuint);
                }

                if (scoresScroll.Padding.Bottom > 0)
                    scoresScroll.TransformTo(nameof(scoresScroll.Padding), new MarginPadding(), 300, Easing.OutQuint);
            }

            if (scoreList.Count == 0)
            {
                clearScores(keepPersonalBest: userScore != null);
                scoresContainer.FadeTo(1f);
                SetState(LeaderboardState.NoScores);
                return;
            }

            cancellationTokenSource = new CancellationTokenSource();

            HashSet<int>? friendUserIds = null;
            if (Scope.Value != BeatmapLeaderboardScope.Friend && friendsList.Count > 0)
            {
                if (friendIdsDirty || cachedFriendUserIds == null)
                {
                    cachedFriendUserIds ??= new HashSet<int>(friendsList.Count);
                    cachedFriendUserIds.Clear();
                    for (int i = 0; i < friendsList.Count; i++)
                        cachedFriendUserIds.Add(friendsList[i].TargetID);
                    friendIdsDirty = false;
                }

                friendUserIds = cachedFriendUserIds;
            }

            canPresentActiveScores = songSelect?.CanPresentScore == true;
            activeReplayCallback = canPresentActiveScores ? (showReplayAction ??= onShowReplay) : null;
            activeFriendUserIds = friendUserIds;

            (int firstIndex, int lastIndex) = getVisibleIndexRange(scoreList.Count, 0f);
            int neededCount = Math.Max(0, lastIndex - firstIndex + 1);
            int missingCount = Math.Max(0, neededCount - scorePool.Count);

            if (missingCount == 0)
            {
                isLoadingPoolExpansion = false;
                presentVirtualScores(scoreList, userScore, totalCount, animate: true);
                return;
            }

            var toWarm = new BeatmapLeaderboardScore[missingCount];
            for (int i = 0; i < missingCount; i++)
                toWarm[i] = new BeatmapLeaderboardScore();

            isLoadingPoolExpansion = true;
            LoadComponentsAsync(toWarm, loadedScores =>
            {
                isLoadingPoolExpansion = false;

                foreach (var c in loadedScores)
                    scorePool.Push(c);

                presentVirtualScores(scoreList, userScore, totalCount, animate: true);
            }, cancellation: cancellationTokenSource.Token);
        }

        private void presentVirtualScores(IReadOnlyList<ScoreInfo> scoreList, ScoreInfo? userScore, int? totalCount, bool animate)
        {
            clearScores(keepPersonalBest: userScore != null);
            displayedTopScores = scoreList;
            displayedUserScore = userScore;
            displayedTotalCount = totalCount;
            displayedScope = Scope.Value;
            scoresContainer.FadeTo(1f);
            scoresContainer.Height = getContainerHeightForCount(scoreList.Count);

            scoresScroll.ScrollToStart(false);

            (int firstIndex, int lastIndex) = getVisibleIndexRange(scoreList.Count, 0f);
            materializedFirstIndex = firstIndex;
            materializedLastIndex = lastIndex;

            int visibleOrder = 0;
            for (int idx = firstIndex; idx <= lastIndex; idx++)
            {
                if (scorePool.Count == 0)
                    break;

                var card = scorePool.Pop();
                configureScoreCard(card, idx, scoreList[idx], animate, visibleOrder++);
                scoresContainer.Add(card);
                activeVirtualScores.Add((card, idx));
            }
        }

        private float getContainerHeightForCount(int count)
        {
            if (count <= 0)
                return 0;

            return scores_scroll_top_padding
                   + count * score_stride
                   - SPACING_BETWEEN_SCORES
                   + BeatmapLeaderboardScore.HEIGHT * 3;
        }

        private (int firstIndex, int lastIndex) getVisibleIndexRange(int count, float scrollCurrent)
        {
            if (count <= 0)
                return (0, -1);

            float viewportTop = Math.Max(0f, scrollCurrent - scores_scroll_top_padding);
            float viewportHeight = scoresScroll.DrawHeight > 0 ? scoresScroll.DrawHeight : 600f;

            int first = Math.Max(0, (int)Math.Floor(viewportTop / score_stride) - virtualisation_buffer_cards);
            int last = Math.Min(count - 1, (int)Math.Ceiling((viewportTop + viewportHeight) / score_stride) + virtualisation_buffer_cards);
            return (first, last);
        }

        private void configureScoreCard(BeatmapLeaderboardScore card, int scoreIndex, ScoreInfo score, bool animate, int staggerOrder)
        {
            BeatmapLeaderboardScore.HighlightType? highlightType = null;
            if (score.OnlineID == displayedUserScore?.OnlineID && displayedUserScore != null)
                highlightType = BeatmapLeaderboardScore.HighlightType.Own;
            else if (activeFriendUserIds != null && activeFriendUserIds.Contains(score.UserID))
                highlightType = BeatmapLeaderboardScore.HighlightType.Friend;

            card.ResetForPool();
            card.SetScore(
                score,
                scoreIndex + 1,
                highlightType,
                mods,
                action: canPresentActiveScores ? () => songSelect!.PresentScore(score) : null,
                showReplay: activeReplayCallback);

            card.Y = score_stride * scoreIndex;
            // This is a bit of a weird one. We're already in a sheared state and don't want top-level
            // shear applied, but still need the `BeatmapLeaderboardScore` to be in "sheared" mode (see ctor).
            card.Shear = Vector2.Zero;

            if (animate)
            {
                card.Alpha = 0;
                card.X = -30f;

                double delay = Math.Min(staggerOrder * 30, 300);

                card.Delay(delay)
                    .FadeIn(250, Easing.OutQuint)
                    .MoveToX(0f, 350, Easing.OutQuint);

                if (card.Y < viewportHeightOrDefault())
                {
                    var del = Scheduler.AddDelayed(playSwishSampleAction ??= playSwishSample, delay);
                    scoreSfxDelegates.Add(del);
                }
            }
            else
            {
                card.Alpha = 1f;
                card.X = 0f;
            }
        }

        private float viewportHeightOrDefault() => scoresScroll.DrawHeight > 0 ? scoresScroll.DrawHeight : 600f;

        private void releaseScore(BeatmapLeaderboardScore card)
        {
            card.ResetForPool();
            scorePool.Push(card);
        }

        private bool isIdenticalToDisplayed(IReadOnlyList<ScoreInfo> incomingScores, ScoreInfo? incomingUserScore, int? incomingTotalCount)
        {
            if (displayedTopScores == null || displayedScope != Scope.Value)
                return false;

            if (displayedState != LeaderboardState.Success && displayedState != LeaderboardState.Retrieving)
                return false;

            if (displayedTotalCount != incomingTotalCount || !scoresEqualForDisplay(displayedUserScore, incomingUserScore))
                return false;

            if (displayedTopScores.Count != incomingScores.Count || incomingScores.Count == 0 || activeVirtualScores.Count == 0)
                return false;

            for (int i = 0; i < incomingScores.Count; i++)
            {
                if (!scoresEqualForDisplay(displayedTopScores[i], incomingScores[i]))
                    return false;
            }

            return true;
        }

        private static bool scoresEqualForDisplay(ScoreInfo? a, ScoreInfo? b)
        {
            if (ReferenceEquals(a, b))
                return true;

            if (a == null || b == null)
                return false;

            return a.ID == b.ID
                   && a.OnlineID == b.OnlineID
                   && a.TotalScore == b.TotalScore
                   && a.Rank == b.Rank
                   && a.Position == b.Position
                   && string.Equals(a.Hash, b.Hash, StringComparison.Ordinal)
                   && a.UserID == b.UserID
                   && string.Equals(a.User?.Team?.ShortName, b.User?.Team?.ShortName, StringComparison.Ordinal);
        }

        private void clearScores(bool keepPersonalBest = false)
        {
            displayedTopScores = null;
            displayedUserScore = null;
            displayedTotalCount = null;
            displayedScope = null;
            materializedFirstIndex = -1;
            materializedLastIndex = -1;
            pendingRangeIncomplete = false;
            isLoadingPoolExpansion = false;

            float delay = 0;
            float scrollCurrent = (float)scoresScroll.Current;
            float scrollHeight = viewportHeightOrDefault();
            double now = Time.Current;

            for (int i = 0; i < activeVirtualScores.Count; i++)
            {
                var d = activeVirtualScores[i].Card;
                d.Paused = true;

                // Offscreen scores don't need slide-out animation; return them immediately to the pool.
                if (d.Y + BeatmapLeaderboardScore.HEIGHT < scrollCurrent || d.Y > scrollCurrent + scrollHeight)
                {
                    scoresContainer.Remove(d, false);
                    releaseScore(d);
                    continue;
                }

                d.Delay(delay)
                 .MoveToX(-20f, 180, Easing.OutQuint)
                 .FadeOut(180, Easing.OutQuint);

                expiringScores.Add((d, now + delay + 180));
                delay += 15;
            }

            activeVirtualScores.Clear();
            scoresContainer.Height = 0;

            if (!keepPersonalBest)
            {
                if (personalBestDisplay.Alpha > 0)
                {
                    personalBestDisplay.MoveToX(-100, 300, Easing.OutQuint);
                    personalBestDisplay.FadeOut(300, Easing.OutQuint);
                }

                if (scoresScroll.Padding.Bottom > 0)
                    scoresScroll.TransformTo(nameof(scoresScroll.Padding), new MarginPadding(), 300, Easing.OutQuint);
            }
            else if (personalBestDisplay.Alpha > 0)
            {
                personalBestDisplay.FadeTo(0.4f, 200, Easing.OutQuint);
            }

            for (int i = 0; i < scoreSfxDelegates.Count; i++)
                scoreSfxDelegates[i].Cancel();
            scoreSfxDelegates.Clear();
        }

        private void onLeaderboardScoreClicked(ScoreInfo score) => songSelect?.PresentScore(score);

        private LeaderboardState displayedState;

        private ScheduledDelegate? loadingShowDelegate;

        protected void SetState(LeaderboardState state)
        {
            if (state == displayedState)
                return;

            loading.Hide();

            if (state == LeaderboardState.Retrieving)
            {
                // Slight delay so this doesn't display for a few silly frames for local score retrievals.
                loadingShowDelegate ??= Scheduler.AddDelayed(showLoadingAction ??= loading.Show, 250);
            }
            else
            {
                loadingShowDelegate?.Cancel();
                loadingShowDelegate = null;
            }

            if (state != LeaderboardState.Success && state != LeaderboardState.Retrieving)
                clearScores();

            displayedState = state;

            placeholder?.FadeOut(150, Easing.OutQuint).Expire();
            placeholder = getPlaceholderFor(state);

            if (placeholder == null)
                return;

            clearScores();

            placeholderContainer.Child = placeholder;

            placeholder.ScaleTo(0.8f).Then().ScaleTo(1, 900, Easing.OutQuint);
            placeholder.FadeInFromZero(300, Easing.OutQuint);
        }

        protected override void Update()
        {
            base.Update();

            double current = scoresScroll.Current;
            double scrollDelta = double.IsNaN(lastScrollCurrent) ? 0 : Math.Abs(current - lastScrollCurrent);
            double instantVelocity = Time.Elapsed > 0 ? (scrollDelta / Time.Elapsed) * 1000 : 0;
            lastScrollCurrent = current;

            smoothedScrollVelocity = Time.Elapsed > 0
                ? Interpolation.DampContinuously(smoothedScrollVelocity, instantVelocity, 35, Time.Elapsed)
                : instantVelocity;

            bool currentlyFast = smoothedScrollVelocity > 1200 || Math.Abs(current - scoresScroll.Target) > 500;
            if (currentlyFast)
                lastFastScrollTime = Time.Current;

            IsScrollingFast = currentlyFast || (Time.Current - lastFastScrollTime < 40);
        }

        private static readonly ColourInfo transparent_colour = ColourInfo.SingleColour(Color4.Transparent);
        private static readonly ColourInfo white_colour = ColourInfo.SingleColour(Color4.White);

        #region Fade handling

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();

            reclaimExpiringScores();
            updateVirtualWindow();

            bool isHidden = State.Value == Visibility.Hidden;
            if (personalBestScore != null)
                personalBestScore.Paused = isHidden;

            const int height = BeatmapLeaderboardScore.HEIGHT;

            float fadeBottom = (float)(scoresScroll.Current + scoresScroll.DrawHeight);
            float fadeTop = (float)(scoresScroll.Current);

            fadeTop += (float)Math.Min(height, Math.Log10(Math.Max(fadeTop, 0) + 1) * height);

            var scores = scoresContainer;
            int count = scores.Count;
            bool isScrollingFast = IsScrollingFast;

            for (int i = 0; i < count; i++)
            {
                var c = scores[i];
                float topY = c.Y;
                float bottomY = topY + height;

                bool isOffScreen = topY > fadeBottom + height || bottomY < fadeTop - height;

                if (isOffScreen)
                {
                    c.Paused = true;
                    if (!c.Colour.Equals(transparent_colour))
                        c.Colour = transparent_colour;
                    continue;
                }

                c.Paused = isHidden || isScrollingFast;

                bool requireBottomFade = bottomY >= fadeBottom;
                bool requireTopFade = topY < fadeTop;

                if (!requireBottomFade && !requireTopFade)
                {
                    if (!c.Colour.Equals(white_colour))
                        c.Colour = white_colour;
                    continue;
                }

                if (requireBottomFade)
                {
                    var targetColour = ColourInfo.GradientVertical(
                        Color4.White.Opacity(Math.Min(1 - (topY - fadeBottom) / height, 1)),
                        Color4.White.Opacity(Math.Min(1 - (bottomY - fadeBottom) / height, 1)));

                    if (!c.Colour.Equals(targetColour))
                        c.Colour = targetColour;
                }
                else
                {
                    Debug.Assert(requireTopFade);

                    var targetColour = ColourInfo.GradientVertical(
                        Color4.White.Opacity(Math.Min(1 - (fadeTop - topY) / height, 1)),
                        Color4.White.Opacity(Math.Min(1 - (fadeTop - bottomY) / height, 1)));

                    if (!c.Colour.Equals(targetColour))
                        c.Colour = targetColour;
                }
            }
        }

        #endregion

        private Placeholder? getPlaceholderFor(LeaderboardState state)
        {
            switch (state)
            {
                case LeaderboardState.NetworkFailure:
                    return new ClickablePlaceholder(LeaderboardStrings.CouldntFetchScores, FontAwesome.Solid.Sync)
                    {
                        Action = RefetchScores
                    };

                case LeaderboardState.NoneSelected:
                    return new MessagePlaceholder(LeaderboardStrings.PleaseSelectABeatmap);

                case LeaderboardState.RulesetUnavailable:
                    return new MessagePlaceholder(LeaderboardStrings.LeaderboardsAreNotAvailableForThisRuleset);

                case LeaderboardState.BeatmapUnavailable:
                    return new MessagePlaceholder(LeaderboardStrings.LeaderboardsAreNotAvailableForThisBeatmap);

                case LeaderboardState.NoScores:
                    return new MessagePlaceholder(LeaderboardStrings.NoRecordsYet);

                case LeaderboardState.NotLoggedIn:
                    return new LoginPlaceholder(LeaderboardStrings.PleaseSignInToViewOnlineLeaderboards);

                case LeaderboardState.NotSupporter:
                    return new MessagePlaceholder(LeaderboardStrings.PleaseInvestInAnOsuSupporterTagToViewThisLeaderboard);

                case LeaderboardState.NoTeam:
                    return new MessagePlaceholder(LeaderboardStrings.NoTeam);

                case LeaderboardState.Retrieving:
                    return null;

                case LeaderboardState.Success:
                    return null;

                default:
                    throw new ArgumentOutOfRangeException(nameof(state));
            }
        }

        private void reclaimExpiringScores()
        {
            if (expiringScores.Count == 0)
                return;

            double now = Time.Current;
            for (int i = expiringScores.Count - 1; i >= 0; i--)
            {
                var (card, recycleAtTime) = expiringScores[i];
                if (now < recycleAtTime)
                    continue;

                expiringScores.RemoveAt(i);
                scoresContainer.Remove(card, false);
                releaseScore(card);
            }
        }

        private void updateVirtualWindow()
        {
            var topScores = displayedTopScores;
            if (topScores == null || topScores.Count == 0 || isLoadingPoolExpansion)
                return;

            (int targetFirst, int targetLast) = getVisibleIndexRange(topScores.Count, (float)scoresScroll.Current);
            if (!pendingRangeIncomplete && targetFirst == materializedFirstIndex && targetLast == materializedLastIndex)
                return;

            for (int i = activeVirtualScores.Count - 1; i >= 0; i--)
            {
                var (card, index) = activeVirtualScores[i];
                if (index >= targetFirst && index <= targetLast)
                    continue;

                activeVirtualScores.RemoveAt(i);
                scoresContainer.Remove(card, false);
                releaseScore(card);
            }

            int missingCount = 0;
            for (int idx = targetFirst; idx <= targetLast; idx++)
            {
                if (hasMaterializedIndex(idx))
                    continue;

                if (scorePool.Count == 0)
                {
                    missingCount++;
                    continue;
                }

                var card = scorePool.Pop();
                configureScoreCard(card, idx, topScores[idx], animate: false, staggerOrder: 0);
                scoresContainer.Add(card);
                activeVirtualScores.Add((card, idx));
            }

            if (missingCount > 0)
            {
                pendingRangeIncomplete = true;
                var toWarm = new BeatmapLeaderboardScore[missingCount];
                for (int i = 0; i < missingCount; i++)
                    toWarm[i] = new BeatmapLeaderboardScore();

                isLoadingPoolExpansion = true;
                var token = cancellationTokenSource?.Token ?? CancellationToken.None;
                LoadComponentsAsync(toWarm, loadedScores =>
                {
                    isLoadingPoolExpansion = false;
                    foreach (var c in loadedScores)
                        scorePool.Push(c);
                }, cancellation: token);
                return;
            }

            pendingRangeIncomplete = false;
            materializedFirstIndex = targetFirst;
            materializedLastIndex = targetLast;
        }

        private bool hasMaterializedIndex(int scoreIndex)
        {
            for (int i = 0; i < activeVirtualScores.Count; i++)
            {
                if (activeVirtualScores[i].Index == scoreIndex)
                    return true;
            }

            return false;
        }

        protected override void Dispose(bool isDisposing)
        {
            refetchOperation?.Cancel();
            cancellationTokenSource?.Cancel();
            cancellationTokenSource?.Dispose();
            cancellationTokenSource = null;

            while (scorePool.Count > 0)
                scorePool.Pop().Dispose();

            activeVirtualScores.Clear();
            expiringScores.Clear();

            base.Dispose(isDisposing);
        }
    }
}
