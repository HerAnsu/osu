// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Extensions;
using osu.Framework.Platform;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Database;
using osu.Game.Rulesets.Osu;
using osu.Game.Tests.Resources;
using osu.Game.Tests.Visual;

namespace osu.Game.Tests.Beatmaps
{
    [HeadlessTest]
    public partial class WorkingBeatmapManagerTest : OsuTestScene
    {
        private BeatmapManager beatmaps = null!;

        private BeatmapSetInfo importedSet = null!;

        [BackgroundDependencyLoader]
        private void load(GameHost host, AudioManager audio)
        {
            Dependencies.Cache(beatmaps = new BeatmapManager(LocalStorage, Realm, null, audio, Resources, host, Beatmap.Default));
        }

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("import beatmap", () =>
            {
                beatmaps.Import(TestResources.GetQuickTestBeatmapForImport()).WaitSafely();
                importedSet = beatmaps.GetAllUsableBeatmapSets().First();
            });
        }

        [Test]
        public void TestGetWorkingBeatmap() => AddStep("run test", () =>
        {
            Assert.That(beatmaps.GetWorkingBeatmap(importedSet.Beatmaps.First()), Is.Not.Null);
        });

        [Test]
        public void TestCachedRetrievalNoFiles() => AddStep("run test", () =>
        {
            var beatmap = importedSet.Beatmaps.First();

            Assert.That(beatmap.BeatmapSet?.Files, Is.Empty);

            var first = beatmaps.GetWorkingBeatmap(beatmap);
            var second = beatmaps.GetWorkingBeatmap(beatmap);

            Assert.That(first, Is.SameAs(second));
            Assert.That(first.BeatmapInfo.BeatmapSet?.Files, Has.Count.GreaterThan(0));
        });

        [Test]
        public void TestCachedRetrievalWithFiles() => AddStep("run test", () =>
        {
            var beatmap = Realm.Run(r => r.Find<BeatmapInfo>(importedSet.Beatmaps.First().ID)!.Detach());

            Assert.That(beatmap.BeatmapSet?.Files, Has.Count.GreaterThan(0));

            var first = beatmaps.GetWorkingBeatmap(beatmap);
            var second = beatmaps.GetWorkingBeatmap(beatmap);

            Assert.That(first, Is.SameAs(second));
            Assert.That(first.BeatmapInfo.BeatmapSet?.Files, Has.Count.GreaterThan(0));
        });

        [Test]
        public void TestForcedRefetchRetrievalNoFiles() => AddStep("run test", () =>
        {
            var beatmap = importedSet.Beatmaps.First();

            Assert.That(beatmap.BeatmapSet?.Files, Is.Empty);

            var first = beatmaps.GetWorkingBeatmap(beatmap);
            var second = beatmaps.GetWorkingBeatmap(beatmap, true);
            Assert.That(first, Is.Not.SameAs(second));
        });

        [Test]
        public void TestForcedRefetchRetrievalWithFiles() => AddStep("run test", () =>
        {
            var beatmap = Realm.Run(r => r.Find<BeatmapInfo>(importedSet.Beatmaps.First().ID)!.Detach());

            Assert.That(beatmap.BeatmapSet?.Files, Has.Count.GreaterThan(0));

            var first = beatmaps.GetWorkingBeatmap(beatmap);
            var second = beatmaps.GetWorkingBeatmap(beatmap, true);
            Assert.That(first, Is.Not.SameAs(second));
        });

        [Test]
        public void TestSavePreservesCollections() => AddStep("run test", () =>
        {
            var beatmap = Realm.Run(r => r.Find<BeatmapInfo>(importedSet.Beatmaps.First().ID)!.Detach());

            var working = beatmaps.GetWorkingBeatmap(beatmap);

            Assert.That(working.BeatmapInfo.BeatmapSet?.Files, Has.Count.GreaterThan(0));

            string initialHash = working.BeatmapInfo.MD5Hash;

            var preserveCollection = new BeatmapCollection("test contained");
            preserveCollection.BeatmapMD5Hashes.Add(initialHash);

            var noNewCollection = new BeatmapCollection("test not contained");

            Realm.Write(r =>
            {
                r.Add(preserveCollection);
                r.Add(noNewCollection);
            });

            Assert.That(preserveCollection.BeatmapMD5Hashes, Does.Contain(initialHash));
            Assert.That(noNewCollection.BeatmapMD5Hashes, Does.Not.Contain(initialHash));

            beatmaps.Save(working.BeatmapInfo, working.GetPlayableBeatmap(new OsuRuleset().RulesetInfo));

            string finalHash = working.BeatmapInfo.MD5Hash;

            Assert.That(finalHash, Is.Not.SameAs(initialHash));

            Assert.That(preserveCollection.BeatmapMD5Hashes, Does.Not.Contain(initialHash));
            Assert.That(preserveCollection.BeatmapMD5Hashes, Does.Contain(finalHash));
            Assert.That(noNewCollection.BeatmapMD5Hashes, Does.Not.Contain(finalHash));
        });

