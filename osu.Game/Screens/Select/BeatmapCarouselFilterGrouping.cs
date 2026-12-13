// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Development;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Graphics.Carousel;
using osu.Game.Localisation;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;
using osu.Game.Screens.Select.Filter;
using osu.Game.Utils;

namespace osu.Game.Screens.Select
{
    public class BeatmapCarouselFilterGrouping : ISynchronousCarouselFilter
    {
        public bool BeatmapSetsGroupedTogether { get; private set; }

        /// <summary>
        /// The total number of beatmap difficulties displayed post filter.
        /// </summary>
        public int BeatmapItemsCount { get; private set; }

        public IDictionary<object, (CarouselItem item, int index)> ItemMap => itemMap;

        /// <summary>
        /// Beatmap sets contain difficulties as related panels. This dictionary holds the relationships between set-difficulties to allow expanding them on selection.
        /// </summary>
        public IDictionary<GroupedBeatmapSet, List<CarouselItem>> SetItems => setMap;

        /// <summary>
        /// A precomputed list of all visible beatmap sets post filter, providing O(1) indexed access.
        /// </summary>
        public IReadOnlyList<GroupedBeatmapSet> SetList => setList;

        /// <summary>
        /// A precomputed list of all visible beatmaps post filter, providing O(1) indexed access.
        /// </summary>
        public IReadOnlyList<GroupedBeatmap> BeatmapList => beatmapList;

        /// <summary>
        /// Lazily populated mapping of visible beatmaps for materialized beatmap set panels.
        /// </summary>
        public IDictionary<GroupedBeatmapSet, HashSet<BeatmapInfo>> VisibleBeatmapMap => visibleBeatmapMap;

        /// <summary>
        /// Groups contain children which are group-selectable. This dictionary holds the relationships between groups-panels to allow expanding them on selection.
        /// </summary>
        public IDictionary<GroupDefinition, List<CarouselItem>> GroupItems => groupMap;

        private Dictionary<object, (CarouselItem, int)> itemMap = new Dictionary<object, (CarouselItem, int)>();
        private Dictionary<GroupedBeatmapSet, List<CarouselItem>> setMap = new Dictionary<GroupedBeatmapSet, List<CarouselItem>>();
        private IReadOnlyList<GroupedBeatmapSet> setList = Array.Empty<GroupedBeatmapSet>();
        private Dictionary<GroupDefinition, List<CarouselItem>> groupMap = new Dictionary<GroupDefinition, List<CarouselItem>>();
        private Dictionary<GroupedBeatmapSet, HashSet<BeatmapInfo>> visibleBeatmapMap = new Dictionary<GroupedBeatmapSet, HashSet<BeatmapInfo>>();
        private IReadOnlyList<GroupedBeatmap> beatmapList = Array.Empty<GroupedBeatmap>();

        private readonly FilterSlot[] slots = [new FilterSlot(), new FilterSlot()];
        private int activeSlotIndex = -1;
        private FilterSlot? activeSlot;
        private readonly ConcurrentDictionary<(int order, string name), GroupDefinition> collectionGroupCache = new ConcurrentDictionary<(int, string), GroupDefinition>();

        /// <summary>
        /// Lazily retrieves and caches the set of visible beatmaps for a materialised <see cref="GroupedBeatmapSet"/> panel.
        /// Computing this on demand avoids eagerly allocating thousands of <see cref="HashSet{T}"/> instances during every filter pass.
        /// </summary>
        public HashSet<BeatmapInfo>? GetVisibleBeatmaps(GroupedBeatmapSet set)
        {
            var currentVisibleMap = visibleBeatmapMap;
            if (currentVisibleMap.TryGetValue(set, out var cached))
                return cached;

            if (!setMap.TryGetValue(set, out var items))
                return null;

            var slot = Volatile.Read(ref activeSlot);
            var visible = slot != null && ReferenceEquals(slot.VisibleBeatmapMap, currentVisibleMap)
                ? slot.RentVisibleBeatmapSet(items.Count)
                : new HashSet<BeatmapInfo>(items.Count);

            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Model is GroupedBeatmap gb)
                    visible.Add(gb.Beatmap);
            }

