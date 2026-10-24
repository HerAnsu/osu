// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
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

namespace osu.Game.Tests.Editing
{
    [TestFixture]
    public class BenchmarkEditorOperationsTest
    {
        private CheckTimeDistanceEquality timeDistanceCheck = null!;
        private BeatmapVerifierContext verifierContext = null!;

        private EditorBeatmap patcherBeatmap = null!;
        private LegacyEditorBeatmapPatcher patcher = null!;
        private byte[] currentBytes = null!;
        private byte[] patchBytes = null!;

        private EditorBeatmap bookmarksBeatmap = null!;
        private int[][] testBookmarkBatches = null!;
        private double[][] testPresetBatches = null!;

        private EditorBeatmap processorBeatmap = null!;
        private EditorBeatmapProcessor editorProcessor = null!;

        [SetUp]
        public void SetUp()
        {
            // 1. Setup TimeDistanceEquality check with 2,000 hit objects and realistic mixed rhythm (1/2, 1/4)
            timeDistanceCheck = new CheckTimeDistanceEquality();
            var checkObjects = new List<HitObject>(2000);
            double time = 0;
            for (int i = 0; i < 2000; i++)
            {
                // Alternating rhythm patterns (125ms stream, 250ms jumps)
                double delta = (i % 8 < 4) ? 125 : 250;
                time += delta;
                checkObjects.Add(new HitCircle
                {
                    StartTime = time,
                    Position = new Vector2((i * 45) % 512, (i * 35) % 384)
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

            // 3. Setup Bookmarks and SliderVelocityPresets deduplication batches
            bookmarksBeatmap = new EditorBeatmap(new OsuBeatmap
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo }
            });
            testBookmarkBatches = new int[20][];
            testPresetBatches = new double[20][];
            var rng = new Random(42);
            for (int b = 0; b < 20; b++)
            {
                testBookmarkBatches[b] = new int[100];
                testPresetBatches[b] = new double[50];
                for (int i = 0; i < 100; i++)
                    testBookmarkBatches[b][i] = rng.Next(0, 100000);
                for (int i = 0; i < 50; i++)
                    testPresetBatches[b][i] = Math.Round(rng.NextDouble() * 3.0 + 0.5, 2);
            }

            // 4. Setup EditorBeatmapProcessor with 1,000 hit objects and break periods
            var procObjects = new List<OsuHitObject>(1000);
            for (int i = 0; i < 1000; i++)
            {
                double t = i * 200;
                if (i >= 300) t += 10000; // Natural break gap
                if (i >= 700) t += 10000; // Second break gap
                procObjects.Add(new HitCircle { StartTime = t, Position = new Vector2(i % 512, 100) });
            }
            var procBeatmap = new OsuBeatmap
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo },
                HitObjects = procObjects
            };
            procBeatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            processorBeatmap = new EditorBeatmap(procBeatmap);
            editorProcessor = new EditorBeatmapProcessor(processorBeatmap, new OsuRuleset());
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

        private int runTimeDistanceCheck()
        {
            int count = 0;
            foreach (var issue in timeDistanceCheck.Run(verifierContext))
                count++;
            return count;
        }

        private void runPatch()
        {
            patcher.Patch(currentBytes, patchBytes);
        }

        private void runBookmarksAndPresets()
        {
            bookmarksBeatmap.Bookmarks.Clear();
            bookmarksBeatmap.SliderVelocityPresets.Clear();
            for (int b = 0; b < 20; b++)
            {
                bookmarksBeatmap.Bookmarks.AddRange(testBookmarkBatches[b]);
                bookmarksBeatmap.SliderVelocityPresets.AddRange(testPresetBatches[b]);
            }
        }

        private void runProcessorEdits()
        {
            for (int i = 0; i < 25; i++)
            {
                processorBeatmap.HitObjects[i * 20].StartTime += 5;
                editorProcessor.PostProcess();
                processorBeatmap.HitObjects[i * 20].StartTime -= 5;
                editorProcessor.PostProcess();
            }
        }

        private void runEncode()
        {
            using var ms = new MemoryStream();
            using var sw = new StreamWriter(ms);
            new LegacyBeatmapEncoder(patcherBeatmap.PlayableBeatmap, null, null).Encode(sw);
        }