        [Test]
        public void TestCloneWithFilesPreservesDetachedData() => AddStep("run test", () =>
        {
            var beatmap = importedSet.Beatmaps.First();
            Assert.That(beatmap.BeatmapSet?.Files, Is.Empty);

            BeatmapInfo? cloned = Realm.Run(r =>
            {
                var managedSet = r.Find<BeatmapSetInfo>(importedSet.ID)!;
                return beatmap.CloneWithFiles(managedSet);
            });

            Assert.That(cloned, Is.Not.Null);
            Assert.That(cloned!.IsManaged, Is.False);
            Assert.That(cloned.BeatmapSet, Is.Not.SameAs(importedSet));
            Assert.That(cloned.BeatmapSet!.Files, Has.Count.GreaterThan(0));
            Assert.That(cloned.BeatmapSet.Beatmaps, Has.Count.EqualTo(importedSet.Beatmaps.Count));
            Assert.That(importedSet.Files, Is.Empty);

            // Stale detached snapshot (mismatched set hash) must return null and fall back safely to full detach.
            cloned.BeatmapSet.Hash = "stale-hash";
            BeatmapInfo? staleResult = Realm.Run(r =>
            {
                var managedSet = r.Find<BeatmapSetInfo>(importedSet.ID)!;
                return cloned.CloneWithFiles(managedSet);
            });
            Assert.That(staleResult, Is.Null);
        });

        [Test]
        public void TestPanelWorkingBeatmapResolvesBackgroundAndCachesHash() => AddStep("run test", () =>
        {
            var beatmap = importedSet.Beatmaps.First();
            Assert.That(beatmap.BeatmapSet?.Files, Is.Empty);
            Assert.That(beatmap.Metadata.BackgroundFile, Is.Not.Null.And.Not.Empty);

            string? expectedHash = Realm.Run(r => r.Find<BeatmapSetInfo>(importedSet.ID)?.GetFile(beatmap.Metadata.BackgroundFile)?.File.Hash);
            Assert.That(expectedHash, Is.Not.Null.And.Not.Empty);

            // Simulate a cold carousel miss (where WorkingBeatmap is not already alive in fastWorkingCache).
            ((IWorkingBeatmapCache)beatmaps).Invalidate(importedSet);

            var panelWorking1 = beatmaps.GetPanelWorkingBeatmap(beatmap);
            Assert.That(panelWorking1.BeatmapSetInfo.Files, Is.Empty);
            Assert.That(panelWorking1.TryGetCachedBackgroundFileHash(out _), Is.False);

            Assert.That(panelWorking1.BackgroundFileHash, Is.EqualTo(expectedHash));
            Assert.That(panelWorking1.BeatmapSetInfo.Files, Is.Empty);
            Assert.That(importedSet.Files, Is.Empty);

            // Next panel wrapper reuses cached hash without touching Realm.
            var panelWorking2 = beatmaps.GetPanelWorkingBeatmap(beatmap);
            Assert.That(panelWorking2.TryGetCachedBackgroundFileHash(out string? cachedHash), Is.True);
            Assert.That(cachedHash, Is.EqualTo(expectedHash));

            // Invalidating clears cached background hash as well.
            ((IWorkingBeatmapCache)beatmaps).Invalidate(importedSet);
            var panelWorking3 = beatmaps.GetPanelWorkingBeatmap(beatmap);
            Assert.That(panelWorking3.TryGetCachedBackgroundFileHash(out _), Is.False);

            // Once full WorkingBeatmap is cached, GetPanelWorkingBeatmap reuses it cleanly.
            var fullWorking = beatmaps.GetWorkingBeatmap(beatmap);
            var panelFromFull = beatmaps.GetPanelWorkingBeatmap(beatmap);
            Assert.That(panelFromFull, Is.SameAs(fullWorking));
        });