            currentVisibleMap[set] = visible;
            return visible;
        }

        public required Func<FilterCriteria> GetCriteria { get; init; }
        public required Func<List<BeatmapCollection>> GetCollections { get; init; }
        public required Func<FilterCriteria, IReadOnlyDictionary<Guid, ScoreRank>> GetLocalUserTopRanks { get; init; }
        public required Func<HashSet<int>> GetFavouriteBeatmapSets { get; init; }

        public Task<List<CarouselItem>> Run(IEnumerable<CarouselItem> items, CancellationToken cancellationToken)
        {
            if (ThreadSafety.IsUpdateThread)
                return Task.Run(() => RunSync((List<CarouselItem>)items, cancellationToken), cancellationToken);

            try
            {
                return Task.FromResult(RunSync((List<CarouselItem>)items, cancellationToken));
            }
            catch (OperationCanceledException)
            {
                return Task.FromCanceled<List<CarouselItem>>(cancellationToken);
            }
        }

        public List<CarouselItem> RunSync(List<CarouselItem> itemList, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var criteria = GetCriteria();

            bool groupedSets = ShouldGroupBeatmapsTogether(criteria);
            int estimatedSets = groupedSets ? Math.Max(itemList.Count >> 2, 16) : 0;
            int estimatedItems = itemList.Count + (groupedSets ? estimatedSets : 0) + 16;

            int candidateSlotIndex = Volatile.Read(ref activeSlotIndex) == 0 ? 1 : 0;
            FilterSlot slot = slots[candidateSlotIndex];
            bool acquiredPooledSlot = slot.BuildLock.TryEnter();

            if (!acquiredPooledSlot)
                slot = new FilterSlot();

            try
            {
                slot.Prepare(estimatedItems, estimatedSets, itemList.Count, groupedSets);

                var newItemMap = slot.ItemMap;
                    var newSetMap = slot.SetMap;
                    var newSetList = slot.SetList;
                    var newGroupMap = slot.GroupMap;
                    var newVisibleBeatmapMap = slot.VisibleBeatmapMap;
                    var newItems = slot.OutputItems;
                    var newBeatmapList = slot.BeatmapList;

                    var groups = getGroups(slot, itemList, criteria);
                    int displayedBeatmapsCount = 0;

                    for (int g = 0; g < groups.Count; g++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        var (group, itemsInGroup) = groups[g];
                        CarouselItem? groupItem = null;
                        List<CarouselItem>? currentGroupItems = null;
                        List<CarouselItem>? currentSetItems = null;
                        BeatmapSetInfo? lastBeatmapSet = null;
                        Guid lastBeatmapSetId = Guid.Empty;

                        if (group != null)
                        {
                            int estimatedGroupItems = itemsInGroup.Count + (groupedSets ? (itemsInGroup.Count >> 2) : 0) + 1;
                            newGroupMap[group] = currentGroupItems = slot.RentGroupList(estimatedGroupItems);

                            groupItem = slot.RentItem(group, PanelGroup.HEIGHT, -2);
                            addItem(groupItem);
                        }

                        var groupSpan = CollectionsMarshal.AsSpan(itemsInGroup);
                        for (int it = 0; it < groupSpan.Length; it++)
                        {
                            if ((it & 255) == 0)
                                cancellationToken.ThrowIfCancellationRequested();

                            var item = groupSpan[it];
                            var beatmap = (BeatmapInfo)item.Model;

                            if (groupedSets)
                            {
                                var beatmapSet = beatmap.BeatmapSet!;
                                bool newBeatmapSet = lastBeatmapSet == null || (!ReferenceEquals(lastBeatmapSet, beatmapSet) && lastBeatmapSetId != beatmapSet.ID);

                                if (newBeatmapSet)
                                {
                                    var groupedBeatmapSet = GroupedBeatmapSet.Create(group, beatmapSet);

                                    if (!newSetMap.TryGetValue(groupedBeatmapSet, out currentSetItems))
                                    {
                                        currentSetItems = slot.RentSetList(beatmapSet.Beatmaps.Count + 1);
                                        newSetMap[groupedBeatmapSet] = currentSetItems;
                                        newSetList.Add(groupedBeatmapSet);
                                    }

                                    if (groupItem != null)
                                        groupItem.NestedItemCount++;

                                    addItem(slot.RentItem(groupedBeatmapSet, PanelBeatmapSet.HEIGHT, -1));

                                    lastBeatmapSet = beatmapSet;
                                    lastBeatmapSetId = beatmapSet.ID;
                                }
                            }
                            else if (groupItem != null)
                            {
                                groupItem.NestedItemCount++;
                            }

                            var groupedBeatmap = GroupedBeatmap.Create(group, beatmap);
                            newBeatmapList.Add(groupedBeatmap);

                            addItem(slot.RentItem(groupedBeatmap, groupedSets ? PanelBeatmap.HEIGHT : PanelBeatmapStandalone.HEIGHT, 0));
                            displayedBeatmapsCount++;
                        }

                        void addItem(CarouselItem i)
                        {
                            newItems.Add(i);

                            newItemMap[i.Model] = (i, newItems.Count - 1);
                            currentGroupItems?.Add(i);
                            currentSetItems?.Add(i);

                            i.IsVisible = i.Model is GroupDefinition || (group == null && (i.Model is GroupedBeatmapSet || !groupedSets));
                        }
                    }

                    cancellationToken.ThrowIfCancellationRequested();

                    BeatmapSetsGroupedTogether = groupedSets;
                    Interlocked.Exchange(ref itemMap, newItemMap);
                    Interlocked.Exchange(ref setMap, newSetMap);
                    Interlocked.Exchange(ref setList, newSetList);
                    Interlocked.Exchange(ref groupMap, newGroupMap);
                    Interlocked.Exchange(ref visibleBeatmapMap, newVisibleBeatmapMap);
                    Interlocked.Exchange(ref beatmapList, newBeatmapList);
                    Volatile.Write(ref activeSlot, slot);
                    BeatmapItemsCount = displayedBeatmapsCount;

                    if (acquiredPooledSlot)
                        Volatile.Write(ref activeSlotIndex, candidateSlotIndex);

                    return newItems;
                }
                finally
                {
                    slot.ClearTempGroupBuffers();

                    if (acquiredPooledSlot)
                        slot.BuildLock.Exit();
                }
        }

        public static bool ShouldGroupBeatmapsTogether(FilterCriteria criteria) =>
            ShouldGroupBeatmapsTogether(criteria.Sort, criteria.Group);

        public static bool ShouldGroupBeatmapsTogether(SortMode sort, GroupMode group)
        {
            // In certain cases, we intentionally split out difficulties
            // where it's more relevant or convenient to view them as individual items.
            if (sort == SortMode.Difficulty || group == GroupMode.Difficulty)
                return false;
            if (sort == SortMode.LastPlayed && group == GroupMode.LastPlayed)
                return false;
            if (group == GroupMode.RankAchieved)
                return false;

            // In the majority case we group sets together for display.
            return true;
        }

        private List<GroupMapping> getGroups(FilterSlot slot, List<CarouselItem> items, FilterCriteria criteria)
        {
            switch (criteria.Group)
            {
                case GroupMode.None:
                    slot.TempGroupBuckets.Add(new GroupMapping(null, items));
                    return slot.TempGroupBuckets;

                case GroupMode.Artist:
                    return getGroupsBy(slot, items, 0, static (b, _) => defineGroupAlphabetically(b.BeatmapSet!.Metadata.Artist));

                case GroupMode.Author:
                    return getGroupsBy(slot, items, 0, static (b, _) => defineGroupAlphabetically(b.BeatmapSet!.Metadata.Author.Username));

                case GroupMode.Title:
                    return getGroupsBy(slot, items, 0, static (b, _) => defineGroupAlphabetically(b.BeatmapSet!.Metadata.Title));

                case GroupMode.DateAdded:
                {
                    var now = DateTimeOffset.Now;
                    return getGroupsBy(slot, items, now, static (b, n) => defineGroupByDate(b.BeatmapSet!.DateAdded, n));
                }

                case GroupMode.DateRanked:
                    return getGroupsBy(slot, items, 0, static (b, _) => defineGroupByRankedDate(b.BeatmapSet!.DateRanked));

                case GroupMode.LastPlayed:
                {
                    var now = DateTimeOffset.Now;
                    return getGroupsBy(slot, items, now, static (b, n) =>
                    {
                        var date = b.LastPlayed;

                        if (date == null)
                            return never_played_group;

                        return defineGroupByDate(date.Value, n);
                    });
                }

                case GroupMode.RankedStatus:
                    return getGroupsBy(slot, items, 0, static (b, _) => defineGroupByStatus(b.BeatmapSet!.Status));

                case GroupMode.BPM:
                    return getGroupsBy(slot, items, 0, static (b, _) => defineGroupByBPM(FormatUtils.RoundBPM(b.BPM)));

                case GroupMode.Difficulty:
                    return getGroupsBy(slot, items, 0, static (b, _) => defineGroupByStars(b.StarRating));

                case GroupMode.Length:
                    return getGroupsBy(slot, items, 0, static (b, _) => defineGroupByLength(b.Length));

                case GroupMode.Source:
                    return getGroupsBy(slot, items, 0, static (b, _) => defineGroupBySource(b.BeatmapSet!.Metadata.Source));

                case GroupMode.Collections:
                {
                    var collections = GetCollections();
                    return defineGroupsByCollection(slot, items, collections);
                }

                case GroupMode.MyMaps:
                    return getGroupsBy(slot, items, (criteria.LocalUserId, criteria.LocalUserUsername), static (b, u) => defineGroupByOwnMaps(b, u.LocalUserId, u.LocalUserUsername));

                case GroupMode.RankAchieved:
                {
                    var topRankMapping = GetLocalUserTopRanks(criteria);
                    return getGroupsBy(slot, items, topRankMapping, static (b, mapping) => defineGroupByRankAchieved(b, mapping));
                }

                case GroupMode.Favourites:
                {
                    var favouriteBeatmapSets = GetFavouriteBeatmapSets();
                    return getGroupsBy(slot, items, favouriteBeatmapSets, static (b, favs) => defineGroupByFavourites(b, favs));
                }

                case GroupMode.Variant:
                {
                    var rulesetInstance = criteria.Ruleset?.GetCachedInstance();

                    if (rulesetInstance == null || !hasMultipleVariants(rulesetInstance))
                        goto case GroupMode.None;

                    return getGroupsBy(slot, items, (rulesetInstance, criteria.Mods), static (b, state) => defineGroupByVariant(state.rulesetInstance, b, state.Mods));
                }

                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        private static bool hasMultipleVariants(Ruleset ruleset)
        {
            if (ruleset.GameplayVariants is ICollection<int> col)
                return col.Count > 1;

            using var enumerator = ruleset.GameplayVariants.GetEnumerator();
            return enumerator.MoveNext() && enumerator.MoveNext();
        }

        private static List<GroupMapping> getGroupsBy<TState>(FilterSlot slot, List<CarouselItem> items, TState state, Func<BeatmapInfo, TState, GroupDefinition?> defineGroup)
        {
            var groupLookup = slot.TempGroupLookup;
            var buckets = slot.TempGroupBuckets;

            var span = CollectionsMarshal.AsSpan(items);
            GroupDefinition? lastGroupDef = null;
            List<CarouselItem>? lastBucketList = null;

            for (int i = 0; i < span.Length; i++)
            {
                var item = span[i];
                var groupDefinition = defineGroup((BeatmapInfo)item.Model, state);
                if (groupDefinition == null)
                    continue;

                List<CarouselItem> bucketList;
                if (ReferenceEquals(lastGroupDef, groupDefinition))
                {
                    bucketList = lastBucketList!;
                }
                else
                {
                    if (!groupLookup.TryGetValue(groupDefinition, out int bucketIndex))
                    {
                        bucketIndex = buckets.Count;
                        groupLookup[groupDefinition] = bucketIndex;
                        bucketList = slot.RentTempBucketList();
                        buckets.Add(new GroupMapping(groupDefinition, bucketList));
                    }
                    else
                    {
                        bucketList = buckets[bucketIndex].ItemsInGroup;
                    }

                    lastGroupDef = groupDefinition;
                    lastBucketList = bucketList;
                }

                bucketList.Add(item);
            }

            CollectionsMarshal.AsSpan(buckets).Sort(default(GroupMappingComparer));
            return buckets;
        }

        private static readonly GroupDefinition digits_group = new GroupDefinition(int.MinValue, "0-9");
        private static readonly GroupDefinition other_symbols_group = new GroupDefinition(int.MaxValue, BeatmapCarouselFilterGroupingStrings.OtherSymbols);
        private static readonly GroupDefinition[] alphabet_groups = initAlphabetGroups();

        private static readonly GroupDefinition date_today = new GroupDefinition(0, BeatmapCarouselFilterGroupingStrings.Today);
        private static readonly GroupDefinition date_yesterday = new GroupDefinition(1, BeatmapCarouselFilterGroupingStrings.Yesterday);
        private static readonly GroupDefinition date_last_week = new GroupDefinition(2, BeatmapCarouselFilterGroupingStrings.LastWeek);
        private static readonly GroupDefinition date_last_month = new GroupDefinition(3, BeatmapCarouselFilterGroupingStrings.LastMonth);
        private static readonly GroupDefinition date_over_5_months = new GroupDefinition(151, BeatmapCarouselFilterGroupingStrings.OverMonthsAgo(5));
        private static readonly GroupDefinition[] date_months_ago =
        {
            new GroupDefinition(60, BeatmapCarouselFilterGroupingStrings.MonthsAgo(1)),
            new GroupDefinition(90, BeatmapCarouselFilterGroupingStrings.MonthsAgo(2)),
            new GroupDefinition(120, BeatmapCarouselFilterGroupingStrings.MonthsAgo(3)),
            new GroupDefinition(150, BeatmapCarouselFilterGroupingStrings.MonthsAgo(4)),
        };

        private static readonly GroupDefinition unranked_date_group = new GroupDefinition(0, BeatmapCarouselFilterGroupingStrings.Unranked);
        private static readonly GroupDefinition never_played_group = new GroupDefinition(int.MaxValue, BeatmapCarouselFilterGroupingStrings.NeverPlayed);
        private static readonly GroupDefinition unplayed_rank_group = new GroupDefinition(int.MaxValue, BeatmapCarouselFilterGroupingStrings.Unplayed);
        private static readonly GroupDefinition my_maps_group = new GroupDefinition(0, BeatmapCarouselFilterGroupingStrings.MyMaps);
        private static readonly GroupDefinition favourites_group = new GroupDefinition(0, BeatmapCarouselFilterGroupingStrings.Favourites);
        private static readonly GroupDefinition unsourced_group = new GroupDefinition(1, BeatmapCarouselFilterGroupingStrings.Unsourced);
        private static readonly GroupDefinition not_in_collection_group = new GroupDefinition(int.MaxValue, BeatmapCarouselFilterGroupingStrings.NotInCollection);

        private static readonly RankedStatusGroupDefinition status_ranked = new RankedStatusGroupDefinition(0, BeatmapOnlineStatus.Ranked);
        private static readonly RankedStatusGroupDefinition status_qualified = new RankedStatusGroupDefinition(1, BeatmapOnlineStatus.Qualified);
        private static readonly RankedStatusGroupDefinition status_wip = new RankedStatusGroupDefinition(2, BeatmapOnlineStatus.WIP);
        private static readonly RankedStatusGroupDefinition status_pending = new RankedStatusGroupDefinition(3, BeatmapOnlineStatus.Pending);
        private static readonly RankedStatusGroupDefinition status_graveyard = new RankedStatusGroupDefinition(4, BeatmapOnlineStatus.Graveyard);
        private static readonly RankedStatusGroupDefinition status_locally_modified = new RankedStatusGroupDefinition(5, BeatmapOnlineStatus.LocallyModified);
        private static readonly RankedStatusGroupDefinition status_none = new RankedStatusGroupDefinition(6, BeatmapOnlineStatus.None);
        private static readonly RankedStatusGroupDefinition status_loved = new RankedStatusGroupDefinition(7, BeatmapOnlineStatus.Loved);

        private static readonly GroupDefinition bpm_under_60 = new GroupDefinition(60, BeatmapCarouselFilterGroupingStrings.UnderBPM(60));
        private static readonly GroupDefinition bpm_over_300 = new GroupDefinition(301, BeatmapCarouselFilterGroupingStrings.OverBPM(300));
        private static readonly GroupDefinition[] bpm_groups = initBpmGroups();

        private static readonly StarDifficultyGroupDefinition stars_below_1 = new StarDifficultyGroupDefinition(0, BeatmapCarouselFilterGroupingStrings.BelowStars(1), new StarDifficulty(0, 0));
        private static readonly StarDifficultyGroupDefinition stars_over_15 = new StarDifficultyGroupDefinition(15, BeatmapCarouselFilterGroupingStrings.OverStars(15), new StarDifficulty(15, 0));
        private static readonly StarDifficultyGroupDefinition[] stars_groups = initStarGroups();

        private static readonly GroupDefinition[] length_groups =
        {
            new GroupDefinition(1, BeatmapCarouselFilterGroupingStrings.MinutesOrLess(1)),
            new GroupDefinition(2, BeatmapCarouselFilterGroupingStrings.MinutesOrLess(2)),
            new GroupDefinition(3, BeatmapCarouselFilterGroupingStrings.MinutesOrLess(3)),
            new GroupDefinition(4, BeatmapCarouselFilterGroupingStrings.MinutesOrLess(4)),
            new GroupDefinition(5, BeatmapCarouselFilterGroupingStrings.MinutesOrLess(5)),
            new GroupDefinition(10, BeatmapCarouselFilterGroupingStrings.MinutesOrLess(10)),
            new GroupDefinition(11, BeatmapCarouselFilterGroupingStrings.OverMinutes(10)),
        };

        private static readonly Dictionary<ScoreRank, RankDisplayGroupDefinition> rank_groups = Enum.GetValues<ScoreRank>().ToDictionary(r => r, r => new RankDisplayGroupDefinition(r));

        private static GroupDefinition[] initAlphabetGroups()
        {
            var groups = new GroupDefinition[26];
            for (int i = 0; i < 26; i++)
            {
                char c = (char)('A' + i);
                groups[i] = new GroupDefinition(i, c.ToString());
            }
            return groups;
        }

        private static GroupDefinition[] initBpmGroups()
        {
            var groups = new GroupDefinition[24];
            for (int i = 70; i <= 300; i += 10)
            {
                int index = (i - 70) / 10;
                groups[index] = new GroupDefinition(i, BeatmapCarouselFilterGroupingStrings.RangeBPM(i - 10, i));
            }
            return groups;
        }

        private static StarDifficultyGroupDefinition[] initStarGroups()
        {
            var groups = new StarDifficultyGroupDefinition[15];
            for (int i = 1; i < 15; i++)
                groups[i] = new StarDifficultyGroupDefinition(i, BeatmapCarouselFilterGroupingStrings.Stars(i), new StarDifficulty(i, 0));
            return groups;
        }

        private static GroupDefinition defineGroupAlphabetically(string? name)
        {
            if (string.IsNullOrEmpty(name))
                return other_symbols_group;

            char firstChar = name[0];

            if (char.IsAsciiDigit(firstChar))
                return digits_group;

            if (char.IsAsciiLetter(firstChar))
                return alphabet_groups[char.ToUpperInvariant(firstChar) - 'A'];

            return other_symbols_group;
        }

        private static GroupDefinition defineGroupByDate(DateTimeOffset date, DateTimeOffset now)
        {
            double elapsedDays = (now - date).TotalDays;

            if (elapsedDays < 1)
                return date_today;

            if (elapsedDays < 2)
                return date_yesterday;

            if (elapsedDays < 7)
                return date_last_week;

            if (elapsedDays < 30)
                return date_last_month;

            if (elapsedDays < 60)
                return date_months_ago[0];

            if (elapsedDays < 90)
                return date_months_ago[1];

            if (elapsedDays < 120)
                return date_months_ago[2];

            if (elapsedDays < 150)
                return date_months_ago[3];

            return date_over_5_months;
        }

        private static readonly ConcurrentDictionary<int, GroupDefinition> ranked_year_groups = new ConcurrentDictionary<int, GroupDefinition>();

        private static GroupDefinition defineGroupByRankedDate(DateTimeOffset? date)
        {
            if (date == null)
                return unranked_date_group;

            int year = date.Value.Year;
            return ranked_year_groups.GetOrAdd(year, static y => new GroupDefinition(-y, $"{y}"));
        }

        private static GroupDefinition defineGroupByStatus(BeatmapOnlineStatus status)
        {
            return status switch
            {
                BeatmapOnlineStatus.Ranked or BeatmapOnlineStatus.Approved => status_ranked,
                BeatmapOnlineStatus.Qualified => status_qualified,
                BeatmapOnlineStatus.WIP => status_wip,
                BeatmapOnlineStatus.Pending => status_pending,
                BeatmapOnlineStatus.Graveyard => status_graveyard,
                BeatmapOnlineStatus.LocallyModified => status_locally_modified,
                BeatmapOnlineStatus.None => status_none,
                BeatmapOnlineStatus.Loved => status_loved,
                _ => throw new ArgumentOutOfRangeException(nameof(status), status, null)
            };
        }

        private static GroupDefinition defineGroupByBPM(double bpm)
        {
            if (bpm < 60)
                return bpm_under_60;

            if (bpm >= 300)
                return bpm_over_300;

            return bpm_groups[(int)((bpm - 60) / 10)];
        }

        private static GroupDefinition defineGroupByStars(double stars)
        {
            // truncation is intentional - compare `FormatUtils.FormatStarRating()`
            int starInt = (int)stars;

            if (starInt <= 0)
                return stars_below_1;

            if (starInt < 15)
                return stars_groups[starInt];

            return stars_over_15;
        }

        private static GroupDefinition defineGroupByLength(double length)
        {
            if (length <= 1 * 60_000) return length_groups[0];
            if (length <= 2 * 60_000) return length_groups[1];
            if (length <= 3 * 60_000) return length_groups[2];
            if (length <= 4 * 60_000) return length_groups[3];
            if (length <= 5 * 60_000) return length_groups[4];
            if (length <= 10 * 60_000) return length_groups[5];

            return length_groups[6];
        }

        private static readonly ConcurrentDictionary<string, GroupDefinition> source_groups = new ConcurrentDictionary<string, GroupDefinition>();

        private static GroupDefinition defineGroupBySource(string? source)
        {
            if (string.IsNullOrEmpty(source))
                return unsourced_group;

            return source_groups.GetOrAdd(source, static s => new GroupDefinition(0, s));
        }

        private List<GroupMapping> defineGroupsByCollection(FilterSlot slot, List<CarouselItem> carouselItems, List<BeatmapCollection> allCollections)
        {
            var groupLookup = slot.TempGroupLookup;
            var allBuckets = slot.TempGroupBuckets;
            // this is a pre-built mapping of MD5s to a list of collection bucket indices in which this MD5 is found in.
            // the reason to pre-build this is that `BeatmapCollection.BeatmapMD5Hashes` is a list and therefore a naive implementation would be slow,
            // particularly in edge cases where most beatmaps are in more than one collection.
            var md5ToCollectionsMap = slot.TempMd5ToCollections;

            for (int i = 0; i < allCollections.Count; i++)
            {
                var collection = allCollections[i];
                // NOTE: the ordering of the incoming collection list is significant and needs to be preserved.
                // the fallback to ordering by name cannot be relied on.
                // see xmldoc of `BeatmapCarousel.GetAllCollections()`.
                var groupDefinition = collectionGroupCache.GetOrAdd((i, collection.Name), static key => new GroupDefinition(key.order, key.name));

                if (!groupLookup.TryGetValue(groupDefinition, out int bucketIndex))
                {
                    bucketIndex = allBuckets.Count;
                    groupLookup[groupDefinition] = bucketIndex;
                    allBuckets.Add(new GroupMapping(groupDefinition, slot.RentTempBucketList()));
                }

                var hashes = collection.BeatmapMD5Hashes;
                for (int h = 0; h < hashes.Count; h++)
                {
                    string md5 = hashes[h];
                    if (!md5ToCollectionsMap.TryGetValue(md5, out var collections))
                        md5ToCollectionsMap[md5] = collections = slot.RentTempIntList();

                    collections.Add(bucketIndex);
                }
            }

            int notInCollectionIndex = allBuckets.Count;
            groupLookup[not_in_collection_group] = notInCollectionIndex;
            allBuckets.Add(new GroupMapping(not_in_collection_group, slot.RentTempBucketList()));

            var itemsSpan = CollectionsMarshal.AsSpan(carouselItems);
            for (int i = 0; i < itemsSpan.Length; i++)
            {
                var item = itemsSpan[i];
                var beatmap = (BeatmapInfo)item.Model;

                if (string.IsNullOrEmpty(beatmap.MD5Hash))
                    continue;

                // as a side note, even reading the `MD5Hash` off a realm model is slow if done enough times,
                // so it definitely helps that thanks to the mapping it needs to only be retrieved once
                if (md5ToCollectionsMap.TryGetValue(beatmap.MD5Hash, out var collections))
                {
                    for (int j = 0; j < collections.Count; j++)
                        allBuckets[collections[j]].ItemsInGroup.Add(item);
                }
                else
                    allBuckets[notInCollectionIndex].ItemsInGroup.Add(item);
            }

            // Compact out empty groups in-place.
            int writeIndex = 0;
            for (int i = 0; i < allBuckets.Count; i++)
            {
                if (allBuckets[i].ItemsInGroup.Count > 0)
                    allBuckets[writeIndex++] = allBuckets[i];
            }

            if (writeIndex < allBuckets.Count)
                allBuckets.RemoveRange(writeIndex, allBuckets.Count - writeIndex);

            CollectionsMarshal.AsSpan(allBuckets).Sort(default(GroupMappingOrderOnlyComparer));
            return allBuckets;
        }

        private static GroupDefinition? defineGroupByOwnMaps(BeatmapInfo beatmap, int? localUserId, string? localUserUsername)
        {
            var author = beatmap.BeatmapSet!.Metadata.Author;

            if (author.OnlineID == localUserId || (author.OnlineID <= 1 && author.Username == localUserUsername))
                return my_maps_group;

            // discard beatmaps not owned by the user.
            return null;
        }

        private static GroupDefinition defineGroupByRankAchieved(BeatmapInfo beatmap, IReadOnlyDictionary<Guid, ScoreRank> topRankMapping)
        {
            if (topRankMapping.TryGetValue(beatmap.ID, out var rank) && rank_groups.TryGetValue(rank, out var group))
                return group;

            return unplayed_rank_group;
        }

        private static GroupDefinition? defineGroupByFavourites(BeatmapInfo beatmap, HashSet<int> favouriteBeatmapSets)
        {
            if (beatmap.BeatmapSet?.OnlineID > 0 && favouriteBeatmapSets.Contains(beatmap.BeatmapSet.OnlineID))
                return favourites_group;

            return null;
        }

        private static readonly ConcurrentDictionary<int, GroupDefinition> variant_groups = new ConcurrentDictionary<int, GroupDefinition>();

        private static GroupDefinition defineGroupByVariant(Ruleset rulesetInstance, BeatmapInfo beatmap, IReadOnlyList<Mod>? mods = null)
        {
            int variant = rulesetInstance.GetVariantForBeatmap(beatmap, mods);
            if (!variant_groups.TryGetValue(variant, out var group))
            {
                var name = rulesetInstance.GetVariantName(variant);
                group = variant_groups.GetOrAdd(variant, new GroupDefinition(variant, name));
            }
            return group;
        }

        private readonly record struct GroupMapping(GroupDefinition? Group, List<CarouselItem> ItemsInGroup);

        private readonly struct GroupMappingComparer : IComparer<GroupMapping>
        {
            public int Compare(GroupMapping a, GroupMapping b)
            {
                int cmp = a.Group!.Order.CompareTo(b.Group!.Order);
                if (cmp != 0) return cmp;

                return StringComparer.CurrentCulture.Compare(a.Group.UncasedTitle, b.Group.UncasedTitle);
            }
        }

        private readonly struct GroupMappingOrderOnlyComparer : IComparer<GroupMapping>
        {
            public int Compare(GroupMapping a, GroupMapping b) => a.Group!.Order.CompareTo(b.Group!.Order);
        }

        private sealed class FilterSlot
        {
            public readonly Lock BuildLock = new Lock();

            public readonly Dictionary<object, (CarouselItem, int)> ItemMap = new Dictionary<object, (CarouselItem, int)>();
            public readonly Dictionary<GroupedBeatmapSet, List<CarouselItem>> SetMap = new Dictionary<GroupedBeatmapSet, List<CarouselItem>>();
            public readonly List<GroupedBeatmapSet> SetList = new List<GroupedBeatmapSet>();
            public readonly Dictionary<GroupDefinition, List<CarouselItem>> GroupMap = new Dictionary<GroupDefinition, List<CarouselItem>>();
            public readonly Dictionary<GroupedBeatmapSet, HashSet<BeatmapInfo>> VisibleBeatmapMap = new Dictionary<GroupedBeatmapSet, HashSet<BeatmapInfo>>();
            public readonly List<CarouselItem> OutputItems = new List<CarouselItem>();
            public readonly List<GroupedBeatmap> BeatmapList = new List<GroupedBeatmap>();

            public readonly Dictionary<GroupDefinition, int> TempGroupLookup = new Dictionary<GroupDefinition, int>();
            public readonly List<GroupMapping> TempGroupBuckets = new List<GroupMapping>();
            public readonly Dictionary<string, List<int>> TempMd5ToCollections = new Dictionary<string, List<int>>();

            private readonly List<CarouselItem> itemPool = new List<CarouselItem>();
            private int itemPoolCursor;

            private readonly List<List<CarouselItem>> setListPool = new List<List<CarouselItem>>();
            private int setListPoolCursor;

            private readonly List<List<CarouselItem>> groupListPool = new List<List<CarouselItem>>();
            private int groupListPoolCursor;

            private readonly List<List<CarouselItem>> tempBucketListPool = new List<List<CarouselItem>>();
            private int tempBucketListCursor;

            private readonly List<List<int>> tempIntListPool = new List<List<int>>();
            private int tempIntListCursor;

            private readonly List<HashSet<BeatmapInfo>> visibleBeatmapSetPool = new List<HashSet<BeatmapInfo>>();
            private int visibleBeatmapSetCursor;

            public void Prepare(int estimatedItems, int estimatedSets, int beatmapCount, bool groupedSets)
            {
                ItemMap.Clear();
                ItemMap.EnsureCapacity(estimatedItems);

                SetMap.Clear();
                SetList.Clear();

                if (groupedSets)
                {
                    SetMap.EnsureCapacity(estimatedSets);
                    if (SetList.Capacity < estimatedSets)
                        SetList.Capacity = estimatedSets;
                }

                GroupMap.Clear();
                VisibleBeatmapMap.Clear();

                OutputItems.Clear();
                if (OutputItems.Capacity < estimatedItems)
                    OutputItems.Capacity = estimatedItems;

                BeatmapList.Clear();
                if (BeatmapList.Capacity < beatmapCount)
                    BeatmapList.Capacity = beatmapCount;

                TempGroupLookup.Clear();
                TempGroupBuckets.Clear();
                TempMd5ToCollections.Clear();

                itemPoolCursor = 0;
                setListPoolCursor = 0;
                groupListPoolCursor = 0;
                tempBucketListCursor = 0;
                tempIntListCursor = 0;
                visibleBeatmapSetCursor = 0;
            }

            public CarouselItem RentItem(object model, float drawHeight, int depthLayer)
            {
                if (itemPoolCursor < itemPool.Count)
                {
                    var item = itemPool[itemPoolCursor++];
                    item.Reset(model, drawHeight, depthLayer);
                    return item;
                }

                var created = new CarouselItem(model)
                {
                    DrawHeight = drawHeight,
                    DepthLayer = depthLayer,
                };
                itemPool.Add(created);
                itemPoolCursor++;
                return created;
            }

            public List<CarouselItem> RentSetList(int initialCapacity)
            {
                if (setListPoolCursor < setListPool.Count)
                {
                    var list = setListPool[setListPoolCursor++];
                    list.Clear();
                    return list;
                }

                var created = new List<CarouselItem>(initialCapacity);
                setListPool.Add(created);
                setListPoolCursor++;
                return created;
            }

            public List<CarouselItem> RentGroupList(int initialCapacity)
            {
                if (groupListPoolCursor < groupListPool.Count)
                {
                    var list = groupListPool[groupListPoolCursor++];
                    list.Clear();
                    return list;
                }

                var created = new List<CarouselItem>(initialCapacity);
                groupListPool.Add(created);
                groupListPoolCursor++;
                return created;
            }

            public List<CarouselItem> RentTempBucketList()
            {
                if (tempBucketListCursor < tempBucketListPool.Count)
                {
                    var list = tempBucketListPool[tempBucketListCursor++];
                    list.Clear();
                    return list;
                }

                var created = new List<CarouselItem>(64);
                tempBucketListPool.Add(created);
                tempBucketListCursor++;
                return created;
            }

            public List<int> RentTempIntList()
            {
                if (tempIntListCursor < tempIntListPool.Count)
                {
                    var list = tempIntListPool[tempIntListCursor++];
                    list.Clear();
                    return list;
                }

                var created = new List<int>(2);
                tempIntListPool.Add(created);
                tempIntListCursor++;
                return created;
            }

            public HashSet<BeatmapInfo> RentVisibleBeatmapSet(int initialCapacity)
            {
                if (visibleBeatmapSetCursor < visibleBeatmapSetPool.Count)
                {
                    var set = visibleBeatmapSetPool[visibleBeatmapSetCursor++];
                    set.Clear();
                    return set;
                }

                var created = new HashSet<BeatmapInfo>(initialCapacity);
                visibleBeatmapSetPool.Add(created);
                visibleBeatmapSetCursor++;
                return created;
            }

            public void ClearTempGroupBuffers()
            {
                TempGroupLookup.Clear();
                TempGroupBuckets.Clear();
                TempMd5ToCollections.Clear();

                for (int i = 0; i < tempBucketListCursor; i++)
                    tempBucketListPool[i].Clear();

                tempBucketListCursor = 0;

                for (int i = 0; i < tempIntListCursor; i++)
                    tempIntListPool[i].Clear();

                tempIntListCursor = 0;
            }
        }
    }
}
