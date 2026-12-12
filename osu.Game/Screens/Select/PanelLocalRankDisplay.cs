// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets;
using osu.Game.Scoring;
using osuTK;
using Realms;

namespace osu.Game.Screens.Select
{
    public partial class PanelLocalRankDisplay : CompositeDrawable
    {
        private static readonly string active_scores_filter = $"{nameof(ScoreInfo.DeletePending)} == false";

        // One shared live Realm subscription per RealmAccess across all carousel panels,
        // eliminating per-panel Realm queries and subscription churn during scrolling.
        private static readonly ConditionalWeakTable<RealmAccess, SharedRankTracker> trackers = new ConditionalWeakTable<RealmAccess, SharedRankTracker>();

        public static void ClearCache()
        {
            foreach (var (_, tracker) in trackers)
                tracker.Clear();
        }

        private BeatmapInfo? beatmap;

        public BeatmapInfo? Beatmap
        {
            get => beatmap;
            set
            {
                if (ReferenceEquals(beatmap, value) || beatmap?.Equals(value) == true)
                    return;

                beatmap = value;

                if (IsLoaded)
                    updateRankDisplay();
            }
        }

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        private readonly IBindable<APIUser> localUser = new Bindable<APIUser>();

        private SharedRankTracker? tracker;
        private bool subscribed;

        private readonly UpdateableRank updateable;

        public bool HasRank => updateable.Rank != null;

        public PanelLocalRankDisplay(BeatmapInfo? beatmap = null)
        {
            AutoSizeAxes = Axes.Both;

            InternalChild = updateable = new UpdateableRank(animate: false)
            {
                Size = new Vector2(40, 20),
                Alpha = 0,
            };

            Beatmap = beatmap;
        }

        [BackgroundDependencyLoader]
        private void load(IAPIProvider api)
        {
            localUser.BindTo(api.LocalUser);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            tracker = trackers.GetValue(realm, static r => new SharedRankTracker(r));
            tracker.Subscribe(localUser.Value.Id, onSharedRanksUpdated);
            subscribed = true;

            ruleset.BindValueChanged(_ => updateRankDisplay());
            localUser.BindValueChanged(u =>
            {
                tracker?.SetUserId(u.NewValue.Id);
                updateRankDisplay();
            }, true);
        }

        private void onSharedRanksUpdated() => updateRankDisplay();

        private void updateRankDisplay()
        {
            if (beatmap == null || tracker == null)
            {
                setRank(null);
                return;
            }

            string rulesetShortName = ruleset.Value?.ShortName ?? string.Empty;
            setRank(tracker.TryGetRank(beatmap.Hash, rulesetShortName, out var rank) ? rank : null);
        }

        private void setRank(ScoreRank? rank)
        {
            if (updateable.Rank != rank)
                updateable.Rank = rank;

            float targetAlpha = rank != null ? 1 : 0;
            if (updateable.Alpha != targetAlpha)
                updateable.Alpha = targetAlpha;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (subscribed && tracker != null)
            {
                tracker.Unsubscribe(onSharedRanksUpdated);
                subscribed = false;
            }
        }

        private sealed class SharedRankTracker
        {
            private readonly RealmAccess realm;
            private readonly Dictionary<(string beatmapHash, string ruleset), (ScoreRank rank, long totalScore, long utcTicks)> bestScores =
                new Dictionary<(string, string), (ScoreRank, long, long)>();

            private IDisposable? subscription;
            private int subscriberCount;
            private int currentUserId = int.MinValue;
            private bool initialized;
            private bool skipNextInitialNotification;

            private event Action? ranksUpdated;

            public SharedRankTracker(RealmAccess realm)
            {
                this.realm = realm;
            }

