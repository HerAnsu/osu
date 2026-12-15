// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.IO;
using BenchmarkDotNet.Attributes;
using osu.Framework.IO.Stores;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.IO;
using osu.Game.IO.Archives;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Tests.Resources;

namespace osu.Game.Benchmarks
{
    public class BenchmarkGameplayOptimizations : BenchmarkTest
    {
        private readonly MemoryStream beatmapStream = new MemoryStream();
        private readonly MemoryStream encodeStream = new MemoryStream(65536);
        private Beatmap decodedBeatmap = null!;
        private FlatWorkingBeatmap workingBeatmap = null!;
        private IBeatmap playableBeatmap = null!;
        private readonly OsuRuleset osuRuleset = new OsuRuleset();

        private Slider[] sliders = null!;
        private SliderPath[] linearSliderPaths = null!;
        private HitSampleInfo[] samples = null!;
        private HitObject[] allHitObjects = null!;

        public override void SetUp()
        {
            using (var resources = new DllResourceStore(typeof(TestResources).Assembly))
            using (var archive = resources.GetStream("Resources/Archives/241526 Soleily - Renatus.osz"))
            using (var reader = new ZipArchiveReader(archive))
                reader.GetStream("Soleily - Renatus (Gamu) [Insane].osu").CopyTo(beatmapStream);

            beatmapStream.Seek(0, SeekOrigin.Begin);
            var bufferedReader = new LineBufferedReader(beatmapStream);
            decodedBeatmap = Decoder.GetDecoder<Beatmap>(bufferedReader).Decode(bufferedReader);
            workingBeatmap = new FlatWorkingBeatmap(decodedBeatmap);
            playableBeatmap = workingBeatmap.GetPlayableBeatmap(osuRuleset.RulesetInfo);

            var sliderList = new List<Slider>();
            var linearList = new List<SliderPath>();
            var sampleList = new List<HitSampleInfo>();
            var allObjectsList = new List<HitObject>();

            foreach (var obj in playableBeatmap.HitObjects)
            {
                allObjectsList.Add(obj);
                foreach (var s in obj.Samples)
                    sampleList.Add(s);

                foreach (var nested in obj.NestedHitObjects)
                    allObjectsList.Add(nested);

                if (obj is Slider slider)
                {
                    sliderList.Add(slider);

                    if (slider.Path.CalculatedPath.Count == 2)
                        linearList.Add(slider.Path);
                }
            }

            sliders = sliderList.ToArray();
            linearSliderPaths = linearList.Count > 0 ? linearList.ToArray() : new[] { sliders[0].Path };
            samples = sampleList.ToArray();
            allHitObjects = allObjectsList.ToArray();
        }

        [Benchmark]
        public Beatmap DecodeBeatmap()
        {
            beatmapStream.Seek(0, SeekOrigin.Begin);
            var reader = new LineBufferedReader(beatmapStream);
            var decoder = Decoder.GetDecoder<Beatmap>(reader);
            return decoder.Decode(reader);
        }

        [Benchmark]
        public long EncodeBeatmap()
        {
            encodeStream.SetLength(0);
            using (var writer = new StreamWriter(encodeStream, leaveOpen: true))
                new LegacyBeatmapEncoder(decodedBeatmap, null, null).Encode(writer);
            return encodeStream.Length;
        }

        [Benchmark]
        public IBeatmap GetPlayableBeatmap() => workingBeatmap.GetPlayableBeatmap(osuRuleset.RulesetInfo);

        [Benchmark]
        public double DifficultyCalculation()
        {
            var calculator = osuRuleset.CreateDifficultyCalculator(workingBeatmap);
            return calculator.Calculate().StarRating;
        }

        [Benchmark]
        public long ScoreProcessorApplyBeatmap()
        {
            var processor = osuRuleset.CreateScoreProcessor();
            processor.ApplyBeatmap(playableBeatmap);
            return processor.TotalScore.Value;
        }

        [Benchmark]
        public double HealthProcessorApplyBeatmap()
        {
            var processor = osuRuleset.CreateHealthProcessor(playableBeatmap.HitObjects[0].StartTime);
            processor.ApplyBeatmap(playableBeatmap);
            return processor.Health.Value;
        }

        [Benchmark]
        public double ControlPointBpmRange()
        {
            var cpi = decodedBeatmap.ControlPointInfo;
            double sum = 0;

            for (int i = 0; i < 1000; i++)
                sum += cpi.BPMMinimum + cpi.BPMMaximum;

            return sum;
        }

        [Benchmark]
        public float SliderPathLinearPositionAt()
        {
            float sum = 0;
            int pathCount = linearSliderPaths.Length;

            for (int i = 0; i < 10000; i++)
            {
                var p = linearSliderPaths[i % pathCount].PositionAt((i & 1023) * (1.0 / 1024.0));
                sum += p.X + p.Y;
            }

            return sum;
        }

        [Benchmark]
        public int SliderAuxiliaryAndSlidingSamples()
        {
            int total = 0;

            for (int i = 0; i < sliders.Length; i++)
            {
                total += sliders[i].AuxiliarySamples.Count;
                total += sliders[i].CreateSlidingSamples().Count;
            }

            return total;
        }

        [Benchmark]
        public int HitSampleLookupNames()
        {
            int count = 0;

            for (int pass = 0; pass < 10; pass++)
            {
                for (int i = 0; i < samples.Length; i++)
                {
                    foreach (string name in samples[i].LookupNames)
                        count += name.Length;
                }
            }

            return count;
        }

        [Benchmark]
        public int HitObjectLifetimeEntriesAndAllJudged()
        {
            int judgedCount = 0;

            for (int i = 0; i < allHitObjects.Length; i++)
            {
                var entry = new HitObjectLifetimeEntry(allHitObjects[i]);
                if (entry.AllJudged)
                    judgedCount++;
            }

            return judgedCount;
        }
    }
}
