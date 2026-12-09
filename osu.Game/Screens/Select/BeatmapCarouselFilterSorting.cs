// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Development;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Carousel;
using osu.Game.Screens.Select.Filter;
using osu.Game.Utils;

namespace osu.Game.Screens.Select
{
    public class BeatmapCarouselFilterSorting : ISynchronousCarouselFilter
    {
        public int BeatmapItemsCount { get; private set; }

        private readonly Func<FilterCriteria> getCriteria;
        private readonly Lock seenSetIdsLock = new Lock();
        private readonly HashSet<Guid> reusableSeenSetIds = new HashSet<Guid>();

        public BeatmapCarouselFilterSorting(Func<FilterCriteria> getCriteria)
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
            bool groupedSets = BeatmapCarouselFilterGrouping.ShouldGroupBeatmapsTogether(criteria);

            var list = items as List<CarouselItem> ?? items.ToList();
            BeatmapItemsCount = list.Count;

            if (list.Count <= 1)
                return list;

            if (groupedSets)
            {
                if (!trySortContiguousGroupedSets(list, criteria.Sort))
                    sortGroupedFallback(list, criteria.Sort);
            }
            else
            {
                sortUngrouped(list, criteria.Sort);
            }

            return list;
        }

        private struct SetRun
        {
            public BeatmapSetInfo Set;
            public int Start;
            public int Count;
            public double AggregateKey;
            public string? SortString;
            public string? Title;
        }

        private bool trySortContiguousGroupedSets(List<CarouselItem> list, SortMode sort)
        {
            var span = CollectionsMarshal.AsSpan(list);
            int n = span.Length;

            if (n < 32)
                return false;

            bool needsAggregate = sort is SortMode.BPM or SortMode.Length or SortMode.LastPlayed;
            int estimatedSets = Math.Max(16, n >> 2);

            SetRun[] runsBuffer = ArrayPool<SetRun>.Shared.Rent(estimatedSets);
            int runCount = 0;

            bool acquiredSeenSet = seenSetIdsLock.TryEnter();
            HashSet<Guid> seenSetIds;

            if (acquiredSeenSet)
            {
                seenSetIds = reusableSeenSetIds;
                seenSetIds.Clear();
                seenSetIds.EnsureCapacity(estimatedSets);
            }
            else
            {
                seenSetIds = new HashSet<Guid>(estimatedSets);
            }

            try
            {
                BeatmapSetInfo? lastSet = null;
                Guid lastSetId = Guid.Empty;

                for (int i = 0; i < n; i++)
                {
                    var beatmap = (BeatmapInfo)span[i].Model;
                    var set = beatmap.BeatmapSet!;

                    if (ReferenceEquals(set, lastSet) || (lastSet != null && set.ID == lastSetId))
                    {
                        runsBuffer[runCount - 1].Count++;
                        continue;
                    }

                    if (!seenSetIds.Add(set.ID))
                        return false;

                    if (runCount == runsBuffer.Length)
                    {
                        var grown = ArrayPool<SetRun>.Shared.Rent(runsBuffer.Length * 2);
                        runsBuffer.AsSpan(0, runCount).CopyTo(grown);
                        Array.Clear(runsBuffer, 0, runCount);
                        ArrayPool<SetRun>.Shared.Return(runsBuffer);
                        runsBuffer = grown;
                    }

                    var metadata = set.Metadata;
                    string? sortString = sort switch
                    {
                        SortMode.Artist => metadata.Artist,
                        SortMode.Title => metadata.Title,
                        SortMode.Author => metadata.Author.Username,
                        SortMode.Source => metadata.Source,
                        _ => null
                    };

                    double aggregateKey = needsAggregate ? computeAggregateMax(set, sort) : 0;

                    runsBuffer[runCount++] = new SetRun
                    {
                        Set = set,
                        Start = i,
                        Count = 1,
                        AggregateKey = aggregateKey,
                        SortString = sortString,
                        Title = metadata.Title,
                    };

                    lastSet = set;
                    lastSetId = set.ID;
                }

                var runsSpan = runsBuffer.AsSpan(0, runCount);
                sortSetRuns(runsSpan, sort);

                CarouselItem[] scratch = ArrayPool<CarouselItem>.Shared.Rent(n);
                try
                {
                    span.CopyTo(scratch);
                    var scratchSpan = scratch.AsSpan(0, n);

                    int writePos = 0;
                    for (int r = 0; r < runCount; r++)
                    {
                        ref readonly var run = ref runsSpan[r];
                        int count = run.Count;

                        if (count == 1)
                        {
                            span[writePos++] = scratchSpan[run.Start];
                            continue;
                        }

                        var destSlice = span.Slice(writePos, count);
                        scratchSpan.Slice(run.Start, count).CopyTo(destSlice);
                        sortDifficultiesInPlace(destSlice);
                        writePos += count;
                    }
                }
                finally
                {
                    Array.Clear(scratch, 0, n);
                    ArrayPool<CarouselItem>.Shared.Return(scratch);
                }

                return true;
            }
            finally
            {
                if (acquiredSeenSet)
                {
                    seenSetIds.Clear();
                    seenSetIdsLock.Exit();
                }

                Array.Clear(runsBuffer, 0, runCount);
                ArrayPool<SetRun>.Shared.Return(runsBuffer);
            }
        }

