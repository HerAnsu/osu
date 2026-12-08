// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading;
using BenchmarkDotNet.Attributes;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Graphics.Carousel;
using osu.Game.Models;
using osu.Game.Rulesets;
using osu.Game.Scoring;
using osu.Game.Screens.Select;
using osu.Game.Screens.Select.Filter;

namespace osu.Game.Benchmarks
{
    public class BenchmarkSongSelectPipeline : BenchmarkTest
    {
        private List<CarouselItem> baselineItems = null!;
        private List<CarouselItem> preSortedItems = null!;
        private RulesetInfo osuRuleset = null!;
        private Dictionary<Guid, ScoreRank> topRanks = null!;

        private FilterCriteria plainSearchCriteria = null!;
        private FilterCriteria unfilteredCriteria = null!;
        private FilterCriteria sortTitleCriteria = null!;
        private FilterCriteria sortBpmCriteria = null!;
        private FilterCriteria sortDifficultyCriteria = null!;
        private FilterCriteria groupNoneCriteria = null!;
        private FilterCriteria groupDateAddedCriteria = null!;
        private FilterCriteria groupRankCriteria = null!;

        private BeatmapCarouselFilterMatching matchingPlain = null!;
        private BeatmapCarouselFilterMatching matchingUnfiltered = null!;
        private BeatmapCarouselFilterSorting sortingTitle = null!;
        private BeatmapCarouselFilterSorting sortingBpm = null!;
        private BeatmapCarouselFilterSorting sortingDifficulty = null!;
        private BeatmapCarouselFilterGrouping groupingNone = null!;
        private BeatmapCarouselFilterGrouping groupingDateAdded = null!;
        private BeatmapCarouselFilterGrouping groupingRank = null!;

        private static readonly string[] sample_artists =
        {
            "xi", "Camellia", "t+pazolite", "Sakuzyo", "LeaF", "Yooh", "UNDEAD CORPORATION",
            "Imperial Circus Dead Decadence", "DragonForce", "Reol", "YOASOBI", "Ado",
            "Kenshi Yonezu", "Linked Horizon", "Mili", "Foreground Eclipse", "Yousei Teikoku",
            "Demetori", "Halozy", "IOSYS"
        };

        private static readonly string[] sample_titles =
        {
            "FREEDOM DiVE", "Blue Zenith", "Exit This Earth's Atomosphere", "Galaxy Collapse",
            "Everything will freeze", "Yomi yori Kikoyu", "Image Material", "Time Freeze",
            "Big Black", "Kimi no Shiranai Monogatari", "Harumachi Clover", "Haitai",
            "Snow Drive", "Astral Empire", "Sidetracked Day", "Honesty", "Cycle Hit",
            "Ascension to Heaven", "Save Me", "Road of Resistance"
        };

        private static readonly string[] sample_diffs =
        {
            "Easy", "Normal", "Hard", "Insane", "FOUR DIMENSIONS"
        };

