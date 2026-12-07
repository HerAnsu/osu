// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Models;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.Scoring;
using Realms;

namespace osu.Game.Scoring
{
    public static class ScoreInfoExtensions
    {
        /// <summary>
        /// A user-presentable display title representing this score.
        /// </summary>
        public static string GetDisplayTitle(this IScoreInfo scoreInfo) => $"{scoreInfo.User.Username} playing {scoreInfo.Beatmap?.GetDisplayTitle() ?? "unknown"}";

        /// <summary>
        /// Comparer for sorting scores by total score, then online ID, then date.
        /// </summary>
        public static readonly IComparer<ScoreInfo> TotalScoreComparer = new TotalScoreComparerImpl();

        private class TotalScoreComparerImpl : IComparer<ScoreInfo>
        {
            public int Compare(ScoreInfo? a, ScoreInfo? b)
            {
                if (ReferenceEquals(a, b)) return 0;
                if (a == null) return -1;
                if (b == null) return 1;

                int c = b.TotalScore.CompareTo(a.TotalScore);
                if (c != 0) return c;

                c = a.OnlineID.CompareTo(b.OnlineID);
                if (c != 0) return c;

                return a.Date.CompareTo(b.Date);
            }
        }

        /// <summary>
        /// Orders an array of <see cref="ScoreInfo"/>s by total score.
        /// </summary>
        /// <param name="scores">The array of <see cref="ScoreInfo"/>s to reorder.</param>
        /// <returns>The given <paramref name="scores"/> ordered by decreasing total score.</returns>
        public static IEnumerable<ScoreInfo> OrderByTotalScore(this IEnumerable<ScoreInfo> scores)
            => scores.OrderByDescending(s => s.TotalScore)
                     .ThenBy(s => s.OnlineID)
                     // Local scores may not have an online ID. Fall back to date in these cases.
                     .ThenBy(s => s.Date);

        /// <summary>
        /// Orders an array of <see cref="ScoreInfo"/>s by the selected <see cref="LeaderboardSortMode"/>.
        /// </summary>
        /// <param name="scores">The array of <see cref="ScoreInfo"/>s to reorder.</param>
        /// <param name="leaderboardSortMode">The attribute to sort the scores by.</param>
        /// <returns>The given <paramref name="scores"/> ordered by the selected mode.</returns>
        public static IEnumerable<ScoreInfo> OrderByCriteria(this IEnumerable<ScoreInfo> scores, LeaderboardSortMode leaderboardSortMode)
        {
            switch (leaderboardSortMode)
            {
                case LeaderboardSortMode.Score:
                    return scores.OrderByDescending(s => s.TotalScore);

                case LeaderboardSortMode.Accuracy:
                    return scores.OrderByDescending(s => s.Accuracy).ThenByDescending(s => s.TotalScore);

                case LeaderboardSortMode.MaxCombo:
                    return scores.OrderByDescending(s => s.MaxCombo).ThenByDescending(s => s.TotalScore);

                case LeaderboardSortMode.Misses:
                    return scores.OrderBy(s => s.Statistics.GetValueOrDefault(HitResult.Miss, 0)).ThenByDescending(s => s.TotalScore);

                case LeaderboardSortMode.Date:
                    return scores.OrderByDescending(s => s.Date);

                default:
                    throw new ArgumentOutOfRangeException(nameof(leaderboardSortMode), leaderboardSortMode, null);
            }
        }

