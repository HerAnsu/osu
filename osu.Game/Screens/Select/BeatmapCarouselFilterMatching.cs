// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Development;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Carousel;
using osu.Game.Utils;

namespace osu.Game.Screens.Select
{
    public class BeatmapCarouselFilterMatching : ISynchronousCarouselFilter
    {
        private readonly Func<FilterCriteria> getCriteria;
        private readonly Lock[] outputLocks = [new Lock(), new Lock()];
        private readonly List<CarouselItem>[] outputBuffers = [new List<CarouselItem>(), new List<CarouselItem>()];
        private int lastBufferIndex = -1;

        public int BeatmapItemsCount { get; private set; }

        public BeatmapCarouselFilterMatching(Func<FilterCriteria> getCriteria)
        {
            this.getCriteria = getCriteria;
        }

        public Task<List<CarouselItem>> Run(IEnumerable<CarouselItem> items, CancellationToken cancellationToken)
        {
            if (ThreadSafety.IsUpdateThread)
                return Task.Run(() => runCore(items, cancellationToken), cancellationToken);

            try
            {
                return Task.FromResult(runCore(items, cancellationToken));
            }
            catch (OperationCanceledException)
            {
                return Task.FromCanceled<List<CarouselItem>>(cancellationToken);
            }
        }

        public List<CarouselItem> RunSync(List<CarouselItem> items, CancellationToken cancellationToken)
            => runCore(items, cancellationToken);

        private List<CarouselItem> runCore(IEnumerable<CarouselItem> items, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var criteria = getCriteria();

            int initialCapacity = items is IReadOnlyCollection<CarouselItem> coll ? coll.Count : 32;

            int candidateIndex = Volatile.Read(ref lastBufferIndex) == 0 ? 1 : 0;
            bool acquiredBuffer = outputLocks[candidateIndex].TryEnter();
            List<CarouselItem> matched;

            if (acquiredBuffer)
            {
                matched = outputBuffers[candidateIndex];
                matched.Clear();
                if (matched.Capacity < initialCapacity)
                    matched.Capacity = initialCapacity;
            }
            else
            {
                matched = new List<CarouselItem>(initialCapacity);
            }

            try
            {
                bool checkAdvanced = hasAdvancedFilters(criteria);
                var searchTerms = criteria.SearchTerms;
                bool hasSearch = searchTerms.Length > 0;
                bool useMetadataCache = hasSearch && searchTerms.Length <= 32;

                IBeatmapMetadataInfo? lastMetadata = null;
                uint evaluatedMask = 0;
                uint matchedMask = 0;

                if (items is List<CarouselItem> list)
                {
                    var span = CollectionsMarshal.AsSpan(list);
                    for (int i = 0; i < span.Length; i++)
                    {
                        if ((i & 255) == 0)
                            cancellationToken.ThrowIfCancellationRequested();

                        var item = span[i];
                        var beatmap = (BeatmapInfo)item.Model;

                        if (beatmap.Hidden)
                            continue;

                        if (!checkCriteriaMatchFast(beatmap, criteria, checkAdvanced, hasSearch, useMetadataCache, ref lastMetadata, ref evaluatedMask, ref matchedMask))
                            continue;

                        matched.Add(item);
                    }
                }
                else
                {
                    int i = 0;
                    foreach (var item in items)
                    {
                        if ((++i & 255) == 0)
                            cancellationToken.ThrowIfCancellationRequested();

                        var beatmap = (BeatmapInfo)item.Model;

                        if (beatmap.Hidden)
                            continue;

                        if (!checkCriteriaMatchFast(beatmap, criteria, checkAdvanced, hasSearch, useMetadataCache, ref lastMetadata, ref evaluatedMask, ref matchedMask))
                            continue;

                        matched.Add(item);
                    }
                }

                BeatmapItemsCount = matched.Count;

                if (acquiredBuffer)
                    Volatile.Write(ref lastBufferIndex, candidateIndex);

                return matched;
            }
            finally
            {
                if (acquiredBuffer)
                    outputLocks[candidateIndex].Exit();
            }
        }

        private static bool hasAdvancedFilters(FilterCriteria criteria) =>
            criteria.BeatmapSetId != null
            || criteria.HasOnlineID == true
            || criteria.OnlineStatus.HasFilter
            || criteria.StarDifficulty.HasFilter
            || criteria.ApproachRate.HasFilter
            || criteria.DrainRate.HasFilter
            || criteria.CircleSize.HasFilter
            || criteria.OverallDifficulty.HasFilter
            || criteria.Length.HasFilter
            || criteria.LastPlayed.HasFilter
            || criteria.DateRanked.HasFilter
            || criteria.DateSubmitted.HasFilter
            || criteria.BPM.HasFilter
            || criteria.BeatDivisor.HasFilter
            || criteria.CollectionBeatmapMD5Hashes != null
            || criteria.RulesetCriteria != null
            || criteria.Creator.HasFilter
            || criteria.Artist.HasFilter
            || criteria.Title.HasFilter
            || criteria.DifficultyName.HasFilter
            || criteria.Source.HasFilter
            || criteria.UserTags.Count > 0;

