// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Development;
using osu.Framework.Graphics;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Screens.Play.Leaderboards;
using Realms;

namespace osu.Game.Online.Leaderboards
{
    public partial class LeaderboardManager : Component
    {
        /// <summary>
        /// The latest leaderboard scores fetched by the criteria in <see cref="CurrentCriteria"/>.
        /// </summary>
        public IBindable<LeaderboardScores?> Scores => scores;

        private readonly Bindable<LeaderboardScores?> scores = new Bindable<LeaderboardScores?>();

        public LeaderboardCriteria? CurrentCriteria { get; private set; }

        private IDisposable? localScoreSubscription;
        private (Guid beatmapId, string beatmapHash, string rulesetShortName)? activeLocalKey;
        private ScoreInfo[]? cachedLocalRawScores;
        private GetScoresRequest? inFlightOnlineRequest;
        private readonly HashSet<string> selectedModsScratch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private RulesetStore rulesets { get; set; } = null!;

        private static readonly Mod[] nomod_request_mods = [new ModNoMod()];

        private const string local_scores_filter = $"{nameof(ScoreInfo.BeatmapInfo)}.{nameof(BeatmapInfo.ID)} == $0"
                                                  + $" AND {nameof(ScoreInfo.BeatmapInfo)}.{nameof(BeatmapInfo.Hash)} == {nameof(ScoreInfo.BeatmapHash)}"
                                                  + $" AND {nameof(ScoreInfo.Ruleset)}.{nameof(RulesetInfo.ShortName)} == $1"
                                                  + $" AND {nameof(ScoreInfo.DeletePending)} == false";

        /// <summary>
        /// Fetch leaderboard content with the new criteria specified in the background.
        /// On completion, <see cref="Scores"/> will be updated with the results from this call (unless a more recent call with a different criteria has completed).
        /// </summary>
        public void FetchWithCriteria(LeaderboardCriteria newCriteria, bool forceRefresh = false)
        {
            if (!ThreadSafety.IsUpdateThread)
                throw new InvalidOperationException(@$"{nameof(FetchWithCriteria)} must be called from the update thread.");

            if (!forceRefresh && CurrentCriteria?.Equals(newCriteria) == true && scores.Value?.FailState == null)
                return;

            CurrentCriteria = newCriteria;
            inFlightOnlineRequest?.Cancel();
            scores.Value = null;

            if (newCriteria.Beatmap == null || newCriteria.Ruleset == null)
            {
                resetLocalSubscription();
                scores.Value = LeaderboardScores.Failure(LeaderboardFailState.NoneSelected);
                return;
            }

            switch (newCriteria.Scope)
            {
                case BeatmapLeaderboardScope.Local:
                {
                    var localKey = (newCriteria.Beatmap.ID, newCriteria.Beatmap.Hash, newCriteria.Ruleset.ShortName);

                    if (!forceRefresh && localScoreSubscription != null && activeLocalKey == localKey && cachedLocalRawScores != null)
                    {
                        publishLocalScores(cachedLocalRawScores, newCriteria);
                        return;
                    }

                    resetLocalSubscription();
                    activeLocalKey = localKey;
                    localScoreSubscription = realm.RegisterForNotifications(r =>
                        r.All<ScoreInfo>().Filter(local_scores_filter, newCriteria.Beatmap.ID, newCriteria.Ruleset.ShortName), localScoresChanged);
                    return;
                }

                default:
                {
                    resetLocalSubscription();
                    if (newCriteria.Sorting != LeaderboardSortMode.Score)
                        throw new NotSupportedException($@"Requesting online scores with a {nameof(LeaderboardSortMode)} other than {nameof(LeaderboardSortMode.Score)} is not supported");

                    if (!api.IsLoggedIn)
                    {
                        scores.Value = LeaderboardScores.Failure(LeaderboardFailState.NotLoggedIn);
                        return;
                    }

                    if (!newCriteria.Ruleset.IsLegacyRuleset())
                    {
                        scores.Value = LeaderboardScores.Failure(LeaderboardFailState.RulesetUnavailable);
                        return;
                    }

                    if (newCriteria.Beatmap.OnlineID <= 0 || newCriteria.Beatmap.Status <= BeatmapOnlineStatus.Pending)
                    {
                        scores.Value = LeaderboardScores.Failure(LeaderboardFailState.BeatmapUnavailable);
                        return;
                    }

                    if ((newCriteria.Scope.RequiresSupporter(newCriteria.ExactMods != null)) && !api.LocalUser.Value.IsSupporter)
                    {
                        scores.Value = LeaderboardScores.Failure(LeaderboardFailState.NotSupporter);
                        return;
                    }

                    if (newCriteria.Scope == BeatmapLeaderboardScope.Team && api.LocalUser.Value.Team == null)
                    {
                        scores.Value = LeaderboardScores.Failure(LeaderboardFailState.NoTeam);
                        return;
                    }

                    IReadOnlyList<Mod>? requestMods = null;

                    if (newCriteria.ExactMods != null)
                    {
                        requestMods = newCriteria.ExactMods.Length == 0
                            // add nomod for the request
                            ? nomod_request_mods
                            : newCriteria.ExactMods;
                    }

                    var newRequest = new GetScoresRequest(newCriteria.Beatmap, newCriteria.Ruleset, newCriteria.Scope, requestMods);
                    newRequest.Success += response =>
                    {
                        if (inFlightOnlineRequest != null && !newRequest.Equals(inFlightOnlineRequest))
                            return;

                        var convertedScores = new ScoreInfo[response.Scores.Count];
                        for (int i = 0; i < response.Scores.Count; i++)
                            convertedScores[i] = response.Scores[i].ToScoreInfo(rulesets, newCriteria.Beatmap);

                        Array.Sort(convertedScores, ScoreInfoExtensions.TotalScoreComparer);

                        for (int i = 0; i < convertedScores.Length; i++)
                            convertedScores[i].Position = i + 1;

                        var result = LeaderboardScores.Success
                        (
                            convertedScores,
                            scoresRequested: newRequest.ScoresRequested,
                            totalScores: response.ScoresCount,
                            response.UserScore?.CreateScoreInfo(rulesets, newCriteria.Beatmap)
                        );
                        inFlightOnlineRequest = null;
                        scores.Value = result;
                    };
                    newRequest.Failure += ex =>
                    {
                        Logger.Log($@"Failed to fetch leaderboards when displaying results: {ex}", LoggingTarget.Network);
                        if (ex is not OperationCanceledException)
                            scores.Value = LeaderboardScores.Failure(LeaderboardFailState.NetworkFailure);
                    };

                    api.Queue(inFlightOnlineRequest = newRequest);
                    break;
                }
            }
        }