            public void Subscribe(int userId, Action handler)
            {
                ranksUpdated += handler;
                subscriberCount++;

                if (subscription == null)
                {
                    currentUserId = userId;
                    refreshFromRealm();
                    skipNextInitialNotification = initialized;
                    subscription = realm.RegisterForNotifications(
                        r => r.All<ScoreInfo>().Filter(active_scores_filter),
                        onScoresChanged);
                }
                else if (currentUserId != userId || !initialized)
                {
                    currentUserId = userId;
                    refreshFromRealm();
                }
            }

            public void SetUserId(int userId)
            {
                if (currentUserId == userId && initialized)
                    return;

                currentUserId = userId;
                refreshFromRealm();
                ranksUpdated?.Invoke();
            }

            public void Unsubscribe(Action handler)
            {
                ranksUpdated -= handler;
                subscriberCount = Math.Max(0, subscriberCount - 1);

                if (subscriberCount == 0)
                {
                    subscription?.Dispose();
                    subscription = null;
                    initialized = false;
                }
            }

            public void Clear()
            {
                bestScores.Clear();
                initialized = false;
            }

            public bool TryGetRank(string beatmapHash, string rulesetShortName, out ScoreRank rank)
            {
                if (bestScores.TryGetValue((beatmapHash, rulesetShortName), out var entry))
                {
                    rank = entry.rank;
                    return true;
                }

                rank = default;
                return false;
            }

            private void refreshFromRealm()
            {
                try
                {
                    realm.Run(r => rebuildBestScores(r.All<ScoreInfo>().Filter(active_scores_filter)));
                }
                catch (ObjectDisposedException)
                {
                    bestScores.Clear();
                    initialized = false;
                }
            }

            private void onScoresChanged(IRealmCollection<ScoreInfo> sender, ChangeSet? changes)
            {
                if (changes == null && skipNextInitialNotification && sender is not RealmResetEmptySet<ScoreInfo>)
                {
                    skipNextInitialNotification = false;
                    return;
                }

                skipNextInitialNotification = false;

                // This subscription may fire from changes to linked beatmaps, which we don't care about.
                // Scores are immutable post-insertion, so modifications without collection changes can be skipped once initialized.
                if (initialized && changes != null)
                {
                    if (changes.DeletedIndices.Length == 0)
                    {
                        if (changes.InsertedIndices.Length == 0)
                            return;

                        // Fast incremental O(Δ) path on score insertion (e.g. finishing a play or importing replays)
                        // instead of rescanning the entire ScoreInfo table on the update thread.
                        bool anyChanged = false;
                        int localUserId = currentUserId;
                        int[] inserted = changes.InsertedIndices;

                        for (int i = 0; i < inserted.Length; i++)
                        {
                            int idx = inserted[i];
                            if ((uint)idx < (uint)sender.Count && tryUpdateBestScore(sender[idx], localUserId))
                                anyChanged = true;
                        }

                        if (anyChanged)
                            ranksUpdated?.Invoke();

                        return;
                    }
                }

                rebuildBestScores(sender);
                ranksUpdated?.Invoke();
            }

            private bool tryUpdateBestScore(ScoreInfo s, int localUserId)
            {
                if (s.UserID != localUserId && s.UserID > 1)
                    return false;

                string? hash = s.BeatmapHash;
                string? rulesetShortName = s.Ruleset?.ShortName;
                if (string.IsNullOrEmpty(hash) || string.IsNullOrEmpty(rulesetShortName))
                    return false;

                var key = (hash, rulesetShortName);
                long totalScore = s.TotalScore;
                long ticks = s.Date.UtcTicks;

                if (!bestScores.TryGetValue(key, out var existing)
                    || totalScore > existing.totalScore
                    || (totalScore == existing.totalScore && ticks < existing.utcTicks))
                {
                    bestScores[key] = (s.Rank, totalScore, ticks);
                    return true;
                }

                return false;
            }

            private void rebuildBestScores(IEnumerable<ScoreInfo> scores)
            {
                bestScores.Clear();
                int localUserId = currentUserId;

                foreach (var s in scores)
                    tryUpdateBestScore(s, localUserId);

                initialized = true;
            }
        }
    }
}