        private static bool checkCriteriaMatchFast(
            BeatmapInfo beatmap,
            FilterCriteria criteria,
            bool checkAdvanced,
            bool hasSearch,
            bool useMetadataCache,
            ref IBeatmapMetadataInfo? lastMetadata,
            ref uint evaluatedMask,
            ref uint matchedMask)
        {
            if (criteria.SelectedBeatmapSet != null)
            {
                return beatmap.BeatmapSet?.Equals(criteria.SelectedBeatmapSet) == true
                       && (criteria.Ruleset == null || beatmap.AllowGameplayWithRuleset(criteria.Ruleset, criteria.AllowConvertedBeatmaps));
            }

            if (criteria.Ruleset != null && !beatmap.AllowGameplayWithRuleset(criteria.Ruleset, criteria.AllowConvertedBeatmaps))
                return false;

            if (criteria.UserStarDifficulty.HasFilter && !criteria.UserStarDifficulty.IsInRange(beatmap.StarRating))
                return false;

            if (checkAdvanced && !checkAdvancedCriteria(beatmap, criteria))
                return false;

            if (!hasSearch)
                return true;

            bool match;

            if (useMetadataCache)
            {
                var metadata = beatmap.Metadata;
                if (!ReferenceEquals(metadata, lastMetadata))
                {
                    lastMetadata = metadata;
                    evaluatedMask = 0;
                    matchedMask = 0;
                }

                match = true;
                var terms = criteria.SearchTerms;

                for (int t = 0; t < terms.Length; t++)
                {
                    uint bit = 1u << t;

                    if ((matchedMask & bit) != 0)
                        continue;

                    if (terms[t].Matches(beatmap.DifficultyName))
                        continue;

                    if ((evaluatedMask & bit) == 0)
                    {
                        evaluatedMask |= bit;
                        if (BeatmapMetadataInfoExtensions.Match(metadata, terms[t]))
                        {
                            matchedMask |= bit;
                            continue;
                        }
                    }

                    match = false;
                    break;
                }
            }
            else
            {
                match = beatmap.Match(criteria.SearchTerms);
            }

            if (!match && criteria.SearchNumber.HasValue)
            {
                match = (beatmap.OnlineID == criteria.SearchNumber.Value) ||
                        (beatmap.BeatmapSet?.OnlineID == criteria.SearchNumber.Value);
            }

            return match;
        }

        public static bool CheckCriteriaMatch(BeatmapInfo beatmap, FilterCriteria criteria)
        {
            if (criteria.SelectedBeatmapSet != null)
            {
                // only check ruleset equality or convertability for selected beatmap
                return beatmap.BeatmapSet?.Equals(criteria.SelectedBeatmapSet) == true
                       && (criteria.Ruleset == null || beatmap.AllowGameplayWithRuleset(criteria.Ruleset, criteria.AllowConvertedBeatmaps));
            }

            if (criteria.Ruleset != null && !beatmap.AllowGameplayWithRuleset(criteria.Ruleset, criteria.AllowConvertedBeatmaps))
                return false;

            if (criteria.UserStarDifficulty.HasFilter && !criteria.UserStarDifficulty.IsInRange(beatmap.StarRating))
                return false;

            if (hasAdvancedFilters(criteria) && !checkAdvancedCriteria(beatmap, criteria))
                return false;

            if (criteria.SearchTerms.Length > 0)
            {
                bool match = beatmap.Match(criteria.SearchTerms);

                // if a match wasn't found via text matching of terms, do a second catch-all check matching against online IDs.
                // this should be done after text matching so we can prioritise matching numbers in metadata.
                if (!match && criteria.SearchNumber.HasValue)
                {
                    match = (beatmap.OnlineID == criteria.SearchNumber.Value) ||
                            (beatmap.BeatmapSet?.OnlineID == criteria.SearchNumber.Value);
                }

                if (!match) return false;
            }

            return true;
        }