        private void resetLocalSubscription()
        {
            localScoreSubscription?.Dispose();
            localScoreSubscription = null;
            activeLocalKey = null;
            cachedLocalRawScores = null;
        }

        private void localScoresChanged(IRealmCollection<ScoreInfo> sender, ChangeSet? changes)
        {
            Debug.Assert(CurrentCriteria != null);

            // This subscription may fire from changes to linked beatmaps, which we don't care about.
            // It's currently not possible for a score to be modified after insertion, so we can safely ignore callbacks with only modifications.
            if (changes?.HasCollectionChanges() == false)
                return;

            int count = sender.Count;
            if (count == 0)
            {
                cachedLocalRawScores = Array.Empty<ScoreInfo>();
                scores.Value = LeaderboardScores.Success(Array.Empty<ScoreInfo>(), scoresRequested: 0, totalScores: 0, null);
                return;
            }

            var raw = new ScoreInfo[count];
            RealmObjectExtensions.DetachContext? detachContext = count > 1 ? new RealmObjectExtensions.DetachContext() : null;
            BeatmapInfo? criteriaBeatmap = CurrentCriteria.Beatmap is { IsManaged: false } detachedCriteria ? detachedCriteria : null;
            BeatmapInfo? sharedBeatmap = null;

            for (int i = 0; i < count; i++)
            {
                var score = sender[i];

                if (sharedBeatmap == null)
                {
                    // Reuse the already-detached criteria beatmap (matching what online leaderboards do)
                    // when its hash matches the score's BeatmapHash, avoiding re-detaching the entire BeatmapSet + Files + UserTags.
                    if (criteriaBeatmap != null && string.Equals(criteriaBeatmap.Hash, score.BeatmapHash, StringComparison.Ordinal))
                        sharedBeatmap = criteriaBeatmap;
                    else
                        sharedBeatmap = score.BeatmapInfo?.Detach();
                }

                raw[i] = score.Detach(sharedBeatmap, detachContext);
            }

            cachedLocalRawScores = raw;
            publishLocalScores(raw, CurrentCriteria);
        }

