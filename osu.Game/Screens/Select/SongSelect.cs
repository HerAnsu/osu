// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Development;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Input.StateChanges;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Screens;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays;
using osu.Game.Overlays.Mods;
using osu.Game.Overlays.Volume;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Screens.Backgrounds;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Play;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.RankingV2;
using osu.Game.Skinning;
using osu.Game.Utils;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Screens.Select
{
    public abstract partial class SongSelect : ScreenWithBeatmapBackground, IKeyBindingHandler<GlobalAction>, ISongSelect, IHandlePresentBeatmap, IProvideCursor
    {
        /// <summary>
        /// A debounce that governs how long after a panel is selected before the rest of song select (and the game at large)
        /// updates to show that selection.
        ///
        /// This is intentionally slightly higher than key repeat, but low enough to not impede user experience.
        /// </summary>
        public const int SELECTION_DEBOUNCE = 150;

        /// <summary>
        /// An adaptive debounce for normal/single-step traversal to allow track/beatmap preloading (~45ms)
        /// before committing global selection and updating song select visuals.
        /// </summary>
        public const int ADAPTIVE_SELECTION_DEBOUNCE = 45;

        /// <summary>
        /// A general "global" debounce to be applied to anything aggressive difficulty calculation at song select,
        /// either after selection or after a panel comes on screen. Value should be low enough that users don't complain,
        /// but otherwise as high as possible to reduce overheads.
        /// </summary>
        public const int DIFFICULTY_CALCULATION_DEBOUNCE = 150;

        private const float logo_scale = 0.4f;
        private const double fade_duration = 300;

        public const float WEDGE_CONTENT_MARGIN = CORNER_RADIUS_HIDE_OFFSET + OsuGame.SCREEN_EDGE_MARGIN;
        public const float CORNER_RADIUS_HIDE_OFFSET = 20f;
        public const float ENTER_DURATION = 600;

        /// <summary>
        /// Whether this song select instance should take control of the global track,
        /// applying looping and preview offsets.
        /// </summary>
        protected bool ControlGlobalMusic { get; init; } = true;

        /// <summary>
        /// Whether this song select instance should allow scoping down to a specific beatmap set,
        /// exposing other difficulties that are otherwise hidden by filter criteria.
        /// </summary>
        protected bool SupportScoping { init => scopedBeatmapSet.Disabled = !value; }

        /// <summary>
        /// Whether the osu! logo should be shown at the bottom-right of the screen.
        /// </summary>
        protected bool ShowOsuLogo { get; init; } = true;

        /// <summary>
        /// Additional padding to be added to the title wedge.
        /// Generally set to show external content in this space.
        /// </summary>
        public float TopPadding { get; init; }

        private ModSelectOverlay modSelectOverlay = null!;
        private ModSpeedHotkeyHandler modSpeedHotkeyHandler = null!;

        // Blue is the most neutral choice, so I'm using that for now.
        // Purple makes the most sense to match the "gameplay" flow, but it's a bit too strong for the current design.
        // TODO: Colour scheme choice should probably be customisable by the user.
        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        private BeatmapCarousel carousel = null!;

        protected FilterControl FilterControl { get; private set; } = null!;

        private BeatmapTitleWedge titleWedge = null!;
        private BeatmapDetailsArea detailsArea = null!;
        private FillFlowContainer wedgesContainer = null!;
        private Box rightGradientBackground = null!;
        private Container mainContent = null!;
        private SkinnableContainer skinnableContent = null!;

        private GridContainer mainGridContainer = null!;

        private NoResultsPlaceholder noResultsPlaceholder = null!;

        public override bool? ApplyModTrackAdjustments => true;

        private Sample? errorSample;

        [Resolved]
        private OsuGameBase? game { get; set; }

        [Resolved]
        private OsuLogo? logo { get; set; }

        [Resolved]
        private BeatmapSetOverlay? beatmapOverlay { get; set; }

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private ManageCollectionsDialog? collectionsDialog { get; set; }

        [Resolved]
        private DifficultyRecommender? difficultyRecommender { get; set; }

        [Resolved]
        private IDialogOverlay? dialogOverlay { get; set; }

        [Resolved]
        private IOverlayManager? overlayManager { get; set; }

        private InputManager inputManager = null!;

        private readonly Bindable<IReadOnlyList<Mod>> mods = new Bindable<IReadOnlyList<Mod>>();

        private readonly RealmPopulatingOnlineLookupSource onlineLookupSource = new RealmPopulatingOnlineLookupSource();

        private Bindable<bool> configBackgroundBlur = null!;
        private Bindable<bool> configUseResultsV2 = null!;
        private Bindable<bool> showConvertedBeatmaps = null!;

        private IDisposable? modSelectOverlayRegistration;
        private IDisposable? beatmapInfoRealmSubscription;
        private IDisposable? beatmapSetRealmSubscription;
        private int realmBeatmapVersion;
        private const int max_verified_beatmap_cache_size = 2048;
        private readonly Dictionary<Guid, VerifiedBeatmapEntry> verifiedBeatmapCache = new Dictionary<Guid, VerifiedBeatmapEntry>();
        private int verifiedCacheRealmVersion = -1;
        private int verifiedCacheRulesetOnlineId = -1;
        private bool verifiedCacheShowConverted;

        private readonly record struct VerifiedBeatmapEntry(string? Hash, string? DifficultyName, BeatmapOnlineStatus Status, int OnlineID);

        protected SongSelect()
        {
            FooterContent.Value = ScreenFooterContent.Argon(leftButtons: CreateFooterButtons);
        }

        [BackgroundDependencyLoader]
        private void load(AudioManager audio, OsuConfigManager config)
        {
            errorSample = audio.Samples.Get(@"UI/generic-error");

            AddRangeInternal(new Drawable[]
            {
                new ScrollAdjustsVolume(),
                onlineLookupSource,
                mainContent = new Container
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Bottom = ScreenFooter.HEIGHT },
                    Child = new OsuContextMenuContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Child = new PopoverContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Width = 0.6f,
                                    Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0.3f), Color4.Black.Opacity(0f)),
                                },
                                mainGridContainer = new GridContainer // used for max width implementation
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Content = new[]
                                    {
                                        new[]
                                        {
                                            new Container
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                                // Ensure the left components are on top of the carousel both visually (although they should never overlay)
                                                // but more importantly, for input purposes to allow the scroll-to-selection logic to override carousel's
                                                // screen-wide scroll handling.
                                                Depth = float.MinValue,
                                                Shear = OsuGame.SHEAR,
                                                Padding = new MarginPadding
                                                {
                                                    Top = -CORNER_RADIUS_HIDE_OFFSET,
                                                    Left = -CORNER_RADIUS_HIDE_OFFSET,
                                                },
                                                Children = new Drawable[]
                                                {
                                                    new Container
                                                    {
                                                        // Pad enough to only reset scroll when well into the left wedge areas.
                                                        Padding = new MarginPadding { Right = 40 },
                                                        RelativeSizeAxes = Axes.Both,
                                                        Child = new LeftSideInteractionContainer(() => carousel.ScrollToSelection())
                                                        {
                                                            RelativeSizeAxes = Axes.Both,
                                                        },
                                                    },
                                                    wedgesContainer = new FillFlowContainer
                                                    {
                                                        RelativeSizeAxes = Axes.Both,
                                                        Direction = FillDirection.Vertical,
                                                        Children = new Drawable[]
                                                        {
                                                            new ShearAligningWrapper(titleWedge = new BeatmapTitleWedge
                                                            {
                                                                TopPadding = TopPadding,
                                                            }),
                                                            new InputBlockingContainer
                                                            {
                                                                RelativeSizeAxes = Axes.X,
                                                                Height = 4
                                                            },
                                                            new ShearAligningWrapper(detailsArea = new BeatmapDetailsArea()),
                                                        },
                                                    },
                                                }
                                            },
                                            Empty(),
                                            new Container
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                                Children = new Drawable[]
                                                {
                                                    rightGradientBackground = new Box
                                                    {
                                                        Anchor = Anchor.TopRight,
                                                        Origin = Anchor.TopRight,
                                                        Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0.0f), Color4.Black.Opacity(0.5f)),
                                                        RelativeSizeAxes = Axes.Both,
                                                    },
                                                    new Container
                                                    {
                                                        RelativeSizeAxes = Axes.Both,
                                                        Padding = new MarginPadding
                                                        {
                                                            Top = FilterControl.HEIGHT_FROM_SCREEN_TOP + 5,
                                                            Bottom = 5,
                                                        },
                                                        Children = new Drawable[]
                                                        {
                                                            carousel = new BeatmapCarousel
                                                            {
                                                                BleedTop = FilterControl.HEIGHT_FROM_SCREEN_TOP + 5,
                                                                BleedBottom = ScreenFooter.HEIGHT + 5,
                                                                RelativeSizeAxes = Axes.Both,
                                                                RequestPresentBeatmap = b => SelectAndRun(b, OnStart),
                                                                RequestSelection = queueBeatmapSelection,
                                                                RequestRecommendedSelection = requestRecommendedSelection,
                                                                NewItemsPresented = newItemsPresented,
                                                            },
                                                            noResultsPlaceholder = new NoResultsPlaceholder
                                                            {
                                                                RequestClearFilterText = () => FilterControl.Search(string.Empty)
                                                            }
                                                        }
                                                    },
                                                    FilterControl = new FilterControl
                                                    {
                                                        Anchor = Anchor.TopRight,
                                                        Origin = Anchor.TopRight,
                                                        RelativeSizeAxes = Axes.X,
                                                        ScopedBeatmapSet = { BindTarget = ScopedBeatmapSet },
                                                    },
                                                }
                                            },
                                        },
                                    }
                                },
                            }
                        },
                    }
                },
                skinnableContent = new SkinnableContainer(new GlobalSkinnableContainerLookup(GlobalSkinnableContainers.SongSelect))
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                },
                modSpeedHotkeyHandler = new ModSpeedHotkeyHandler()
            });

            LoadComponent(modSelectOverlay = CreateModSelectOverlay());

            configBackgroundBlur = config.GetBindable<bool>(OsuSetting.SongSelectBackgroundBlur);
            configBackgroundBlur.BindValueChanged(_ =>
            {
                if (!this.IsCurrentScreen())
                    return;

                updateBackgroundDim();
            });

            configUseResultsV2 = config.GetBindable<bool>(OsuSetting.UseResultsV2);

            showConvertedBeatmaps = config.GetBindable<bool>(OsuSetting.ShowConvertedBeatmaps);
        }

        // Colour scheme for mod overlay is left as default (green) to match mods button.
        // Not sure about this, but we'll iterate based on feedback.
        protected virtual ModSelectOverlay CreateModSelectOverlay() => new UserModSelectOverlay
        {
            ShowPresets = true,
            DeferColumnPanelLoading = true,
        };

        private void requestRecommendedSelection(IEnumerable<GroupedBeatmap> groupedBeatmaps, bool instant = false)
        {
            var list = groupedBeatmaps as IReadOnlyList<GroupedBeatmap> ?? new List<GroupedBeatmap>(groupedBeatmaps);
            if (list.Count == 0)
                return;

            BeatmapInfo? recommendedBeatmap = null;
            if (difficultyRecommender != null)
            {
                var pool = System.Buffers.ArrayPool<BeatmapInfo>.Shared;
                var rented = pool.Rent(list.Count);
                try
                {
                    for (int i = 0; i < list.Count; i++)
                        rented[i] = list[i].Beatmap;
                    recommendedBeatmap = difficultyRecommender.GetRecommendedBeatmap(new ArraySegment<BeatmapInfo>(rented, 0, list.Count));
                }
                finally
                {
                    pool.Return(rented, clearArray: true);
                }
            }

            recommendedBeatmap ??= list[0].Beatmap;

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Beatmap.Equals(recommendedBeatmap))
                {
                    queueBeatmapSelection(list[i], instant);
                    return;
                }
            }

            queueBeatmapSelection(list[0], instant);
        }

        /// <summary>
        /// Called when a selection is made to progress away from the song select screen.
        ///
        /// This is the default action which should be provided to <see cref="SelectAndRun"/>.
        /// </summary>
        protected abstract void OnStart();

        public virtual IReadOnlyList<ScreenFooterButton> CreateFooterButtons() => new ScreenFooterButton[]
        {
            new FooterButtonMods(modSelectOverlay)
            {
                Hotkey = GlobalAction.ToggleModSelection,
                Mods = mods,
                Ruleset = Ruleset,
                RequestDeselectAllMods = () =>
                {
                    if (modSelectOverlay.State.Value == Visibility.Visible)
                        modSelectOverlay.DeselectAll();
                    else
                        mods.Value = Array.Empty<Mod>();
                }
            },
            new FooterButtonRandom
            {
                NextRandom = () =>
                {
                    if (!carousel.NextRandom())
                        errorSample?.Play();
                },
                PreviousRandom = () =>
                {
                    if (!carousel.PreviousRandom())
                        errorSample?.Play();
                }
            },
            new FooterButtonOptions
            {
                Hotkey = GlobalAction.ToggleBeatmapOptions,
            }
        };

        protected override void LoadComplete()
        {
            base.LoadComplete();

            modSelectOverlayRegistration = overlayManager?.RegisterBlockingOverlay(modSelectOverlay);

            beatmapInfoRealmSubscription = realm.RegisterForNotifications(r => r.All<BeatmapInfo>(), (_, _) => Interlocked.Increment(ref realmBeatmapVersion));
            beatmapSetRealmSubscription = realm.RegisterForNotifications(r => r.All<BeatmapSetInfo>(), (_, _) => Interlocked.Increment(ref realmBeatmapVersion));

            inputManager = GetContainingInputManager()!;

            FilterControl.CriteriaChanged += criteriaChanged;

            modSelectOverlay.State.BindValueChanged(v =>
            {
                if (!this.IsCurrentScreen())
                    return;

                if (ShowOsuLogo)
                    logo?.FadeTo(v.NewValue == Visibility.Visible ? 0f : 1f, 200, Easing.OutQuint);
            });
        }

        private float lastWidescreenBonusWidth = float.MinValue;

        protected override void Update()
        {
            base.Update();

            float targetDetailsHeight = wedgesContainer.ChildSize.Y - titleWedge.LayoutSize.Y - 4;
            if (detailsArea.Height != targetDetailsHeight)
                detailsArea.Height = targetDetailsHeight;

            float widescreenBonusWidth = DrawHeight > 0 ? Math.Max(0, DrawWidth / DrawHeight - 2f) : 0;

            if (Math.Abs(widescreenBonusWidth - lastWidescreenBonusWidth) > 0.001f)
            {
                lastWidescreenBonusWidth = widescreenBonusWidth;
                mainGridContainer.ColumnDimensions = new[]
                {
                    new Dimension(GridSizeMode.Relative, 0.5f, maxSize: 700 + widescreenBonusWidth * 100),
                    new Dimension(),
                    new Dimension(GridSizeMode.Relative, 0.5f, minSize: 500, maxSize: 700 + widescreenBonusWidth * 300),
                };
            }

            if (this.IsCurrentScreen())
                updateDebounce();
        }

        #region Selection debounce

        private BeatmapInfo? debounceQueuedSelection;
        private double debounceElapsedTime;
        private double lastSelectionQueueTime = -10000;
        private bool isRapidSelectionTraversal;
        private WorkingBeatmap? preloadedBeatmap;

        private void debounceQueueSelection(BeatmapInfo beatmap, bool instant = false)
        {
            if (debounceQueuedSelection != null && debounceQueuedSelection.Equals(beatmap))
                return;

            if (preloadedBeatmap != null && preloadedBeatmap != Beatmap.Value)
            {
                preloadedBeatmap.DisposeUnclaimedTrack();
                preloadedBeatmap.CancelAsyncLoad();
            }

            double now = Time.Current;
            isRapidSelectionTraversal = !instant && (now - lastSelectionQueueTime < 180);
            lastSelectionQueueTime = now;

            debounceQueuedSelection = beatmap;
            debounceElapsedTime = 0;
            preloadedBeatmap = null;
        }

        private void updateDebounce()
        {
            if (debounceQueuedSelection == null) return;

            double elapsed = Clock.ElapsedFrameTime;

            // Only suppress selection updates during genuine fast user navigation (RMB drag, PageUp/PageDown jump, fast manual scroll).
            // Never let the carousel's own ScrollToSelection() animation cancel or stall an intentional selection.
            bool isFastNavigation = carousel.AbsoluteScrolling || carousel.IsLargeKeyboardTraversal || (carousel.IsUserScrollingFast && !carousel.IsKeyboardTraversal);

            if (isFastNavigation)
            {
                // While moving fast, suppress background preloading and defer debounce until motion settles.
                if (preloadedBeatmap != null && preloadedBeatmap != Beatmap.Value)
                {
                    preloadedBeatmap.CancelAsyncLoad();
                    preloadedBeatmap = null;
                }

                debounceElapsedTime = 0;
                return;
            }

            // Use the longer debounce only when selections are arriving rapidly (e.g. holding arrow keys / key repeat),
            // rather than whenever any unrelated key (such as Shift/Ctrl) is pressed.
            double debounceInterval = isRapidSelectionTraversal ? SELECTION_DEBOUNCE : ADAPTIVE_SELECTION_DEBOUNCE;

            // avoid debounce running early if there's a single long frame.
            if (!DebugUtils.IsNUnitRunning && Clock.FramesPerSecond > 0)
                elapsed = Math.Min(1000 / Clock.FramesPerSecond, elapsed);

            debounceElapsedTime += elapsed;

            double preloadThreshold = isRapidSelectionTraversal ? 40 : ADAPTIVE_SELECTION_DEBOUNCE * 0.5;
            if (preloadedBeatmap == null && !carousel.IsScrollingFast && debounceElapsedTime >= preloadThreshold)
            {
                preloadedBeatmap = beatmaps.GetWorkingBeatmap(debounceQueuedSelection);
                preloadedBeatmap.BeginAsyncLoad(includeBackground: false, includeTrack: !Beatmap.Value.BeatmapInfo.AudioEquals(preloadedBeatmap.BeatmapInfo));
                updateBackground(preloadedBeatmap);
            }

            if (debounceElapsedTime >= debounceInterval)
            {
                if (!DebugUtils.IsNUnitRunning && !carousel.IsScrollingFast)
                {
                    if (preloadedBeatmap == null)
                    {
                        preloadedBeatmap = beatmaps.GetWorkingBeatmap(debounceQueuedSelection);
                        updateBackground(preloadedBeatmap);
                    }

                    bool needsTrackLoad = !preloadedBeatmap.IsTrackReady && !Beatmap.Value.BeatmapInfo.AudioEquals(preloadedBeatmap.BeatmapInfo);
                    if (needsTrackLoad && debounceElapsedTime < debounceInterval + 250)
                    {
                        preloadedBeatmap.BeginAsyncLoad(includeBackground: false, includeTrack: true);
                        return;
                    }
                }

                performDebounceSelection();
            }
        }

        private void performDebounceSelection()
        {
            if (debounceQueuedSelection == null) return;

            if (!this.IsCurrentScreen())
            {
                cancelDebounceSelection();
                return;
            }

            try
            {
                if (Beatmap.Value.BeatmapInfo.Equals(debounceQueuedSelection))
                    return;

                var workingBeatmap = (preloadedBeatmap != null && preloadedBeatmap.BeatmapInfo.Equals(debounceQueuedSelection))
                    ? preloadedBeatmap
                    : beatmaps.GetWorkingBeatmap(debounceQueuedSelection);

                if (!checkBeatmapValidForSelection(workingBeatmap.BeatmapInfo))
                    return;

                Beatmap.Value = workingBeatmap;
            }
            finally
            {
                cancelDebounceSelection();
            }
        }

        private void cancelDebounceSelection()
        {
            if (preloadedBeatmap != null && preloadedBeatmap != Beatmap.Value)
            {
                preloadedBeatmap.DisposeUnclaimedTrack();
                preloadedBeatmap.CancelAsyncLoad();
            }

            preloadedBeatmap = null;
            debounceQueuedSelection = null;
            debounceElapsedTime = 0;
            isRapidSelectionTraversal = false;
        }

        #endregion

        #region Audio

        [Resolved]
        private MusicController music { get; set; } = null!;

        private readonly WeakReference<ITrack?> lastTrack = new WeakReference<ITrack?>(null);

        /// <summary>
        /// Ensures some music is playing for the current track.
        /// Will resume playback from a manual user pause if the track has changed.
        /// </summary>
        private void ensurePlayingSelected()
        {
            if (!ControlGlobalMusic)
                return;

            ITrack track = music.CurrentTrack;

            bool isNewTrack = !lastTrack.TryGetTarget(out var last) || last != track;

            if (!track.IsRunning && (music.UserPauseRequested != true || isNewTrack))
            {
                Logger.Log($"Song select decided to {nameof(ensurePlayingSelected)}");

                // Only restart playback if a new track.
                // This is important so that when exiting gameplay, the track is not restarted back to the preview point.
                music.Play(isNewTrack);
            }

            lastTrack.SetTarget(track);
        }

        private bool isHandlingLooping;

        private void beginLooping()
        {
            Debug.Assert(!isHandlingLooping);

            isHandlingLooping = true;

            ensureTrackLooping(Beatmap.Value, TrackChangeDirection.None);

            music.TrackChanged += ensureTrackLooping;
        }

        private void endLooping()
        {
            // may be called multiple times during screen exit process.
            if (!isHandlingLooping)
                return;

            music.CurrentTrack.Looping = isHandlingLooping = false;

            music.TrackChanged -= ensureTrackLooping;
        }

        private void ensureTrackLooping(IWorkingBeatmap beatmap, TrackChangeDirection changeDirection)
            => beatmap.PrepareTrackForPreview(true);

        #endregion

        #region Selection handling

        /// <summary>
        /// Finalises selection on the given <see cref="BeatmapInfo"/> and runs the provided action if possible.
        /// </summary>
        /// <param name="beatmap">The beatmap which should be selected. If not provided, the current globally selected beatmap will be used.</param>
        /// <param name="startAction">The action to perform if conditions are met to be able to proceed. May not be invoked if in an invalid state.</param>
        /// <param name="forceRefetch">Whether to force invalidation and refetching of the cached <see cref="WorkingBeatmap"/>.</param>
        protected void SelectAndRun(BeatmapInfo beatmap, Action startAction, bool forceRefetch = false)
        {
            if (!this.IsCurrentScreen())
                return;

            if (!checkBeatmapValidForSelection(beatmap))
                return;

            // To ensure sanity, cancel any pending selection as we are about to force a selection.
            // Carousel selection will update to the forced selection via a call of `ensureGlobalBeatmapValid` below, or when song select becomes current again.
            cancelDebounceSelection();

            // Forced refetch is important when entering the editor to guarantee correct invalidation across all difficulties.
            Beatmap.Value = beatmaps.GetWorkingBeatmap(beatmap, forceRefetch);

            if (Beatmap.IsDefault)
                return;

            startAction();
        }

        /// <summary>
        /// Prepares the proposed beatmap for global selection based on a carousel user-performed action.
        /// </summary>
        /// <remarks>
        /// Calling this method will:
        /// - Immediately update the selection the carousel.
        /// - After <see cref="SELECTION_DEBOUNCE"/>, update the global beatmap. This in turn causes song select visuals (title, details, leaderboard) to update.
        ///   This debounce is intended to avoid high overheads from churning lookups while a user is changing selection via rapid keyboard operations.
        /// </remarks>
        /// <param name="groupedBeatmap">The beatmap to be selected.</param>
        /// <param name="instant">Whether the selection should be applied immediately without debounce.</param>
        private void queueBeatmapSelection(GroupedBeatmap groupedBeatmap, bool instant = false)
        {
            if (!this.IsCurrentScreen())
                return;

            carousel.CurrentGroupedBeatmap = groupedBeatmap;

            debounceQueueSelection(groupedBeatmap.Beatmap, instant);

            if (instant)
            {
                if (DebugUtils.IsNUnitRunning || Beatmap.Value.BeatmapInfo.AudioEquals(groupedBeatmap.Beatmap))
                {
                    performDebounceSelection();
                    return;
                }

                preloadedBeatmap = beatmaps.GetWorkingBeatmap(groupedBeatmap.Beatmap);
                preloadedBeatmap.BeginAsyncLoad(includeBackground: false, includeTrack: true);
                updateBackground(preloadedBeatmap);

                if (preloadedBeatmap.IsTrackReady)
                    performDebounceSelection();
                else
                    debounceElapsedTime = ADAPTIVE_SELECTION_DEBOUNCE;
            }
        }

        private readonly List<BeatmapInfo> validBeatmapsBuffer = new List<BeatmapInfo>();

        private bool ensureGlobalBeatmapValid(bool forceRefetch = false)
        {
            if (!this.IsCurrentScreen())
                return false;

            performDebounceSelection();

            // While filtering, let's not ever attempt to change selection.
            // This will be resolved after the filter completes, see `newItemsPresented`.
            if (IsFiltering)
                return false;

            var currentBeatmapInfo = Beatmap.Value.BeatmapInfo;
            bool validSelection;

            // When refetch is not forced, check if current selection is already valid to avoid forcing a database refetch and cache invalidation.
            if (!forceRefetch)
            {
                validSelection = checkBeatmapValidForSelection(currentBeatmapInfo);

                if (validSelection)
                {
                    carousel.CurrentBeatmap = currentBeatmapInfo;
                    return true;
                }
            }
            else if (!Beatmap.IsDefault && checkBeatmapValidForSelection(currentBeatmapInfo) && isUnchangedValidInRealm(currentBeatmapInfo))
            {
                // Avoid evicting the cached WorkingBeatmap and detaching the full BeatmapSet on every search keystroke
                // when the currently selected beatmap is still valid and unchanged in Realm.
                carousel.CurrentBeatmap = currentBeatmapInfo;
                return true;
            }

            // Refetch to be confident that the current selection is still valid. It may have been deleted or hidden.
            var currentBeatmap = beatmaps.GetWorkingBeatmap(currentBeatmapInfo, true);
            validSelection = checkBeatmapValidForSelection(currentBeatmap.BeatmapInfo);

            if (validSelection)
            {
                carousel.CurrentBeatmap = currentBeatmap.BeatmapInfo;
                return true;
            }

            // If there was no beatmap selected, pick a random one.
            if (Beatmap.IsDefault)
            {
                validSelection = carousel.NextRandom();
                performDebounceSelection();
                return validSelection;
            }

            // If a previous non-default selection became non-valid, it was likely hidden or deleted.
            if (!validSelection)
            {
                // In the case a difficulty was hidden or removed, prefer selecting another difficulty from the same set.
                var activeSet = currentBeatmap.BeatmapSetInfo;
                var setBeatmaps = activeSet.Beatmaps;
                validBeatmapsBuffer.Clear();

                for (int i = 0; i < setBeatmaps.Count; i++)
                {
                    var b = setBeatmaps[i];
                    if (checkBeatmapValidForSelection(b))
                        validBeatmapsBuffer.Add(b);
                }

                if (validBeatmapsBuffer.Count > 0)
                {
                    var beatmap = difficultyRecommender?.GetRecommendedBeatmap(validBeatmapsBuffer) ?? validBeatmapsBuffer[0];
                    carousel.CurrentBeatmap = beatmap;
                    debounceQueueSelection(beatmap);
                    return true;
                }
            }

            // If all else fails, use the default beatmap.
            Beatmap.SetDefault();
            performDebounceSelection();

            return validSelection;
        }

        private bool isUnchangedValidInRealm(BeatmapInfo detachedBeatmap)
        {
            int currentRealmVersion = Volatile.Read(ref realmBeatmapVersion);
            int rulesetOnlineId = Ruleset.Value.OnlineID;
            bool showConverted = showConvertedBeatmaps.Value;

            if (verifiedCacheRealmVersion != currentRealmVersion
                || verifiedCacheRulesetOnlineId != rulesetOnlineId
                || verifiedCacheShowConverted != showConverted)
            {
                verifiedBeatmapCache.Clear();
                verifiedCacheRealmVersion = currentRealmVersion;
                verifiedCacheRulesetOnlineId = rulesetOnlineId;
                verifiedCacheShowConverted = showConverted;
            }
            else if (verifiedBeatmapCache.TryGetValue(detachedBeatmap.ID, out var cached)
                     && string.Equals(cached.Hash, detachedBeatmap.Hash, StringComparison.Ordinal)
                     && string.Equals(cached.DifficultyName, detachedBeatmap.DifficultyName, StringComparison.Ordinal)
                     && cached.Status == detachedBeatmap.Status
                     && cached.OnlineID == detachedBeatmap.OnlineID)
            {
                return true;
            }

            bool valid = realm.Run(r =>
            {
                var managed = r.Find<BeatmapInfo>(detachedBeatmap.ID);
                if (managed == null || managed.Hidden)
                    return false;

                var managedSet = managed.BeatmapSet;
                if (managedSet == null || managedSet.Protected || managedSet.DeletePending)
                    return false;

                if (!managed.AllowGameplayWithRuleset(Ruleset.Value, showConverted))
                    return false;

                return string.Equals(managed.Hash, detachedBeatmap.Hash, StringComparison.Ordinal)
                       && string.Equals(managed.DifficultyName, detachedBeatmap.DifficultyName, StringComparison.Ordinal)
                       && managed.Status == detachedBeatmap.Status
                       && managed.OnlineID == detachedBeatmap.OnlineID;
            });

            if (valid)
            {
                if (verifiedBeatmapCache.Count >= max_verified_beatmap_cache_size)
                    verifiedBeatmapCache.Clear();

                verifiedBeatmapCache[detachedBeatmap.ID] = new VerifiedBeatmapEntry(detachedBeatmap.Hash, detachedBeatmap.DifficultyName, detachedBeatmap.Status, detachedBeatmap.OnlineID);
            }
            else
            {
                verifiedBeatmapCache.Remove(detachedBeatmap.ID);
            }

            return valid;
        }

        private bool checkBeatmapValidForSelection(BeatmapInfo beatmap)
        {
            if (!beatmap.AllowGameplayWithRuleset(Ruleset.Value, showConvertedBeatmaps.Value))
                return false;

            if (beatmap.Hidden)
                return false;

            if (beatmap.BeatmapSet == null)
                return false;

            if (beatmap.BeatmapSet.Protected || beatmap.BeatmapSet.DeletePending)
                return false;

            return true;
        }

        #endregion

        #region Transitions

        public override void OnEntering(ScreenTransitionEvent e)
        {
            base.OnEntering(e);

            this.FadeIn();
            onArrivingAtScreen();
        }

        public override void OnResuming(ScreenTransitionEvent e)
        {
            base.OnResuming(e);

            this.FadeIn(fade_duration, Easing.OutQuint);
            onArrivingAtScreen();

            ensureGlobalBeatmapValid(true);

            detailsArea.Refresh();

            if (ControlGlobalMusic)
            {
                // restart playback on returning to song select, regardless.
                // not sure this should be a permanent thing (we may want to leave a user pause paused even on returning)
                music.ResetTrackAdjustments();
                music.Play(requestedByUser: true);
            }
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            carousel.VisuallyFocusSelected = true;

            this.FadeOut(fade_duration, Easing.OutQuint);
            onLeavingScreen();

            base.OnSuspending(e);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            this.FadeOut(fade_duration, Easing.OutQuint);
            onLeavingScreen();

            return base.OnExiting(e);
        }

        private void onArrivingAtScreen()
        {
            verifiedBeatmapCache.Clear();
            mods.BindTo(Mods);

            modSelectOverlay.Beatmap.BindTo(Beatmap);
            modSelectOverlay.Ruleset.BindTo(Ruleset);
            // required due to https://github.com/ppy/osu-framework/issues/3218
            modSelectOverlay.SelectedMods.Disabled = false;
            modSelectOverlay.SelectedMods.BindTo(mods);

            carousel.VisuallyFocusSelected = false;

            if (ControlGlobalMusic)
            {
                // Avoid abruptly starting playback at preview point.
                // Importantly, this should be done before looping is setup to ensure we get the correct imminent `IsPlaying` state.
                if (!music.IsPlaying)
                {
                    music.DuckMomentarily(0, new DuckParameters
                    {
                        DuckDuration = 0,
                        DuckVolumeTo = 0,
                        RestoreDuration = 800,
                        RestoreEasing = Easing.OutQuint
                    });
                }

                beginLooping();
            }

            Beatmap.BindValueChanged(updateVariousState, true);
        }

        private void updateVariousState(ValueChangedEvent<WorkingBeatmap> e)
        {
            if (!this.IsCurrentScreen())
                return;

            ensureGlobalBeatmapValid();

            ensurePlayingSelected();
            updateBackgroundDim();
            updateWedgeVisibility();
            fetchOnlineInfo(force: ReferenceEquals(e.OldValue, e.NewValue));
        }

        private void onLeavingScreen()
        {
            cancelDebounceSelection();
            filterDebounce?.Cancel();

            restoreBackground();

            Beatmap.ValueChanged -= updateVariousState;

            modSelectOverlay.SelectedMods.UnbindFrom(mods);
            modSelectOverlay.Ruleset.UnbindFrom(Ruleset);
            modSelectOverlay.Beatmap.UnbindFrom(Beatmap);
            modSelectOverlay.Hide();

            mods.UnbindBindings();

            updateWedgeVisibility();

            endLooping();

            // Release idle ImageSharp LOH decode buffers accumulated while scrolling song select.
            SixLabors.ImageSharp.Configuration.Default.MemoryAllocator.ReleaseRetainedResources();

            if (GC.GetTotalMemory(false) > 192L * 1024 * 1024)
                GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
        }

        protected override void LogoArriving(OsuLogo logo, bool resuming)
        {
            base.LogoArriving(logo, resuming);

            if (!ShowOsuLogo)
                return;

            if (logo.Alpha > 0.8f && resuming)
                Footer?.StartTrackingLogo(logo, 400, Easing.OutQuint);
            else
            {
                logo.Hide();
                logo.ScaleTo(0.2f);
                Footer?.StartTrackingLogo(logo);
            }

            logo.FadeIn(240, Easing.OutQuint);
            logo.ScaleTo(logo_scale, 240, Easing.OutQuint);

            logo.Action = () =>
            {
                ensureGlobalBeatmapValid(true);
                SelectAndRun(Beatmap.Value.BeatmapInfo, OnStart);
                return false;
            };
        }

        protected override void LogoSuspending(OsuLogo logo)
        {
            base.LogoSuspending(logo);

            if (!ShowOsuLogo)
                return;

            Footer?.StopTrackingLogo();
        }

        protected override void LogoExiting(OsuLogo logo)
        {
            base.LogoExiting(logo);

            if (!ShowOsuLogo)
                return;

            Footer?.StopTrackingLogo();

            logo.ScaleTo(0.2f, 120, Easing.Out);
            logo.FadeOut(120, Easing.Out);
        }

        private void updateWedgeVisibility()
        {
            // Ensure we don't show an invalid selection before the carousel has finished initially filtering.
            // This avoids a flicker of a placeholder or invalid beatmap before a proper selection.
            //
            // After the carousel finishes filtering, it will attempt a selection then call this method again.
            if (!CarouselItemsPresented && !checkBeatmapValidForSelection(Beatmap.Value.BeatmapInfo))
                return;

            if (carousel.VisuallyFocusSelected)
            {
                titleWedge.Hide();
                detailsArea.Hide();
                FilterControl.Hide();
            }
            else
            {
                titleWedge.Show();
                detailsArea.Show();
                FilterControl.Show();
            }
        }

        private WorkingBeatmap? pendingBackgroundBeatmap;
        private Action<BackgroundScreenBeatmap>? applyBackgroundAction;

        private void updateBackground(WorkingBeatmap beatmap)
        {
            if (!this.IsCurrentScreen())
                return;

            pendingBackgroundBeatmap = beatmap;
            ApplyToBackground(applyBackgroundAction ??= applyPendingBackground);
        }

        private void applyPendingBackground(BackgroundScreenBeatmap backgroundModeBeatmap)
        {
            if (pendingBackgroundBeatmap != null)
                backgroundModeBeatmap.Beatmap = pendingBackgroundBeatmap;

            backgroundModeBeatmap.IgnoreUserSettings.Value = true;

            backgroundModeBeatmap.DimWhenUserSettingsIgnored.Value = 0.1f;

            // Required to undo results screen dimming the background.
            // Probably needs more thought because this needs to be in every `ApplyToBackground` currently to restore sane defaults.
            if (backgroundModeBeatmap.Colour != Color4.White)
                backgroundModeBeatmap.FadeColour(Color4.White, 250);

            bool backgroundRevealActive = revealBackgroundDelegate?.State == ScheduledDelegate.RunState.Running || revealBackgroundDelegate?.State == ScheduledDelegate.RunState.Complete;
            backgroundModeBeatmap.BlurAmount.Value = configBackgroundBlur.Value && !backgroundRevealActive ? 20 : 0f;
        }

        private void updateBackgroundDim() => updateBackground(Beatmap.Value);

        #endregion

        #region Filtering

        /// <summary>
        /// Whether the carousel has finished initial presentation of beatmap panels.
        /// </summary>
        public bool CarouselItemsPresented { get; private set; }

        /// <summary>
        /// Whether the carousel is or will be undergoing a filter operation.
        /// </summary>
        public bool IsFiltering => carousel.IsFiltering || filterDebounce?.State == ScheduledDelegate.RunState.Waiting;

        private const double filter_delay = 100;
        public const double REVEAL_BACKGROUND_DELAY = 200;

        private ScheduledDelegate? filterDebounce;
        private FilterCriteria? pendingFilterCriteria;
        private bool pendingFilterShowLoadingImmediately;
        private Action? performPendingFilterAction;

        private void criteriaChanged(FilterCriteria criteria)
        {
            filterDebounce?.Cancel();

            // The first filter needs to be applied immediately as this triggers the initial carousel load.
            bool isFirstFilter = filterDebounce == null;

            // Criteria change may have included a ruleset change which made the current selection invalid.
            bool isSelectionValid = checkBeatmapValidForSelection(Beatmap.Value.BeatmapInfo);

            pendingFilterCriteria = criteria;
            pendingFilterShowLoadingImmediately = !isSelectionValid;

            filterDebounce = Scheduler.AddDelayed(performPendingFilterAction ??= performPendingFilter, isFirstFilter || !isSelectionValid ? 0 : filter_delay);
        }

        private void performPendingFilter()
        {
            if (pendingFilterCriteria != null)
                carousel.Filter(pendingFilterCriteria, pendingFilterShowLoadingImmediately);
        }

        private void newItemsPresented(IEnumerable<CarouselItem> carouselItems)
        {
            if (carousel.Criteria == null)
                return;

            CarouselItemsPresented = true;

            updateNoResultsPlaceholder();

            FilterControl.StatusText = SongSelectStrings.MatchesCount(carousel.MatchedBeatmapsCount);

            // If there's already a selection update in progress, let's not interrupt it.
            // Interrupting could cause the debounce interval to be reduced.
            //
            // `ensureGlobalBeatmapValid` is run post-selection which will resolve any pending incompatibilities (see `Beatmap` bindable callback).
            if (debounceQueuedSelection == null)
                ensureGlobalBeatmapValid(true);

            updateWedgeVisibility();
        }

        private void updateNoResultsPlaceholder()
        {
            int count = carousel.MatchedBeatmapsCount;

            if (count == 0)
            {
                if (noResultsPlaceholder.State.Value == Visibility.Hidden)
                {
                    // Duck audio temporarily when the no results placeholder becomes visible.
                    //
                    // Temporary ducking makes it easier to avoid scenarios where the ducking interacts badly
                    // with other global UI components (like overlays).
                    music.DuckMomentarily(400, new DuckParameters
                    {
                        DuckVolumeTo = 1,
                        DuckCutoffTo = 500,
                        DuckDuration = 250,
                        RestoreDuration = 2000,
                    });
                }

                noResultsPlaceholder.Show();
                noResultsPlaceholder.Filter = carousel.Criteria!;

                rightGradientBackground.ResizeWidthTo(3, 1000, Easing.OutPow10);
            }
            else
            {
                noResultsPlaceholder.Hide();

                rightGradientBackground.ResizeWidthTo(1, 400, Easing.OutPow10);
            }
        }

        #endregion

        #region Background reveal

        private ScheduledDelegate? revealBackgroundDelegate;

        public CursorContainer? Cursor => null;
        bool IProvideCursor.ProvidingUserCursor => revealBackgroundDelegate?.Completed == true;

        protected override bool OnHover(HoverEvent e) => true;

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            if (!this.IsCurrentScreen())
                return base.OnMouseDown(e);

            var containingInputManager = inputManager ?? GetContainingInputManager();

            // I don't know why this works, but it does.
            // If the carousel panels are hovered, hovered no longer contains the screen.
            // Maybe there's a better way of doing this, but I couldn't immediately find a good setup.
            bool mouseDownPriority = containingInputManager!.HoveredDrawables.Contains(this);

            // Touch input synthesises right clicks, which allow absolute scroll of the carousel.
            // For simplicity, disable this functionality on mobile.
            bool isTouchInput = e.CurrentState.Mouse.LastSource is ISourcedFromTouch;

            if (!carousel.AbsoluteScrolling && !isTouchInput && mouseDownPriority && revealBackgroundDelegate == null)
            {
                revealBackgroundDelegate = Scheduler.AddDelayed(() =>
                {
                    if (containingInputManager.DraggedDrawable != null)
                    {
                        revealBackgroundDelegate = null;
                        return;
                    }

                    mainContent.ResizeWidthTo(1.2f, 600, Easing.OutQuint);
                    mainContent.ScaleTo(1.2f, 600, Easing.OutQuint);
                    mainContent.FadeOut(200, Easing.OutQuint);

                    skinnableContent.ResizeWidthTo(1.2f, 600, Easing.OutQuint);
                    skinnableContent.ScaleTo(1.2f, 600, Easing.OutQuint);
                    skinnableContent.FadeOut(200, Easing.OutQuint);

                    updateBackgroundDim();

                    Footer?.Hide();
                }, REVEAL_BACKGROUND_DELAY);
            }

            return base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseUpEvent e)
        {
            if (this.IsCurrentScreen())
                restoreBackground();
            base.OnMouseUp(e);
        }

        private void restoreBackground()
        {
            if (revealBackgroundDelegate == null)
                return;

            if (revealBackgroundDelegate.State == ScheduledDelegate.RunState.Complete)
            {
                mainContent.ResizeWidthTo(1f, 500, Easing.OutQuint);
                mainContent.ScaleTo(1, 500, Easing.OutQuint);
                mainContent.FadeIn(500, Easing.OutQuint);

                skinnableContent.ResizeWidthTo(1f, 500, Easing.OutQuint);
                skinnableContent.ScaleTo(1, 500, Easing.OutQuint);
                skinnableContent.FadeIn(500, Easing.OutQuint);

                Footer?.Show();
            }

            revealBackgroundDelegate.Cancel();
            revealBackgroundDelegate = null;

            if (this.IsCurrentScreen())
                updateBackgroundDim();
        }

        #endregion

        #region Input

        public virtual bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (!this.IsCurrentScreen()) return false;

            if (game == null)
                return false;

            switch (e.Action)
            {
                case GlobalAction.Select:
                    // in most circumstances this is handled already by the carousel itself, but there are cases where it will not be.
                    // one of which is filtering out all visible beatmaps and attempting to start gameplay.
                    // in that case, users still expect a `Select` press to advance to gameplay anyway, using the ambient selected beatmap if there is one,
                    // which matches the behaviour resulting from clicking the osu! cookie in that scenario.
                    ensureGlobalBeatmapValid(true);
                    SelectAndRun(Beatmap.Value.BeatmapInfo, OnStart);
                    return true;

                case GlobalAction.IncreaseModSpeed:
                    return changeModSpeed(0.05);

                case GlobalAction.DecreaseModSpeed:
                    return changeModSpeed(-0.05);
            }

            return false;
        }

        private readonly List<Mod> availableModsBuffer = new List<Mod>();

        private bool changeModSpeed(double delta)
        {
            availableModsBuffer.Clear();
            foreach (var kv in game!.AvailableMods.Value)
            {
                for (int i = 0; i < kv.Value.Count; i++)
                    availableModsBuffer.Add(kv.Value[i]);
            }

            return modSpeedHotkeyHandler.ChangeSpeed(delta, ModUtils.FlattenMods(availableModsBuffer));
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (e.Repeat) return false;

            switch (e.Key)
            {
                case Key.Delete:
                    if (e.ShiftPressed)
                    {
                        if (!Beatmap.IsDefault)
                            Delete(Beatmap.Value.BeatmapSetInfo);
                        return true;
                    }

                    break;
            }

            return base.OnKeyDown(e);
        }

        #endregion

        #region Online lookups

        public enum BeatmapSetLookupStatus
        {
            InProgress,
            Completed,
        }

        public class BeatmapSetLookupResult
        {
            public BeatmapSetLookupStatus Status { get; }
            public APIBeatmapSet? Result { get; }

            private BeatmapSetLookupResult(BeatmapSetLookupStatus status, APIBeatmapSet? result)
            {
                Status = status;
                Result = result;
            }

            private static readonly BeatmapSetLookupResult in_progress_instance = new BeatmapSetLookupResult(BeatmapSetLookupStatus.InProgress, null);
            private static readonly BeatmapSetLookupResult completed_null_instance = new BeatmapSetLookupResult(BeatmapSetLookupStatus.Completed, null);

            public static BeatmapSetLookupResult InProgress() => in_progress_instance;
            public static BeatmapSetLookupResult Completed(APIBeatmapSet? beatmapSet) => beatmapSet == null ? completed_null_instance : new BeatmapSetLookupResult(BeatmapSetLookupStatus.Completed, beatmapSet);
        }

        /// <summary>
        /// Result of the latest online beatmap set lookup.
        /// Note that this being <see langword="null"/> or <see cref="BeatmapSetLookupResult.InProgress"/> is different from
        /// being a <see cref="BeatmapSetLookupResult.Completed"/> with a <see cref="BeatmapSetLookupResult.Result"/> of null.
        /// The former indicates a lookup never occurring or being in progress, while the latter indicates a completed lookup with no result.
        /// </summary>
        [Cached(typeof(IBindable<BeatmapSetLookupResult?>))]
        private readonly Bindable<BeatmapSetLookupResult?> lastLookupResult = new Bindable<BeatmapSetLookupResult?>();

        private CancellationTokenSource? onlineLookupCancellation;
        private Task<APIBeatmapSet?>? currentOnlineLookup;
        private Action<Task<APIBeatmapSet?>>? onlineLookupCompletedCallback;

        private void fetchOnlineInfo(bool force = false)
        {
            var beatmapSetInfo = Beatmap.Value.BeatmapSetInfo;

            if (!force)
            {
                if (beatmapSetInfo.OnlineID < 0 && lastLookupResult.Value?.Status == BeatmapSetLookupStatus.Completed && lastLookupResult.Value.Result == null)
                    return;

                if (beatmapSetInfo.OnlineID >= 0 && lastLookupResult.Value?.Result?.OnlineID == beatmapSetInfo.OnlineID)
                    return;
            }

            onlineLookupCancellation?.Cancel();
            onlineLookupCancellation?.Dispose();
            onlineLookupCancellation = null;

            if (beatmapSetInfo.OnlineID < 0)
            {
                lastLookupResult.Value = BeatmapSetLookupResult.Completed(null);
                return;
            }

            lastLookupResult.Value = BeatmapSetLookupResult.InProgress();
            onlineLookupCancellation = new CancellationTokenSource();
            currentOnlineLookup = onlineLookupSource.GetBeatmapSetAsync(beatmapSetInfo.OnlineID, onlineLookupCancellation.Token);

            if (currentOnlineLookup.IsCompletedSuccessfully)
            {
                lastLookupResult.Value = BeatmapSetLookupResult.Completed(currentOnlineLookup.GetResultSafely());
            }
            else
            {
                currentOnlineLookup.ContinueWith(onlineLookupCompletedCallback ??= onOnlineLookupCompleted);
            }
        }

        private void onOnlineLookupCompleted(Task<APIBeatmapSet?> t)
        {
            if (t.IsCompletedSuccessfully)
            {
                var result = t.GetResultSafely();
                Schedule(() => lastLookupResult.Value = BeatmapSetLookupResult.Completed(result));
            }

            if (!t.IsCanceled && t.Exception != null)
            {
                Logger.Log($"Error when fetching online beatmap set: {t.Exception}", LoggingTarget.Network);
                Schedule(setEmptyOnlineLookupResult);
            }
        }

        private void setEmptyOnlineLookupResult() => lastLookupResult.Value = BeatmapSetLookupResult.Completed(null);

        #endregion

        #region Implementation of ISongSelect

        void ISongSelect.AddToSearch(string query) => FilterControl.AddToSearch(query);

        bool ISongSelect.CanPresentScore => true;

        void ISongSelect.PresentScore(ScoreInfo score, ScorePresentType presentType)
        {
            // Unbind earlier than `OnSuspending` to avoid footer button state updating on showing a replay.
            mods.UnbindBindings();

            switch (presentType)
            {
                case ScorePresentType.Results:
                    Debug.Assert(Beatmap.Value.BeatmapInfo.Equals(score.BeatmapInfo));
                    Debug.Assert(Ruleset.Value.Equals(score.Ruleset));

                    if (configUseResultsV2.Value)
                        this.Push(new SoloResultsScreenV2(score));
                    else
                        this.Push(new SoloResultsScreen(score));
                    break;

                case ScorePresentType.Gameplay:
                    (game as OsuGame)?.PresentScore(score, presentType);
                    break;
            }
        }

        #endregion

        #region IHandlePresentBeatmap

        void IHandlePresentBeatmap.PresentBeatmap(WorkingBeatmap workingBeatmap, RulesetInfo ruleset)
        {
            unscopeBeatmapSet(restorePreviousSelection: false);
            cancelDebounceSelection();

            var beatmapInfo = workingBeatmap.BeatmapInfo;

            // Don't change the local ruleset if the user is on another ruleset and is showing converted beatmaps.
            // Eventually we probably want to check whether conversion is actually possible for the current ruleset.
            bool requiresRulesetSwitch = !beatmapInfo.Ruleset.Equals(Ruleset.Value)
                                         && (beatmapInfo.Ruleset.OnlineID > 0 || !showConvertedBeatmaps.Value);

            if (requiresRulesetSwitch)
            {
                Ruleset.Value = beatmapInfo.Ruleset;
                Beatmap.Value = workingBeatmap;

                Logger.Log($"Completing {nameof(IHandlePresentBeatmap.PresentBeatmap)} with beatmap {workingBeatmap} ruleset {beatmapInfo.Ruleset}");
            }
            else
            {
                Beatmap.Value = workingBeatmap;

                Logger.Log($"Completing {nameof(IHandlePresentBeatmap.PresentBeatmap)} with beatmap {workingBeatmap} (maintaining ruleset)");
            }
        }

        #endregion

        #region Beatmap management

        [Resolved]
        private ManageCollectionsDialog? manageCollectionsDialog { get; set; }

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        public virtual IEnumerable<OsuMenuItem> GetForwardActions(BeatmapInfo beatmap)
        {
            yield return new OsuMenuItem(GlobalActionKeyBindingStrings.Select, MenuItemType.Highlighted, () => SelectAndRun(beatmap, OnStart))
            {
                Icon = FontAwesome.Solid.Check
            };

            yield return new OsuMenuItemSpacer();

            if (beatmap.OnlineID > 0)
            {
                yield return new OsuMenuItem(LocalisableString.Interpolate($@"{CommonStrings.Details}..."), MenuItemType.Standard, () => beatmapOverlay?.FetchAndShowBeatmap(beatmap.OnlineID));

                if (beatmap.GetOnlineURL(api, Ruleset.Value) is string url)
                    yield return new OsuMenuItem(CommonStrings.CopyLink, MenuItemType.Standard, () => (game as OsuGame)?.CopyToClipboard(url));
            }

            yield return new OsuMenuItemSpacer();

            foreach (var i in CreateCollectionMenuActions(beatmap))
                yield return i;
        }

        protected IEnumerable<OsuMenuItem> CreateCollectionMenuActions(BeatmapInfo beatmap)
        {
            var cachedCollections = carousel.GetCachedCollections();
            var collectionItems = new List<OsuMenuItem>(cachedCollections.Count + 1);
            for (int i = 0; i < cachedCollections.Count; i++)
                collectionItems.Add(new CollectionToggleMenuItem(cachedCollections[i], realm, beatmap));

            collectionItems.Add(new OsuMenuItem(LocalisableString.Interpolate($@"{CommonStrings.Manage}..."), MenuItemType.Standard, () => manageCollectionsDialog?.Show()));

            yield return new OsuMenuItem(CommonStrings.Collections) { Items = collectionItems };
        }

        public void ManageCollections() => collectionsDialog?.Show();

        public void Delete(BeatmapSetInfo beatmapSet) => dialogOverlay?.Push(new BeatmapDeleteDialog(beatmapSet));

        public void RestoreAllHidden(BeatmapSetInfo beatmapSet) => beatmaps.Restore(beatmapSet);

        private GroupedBeatmap? beforeScopedSelection;

        private readonly Bindable<BeatmapSetInfo?> scopedBeatmapSet = new Bindable<BeatmapSetInfo?>();
        public IBindable<BeatmapSetInfo?> ScopedBeatmapSet => scopedBeatmapSet;

        public void ScopeToBeatmapSet(BeatmapSetInfo beatmapSet)
        {
            beforeScopedSelection = carousel.CurrentGroupedBeatmap;

            scopedBeatmapSet.Value = beatmapSet;
        }

        public void UnscopeBeatmapSet() => unscopeBeatmapSet(restorePreviousSelection: true);

        private void unscopeBeatmapSet(bool restorePreviousSelection)
        {
            if (scopedBeatmapSet.Value == null)
                return;

            if (beforeScopedSelection != null && restorePreviousSelection)
                queueBeatmapSelection(beforeScopedSelection, instant: true);

            scopedBeatmapSet.Value = null;
            beforeScopedSelection = null;
        }

        #endregion

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            cancelDebounceSelection();
            filterDebounce?.Cancel();
            onlineLookupCancellation?.Cancel();
            onlineLookupCancellation?.Dispose();
            onlineLookupCancellation = null;
            modSelectOverlayRegistration?.Dispose();
            beatmapInfoRealmSubscription?.Dispose();
            beatmapInfoRealmSubscription = null;
            beatmapSetRealmSubscription?.Dispose();
            beatmapSetRealmSubscription = null;
        }
    }
}
