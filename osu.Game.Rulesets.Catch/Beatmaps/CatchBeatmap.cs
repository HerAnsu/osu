// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Localisation;
using osu.Game.Rulesets.Catch.Objects;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Rulesets.Catch.Beatmaps
{
    public class CatchBeatmap : Beatmap<CatchHitObject>
    {
        public override IEnumerable<BeatmapStatistic> GetStatistics()
        {
            int fruits = 0;
            int juiceStreams = 0;
            int bananaShowers = 0;

            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(HitObjects);
            for (int i = 0; i < span.Length; i++)
            {
                switch (span[i])
                {
                    case Fruit:
                        fruits++;
                        break;

                    case JuiceStream:
                        juiceStreams++;
                        break;

                    case BananaShower:
                        bananaShowers++;
                        break;
                }
            }

            int sum = Math.Max(1, fruits + juiceStreams);

            return new[]
            {
                new BeatmapStatistic
                {
                    Name = BeatmapStatisticStrings.Fruits,
                    Content = fruits.ToString(),
                    CreateIcon = () => new BeatmapStatisticIcon(BeatmapStatisticsIconType.Circles),
                    BarDisplayLength = fruits / (float)sum,
                },
                new BeatmapStatistic
                {
                    Name = BeatmapStatisticStrings.JuiceStreams,
                    Content = juiceStreams.ToString(),
                    CreateIcon = () => new BeatmapStatisticIcon(BeatmapStatisticsIconType.Sliders),
                    BarDisplayLength = juiceStreams / (float)sum,
                },
                new BeatmapStatistic
                {
                    Name = BeatmapStatisticStrings.BananaShowers,
                    Content = bananaShowers.ToString(),
                    CreateIcon = () => new BeatmapStatisticIcon(BeatmapStatisticsIconType.Spinners),
                    BarDisplayLength = Math.Min(bananaShowers / 10f, 1),
                }
            };
        }

        /// <summary>
        /// Enumerate all <see cref="PalpableCatchHitObject"/>s, sorted by their start times.
        /// </summary>
        /// <remarks>
        /// If multiple objects have the same start time, the ordering is preserved (it is a stable sorting).
        /// </remarks>
        public static List<PalpableCatchHitObject> GetPalpableObjects(IReadOnlyList<HitObject> hitObjects)
            => GetPalpableObjects(hitObjects, null);

        public static List<PalpableCatchHitObject> GetPalpableObjects(IReadOnlyList<HitObject> hitObjects, Predicate<PalpableCatchHitObject>? filter)
        {
            var list = new List<PalpableCatchHitObject>(hitObjects.Count);

            for (int i = 0; i < hitObjects.Count; i++)
            {
                var h = hitObjects[i];

                if (h is PalpableCatchHitObject palpable && (filter == null || filter(palpable)))
                    list.Add(palpable);

                var nested = h.NestedHitObjects;
                for (int j = 0; j < nested.Count; j++)
                {
                    if (nested[j] is PalpableCatchHitObject nestedPalpable && (filter == null || filter(nestedPalpable)))
                        list.Add(nestedPalpable);
                }
            }

            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list);
            bool isSorted = true;
            for (int i = 1; i < span.Length; i++)
            {
                if (span[i].StartTime < span[i - 1].StartTime)
                {
                    isSorted = false;
                    break;
                }
            }

            if (!isSorted)
                list.Sort(static (a, b) => a.StartTime.CompareTo(b.StartTime));

            return list;
        }

        public static IEnumerable<PalpableCatchHitObject> GetPalpableObjects(IEnumerable<HitObject> hitObjects)
        {
            if (hitObjects is IReadOnlyList<HitObject> list)
                return GetPalpableObjects(list);

            return hitObjects.SelectMany(selectPalpableObjects).OrderBy(h => h.StartTime);

            static IEnumerable<PalpableCatchHitObject> selectPalpableObjects(HitObject h)
            {
                if (h is PalpableCatchHitObject palpable)
                    yield return palpable;

                var nested = h.NestedHitObjects;
                for (int j = 0; j < nested.Count; j++)
                {
                    if (nested[j] is PalpableCatchHitObject nestedPalpable)
                        yield return nestedPalpable;
                }
            }
        }
    }
}