        private static bool checkAdvancedCriteria(BeatmapInfo beatmap, FilterCriteria criteria)
        {
            if (criteria.BeatmapSetId != null && criteria.BeatmapSetId != beatmap.BeatmapSet?.OnlineID)
                return false;

            if (criteria.HasOnlineID == true && beatmap.OnlineID < 0)
                return false;

            if (criteria.OnlineStatus.HasFilter && !criteria.OnlineStatus.IsInRange(beatmap.Status))
                return false;

            if (criteria.StarDifficulty.HasFilter && !criteria.StarDifficulty.IsInRange(beatmap.StarRating.FloorToDecimalDigits(2)))
                return false;
            if (criteria.ApproachRate.HasFilter && !criteria.ApproachRate.IsInRange(beatmap.Difficulty.ApproachRate))
                return false;
            if (criteria.DrainRate.HasFilter && !criteria.DrainRate.IsInRange(beatmap.Difficulty.DrainRate))
                return false;
            if (criteria.CircleSize.HasFilter && !criteria.CircleSize.IsInRange(beatmap.Difficulty.CircleSize))
                return false;
            if (criteria.OverallDifficulty.HasFilter && !criteria.OverallDifficulty.IsInRange(beatmap.Difficulty.OverallDifficulty))
                return false;
            if (criteria.Length.HasFilter && !criteria.Length.IsInRange(beatmap.Length))
                return false;
            if (criteria.LastPlayed.HasFilter && !criteria.LastPlayed.IsInRange(beatmap.LastPlayed ?? DateTimeOffset.MinValue))
                return false;
            if (criteria.DateRanked.HasFilter && (beatmap.BeatmapSet?.DateRanked == null || !criteria.DateRanked.IsInRange(beatmap.BeatmapSet.DateRanked.Value)))
                return false;
            if (criteria.DateSubmitted.HasFilter && (beatmap.BeatmapSet?.DateSubmitted == null || !criteria.DateSubmitted.IsInRange(beatmap.BeatmapSet.DateSubmitted.Value)))
                return false;
            if (criteria.BPM.HasFilter && !criteria.BPM.IsInRange(beatmap.BPM))
                return false;
            if (criteria.BeatDivisor.HasFilter && !criteria.BeatDivisor.IsInRange(beatmap.BeatDivisor))
                return false;

            if (criteria.CollectionBeatmapMD5Hashes != null && !criteria.CollectionBeatmapMD5Hashes.Contains(beatmap.MD5Hash))
                return false;

            if (criteria.RulesetCriteria != null && !criteria.RulesetCriteria.Matches(beatmap, criteria))
                return false;

            if (criteria.Creator.HasFilter && !criteria.Creator.Matches(beatmap.Metadata.Author.Username))
                return false;

            if (criteria.Artist.HasFilter)
            {
                bool hasArtistUnicode = !string.IsNullOrEmpty(beatmap.Metadata.ArtistUnicode) && !ReferenceEquals(beatmap.Metadata.ArtistUnicode, beatmap.Metadata.Artist);
                if (criteria.Artist.ExcludeTerm)
                {
                    if (!criteria.Artist.Matches(beatmap.Metadata.Artist) || (hasArtistUnicode && !criteria.Artist.Matches(beatmap.Metadata.ArtistUnicode)))
                        return false;
                }
                else
                {
                    if (!criteria.Artist.Matches(beatmap.Metadata.Artist) && (!hasArtistUnicode || !criteria.Artist.Matches(beatmap.Metadata.ArtistUnicode)))
                        return false;
                }
            }

            if (criteria.Title.HasFilter)
            {
                bool hasTitleUnicode = !string.IsNullOrEmpty(beatmap.Metadata.TitleUnicode) && !ReferenceEquals(beatmap.Metadata.TitleUnicode, beatmap.Metadata.Title);
                if (criteria.Title.ExcludeTerm)
                {
                    if (!criteria.Title.Matches(beatmap.Metadata.Title) || (hasTitleUnicode && !criteria.Title.Matches(beatmap.Metadata.TitleUnicode)))
                        return false;
                }
                else
                {
                    if (!criteria.Title.Matches(beatmap.Metadata.Title) && (!hasTitleUnicode || !criteria.Title.Matches(beatmap.Metadata.TitleUnicode)))
                        return false;
                }
            }

            if (criteria.DifficultyName.HasFilter && !criteria.DifficultyName.Matches(beatmap.DifficultyName))
                return false;

            if (criteria.Source.HasFilter && !criteria.Source.Matches(beatmap.Metadata.Source))
                return false;

            if (criteria.UserTags.Count > 0)
            {
                var userTags = beatmap.Metadata.UserTags;
                for (int i = 0; i < criteria.UserTags.Count; i++)
                {
                    var tagFilter = criteria.UserTags[i];
                    if (tagFilter.ExcludeTerm)
                    {
                        for (int j = 0; j < userTags.Count; j++)
                        {
                            if (!tagFilter.Matches(userTags[j]))
                                return false;
                        }
                    }
                    else
                    {
                        bool anyTagMatched = false;
                        for (int j = 0; j < userTags.Count; j++)
                        {
                            if (tagFilter.Matches(userTags[j]))
                            {
                                anyTagMatched = true;
                                break;
                            }
                        }

                        if (!anyTagMatched)
                            return false;
                    }
                }
            }

            return true;
        }
    }
}