        [Test]
        public void TestSiblingDifficultyReusesSetFilesCache() => AddStep("run test", () =>
        {
            Assert.That(importedSet.Beatmaps.Count, Is.GreaterThanOrEqualTo(2));

            var firstDiff = importedSet.Beatmaps[0];
            var secondDiff = importedSet.Beatmaps[1];

            Assert.That(firstDiff.BeatmapSet?.Files, Is.Empty);
            Assert.That(secondDiff.BeatmapSet?.Files, Is.Empty);

            // Seed cache via first difficulty, then retrieve second difficulty cleanly.
            var firstWorking = beatmaps.GetWorkingBeatmap(firstDiff);
            int expectedFileCount = firstWorking.BeatmapSetInfo.Files.Count;
            Assert.That(expectedFileCount, Is.GreaterThan(0));

            var secondWorking = beatmaps.GetWorkingBeatmap(secondDiff);
            Assert.That(secondWorking, Is.Not.SameAs(firstWorking));
            Assert.That(secondWorking.BeatmapSetInfo.Files, Has.Count.EqualTo(expectedFileCount));
            Assert.That(secondWorking.BeatmapSetInfo.Files, Is.Not.SameAs(firstWorking.BeatmapSetInfo.Files));
            Assert.That(importedSet.Files, Is.Empty);

            // Refetch invalidates sibling set files cache and still returns valid files.
            var refetchedSecond = beatmaps.GetWorkingBeatmap(secondDiff, refetch: true);
            Assert.That(refetchedSecond, Is.Not.SameAs(secondWorking));
            Assert.That(refetchedSecond.BeatmapSetInfo.Files, Has.Count.EqualTo(expectedFileCount));
        });

        [Test]
        public void TestNullDefaultBeatmapDoesNotThrow() => AddStep("run test", () =>
        {
            var cacheWithoutDefault = new WorkingBeatmapCache(null!, null!, null!, Resources, defaultBeatmap: null, realm: Realm);

            Assert.That(cacheWithoutDefault.GetPanelWorkingBeatmap(null), Is.Null);
            Assert.That(cacheWithoutDefault.GetWorkingBeatmap(null), Is.Null);
            Assert.That(cacheWithoutDefault.GetPanelWorkingBeatmap(importedSet.Beatmaps.First()), Is.Not.Null);
        });

        [Test]
        public void TestPersistentBackgroundHashCacheAndSetHashInvalidation()
        {
            Storage cacheStorage = null!;
            BeatmapInfo beatmap = null!;
            string expectedHash = null!;

            AddStep("resolve and flush persistent background cache", () =>
            {
                cacheStorage = LocalStorage.GetStorageForDirectory(@"test-bg-cache-" + Guid.NewGuid().ToString("N"));
                beatmap = importedSet.Beatmaps.First();
                expectedHash = Realm.Run(r => r.Find<BeatmapSetInfo>(importedSet.ID)?.GetFile(beatmap.Metadata.BackgroundFile)?.File.Hash)!;

                var seedingCache = new WorkingBeatmapCache(null!, null!, Resources, Resources, defaultBeatmap: null, realm: Realm, cacheStorage: cacheStorage);
                var panel = seedingCache.GetPanelWorkingBeatmap(beatmap);

                Assert.That(panel.BackgroundFileHash, Is.EqualTo(expectedHash));
                seedingCache.FlushBackgroundHashCache();
                Assert.That(cacheStorage.Exists(@"beatmap-backgrounds.v1.cache"), Is.True);
            });

            AddStep("verify cold cache loads without Realm and invalidates on SetHash mismatch", () =>
            {
                var offlineCache = new WorkingBeatmapCache(null!, null!, Resources, Resources, defaultBeatmap: null, realm: null, cacheStorage: cacheStorage);

                WorkingBeatmap panel = null!;
                string? loadedHash = null;

                // Constructor loads persistent cache on ThreadPool; wait briefly until loaded.
                for (int attempt = 0; attempt < 100; attempt++)
                {
                    panel = offlineCache.GetPanelWorkingBeatmap(beatmap);
                    if (panel.TryGetCachedBackgroundFileHash(out loadedHash))
                        break;

                    System.Threading.Thread.Sleep(10);
                }

                Assert.That(loadedHash, Is.EqualTo(expectedHash));

                // Mismatched BeatmapSet.Hash must bypass stale cache safely.
                var mutated = beatmap.Detach();
                mutated.BeatmapSet!.Hash = @"modified-set-hash";
                var mutatedPanel = offlineCache.GetPanelWorkingBeatmap(mutated);
                Assert.That(mutatedPanel.TryGetCachedBackgroundFileHash(out _), Is.False);
            });
        }
    }
}