        private static void sortSetRuns(Span<SetRun> runs, SortMode sort)
        {
            switch (sort)
            {
                case SortMode.Title:
                    runs.Sort(default(SetRunTitleComparer));
                    break;

                case SortMode.Artist:
                    runs.Sort(default(SetRunStringThenTitleComparer));
                    break;

                case SortMode.Author:
                case SortMode.Source:
                    runs.Sort(default(SetRunStringThenTitleComparer));
                    break;

                case SortMode.DateAdded:
                    runs.Sort(default(SetRunDateAddedComparer));
                    break;

                case SortMode.DateRanked:
                    runs.Sort(default(SetRunDateRankedComparer));
                    break;

                case SortMode.DateSubmitted:
                    runs.Sort(default(SetRunDateSubmittedComparer));
                    break;

                case SortMode.BPM:
                case SortMode.Length:
                    runs.Sort(default(SetRunAggregateAscComparer));
                    break;

                case SortMode.LastPlayed:
                    runs.Sort(default(SetRunAggregateDescComparer));
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(sort));
            }
        }

        private static void sortDifficultiesInPlace(Span<CarouselItem> slice)
        {
            int count = slice.Length;
            if (count <= 1)
                return;

            if (count == 2)
            {
                if (compareDifficulty((BeatmapInfo)slice[0].Model, (BeatmapInfo)slice[1].Model) > 0)
                    (slice[0], slice[1]) = (slice[1], slice[0]);
                return;
            }

            if (count <= 16)
            {
                for (int i = 1; i < count; i++)
                {
                    var key = slice[i];
                    var keyBeatmap = (BeatmapInfo)key.Model;
                    int j = i - 1;

                    while (j >= 0 && compareDifficulty((BeatmapInfo)slice[j].Model, keyBeatmap) > 0)
                    {
                        slice[j + 1] = slice[j];
                        j--;
                    }

                    slice[j + 1] = key;
                }

                return;
            }

            slice.Sort(default(DifficultyWithinSetComparer));
        }

        private static void sortGroupedFallback(List<CarouselItem> list, SortMode sort)
        {
            Dictionary<Guid, double>? aggregateCache = null;

            if (sort is SortMode.BPM or SortMode.Length or SortMode.LastPlayed)
            {
                aggregateCache = new Dictionary<Guid, double>();
                var span = CollectionsMarshal.AsSpan(list);

                for (int i = 0; i < span.Length; i++)
                {
                    var set = ((BeatmapInfo)span[i].Model).BeatmapSet!;
                    if (!aggregateCache.ContainsKey(set.ID))
                        aggregateCache[set.ID] = computeAggregateMax(set, sort);
                }
            }

            CollectionsMarshal.AsSpan(list).Sort(new GroupedFallbackComparer(sort, aggregateCache));
        }

        private static void sortUngrouped(List<CarouselItem> list, SortMode sort)
        {
            var span = CollectionsMarshal.AsSpan(list);

            switch (sort)
            {
                case SortMode.Difficulty:
                    span.Sort(default(UngroupedDifficultyComparer));
                    break;

                case SortMode.Title:
                    span.Sort(default(UngroupedTitleComparer));
                    break;

                case SortMode.Artist:
                    span.Sort(default(UngroupedArtistComparer));
                    break;

                case SortMode.DateAdded:
                    span.Sort(default(UngroupedDateAddedComparer));
                    break;

                case SortMode.LastPlayed:
                    span.Sort(default(UngroupedLastPlayedComparer));
                    break;

                case SortMode.BPM:
                    span.Sort(default(UngroupedBpmComparer));
                    break;

                case SortMode.Length:
                    span.Sort(default(UngroupedLengthComparer));
                    break;

                default:
                    span.Sort(new UngroupedGeneralComparer(sort));
                    break;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int compareStrings(string? a, string? b)
        {
            if (ReferenceEquals(a, b))
                return 0;

            int result = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            if (result == 0)
                result = -string.Compare(a, b, StringComparison.Ordinal);
            return result;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int compareSetTieBreakers(BeatmapSetInfo a, string? aTitle, BeatmapSetInfo b, string? bTitle)
        {
            int comparison = compareStrings(aTitle, bTitle);
            if (comparison != 0)
                return comparison;

            comparison = b.DateAdded.CompareTo(a.DateAdded);
            if (comparison != 0)
                return comparison;

            return b.ID.CompareTo(a.ID);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int compareDateAndIdTieBreakers(BeatmapSetInfo a, BeatmapSetInfo b)
        {
            int comparison = b.DateAdded.CompareTo(a.DateAdded);
            return comparison != 0 ? comparison : b.ID.CompareTo(a.ID);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int compareDifficulty(BeatmapInfo a, BeatmapInfo b)
        {
            int comparison = a.Ruleset.OnlineID >= 0 && b.Ruleset.OnlineID >= 0
                ? a.Ruleset.OnlineID.CompareTo(b.Ruleset.OnlineID)
                : a.Ruleset.CompareTo(b.Ruleset);

            return comparison != 0 ? comparison : a.StarRating.CompareTo(b.StarRating);
        }

        private static double computeAggregateMax(BeatmapSetInfo set, SortMode sort)
        {
            double max = double.NegativeInfinity;
            bool any = false;
            var beatmaps = set.Beatmaps;

            if (beatmaps is List<BeatmapInfo> list)
            {
                var span = CollectionsMarshal.AsSpan(list);
                for (int i = 0; i < span.Length; i++)
                {
                    var b = span[i];
                    if (b.Hidden) continue;

                    double val = getAggregateValue(b, sort);
                    if (!any || val > max)
                        max = val;
                    any = true;
                }

                return max;
            }

            for (int i = 0; i < beatmaps.Count; i++)
            {
                var b = beatmaps[i];
                if (b.Hidden) continue;

                double val = getAggregateValue(b, sort);
                if (!any || val > max)
                    max = val;
                any = true;
            }

            return max;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static double getAggregateValue(BeatmapInfo b, SortMode sort) => sort switch
        {
            SortMode.LastPlayed => (b.LastPlayed ?? DateTimeOffset.MinValue).ToUnixTimeSeconds(),
            SortMode.BPM => b.BPM,
            SortMode.Length => b.Length,
            _ => 0
        };

        private static int compareGeneral(BeatmapInfo a, BeatmapInfo b, SortMode sort, bool aggregate, Dictionary<Guid, double>? cache)
        {
            var setA = a.BeatmapSet!;
            var setB = b.BeatmapSet!;
            int comparison;

            switch (sort)
            {
                case SortMode.Artist:
                    comparison = compareStrings(setA.Metadata.Artist, setB.Metadata.Artist);
                    if (comparison == 0)
                        goto case SortMode.Title;
                    break;

                case SortMode.Title:
                    comparison = compareStrings(setA.Metadata.Title, setB.Metadata.Title);
                    break;

                case SortMode.Author:
                    comparison = compareStrings(setA.Metadata.Author.Username, setB.Metadata.Author.Username);
                    break;

                case SortMode.Source:
                    comparison = compareStrings(setA.Metadata.Source, setB.Metadata.Source);
                    break;

                case SortMode.Difficulty:
                    comparison = a.StarRating.CompareTo(b.StarRating);
                    break;

                case SortMode.DateAdded:
                    comparison = setB.DateAdded.CompareTo(setA.DateAdded);
                    break;

                case SortMode.DateRanked:
                    comparison = Nullable.Compare(setB.DateRanked, setA.DateRanked);
                    break;

                case SortMode.DateSubmitted:
                    comparison = Nullable.Compare(setB.DateSubmitted, setA.DateSubmitted);
                    break;

                case SortMode.LastPlayed:
                    if (aggregate)
                        comparison = cache![setB.ID].CompareTo(cache[setA.ID]);
                    else
                        comparison = Nullable.Compare(b.LastPlayed, a.LastPlayed);
                    break;

                case SortMode.BPM:
                    if (aggregate)
                        comparison = cache![setA.ID].CompareTo(cache[setB.ID]);
                    else
                        comparison = a.BPM.CompareTo(b.BPM);
                    break;

                case SortMode.Length:
                    if (aggregate)
                        comparison = cache![setA.ID].CompareTo(cache[setB.ID]);
                    else
                        comparison = a.Length.CompareTo(b.Length);
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(sort));
            }

            if (comparison == 0)
                comparison = compareStrings(setA.Metadata.Title, setB.Metadata.Title);

            if (comparison == 0)
                comparison = setB.DateAdded.CompareTo(setA.DateAdded);

            if (comparison == 0)
                comparison = setB.ID.CompareTo(setA.ID);

            return comparison;
        }

        private readonly struct SetRunTitleComparer : IComparer<SetRun>
        {
            public int Compare(SetRun a, SetRun b)
            {
                int cmp = compareStrings(a.SortString, b.SortString);
                return cmp != 0 ? cmp : compareDateAndIdTieBreakers(a.Set, b.Set);
            }
        }

        private readonly struct SetRunStringThenTitleComparer : IComparer<SetRun>
        {
            public int Compare(SetRun a, SetRun b)
            {
                int cmp = compareStrings(a.SortString, b.SortString);
                return cmp != 0 ? cmp : compareSetTieBreakers(a.Set, a.Title, b.Set, b.Title);
            }
        }

        private readonly struct SetRunDateAddedComparer : IComparer<SetRun>
        {
            public int Compare(SetRun a, SetRun b)
            {
                int cmp = b.Set.DateAdded.CompareTo(a.Set.DateAdded);
                if (cmp != 0) return cmp;

                cmp = compareStrings(a.Title, b.Title);
                return cmp != 0 ? cmp : b.Set.ID.CompareTo(a.Set.ID);
            }
        }

        private readonly struct SetRunDateRankedComparer : IComparer<SetRun>
        {
            public int Compare(SetRun a, SetRun b)
            {
                int cmp = Nullable.Compare(b.Set.DateRanked, a.Set.DateRanked);
                return cmp != 0 ? cmp : compareSetTieBreakers(a.Set, a.Title, b.Set, b.Title);
            }
        }

        private readonly struct SetRunDateSubmittedComparer : IComparer<SetRun>
        {
            public int Compare(SetRun a, SetRun b)
            {
                int cmp = Nullable.Compare(b.Set.DateSubmitted, a.Set.DateSubmitted);
                return cmp != 0 ? cmp : compareSetTieBreakers(a.Set, a.Title, b.Set, b.Title);
            }
        }

        private readonly struct SetRunAggregateAscComparer : IComparer<SetRun>
        {
            public int Compare(SetRun a, SetRun b)
            {
                int cmp = a.AggregateKey.CompareTo(b.AggregateKey);
                return cmp != 0 ? cmp : compareSetTieBreakers(a.Set, a.Title, b.Set, b.Title);
            }
        }

        private readonly struct SetRunAggregateDescComparer : IComparer<SetRun>
        {
            public int Compare(SetRun a, SetRun b)
            {
                int cmp = b.AggregateKey.CompareTo(a.AggregateKey);
                return cmp != 0 ? cmp : compareSetTieBreakers(a.Set, a.Title, b.Set, b.Title);
            }
        }

        private readonly struct DifficultyWithinSetComparer : IComparer<CarouselItem>
        {
            public int Compare(CarouselItem? x, CarouselItem? y)
                => compareDifficulty((BeatmapInfo)x!.Model, (BeatmapInfo)y!.Model);
        }

        private readonly struct GroupedFallbackComparer : IComparer<CarouselItem>
        {
            private readonly SortMode sort;
            private readonly Dictionary<Guid, double>? cache;

            public GroupedFallbackComparer(SortMode sort, Dictionary<Guid, double>? cache)
            {
                this.sort = sort;
                this.cache = cache;
            }

            public int Compare(CarouselItem? x, CarouselItem? y)
            {
                var ab = (BeatmapInfo)x!.Model;
                var bb = (BeatmapInfo)y!.Model;

                if (ReferenceEquals(ab.BeatmapSet, bb.BeatmapSet) || ab.BeatmapSet!.ID == bb.BeatmapSet!.ID)
                    return compareDifficulty(ab, bb);

                return compareGeneral(ab, bb, sort, aggregate: true, cache);
            }
        }

        private readonly struct UngroupedDifficultyComparer : IComparer<CarouselItem>
        {
            public int Compare(CarouselItem? x, CarouselItem? y)
            {
                var a = (BeatmapInfo)x!.Model;
                var b = (BeatmapInfo)y!.Model;
                int cmp = a.StarRating.CompareTo(b.StarRating);
                if (cmp != 0) return cmp;

                var setA = a.BeatmapSet!;
                var setB = b.BeatmapSet!;
                return compareSetTieBreakers(setA, setA.Metadata.Title, setB, setB.Metadata.Title);
            }
        }

        private readonly struct UngroupedTitleComparer : IComparer<CarouselItem>
        {
            public int Compare(CarouselItem? x, CarouselItem? y)
            {
                var setA = ((BeatmapInfo)x!.Model).BeatmapSet!;
                var setB = ((BeatmapInfo)y!.Model).BeatmapSet!;
                int cmp = compareStrings(setA.Metadata.Title, setB.Metadata.Title);
                return cmp != 0 ? cmp : compareDateAndIdTieBreakers(setA, setB);
            }
        }

        private readonly struct UngroupedArtistComparer : IComparer<CarouselItem>
        {
            public int Compare(CarouselItem? x, CarouselItem? y)
            {
                var setA = ((BeatmapInfo)x!.Model).BeatmapSet!;
                var setB = ((BeatmapInfo)y!.Model).BeatmapSet!;
                int cmp = compareStrings(setA.Metadata.Artist, setB.Metadata.Artist);
                return cmp != 0 ? cmp : compareSetTieBreakers(setA, setA.Metadata.Title, setB, setB.Metadata.Title);
            }
        }

        private readonly struct UngroupedDateAddedComparer : IComparer<CarouselItem>
        {
            public int Compare(CarouselItem? x, CarouselItem? y)
            {
                var setA = ((BeatmapInfo)x!.Model).BeatmapSet!;
                var setB = ((BeatmapInfo)y!.Model).BeatmapSet!;
                int cmp = setB.DateAdded.CompareTo(setA.DateAdded);
                if (cmp != 0) return cmp;

                cmp = compareStrings(setA.Metadata.Title, setB.Metadata.Title);
                return cmp != 0 ? cmp : setB.ID.CompareTo(setA.ID);
            }
        }

        private readonly struct UngroupedLastPlayedComparer : IComparer<CarouselItem>
        {
            public int Compare(CarouselItem? x, CarouselItem? y)
            {
                var a = (BeatmapInfo)x!.Model;
                var b = (BeatmapInfo)y!.Model;
                int cmp = Nullable.Compare(b.LastPlayed, a.LastPlayed);
                if (cmp != 0) return cmp;

                var setA = a.BeatmapSet!;
                var setB = b.BeatmapSet!;
                return compareSetTieBreakers(setA, setA.Metadata.Title, setB, setB.Metadata.Title);
            }
        }

        private readonly struct UngroupedBpmComparer : IComparer<CarouselItem>
        {
            public int Compare(CarouselItem? x, CarouselItem? y)
            {
                var a = (BeatmapInfo)x!.Model;
                var b = (BeatmapInfo)y!.Model;
                int cmp = a.BPM.CompareTo(b.BPM);
                if (cmp != 0) return cmp;

                var setA = a.BeatmapSet!;
                var setB = b.BeatmapSet!;
                return compareSetTieBreakers(setA, setA.Metadata.Title, setB, setB.Metadata.Title);
            }
        }

        private readonly struct UngroupedLengthComparer : IComparer<CarouselItem>
        {
            public int Compare(CarouselItem? x, CarouselItem? y)
            {
                var a = (BeatmapInfo)x!.Model;
                var b = (BeatmapInfo)y!.Model;
                int cmp = a.Length.CompareTo(b.Length);
                if (cmp != 0) return cmp;

                var setA = a.BeatmapSet!;
                var setB = b.BeatmapSet!;
                return compareSetTieBreakers(setA, setA.Metadata.Title, setB, setB.Metadata.Title);
            }
        }

        private readonly struct UngroupedGeneralComparer : IComparer<CarouselItem>
        {
            private readonly SortMode sort;

            public UngroupedGeneralComparer(SortMode sort)
            {
                this.sort = sort;
            }

            public int Compare(CarouselItem? x, CarouselItem? y)
                => compareGeneral((BeatmapInfo)x!.Model, (BeatmapInfo)y!.Model, sort, aggregate: false, null);
        }
    }
}