        private void publishLocalScores(ScoreInfo[] rawScores, LeaderboardCriteria criteria)
        {
            if (rawScores.Length == 0)
            {
                scores.Value = LeaderboardScores.Success(Array.Empty<ScoreInfo>(), scoresRequested: 0, totalScores: 0, null);
                return;
            }

            var exactMods = criteria.ExactMods;
            var filteredScores = new List<ScoreInfo>(rawScores.Length);

            if (exactMods == null)
            {
                filteredScores.AddRange(rawScores);
            }
            else if (exactMods.Length == 0)
            {
                // we need to filter out all scores that have any mods to get all local nomod scores
                for (int i = 0; i < rawScores.Length; i++)
                {
                    var s = rawScores[i];
                    string modsJson = s.ModsJson;
                    if (string.IsNullOrEmpty(modsJson) || modsJson == @"[]" || s.APIMods.Length == 0)
                        filteredScores.Add(s);
                }
            }
            else
            {
                // otherwise find all the scores that have all of the currently selected mods (similar to how web applies mod filters)
                selectedModsScratch.Clear();
                for (int i = 0; i < exactMods.Length; i++)
                    selectedModsScratch.Add(exactMods[i].Acronym);

                int requiredModCount = selectedModsScratch.Count;

                for (int i = 0; i < rawScores.Length; i++)
                {
                    var s = rawScores[i];
                    string modsJson = s.ModsJson;
                    if (string.IsNullOrEmpty(modsJson) || modsJson == @"[]")
                        continue;

                    var scoreMods = s.APIMods;

                    if (scoreMods.Length != requiredModCount)
                        continue;

                    bool allMatch = true;

                    for (int m = 0; m < scoreMods.Length; m++)
                    {
                        if (!selectedModsScratch.Contains(scoreMods[m].Acronym))
                        {
                            allMatch = false;
                            break;
                        }
                    }

                    if (allMatch)
                        filteredScores.Add(s);
                }
            }

            if (filteredScores.Count > 1)
                filteredScores.SortByCriteria(criteria.Sorting);

            scores.Value = LeaderboardScores.Success(filteredScores, scoresRequested: filteredScores.Count, totalScores: filteredScores.Count, null);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            resetLocalSubscription();
        }
    }

    public record LeaderboardCriteria(
        BeatmapInfo? Beatmap,
        RulesetInfo? Ruleset,
        BeatmapLeaderboardScope Scope,
        Mod[]? ExactMods,
        LeaderboardSortMode Sorting = LeaderboardSortMode.Score
    );

    public record LeaderboardScores
    {
        /// <summary>
        /// The collection of all scores received through the leaderboard lookup.
        /// </summary>
        public ICollection<ScoreInfo> TopScores { get; }

        /// <summary>
        /// The number of scores which was requested.
        /// Used to determine whether the returned leaderboard can be judged to be a partial or full leaderboard
        /// (i.e. whether <see cref="TopScores"/> contains all scores that it could ever contain).
        /// </summary>
        public int ScoresRequested { get; }

        /// <summary>
        /// The number of all scores that exist on the leaderboard.
        /// </summary>
        public int TotalScores { get; }

        public bool IsPartial => ScoresRequested < TotalScores;

        /// <summary>
        /// The local user's best score.
        /// </summary>
        public ScoreInfo? UserScore { get; }

        /// <summary>
        /// The failure state that occurred when attempting to retrieve the leaderboard.
        /// </summary>
        public LeaderboardFailState? FailState { get; }

        public IEnumerable<ScoreInfo> AllScores
        {
            get
            {
                foreach (var score in TopScores)
                    yield return score;

                if (UserScore != null)
                {
                    bool found = false;
                    foreach (var topScore in TopScores)
                    {
                        if (topScore.Equals(UserScore) || topScore.MatchesOnlineID(UserScore))
                        {
                            found = true;
                            break;
                        }
                    }

                    if (!found)
                        yield return UserScore;
                }
            }
        }

        private LeaderboardScores(ICollection<ScoreInfo> topScores, int scoresRequested, int totalScores, ScoreInfo? userScore, LeaderboardFailState? failState)
        {
            TopScores = topScores;
            ScoresRequested = scoresRequested;
            TotalScores = totalScores;
            UserScore = userScore;
            FailState = failState;
        }

        public static LeaderboardScores Success(ICollection<ScoreInfo> topScores, int scoresRequested, int totalScores, ScoreInfo? userScore)
            => new LeaderboardScores(topScores, scoresRequested, totalScores, userScore, null);

        public static LeaderboardScores Failure(LeaderboardFailState failState)
            => new LeaderboardScores([], scoresRequested: 0, totalScores: 0, null, failState);
    }

    public enum LeaderboardFailState
    {
        NetworkFailure = -1,
        BeatmapUnavailable = -2,
        RulesetUnavailable = -3,
        NoneSelected = -4,
        NotLoggedIn = -5,
        NotSupporter = -6,
        NoTeam = -7
    }
}
