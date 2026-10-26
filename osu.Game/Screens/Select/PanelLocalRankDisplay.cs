// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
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
        private static readonly string query_filter =
            $"{nameof(ScoreInfo.BeatmapHash)} == $0"
            + $" AND {nameof(ScoreInfo.Ruleset)}.{nameof(RulesetInfo.ShortName)} == $1"
            + $" AND {nameof(ScoreInfo.DeletePending)} == false";

        // Fast in-memory cache of local top ranks across carousel panels to eliminate pop-in and redundant queries
        private static readonly Dictionary<(string hash, string ruleset), ScoreRank?> rank_cache = new Dictionary<(string, string), ScoreRank?>();

        public static void ClearCache() => rank_cache.Clear();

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
                    updateSubscription();
            }
        }

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private BeatmapCarousel? carousel { get; set; }

        private readonly IBindable<APIUser> localUser = new Bindable<APIUser>();

        private IDisposable? scoreSubscription;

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

            ruleset.BindValueChanged(_ => updateSubscription());
            localUser.BindValueChanged(_ =>
            {
                rank_cache.Clear();
                updateSubscription();
            }, true);
        }

        protected override void Update()
        {
            base.Update();

            if (scoreSubscription == null && beatmap != null && carousel?.IsScrollingFast != true)
                updateSubscription();
        }

        private void updateSubscription()
        {
            scoreSubscription?.Dispose();
            scoreSubscription = null;

            if (beatmap == null)
            {
                setRank(null);
                return;
            }

            string rulesetShortName = ruleset.Value?.ShortName ?? string.Empty;

            // Fast-path: immediately display cached rank to eliminate visual pop-in and prevent destroying UpdateableRank's inner drawable
            if (rank_cache.TryGetValue((beatmap.Hash, rulesetShortName), out var cachedRank))
                setRank(cachedRank);
            else
                setRank(null);

            if (carousel?.IsScrollingFast == true)
                return;

            scoreSubscription = realm.RegisterForNotifications(r =>
                r.All<ScoreInfo>().Filter(query_filter, beatmap.Hash, rulesetShortName), localScoresChanged);
        }

        private void localScoresChanged(IRealmCollection<ScoreInfo> sender, ChangeSet? changes)
        {
            // This subscription may fire from changes to linked beatmaps, which we don't care about.
            // It's currently not possible for a score to be modified after insertion, so we can safely ignore callbacks with only modifications.
            if (changes?.HasCollectionChanges() == false)
                return;

            ScoreInfo? topScore = null;
            long maxTotalScore = -1;
            long minTicks = long.MaxValue;
            int localUserId = localUser.Value.Id;

            foreach (var s in sender)
            {
                if (s.UserID == localUserId || s.UserID <= 1)
                {
                    long totalScore = s.TotalScore;
                    long ticks = s.Date.UtcTicks;

                    if (topScore == null
                        || totalScore > maxTotalScore
                        || (totalScore == maxTotalScore && ticks < minTicks))
                    {
                        topScore = s;
                        maxTotalScore = totalScore;
                        minTicks = ticks;
                    }
                }
            }

            setRank(topScore?.Rank);
        }

        private void setRank(ScoreRank? rank)
        {
            if (beatmap != null)
            {
                string rulesetShortName = ruleset.Value?.ShortName ?? string.Empty;
                rank_cache[(beatmap.Hash, rulesetShortName)] = rank;
            }

            if (updateable.Rank != rank)
                updateable.Rank = rank;

            float targetAlpha = rank != null ? 1 : 0;
            if (updateable.Alpha != targetAlpha)
                updateable.Alpha = targetAlpha;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            scoreSubscription?.Dispose();
        }
    }
}
