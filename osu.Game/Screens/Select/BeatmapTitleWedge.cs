// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Localisation;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Screens.Select
{
    public partial class BeatmapTitleWedge : VisibilityContainer
    {
        private const float corner_radius = 10;

        private static readonly string[] cached_bpm_strings = initBpmStrings();

        private static string[] initBpmStrings()
        {
            var strings = new string[401];
            for (int i = 0; i < strings.Length; i++)
                strings[i] = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return strings;
        }

        private static string formatBpm(int bpm) =>
            (uint)bpm < (uint)cached_bpm_strings.Length
                ? cached_bpm_strings[bpm]
                : bpm.ToString(System.Globalization.CultureInfo.InvariantCulture);

        [Resolved]
        private IBindable<WorkingBeatmap> working { get; set; } = null!;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        [Resolved]
        private IBindable<SongSelect.BeatmapSetLookupResult?> onlineLookupResult { get; set; } = null!;

        public float TopPadding { get; init; }

        protected override bool StartHidden => true;

        private ModSettingChangeTracker? settingChangeTracker;

        private BeatmapSetOnlineStatusPill statusPill = null!;
        private OsuHoverContainer titleLink = null!;
        private MarqueeContainer titleLabel = null!;
        private OsuHoverContainer artistLink = null!;
        private MarqueeContainer artistLabel = null!;

        internal string DisplayedTitle { get; private set; } = string.Empty;
        internal string DisplayedArtist { get; private set; } = string.Empty;

        private StatisticPlayCount playCount = null!;
        private FavouriteButton favouriteButton = null!;
        private Statistic lengthStatistic = null!;
        private Statistic bpmStatistic = null!;

        [Resolved]
        private ISongSelect? songSelect { get; set; }

        [Resolved]
        private LocalisationManager localisation { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        private FillFlowContainer statisticsFlow = null!;

        public BeatmapTitleWedge()
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Masking = true;
            CornerRadius = corner_radius;

            InternalChildren = new Drawable[]
            {
                new WedgeBackground(),
                new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Padding = new MarginPadding
                    {
                        Top = SongSelect.WEDGE_CONTENT_MARGIN + TopPadding,
                        Left = SongSelect.WEDGE_CONTENT_MARGIN
                    },
                    Spacing = new Vector2(0f, 4f),
                    Children = new Drawable[]
                    {
                        new ShearAligningWrapper(statusPill = new BeatmapSetOnlineStatusPill
                        {
                            Shear = -OsuGame.SHEAR,
                            ShowUnknownStatus = true,
                            TextSize = OsuFont.Style.Caption1.Size,
                            TextPadding = new MarginPadding { Horizontal = 6, Vertical = 1 },
                        }),
                        new ShearAligningWrapper(new Container
                        {
                            Shear = -OsuGame.SHEAR,
                            RelativeSizeAxes = Axes.X,
                            Height = OsuFont.Style.Title.Size,
                            Margin = new MarginPadding { Bottom = -4f },
                            Child = titleLink = new OsuHoverContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Action = searchTitle,
                                Child = titleLabel = new MarqueeContainer
                                {
                                    OverflowSpacing = 50,
                                    CreateContent = () => new OsuSpriteText
                                    {
                                        Shadow = true,
                                        Font = OsuFont.Style.Title,
                                    },
                                }
                            }
                        }),
                        new ShearAligningWrapper(new Container
                        {
                            Shear = -OsuGame.SHEAR,
                            RelativeSizeAxes = Axes.X,
                            Height = OsuFont.Style.Heading2.Size,
                            Margin = new MarginPadding { Left = 1f },
                            Child = artistLink = new OsuHoverContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Action = searchArtist,
                                Child = artistLabel = new MarqueeContainer
                                {
                                    OverflowSpacing = 50,
                                    CreateContent = () => new OsuSpriteText
                                    {
                                        Shadow = true,
                                        Font = OsuFont.Style.Heading2,
                                    },
                                }
                            }
                        }),
                        new ShearAligningWrapper(statisticsFlow = new FillFlowContainer
                        {
                            Shear = -OsuGame.SHEAR,
                            AutoSizeAxes = Axes.X,
                            Height = 30,
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(2f, 0f),
                            Children = new Drawable[]
                            {
                                playCount = new StatisticPlayCount(background: true, leftPadding: SongSelect.WEDGE_CONTENT_MARGIN, minSize: 50f)
                                {
                                    Margin = new MarginPadding { Left = -SongSelect.WEDGE_CONTENT_MARGIN },
                                },
                                favouriteButton = new FavouriteButton(),
                                lengthStatistic = new Statistic(OsuIcon.Clock),
                                bpmStatistic = new Statistic(OsuIcon.Metronome)
                                {
                                    Margin = new MarginPadding { Left = 5f },
                                },
                            },
                        }),
                        new ShearAligningWrapper(new Container
                        {
                            Shear = -OsuGame.SHEAR,
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Margin = new MarginPadding { Left = -SongSelect.WEDGE_CONTENT_MARGIN },
                            Padding = new MarginPadding { Right = -SongSelect.WEDGE_CONTENT_MARGIN },
                            Child = new DifficultyDisplay(),
                        }),
                    },
                }
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            working.BindValueChanged(_ => updateDisplay());
            onlineLookupResult.BindValueChanged(_ => updateOnlineDisplay());

            mods.BindValueChanged(m =>
            {
                settingChangeTracker?.Dispose();

                updateLengthAndBpmStatistics();

                if (m.NewValue.Count > 0)
                {
                    settingChangeTracker = new ModSettingChangeTracker(m.NewValue);
                    settingChangeTracker.SettingChanged += onModSettingChanged;
                }
            });

            updateDisplay();

            statisticsFlow.AutoSizeDuration = 100;
            statisticsFlow.AutoSizeEasing = Easing.OutQuint;
        }

        private void onModSettingChanged(Mod _) => updateLengthAndBpmStatistics();

        private void searchTitle()
        {
            var metadata = working.Value.Metadata;
            bool preferOriginal = localisation.CurrentParameters.Value.PreferOriginalScript;
            string search = preferOriginal && !string.IsNullOrEmpty(metadata.TitleUnicode) ? metadata.TitleUnicode : metadata.Title;
            songSelect?.AddToSearch(search);
        }

        private void searchArtist()
        {
            var metadata = working.Value.Metadata;
            bool preferOriginal = localisation.CurrentParameters.Value.PreferOriginalScript;
            string search = preferOriginal && !string.IsNullOrEmpty(metadata.ArtistUnicode) ? metadata.ArtistUnicode : metadata.Artist;
            songSelect?.AddToSearch(search);
        }

        protected override void PopIn()
        {
            this.MoveToX(0, SongSelect.ENTER_DURATION, Easing.OutQuint)
                .FadeIn(SongSelect.ENTER_DURATION / 3, Easing.In);
        }

        protected override void PopOut()
        {
            this.MoveToX(-150, SongSelect.ENTER_DURATION, Easing.OutQuint)
                .FadeOut(SongSelect.ENTER_DURATION / 3, Easing.In);
        }

        private void updateDisplay()
        {
            var metadata = working.Value.Metadata;
            var beatmapInfo = working.Value.BeatmapInfo;

            statusPill.Status = beatmapInfo.Status;

            var romanised = metadata.GetRomanisedStrings();

            string titleString = metadata.Title;
            if (DisplayedTitle != titleString)
            {
                titleLabel.SetText(romanised.Title);
                DisplayedTitle = titleString;
            }

            string artistString = metadata.Artist;
            if (DisplayedArtist != artistString)
            {
                artistLabel.SetText(romanised.Artist);
                DisplayedArtist = artistString;
            }

            updateLengthAndBpmStatistics();
            updateOnlineDisplay();
        }

        private ScheduledDelegate? lengthBpmScheduledDelegate;
        private CancellationTokenSource? lengthBpmCancellationSource;

        private void applyLengthAndBpmStatistics(IBeatmap beatmap, BeatmapInfo beatmapInfo)
        {
            double rate = mods.Value.Count == 0 ? 1.0 : ModUtils.CalculateRateWithMods(mods.Value);

            int bpmMax = rate == 1.0 ? FormatUtils.RoundBPM(beatmap.ControlPointInfo.BPMMaximum) : FormatUtils.RoundBPM(beatmap.ControlPointInfo.BPMMaximum, rate);
            int bpmMin = rate == 1.0 ? FormatUtils.RoundBPM(beatmap.ControlPointInfo.BPMMinimum) : FormatUtils.RoundBPM(beatmap.ControlPointInfo.BPMMinimum, rate);

            double drainLength = rate == 1.0 ? Math.Round(beatmap.CalculateDrainLength()) : Math.Round(beatmap.CalculateDrainLength() / rate);
            double hitLength = rate == 1.0 ? Math.Round(beatmapInfo.Length) : Math.Round(beatmapInfo.Length / rate);

            lengthStatistic.Text = hitLength.ToFormattedDuration();
            lengthStatistic.TooltipText = BeatmapsetsStrings.ShowStatsTotalLength(drainLength.ToFormattedDuration());

            if (bpmMin == bpmMax)
            {
                bpmStatistic.Text = formatBpm(bpmMin);
            }
            else
            {
                int mostCommonBPM = rate == 1.0
                    ? FormatUtils.RoundBPM(60000 / beatmap.GetMostCommonBeatLength())
                    : FormatUtils.RoundBPM(60000 / beatmap.GetMostCommonBeatLength(), rate);

                bpmStatistic.Text = LocalisableString.Interpolate($"{bpmMin}-{bpmMax} ({SongSelectStrings.MostlyBPM(mostCommonBPM)})");
            }

            double onlineOffset = beatmapInfo.BeatmapSet?.OnlineOffset ?? 0;

            bpmStatistic.TooltipText = onlineOffset != 0
                ? LocalisableString.Interpolate($@"{BeatmapsetsStrings.ShowStatsBpm} ({BeatmapsetsStrings.ShowStatsOffset(onlineOffset.ToString(@"N0", CultureInfo.CurrentCulture))})")
                : BeatmapsetsStrings.ShowStatsBpm;
        }

        private void updateLengthAndBpmStatistics()
        {
            lengthBpmScheduledDelegate?.Cancel();
            lengthBpmScheduledDelegate = null;
            lengthBpmCancellationSource?.Cancel();
            lengthBpmCancellationSource?.Dispose();
            lengthBpmCancellationSource = null;

            var targetWorking = working.Value;

            if (targetWorking.BeatmapLoaded)
            {
                var loadedBeatmap = targetWorking.Beatmap;
                if (loadedBeatmap != null)
                {
                    applyLengthAndBpmStatistics(loadedBeatmap, targetWorking.BeatmapInfo);
                    return;
                }
            }

            // Show known length from BeatmapInfo immediately and debounce full .osu decoding during rapid scrolling.
            var beatmapInfo = targetWorking.BeatmapInfo;
            double rate = mods.Value.Count == 0 ? 1.0 : ModUtils.CalculateRateWithMods(mods.Value);
            double hitLength = rate == 1.0 ? Math.Round(beatmapInfo.Length) : Math.Round(beatmapInfo.Length / rate);
            lengthStatistic.Text = hitLength.ToFormattedDuration();

            lengthBpmScheduledDelegate = Scheduler.AddDelayed(() =>
            {
                if (!ReferenceEquals(working.Value, targetWorking))
                    return;

                lengthBpmCancellationSource = new CancellationTokenSource();
                var token = lengthBpmCancellationSource.Token;

                targetWorking.GetBeatmapAsync().ContinueWith(t =>
                {
                    if (token.IsCancellationRequested)
                        return;

                    var beatmap = t.GetResultSafely();

                    Schedule(() =>
                    {
                        if (token.IsCancellationRequested || !ReferenceEquals(working.Value, targetWorking))
                            return;

                        applyLengthAndBpmStatistics(beatmap, beatmapInfo);
                    });
                }, CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            }, 50);
        }

        private ScheduledDelegate? onlineDisplayScheduledDelegate;
        private CancellationTokenSource? onlineDisplayCancellationSource;

        private void updateOnlineDisplay()
        {
            onlineDisplayScheduledDelegate?.Cancel();
            onlineDisplayScheduledDelegate = null;
            onlineDisplayCancellationSource?.Cancel();
            onlineDisplayCancellationSource?.Dispose();
            onlineDisplayCancellationSource = null;

            if (onlineLookupResult.Value?.Status != SongSelect.BeatmapSetLookupStatus.Completed)
            {
                playCount.Value = null;
                favouriteButton.SetLoading();
            }
            else
            {
                APIBeatmap? onlineBeatmap = null;
                if (onlineLookupResult.Value.Result?.Beatmaps is { } apiBeatmaps)
                {
                    int targetId = working.Value.BeatmapInfo.OnlineID;
                    for (int i = 0; i < apiBeatmaps.Length; i++)
                    {
                        if (apiBeatmaps[i].OnlineID == targetId)
                        {
                            onlineBeatmap = apiBeatmaps[i];
                            break;
                        }
                    }
                }

                playCount.Value = onlineBeatmap == null ? StatisticPlayCount.Data.Empty : new StatisticPlayCount.Data(onlineBeatmap.PlayCount, onlineBeatmap.UserPlayCount);
                favouriteButton.SetBeatmapSet(onlineLookupResult.Value.Result);

                // Local/unsubmitted beatmaps with no online result have no status updates to reconcile with Realm.
                if (onlineLookupResult.Value.Result == null)
                    return;

                var beatmapId = working.Value.BeatmapInfo.ID;

                // Debounce Realm status reconciliation so rapid beatmap scrolling skips intermediate DB tasks and CTS allocations.
                onlineDisplayScheduledDelegate = Scheduler.AddDelayed(() =>
                {
                    if (working.Value.BeatmapInfo.ID != beatmapId)
                        return;

                    onlineDisplayCancellationSource = new CancellationTokenSource();
                    var token = onlineDisplayCancellationSource.Token;

                    // the online fetch may have also updated the beatmap's status.
                    // this needs to be checked against the *local* beatmap model rather than the online one, because it's not known here whether the status change has occurred or not
                    // (think scenarios like the beatmap being locally modified).
                    // it also has to be handled explicitly like this because the working beatmap's `BeatmapInfo` will not receive these updates due to being detached
                    // (and because of https://github.com/ppy/osu/blob/4b73afd1957a9161e2956fc4191c8114d9958372/osu.Game/Screens/SelectV2/SongSelect.cs#L487-L488
                    // which prevents working beatmap refetches caused by changes to the realm model of perceived low importance).
                    realm.RunAsync(r =>
                    {
                        if (token.IsCancellationRequested)
                            return (BeatmapOnlineStatus?)null;

                        var refetchedBeatmap = r.Find<BeatmapInfo>(beatmapId);
                        return refetchedBeatmap?.Status;
                    }, token).ContinueWith(t =>
                    {
                        var status = t.GetResultSafely();

                        if (status != null)
                        {
                            Schedule(() =>
                            {
                                if (token.IsCancellationRequested)
                                    return;

                                statusPill.Status = status.Value;
                            });
                        }
                    }, token);
                }, 90);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            lengthBpmScheduledDelegate?.Cancel();
            lengthBpmScheduledDelegate = null;
            lengthBpmCancellationSource?.Cancel();
            lengthBpmCancellationSource?.Dispose();
            lengthBpmCancellationSource = null;
            onlineDisplayScheduledDelegate?.Cancel();
            onlineDisplayScheduledDelegate = null;
            onlineDisplayCancellationSource?.Dispose();
            onlineDisplayCancellationSource = null;
            base.Dispose(isDisposing);
        }
    }
}