        [Test]
        public void BenchmarkSuite()
        {
            // Warmup
            runTimeDistanceCheck();
            runPatch();
            runBookmarksAndPresets();
            runProcessorEdits();
            runEncode();

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            TestContext.Progress.WriteLine("===============================================================================");
            TestContext.Progress.WriteLine("  COMPREHENSIVE OSU! EDITOR BENCHMARK SUITE: EXECUTION TIME & GC ALLOCATIONS");
            TestContext.Progress.WriteLine("===============================================================================");

            // 1. TimeDistanceEqualityCheck
            long memBefore = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();
            int issues = runTimeDistanceCheck();
            sw.Stop();
            long memAllocated = GC.GetAllocatedBytesForCurrentThread() - memBefore;
            TestContext.Progress.WriteLine($"[1] CheckTimeDistanceEquality (2,000 objects with mixed 1/2 & 1/4 rhythm):");
            TestContext.Progress.WriteLine($"    Time: {sw.Elapsed.TotalMilliseconds:F3} ms");
            TestContext.Progress.WriteLine($"    Memory: {memAllocated:N0} bytes ({memAllocated / 1024.0:F2} KB)");
            TestContext.Progress.WriteLine($"    Issues detected: {issues}");

            // 2. LegacyEditorBeatmapPatch
            memBefore = GC.GetAllocatedBytesForCurrentThread();
            sw.Restart();
            for (int i = 0; i < 5; i++)
                runPatch();
            sw.Stop();
            memAllocated = GC.GetAllocatedBytesForCurrentThread() - memBefore;
            TestContext.Progress.WriteLine($"[2] LegacyEditorBeatmapPatch (1,000 objects x 5 Undo/Redo cycles):");
            TestContext.Progress.WriteLine($"    Time: {sw.Elapsed.TotalMilliseconds:F3} ms");
            TestContext.Progress.WriteLine($"    Memory: {memAllocated:N0} bytes ({memAllocated / 1024.0:F2} KB)");

            // 3. Bookmarks and Presets Deduplication
            memBefore = GC.GetAllocatedBytesForCurrentThread();
            sw.Restart();
            for (int i = 0; i < 10; i++)
                runBookmarksAndPresets();
            sw.Stop();
            memAllocated = GC.GetAllocatedBytesForCurrentThread() - memBefore;
            TestContext.Progress.WriteLine($"[3] Bookmarks & SV Presets (20 batches x 100 bookmarks + 50 presets x 10 passes):");
            TestContext.Progress.WriteLine($"    Time: {sw.Elapsed.TotalMilliseconds:F3} ms");
            TestContext.Progress.WriteLine($"    Memory: {memAllocated:N0} bytes ({memAllocated / 1024.0:F2} KB)");

            // 4. EditorBeatmapProcessor HitObject mutation & Break generation
            memBefore = GC.GetAllocatedBytesForCurrentThread();
            sw.Restart();
            runProcessorEdits();
            sw.Stop();
            memAllocated = GC.GetAllocatedBytesForCurrentThread() - memBefore;
            TestContext.Progress.WriteLine($"[4] EditorBeatmapProcessor PostProcess (1,000 objects x 50 edit mutations):");
            TestContext.Progress.WriteLine($"    Time: {sw.Elapsed.TotalMilliseconds:F3} ms");
            TestContext.Progress.WriteLine($"    Memory: {memAllocated:N0} bytes ({memAllocated / 1024.0:F2} KB)");

            // 5. LegacyBeatmapEncoder Encode
            memBefore = GC.GetAllocatedBytesForCurrentThread();
            sw.Restart();
            for (int i = 0; i < 10; i++)
                runEncode();
            sw.Stop();
            memAllocated = GC.GetAllocatedBytesForCurrentThread() - memBefore;
            TestContext.Progress.WriteLine($"[5] LegacyBeatmapEncoder Encode (1,000 objects x 10 passes):");
            TestContext.Progress.WriteLine($"    Time: {sw.Elapsed.TotalMilliseconds:F3} ms");
            TestContext.Progress.WriteLine($"    Memory: {memAllocated:N0} bytes ({memAllocated / 1024.0:F2} KB)");

            TestContext.Progress.WriteLine("===============================================================================");

            Assert.Pass();
        }
    }
}
