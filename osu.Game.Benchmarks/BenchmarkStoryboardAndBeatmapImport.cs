// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Text;
using BenchmarkDotNet.Attributes;
using osu.Framework.Testing;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.IO;
using osu.Game.Models;
using osu.Game.Rulesets;
using osu.Game.Storyboards;
using osu.Game.Storyboards.Drawables;
using osu.Game.Tests.Resources;
using Decoder = osu.Game.Beatmaps.Formats.Decoder;

namespace osu.Game.Benchmarks
{
    public class BenchmarkStoryboardAndBeatmapImport : BenchmarkTest
    {
        private byte[] heavyStoryboardBytes = null!;
        private Storyboard decodedStoryboard = null!;
        private StoryboardTriggerController triggerController = null!;
        private readonly IFrameBasedClock clock = new FramedClock(new ManualClock());
        private BeatmapSetInfo storyboardBeatmapSet = null!;
        private string[] storyboardLookupPaths = null!;
        private string[] sampleFilenames = null!;

        private TemporaryNativeStorage storage = null!;
        private RealmAccess realm = null!;
        private RealmRulesetStore rulesetStore = null!;
        private BeatmapImporter beatmapImporter = null!;
        private byte[] renatusOszBytes = null!;

        public override void SetUp()
        {
            // 1. Build a realistic heavy .osb storyboard:
            //    30 variables, 5,000 sprites (~50,000 commands + 500 loops + 100 triggers) reusing 40 sprite textures.
            var sb = new StringBuilder(4 * 1024 * 1024);
            sb.AppendLine("[Variables]");

            for (int v = 0; v < 30; v++)
                sb.AppendLine($"$tex{v}=sb/particles/sprite_{v:D2}.png");

            sb.AppendLine("[Events]");
            sb.AppendLine("//Background and Video events");
            sb.AppendLine("0,0,\"bg.jpg\",0,0");

            for (int i = 0; i < 5000; i++)
            {
                int layer = i % 3 == 0 ? 0 : 3; // Background / Foreground
                int origin = i % 10;
                int texIdx = i % 30;
                double t0 = i * 20;

                // Mix of variable-referenced paths and literal paths (reusing textures like real storyboards).
                string path = (i & 1) == 0 ? $"\"$tex{texIdx}\"" : $"\"sb/particles/sprite_{texIdx:D2}.png\"";
                sb.AppendLine($"Sprite,{layer},{origin},{path},{320 + (i % 100)},{240 + (i % 80)}");

                sb.AppendLine($" F,0,{t0},{t0 + 200},0,1");
                sb.AppendLine($" F,0,{t0 + 800},{t0 + 1000},1,0");
                sb.AppendLine($" M,1,{t0},{t0 + 1000},{100 + (i % 400)},{50 + (i % 300)},{200 + (i % 300)},{150 + (i % 200)}");
                sb.AppendLine($" S,2,{t0},{t0 + 500},0.5,1.25");
                sb.AppendLine($" R,0,{t0},{t0 + 1000},0,1.57");
                sb.AppendLine($" C,0,{t0},{t0 + 500},255,128,64,64,128,255");

                if ((i % 10) == 0)
                {
                    sb.AppendLine($" L,{t0},4");
                    sb.AppendLine("  V,0,0,100,1,1,1.2,0.8");
                    sb.AppendLine("  P,0,0,100,A");
                }

                if ((i % 50) == 0)
                {
                    sb.AppendLine($" T,HitSoundSoftWhistle,{t0},{t0 + 2000}");
                    sb.AppendLine("  F,0,0,150,1,0");
                    sb.AppendLine("  S,0,0,150,1,1.5");
                }
            }

            heavyStoryboardBytes = Encoding.UTF8.GetBytes(sb.ToString());

            using (var ms = new MemoryStream(heavyStoryboardBytes, writable: false))
            using (var reader = new LineBufferedReader(ms))
                decodedStoryboard = Decoder.GetDecoder<Storyboard>(reader).Decode(reader);

            // Seed a BeatmapSetInfo with 500 files for storyboard path resolution benchmark.
            storyboardBeatmapSet = new BeatmapSetInfo();
            for (int i = 0; i < 500; i++)
            {
                string fakeHash = $"{i:x64}";
                storyboardBeatmapSet.Files.Add(new RealmNamedFileUsage(new RealmFile { Hash = fakeHash }, $"sb/particles/sprite_{i:D3}.png"));
            }

            decodedStoryboard.BeatmapInfo.BeatmapSet = storyboardBeatmapSet;
            decodedStoryboard.BeatmapInfo.Metadata.BackgroundFile = "bg.jpg";

            storyboardLookupPaths = new string[500];
            for (int i = 0; i < 500; i++)
                storyboardLookupPaths[i] = (i & 3) == 0 ? $"sb/particles/sprite_{i:D3}" : $"sb/particles/sprite_{i:D3}.png";

            triggerController = new StoryboardTriggerController();

            sampleFilenames = new string[200];
            for (int i = 0; i < 200; i++)
                sampleFilenames[i] = (i % 5 == 0)
                    ? $"Artist: Name? / Track #{i} <Mix> *2026*.osb"
                    : $"Soleily - Renatus (Gamu) [Insane_{i}].osb";

            // 2. Setup Realm + BeatmapImporter + in-memory renatus.osz bytes.
            storage = new TemporaryNativeStorage("sb-import-benchmark");
            storage.DeleteDirectory(string.Empty);

            realm = new RealmAccess(storage, OsuGameBase.CLIENT_DATABASE_FILENAME);
            rulesetStore = new RealmRulesetStore(realm, storage);
            beatmapImporter = new BeatmapImporter(storage, realm);

            using (var stream = TestResources.GetTestBeatmapStream())
            using (var ms = new MemoryStream())
            {
                stream.CopyTo(ms);
                renatusOszBytes = ms.ToArray();
            }
        }

