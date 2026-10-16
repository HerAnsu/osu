// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.IO;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Engines;
using osu.Framework.IO.Stores;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.IO;
using osu.Game.IO.Archives;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Scoring;
using osu.Game.Tests.Resources;

namespace osu.Game.Benchmarks
{
    public class BenchmarkBeatmapParsing : BenchmarkTest
    {
        private readonly MemoryStream beatmapStream = new MemoryStream();
        private readonly Consumer consumer = new Consumer();
        private Beatmap decodedBeatmap = null!;
        private FlatWorkingBeatmap workingBeatmap = null!;
        private IBeatmap playableBeatmap = null!;
        private readonly OsuRuleset osuRuleset = new OsuRuleset();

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
        }

        [Benchmark]
        public Beatmap BenchmarkBundledBeatmap()
        {
            beatmapStream.Seek(0, SeekOrigin.Begin);
            var reader = new LineBufferedReader(beatmapStream); // no disposal

            var decoder = Decoder.GetDecoder<Beatmap>(reader);
            return decoder.Decode(reader);
        }

        [Benchmark]
        public IBeatmap BenchmarkPlayableBeatmapLoad()
        {
            return workingBeatmap.GetPlayableBeatmap(osuRuleset.RulesetInfo);
        }

        [Benchmark]
        public void BenchmarkGetStatistics()
        {
            decodedBeatmap.GetStatistics().Consume(consumer);
        }

        [Benchmark]
        public void BenchmarkScoreProcessorApply()
        {
            var processor = osuRuleset.CreateScoreProcessor();
            processor.ApplyBeatmap(playableBeatmap);
        }

        [Benchmark]
        public void BenchmarkHealthProcessorApply()
        {
            var processor = osuRuleset.CreateHealthProcessor(playableBeatmap.HitObjects[0].StartTime);
            processor.ApplyBeatmap(playableBeatmap);
        }

        [Benchmark]
        public void BenchmarkSliderEventGeneration()
        {
            SliderEventGenerator.Generate(0, 500, 1.5, 25, 750, 4).Consume(consumer);
        }
    }
}