        public override void SetUp()
        {
            osuRuleset = new RulesetInfo { OnlineID = 0, ShortName = "osu", Name = "osu!" };
            var rng = new Random(1337);

            const int set_count = 2000;
            const int diffs_per_set = 5;

            baselineItems = new List<CarouselItem>(set_count * diffs_per_set);
            topRanks = new Dictionary<Guid, ScoreRank>(set_count);

            var now = DateTimeOffset.UtcNow;

            for (int s = 0; s < set_count; s++)
            {
                string artist = sample_artists[s % sample_artists.Length];
                string title = $"{sample_titles[(s * 7) % sample_titles.Length]} #{s}";
                var metadata = new BeatmapMetadata
                {
                    Artist = artist,
                    ArtistUnicode = artist,
                    Title = title,
                    TitleUnicode = title,
                    Author = new RealmUser { Username = $"Mapper{s % 250}", OnlineID = (s % 250) + 1 },
                    Source = s % 3 == 0 ? "BMS" : (s % 3 == 1 ? "Anime" : string.Empty),
                    Tags = "stream jump tech speed stamina marathon ranked tournament",
                };

                var set = new BeatmapSetInfo
                {
                    OnlineID = 10000 + s,
                    DateAdded = now.AddDays(-(s % 200)),
                    DateSubmitted = now.AddDays(-(s % 1500)),
                    DateRanked = s % 2 == 0 ? now.AddDays(-(s % 1200)) : null,
                    Status = (BeatmapOnlineStatus)((s % 5) - 1),
                };

                double baseBpm = 120 + (s % 140);

                for (int d = 0; d < diffs_per_set; d++)
                {
                    var beatmap = new BeatmapInfo(osuRuleset, new BeatmapDifficulty
                    {
                        ApproachRate = 6 + d * 0.8f,
                        DrainRate = 4 + d * 0.5f,
                        CircleSize = 4,
                        OverallDifficulty = 6 + d * 0.7f,
                    }, metadata)
                    {
                        OnlineID = 100000 + s * diffs_per_set + d,
                        DifficultyName = sample_diffs[d],
                        StarRating = 2.0 + d * 1.3 + (rng.NextDouble() * 0.5),
                        BPM = baseBpm + d * 2,
                        Length = 90_000 + (s % 180) * 1000,
                        Status = set.Status,
                        BeatmapSet = set,
                        MD5Hash = $"{s:x8}{d:x4}",
                        Hash = $"{s:x8}{d:x4}deadbeef",
                    };

                    set.Beatmaps.Add(beatmap);
                    baselineItems.Add(new CarouselItem(beatmap));

                    if (d == 4 && s % 3 == 0)
                        topRanks[beatmap.ID] = (ScoreRank)(s % 7);
                }
            }

            plainSearchCriteria = new FilterCriteria { Ruleset = osuRuleset, Sort = SortMode.Title, SearchText = "freedom dive" };

            unfilteredCriteria = new FilterCriteria { Ruleset = osuRuleset, Sort = SortMode.Title };
            sortTitleCriteria = new FilterCriteria { Ruleset = osuRuleset, Sort = SortMode.Title };
            sortBpmCriteria = new FilterCriteria { Ruleset = osuRuleset, Sort = SortMode.BPM };
            sortDifficultyCriteria = new FilterCriteria { Ruleset = osuRuleset, Sort = SortMode.Difficulty };
            groupNoneCriteria = new FilterCriteria { Ruleset = osuRuleset, Sort = SortMode.Title, Group = GroupMode.None };
            groupDateAddedCriteria = new FilterCriteria { Ruleset = osuRuleset, Sort = SortMode.Title, Group = GroupMode.DateAdded };
            groupRankCriteria = new FilterCriteria { Ruleset = osuRuleset, Sort = SortMode.Title, Group = GroupMode.RankAchieved };

            matchingPlain = new BeatmapCarouselFilterMatching(() => plainSearchCriteria);
            matchingUnfiltered = new BeatmapCarouselFilterMatching(() => unfilteredCriteria);
            sortingTitle = new BeatmapCarouselFilterSorting(() => sortTitleCriteria);
            sortingBpm = new BeatmapCarouselFilterSorting(() => sortBpmCriteria);
            sortingDifficulty = new BeatmapCarouselFilterSorting(() => sortDifficultyCriteria);

            groupingNone = new BeatmapCarouselFilterGrouping
            {
                GetCriteria = () => groupNoneCriteria,
                GetCollections = () => new List<BeatmapCollection>(),
                GetLocalUserTopRanks = _ => topRanks,
                GetFavouriteBeatmapSets = () => new HashSet<int>(),
            };

            groupingDateAdded = new BeatmapCarouselFilterGrouping
            {
                GetCriteria = () => groupDateAddedCriteria,
                GetCollections = () => new List<BeatmapCollection>(),
                GetLocalUserTopRanks = _ => topRanks,
                GetFavouriteBeatmapSets = () => new HashSet<int>(),
            };

            groupingRank = new BeatmapCarouselFilterGrouping
            {
                GetCriteria = () => groupRankCriteria,
                GetCollections = () => new List<BeatmapCollection>(),
                GetLocalUserTopRanks = _ => topRanks,
                GetFavouriteBeatmapSets = () => new HashSet<int>(),
            };

            preSortedItems = sortingTitle.Run(new List<CarouselItem>(baselineItems), CancellationToken.None).GetAwaiter().GetResult();
        }

        [Benchmark]
        public int FilterMatchingPlainSearch10k()
            => matchingPlain.Run(baselineItems, CancellationToken.None).GetAwaiter().GetResult().Count;

        [Benchmark]
        public int FilterMatchingUnfiltered10k()
            => matchingUnfiltered.Run(baselineItems, CancellationToken.None).GetAwaiter().GetResult().Count;

        [Benchmark]
        public int FilterSortingTitleGrouped10k()
            => sortingTitle.Run(new List<CarouselItem>(baselineItems), CancellationToken.None).GetAwaiter().GetResult().Count;

        [Benchmark]
        public int FilterSortingBpmGrouped10k()
            => sortingBpm.Run(new List<CarouselItem>(baselineItems), CancellationToken.None).GetAwaiter().GetResult().Count;

        [Benchmark]
        public int FilterSortingDifficulty10k()
            => sortingDifficulty.Run(new List<CarouselItem>(baselineItems), CancellationToken.None).GetAwaiter().GetResult().Count;

        [Benchmark]
        public int FilterGroupingNone10k()
            => groupingNone.Run(preSortedItems, CancellationToken.None).GetAwaiter().GetResult().Count;

        [Benchmark]
        public int FilterGroupingDateAdded10k()
            => groupingDateAdded.Run(preSortedItems, CancellationToken.None).GetAwaiter().GetResult().Count;

        [Benchmark]
        public int FilterGroupingRankAchieved10k()
            => groupingRank.Run(preSortedItems, CancellationToken.None).GetAwaiter().GetResult().Count;
    }
}
