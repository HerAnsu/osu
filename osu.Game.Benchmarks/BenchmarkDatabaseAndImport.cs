// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using BenchmarkDotNet.Attributes;
using osu.Framework.Input;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Input;
using osu.Game.Input.Bindings;
using osu.Game.IO.Archives;
using osu.Game.Rulesets;
using osu.Game.Tests.Resources;

namespace osu.Game.Benchmarks
{
    public class BenchmarkDatabaseAndImport : BenchmarkTest
    {
        private TemporaryNativeStorage storage = null!;
        private RealmAccess realm = null!;
        private RealmRulesetStore rulesetStore = null!;
        private RealmKeyBindingStore keyBindingStore = null!;
        private RealmFileStore fileStore = null!;
        private BeatmapImporter beatmapImporter = null!;
        private ModelManager<BeatmapSetInfo> modelManager = null!;
        private GlobalActionContainer globalBindings = null!;

        private BeatmapSetInfo importedBeatmapSet = null!;
        private List<BeatmapSetInfo> batchDeleteSets = null!;
        private List<BeatmapSetInfo> copyChangesDetachedSets = null!;
        private byte[] largeZipBytes = null!;

        public override void SetUp()
        {
            storage = new TemporaryNativeStorage("db-import-benchmark");
            storage.DeleteDirectory(string.Empty);

            realm = new RealmAccess(storage, OsuGameBase.CLIENT_DATABASE_FILENAME);
            rulesetStore = new RealmRulesetStore(realm, storage);
            fileStore = new RealmFileStore(realm, storage);
            beatmapImporter = new BeatmapImporter(storage, realm);
            modelManager = new ModelManager<BeatmapSetInfo>(storage, realm);

            globalBindings = new GlobalActionContainer(null);
            keyBindingStore = new RealmKeyBindingStore(realm, new ReadableKeyCombinationProvider());
            keyBindingStore.Register(globalBindings, rulesetStore.AvailableRulesets);

            // Seed 500 beatmap sets x 4 difficulties = 2,000 BeatmapInfo rows.
            realm.Write(r =>
            {
                var managedRulesets = r.All<RulesetInfo>().ToArray();

                for (int i = 0; i < 500; i++)
                {
                    var set = TestResources.CreateTestBeatmapSetInfo(4, managedRulesets);
                    set.OnlineID = 100_000 + i;
                    r.Add(set);
                }
            });

            // Import a real .osz so ComputeHash exercises real disk files in RealmFileStore.
            var liveImported = beatmapImporter.Import(new ImportTask(TestResources.GetTestBeatmapStream(), "renatus.osz"))
                                              .GetAwaiter()
                                              .GetResult()!;

            importedBeatmapSet = liveImported.PerformRead(s =>
            {
                // Keep Files populated for ComputeHash by detaching via BeatmapInfo.
                return s.Beatmaps[0].Detach().BeatmapSet!;
            });

            // Prepare 100 detached BeatmapSetInfo references for batched Delete/Undelete.
            batchDeleteSets = realm.Run(r => r.All<BeatmapSetInfo>().AsEnumerable().Take(100).Detach());

            // Prepare 50 detached BeatmapSetInfo copies for CopyChangesToRealm.
            copyChangesDetachedSets = realm.Run(r => r.All<BeatmapSetInfo>().AsEnumerable().Take(50).Detach());

            // Build an in-memory 500-file ZIP archive (representative of a typical .osk skin or storyboarded .osz).
            using (var ms = new MemoryStream())
            {
                using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
                {
                    byte[] payload = new byte[512];
                    new Random(42).NextBytes(payload);

                    for (int i = 0; i < 500; i++)
                    {
                        var entry = archive.CreateEntry($"assets/sprite_{i:D4}.png", CompressionLevel.NoCompression);
                        using var entryStream = entry.Open();
                        entryStream.Write(payload, 0, payload.Length);
                    }
                }

                largeZipBytes = ms.ToArray();
            }
        }

        [Benchmark]
        public int BulkDetach500BeatmapSets()
        {
            return realm.Run(r => r.All<BeatmapSetInfo>().Detach().Count);
        }

        [Benchmark]
        public void CopyChangesToRealm50Sets()
        {
            realm.Write(r =>
            {
                for (int i = 0; i < copyChangesDetachedSets.Count; i++)
                {
                    var detached = copyChangesDetachedSets[i];
                    var live = r.Find<BeatmapSetInfo>(detached.ID)!;
                    detached.CopyChangesToRealm(live);
                }
            });
        }

        [Benchmark]
        public void ColdStartupKeyBindingsRegister()
        {
            keyBindingStore.Register(globalBindings, rulesetStore.AvailableRulesets);
        }

        [Benchmark]
        public int ColdStartupRulesetStoreInit()
        {
            using var store = new RealmRulesetStore(realm, storage);
            return store.AvailableRulesets.Count();
        }

        [Benchmark]
        public void ColdStartupFileStoreCleanup()
        {
            fileStore.Cleanup();
        }

        [Benchmark]
        public long ZipArchiveExtract500Files()
        {
            long totalBytes = 0;

            using var reader = new ZipArchiveReader(new MemoryStream(largeZipBytes, writable: false), "skin.osk");

            foreach (string filename in reader.Filenames)
            {
                using var stream = reader.GetStream(filename);
                totalBytes += stream.Length;
            }

            return totalBytes;
        }

        [Benchmark]
        public string ComputeBeatmapSetHash()
        {
            return beatmapImporter.ComputeHash(importedBeatmapSet);
        }

        [Benchmark]
        public void BatchDeleteAndUndelete100Sets()
        {
            modelManager.Delete(batchDeleteSets, silent: true);
            modelManager.Undelete(batchDeleteSets, silent: true);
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