        /// <summary>
        /// Sorts a list of <see cref="ScoreInfo"/>s in place by the selected <see cref="LeaderboardSortMode"/> without LINQ allocations.
        /// </summary>
        public static void SortByCriteria(this List<ScoreInfo> scores, LeaderboardSortMode leaderboardSortMode)
        {
            Comparison<ScoreInfo> comparison = leaderboardSortMode switch
            {
                LeaderboardSortMode.Score => static (a, b) => b.TotalScore.CompareTo(a.TotalScore),
                LeaderboardSortMode.Accuracy => static (a, b) =>
                {
                    int c = b.Accuracy.CompareTo(a.Accuracy);
                    return c != 0 ? c : b.TotalScore.CompareTo(a.TotalScore);
                },
                LeaderboardSortMode.MaxCombo => static (a, b) =>
                {
                    int c = b.MaxCombo.CompareTo(a.MaxCombo);
                    return c != 0 ? c : b.TotalScore.CompareTo(a.TotalScore);
                },
                LeaderboardSortMode.Misses => static (a, b) =>
                {
                    int aMiss = a.Statistics.GetValueOrDefault(HitResult.Miss, 0);
                    int bMiss = b.Statistics.GetValueOrDefault(HitResult.Miss, 0);
                    int c = aMiss.CompareTo(bMiss);
                    return c != 0 ? c : b.TotalScore.CompareTo(a.TotalScore);
                },
                LeaderboardSortMode.Date => static (a, b) => b.Date.CompareTo(a.Date),
                _ => throw new ArgumentOutOfRangeException(nameof(leaderboardSortMode), leaderboardSortMode, null)
            };

            scores.Sort(comparison);
        }

        /// <summary>
        /// Retrieves the maximum achievable combo for the provided score.
        /// </summary>
        /// <param name="score">The <see cref="ScoreInfo"/> to compute the maximum achievable combo for.</param>
        /// <returns>The maximum achievable combo.</returns>
        public static int GetMaximumAchievableCombo(this IScoreInfo score)
        {
            int maxCombo = 0;

            foreach (var kvp in score.MaximumStatistics)
            {
                if (kvp.Key.AffectsCombo())
                    maxCombo += kvp.Value;
            }

            return maxCombo;
        }

        /// <summary>
        /// Returns whether the supplied <paramref name="score"/> is a "perfect" score (also referred to as "full combo").
        /// </summary>
        public static bool IsPerfect(this IScoreInfo score) => score.MaxCombo == score.GetMaximumAchievableCombo();

        public static IEnumerable<HitResultDisplayStatistic> GetStatisticsForDisplay(this IScoreInfo scoreInfo)
        {
            var rulesetInstance = (scoreInfo.Ruleset as Rulesets.RulesetInfo)?.GetCachedInstance() ?? scoreInfo.Ruleset.CreateInstance();

            foreach (var r in rulesetInstance.GetHitResultsForDisplay())
            {
                int value = scoreInfo.Statistics.GetValueOrDefault(r.result);

                switch (r.result)
                {
                    case HitResult.SmallTickHit:
                    case HitResult.LargeTickHit:
                    case HitResult.SliderTailHit:
                    case HitResult.LargeBonus:
                    case HitResult.SmallBonus:
                        if (scoreInfo.MaximumStatistics.TryGetValue(r.result, out int count) && count > 0)
                            yield return new HitResultDisplayStatistic(r.result, value, count, r.displayName);

                        break;

                    case HitResult.SmallTickMiss:
                    case HitResult.LargeTickMiss:
                        break;

                    default:
                        yield return new HitResultDisplayStatistic(r.result, value, null, r.displayName);

                        break;
                }
            }
        }

        /// <summary>
        /// Performs a realm filter that returns all scores that belong to the user with the given <paramref name="userId"/>.
        /// <see langword="null"/> <paramref name="userId"/> (for guests) is supported.
        /// </summary>
        /// <remarks>
        /// All guest scores (with user ID of <see cref="APIUser.SYSTEM_USER_ID"/>),
        /// as well as scores of unknown provenance (with default user ID of 1, see <see cref="APIUser.OnlineID"/>),
        /// will be treated as if they belong to the local user.
        /// This may not be necessarily considered fully correct in some circumstances, but in most cases it is the desired effect.
        /// </remarks>
        public static IQueryable<ScoreInfo> GetAllLocalScoresForUser(this Realm realm, int? userId)
        {
            return realm.All<ScoreInfo>()
                        .Filter($@"({nameof(ScoreInfo.User)}.{nameof(RealmUser.OnlineID)} == $0 || {nameof(ScoreInfo.User)}.{nameof(RealmUser.OnlineID)} <= 1)"
                                + $@" && {nameof(ScoreInfo.BeatmapInfo)}.{nameof(BeatmapInfo.Hash)} == {nameof(ScoreInfo.BeatmapHash)}"
                                + $@" && {nameof(ScoreInfo.DeletePending)} == false", userId);
        }
    }
}
