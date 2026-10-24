// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using BenchmarkDotNet.Attributes;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Edit.Checks;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Edit;
using osu.Game.Tests.Beatmaps;
using osuTK;

namespace osu.Game.Benchmarks
{
    public class BenchmarkEditorOperations : BenchmarkTest
    {
        private CheckTimeDistanceEquality timeDistanceCheck = null!;
        private BeatmapVerifierContext verifierContext = null!;

        private EditorBeatmap patcherBeatmap = null!;
        private LegacyEditorBeatmapPatcher patcher = null!;
        private byte[] currentBytes = null!;
        private byte[] patchBytes = null!;

        private EditorBeatmap bookmarksBeatmap = null!;
        private int[][] testBookmarkBatches = null!;

        public override void SetUp()
        {
            base.SetUp();

            // 1. Setup TimeDistanceEquality check with 1,500 hit objects
            timeDistanceCheck = new CheckTimeDistanceEquality();
            var checkObjects = new List<HitObject>(1500);
            for (int i = 0; i < 1500; i++)
            {
                checkObjects.Add(new HitCircle
                {
                    StartTime = i * 250,
                    Position = new Vector2((i * 40) % 512, 192)
                });
            }
            var checkBeatmap = new Beatmap<HitObject> { HitObjects = checkObjects };
            verifierContext = new BeatmapVerifierContext(checkBeatmap, new TestWorkingBeatmap(checkBeatmap), DifficultyRating.Easy);

            // 2. Setup LegacyEditorBeatmapPatcher with 1,000 hit objects
            var currentObjects = new List<OsuHitObject>(1000);
            var patchObjects = new List<OsuHitObject>(1000);

            for (int i = 0; i < 1000; i++)
            {
                currentObjects.Add(new HitCircle { StartTime = i * 200, Position = new Vector2(i % 512, 100) });
                // Simulate modification of every 10th object
                patchObjects.Add(new HitCircle { StartTime = i * 200 + (i % 10 == 0 ? 5 : 0), Position = new Vector2((i + (i % 10 == 0 ? 10 : 0)) % 512, 100) });
            }

            var initialBeatmap = new OsuBeatmap
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo },
                HitObjects = currentObjects
            };
            patcherBeatmap = new EditorBeatmap(initialBeatmap);
            patcher = new LegacyEditorBeatmapPatcher(patcherBeatmap);

            var incomingPatchBeatmap = new OsuBeatmap
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo },
                HitObjects = patchObjects
            };

            currentBytes = encode(initialBeatmap);
            patchBytes = encode(incomingPatchBeatmap);

            // 3. Setup Bookmarks deduplication batches
            bookmarksBeatmap = new EditorBeatmap(new OsuBeatmap
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo }
            });
            testBookmarkBatches = new int[50][];
            var rng = new Random(42);
            for (int b = 0; b < 50; b++)
            {
                testBookmarkBatches[b] = new int[100];
                for (int i = 0; i < 100; i++)
                    testBookmarkBatches[b][i] = rng.Next(0, 100000);
            }
        }

        private static byte[] encode(IBeatmap beatmap)
        {
            using (var encoded = new MemoryStream())
            {
                using (var sw = new StreamWriter(encoded))
                    new LegacyBeatmapEncoder(beatmap, null, null).Encode(sw);

                return encoded.ToArray();
            }
        }

        [Benchmark]
        public int BenchmarkTimeDistanceEqualityCheck()
        {
            int count = 0;
            foreach (var issue in timeDistanceCheck.Run(verifierContext))
                count++;
            return count;
        }

        [Benchmark]
        public void BenchmarkLegacyEditorBeatmapPatch()
        {
            patcher.Patch(currentBytes, patchBytes);
        }

        [Benchmark]
        public void BenchmarkBookmarksDeduplication()
        {
            bookmarksBeatmap.Bookmarks.Clear();
            for (int b = 0; b < 20; b++)
                bookmarksBeatmap.Bookmarks.AddRange(testBookmarkBatches[b]);
        }

        [Benchmark]
        public void BenchmarkLegacyBeatmapEncode()
        {
            using var sw = new StreamWriter(Stream.Null);
            new LegacyBeatmapEncoder(patcherBeatmap.PlayableBeatmap, null, null).Encode(sw);
        }

        [Test]
        public void RunDirectMetrics()
        {
            SetUp();

            // Warmup
            BenchmarkTimeDistanceEqualityCheck();
            BenchmarkLegacyEditorBeatmapPatch();
            BenchmarkBookmarksDeduplication();
            BenchmarkLegacyBeatmapEncode();

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            Console.WriteLine("=========================================================");
            Console.WriteLine("  BENCHMARK METRICS: TIME & ALLOCATIONS");
            Console.WriteLine("=========================================================");

            // 1. TimeDistanceEqualityCheck
            long memBefore = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();
            int issues = BenchmarkTimeDistanceEqualityCheck();
            sw.Stop();
            long memAllocated = GC.GetAllocatedBytesForCurrentThread() - memBefore;
            Console.WriteLine($"[1] CheckTimeDistanceEquality (1500 objects):");
            Console.WriteLine($"    Time: {sw.Elapsed.TotalMilliseconds:F3} ms ({sw.ElapsedTicks} ticks)");
            Console.WriteLine($"    Memory Allocated: {memAllocated:N0} bytes ({memAllocated / 1024.0:F2} KB)");
            Console.WriteLine($"    Issues: {issues}");

            // 2. LegacyEditorBeatmapPatch
            memBefore = GC.GetAllocatedBytesForCurrentThread();
            sw.Restart();
            for (int i = 0; i < 5; i++)
                BenchmarkLegacyEditorBeatmapPatch();
            sw.Stop();
            memAllocated = GC.GetAllocatedBytesForCurrentThread() - memBefore;
            Console.WriteLine($"[2] LegacyEditorBeatmapPatch (1000 objects x 5 passes):");
            Console.WriteLine($"    Time: {sw.Elapsed.TotalMilliseconds:F3} ms");
            Console.WriteLine($"    Memory Allocated: {memAllocated:N0} bytes ({memAllocated / 1024.0:F2} KB)");

            // 3. BookmarksDeduplication
            memBefore = GC.GetAllocatedBytesForCurrentThread();
            sw.Restart();
            for (int i = 0; i < 10; i++)
                BenchmarkBookmarksDeduplication();
            sw.Stop();
            memAllocated = GC.GetAllocatedBytesForCurrentThread() - memBefore;
            Console.WriteLine($"[3] BookmarksDeduplication (20 batches x 100 items x 10 passes):");
            Console.WriteLine($"    Time: {sw.Elapsed.TotalMilliseconds:F3} ms");
            Console.WriteLine($"    Memory Allocated: {memAllocated:N0} bytes ({memAllocated / 1024.0:F2} KB)");

            // 4. LegacyBeatmapEncoder.Encode
            memBefore = GC.GetAllocatedBytesForCurrentThread();
            sw.Restart();
            for (int i = 0; i < 10; i++)
                BenchmarkLegacyBeatmapEncode();
            sw.Stop();
            memAllocated = GC.GetAllocatedBytesForCurrentThread() - memBefore;
            Console.WriteLine($"[4] LegacyBeatmapEncode (1000 objects x 10 passes):");
            Console.WriteLine($"    Time: {sw.Elapsed.TotalMilliseconds:F3} ms");
            Console.WriteLine($"    Memory Allocated: {memAllocated:N0} bytes ({memAllocated / 1024.0:F2} KB)");
            Console.WriteLine("=========================================================");
        }
    }
}