        [Benchmark]
        public Storyboard DecodeHeavyStoryboard()
        {
            using var ms = new MemoryStream(heavyStoryboardBytes, writable: false);
            using var reader = new LineBufferedReader(ms);
            return Decoder.GetDecoder<Storyboard>(reader).Decode(reader);
        }

        [Benchmark]
        public double ComputeStoryboardLifetimesAndBounds()
        {
            double sum = (decodedStoryboard.EarliestEventTime ?? 0) + (decodedStoryboard.LatestEventTime ?? 0);
            if (decodedStoryboard.HasDrawable)
                sum += 1;
            if (decodedStoryboard.ReplacesBackground)
                sum += 2;

            foreach (var layer in decodedStoryboard.Layers)
            {
                foreach (var element in layer.Elements)
                {
                    if (element is StoryboardSprite sprite)
                        sum += sprite.StartTime + sprite.EndTimeForDisplay;
                }
            }

            return sum;
        }

        [Benchmark]
        public int ApplyStoryboardTransforms1000Sprites()
        {
            int applied = 0;

            foreach (var layer in decodedStoryboard.Layers)
            {
                foreach (var element in layer.Elements)
                {
                    if (element is StoryboardSprite sprite)
                    {
                        var drawable = new DrawableStoryboardSprite(sprite)
                        {
                            Clock = clock
                        };
                        sprite.ApplyTransforms(drawable, triggerController);

                        if (++applied >= 1000)
                            return applied;
                    }
                }
            }

            return applied;
        }

        [Benchmark]
        public int StoryboardStoragePathLookup500()
        {
            int found = 0;

            for (int i = 0; i < storyboardLookupPaths.Length; i++)
            {
                if (decodedStoryboard.GetStoragePathFromStoryboardPath(storyboardLookupPaths[i]) != null)
                    found++;
            }

            return found;
        }

        [Benchmark]
        public int BeatmapImportFullOsz()
        {
            // Ensure each iteration performs a full fresh import rather than reusing an existing set.
            realm.Write(r =>
            {
                foreach (var set in r.All<BeatmapSetInfo>())
                {
                    foreach (var b in set.Beatmaps)
                    {
                        r.Remove(b.Metadata);
                        r.Remove(b);
                    }

                    r.Remove(set);
                }
            });

            using var ms = new MemoryStream(renatusOszBytes, writable: false);
            var imported = beatmapImporter.Import(new ImportTask(ms, "renatus.osz"))
                                          .GetAwaiter()
                                          .GetResult();

            return imported?.PerformRead(s => s.Beatmaps.Count) ?? 0;
        }

        [Benchmark]
        public int GetValidFilename200()
        {
            int totalLength = 0;

            for (int i = 0; i < sampleFilenames.Length; i++)
                totalLength += sampleFilenames[i].GetValidFilename().Length;

            return totalLength;
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            rulesetStore.Dispose();
            realm.Dispose();
            storage.Dispose();
        }
    }
}
