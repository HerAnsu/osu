// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using BenchmarkDotNet.Attributes;
using osu.Framework.IO.Stores;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.Database;
using osu.Game.IO;
using osu.Game.IO.Archives;
using osu.Game.Models;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Osu;
using osu.Game.Skinning;
using osu.Game.Storyboards;
using osu.Game.Tests.Resources;

namespace osu.Game.Benchmarks
{
    /// <summary>
    /// End-to-end benchmarks covering real beatmap loading paths (stream decode with proper disposal,
    /// <see cref="WorkingBeatmapCache"/> cold/warm beatmap loads from storage, storyboard and skin config decoding,
    /// gameplay preparation, and ruleset lookup).
    /// </summary>
    public class BenchmarkBeatmapLoading : BenchmarkTest
    {
        private byte[] bundledOsuBytes = null!;
        private byte[] sampleManiaSkinBytes = null!;

        private TemporaryNativeStorage storage = null!;
        private RealmAccess realm = null!;
        private RealmRulesetStore rulesetStore = null!;
        private RealmFileStore fileStore = null!;
        private WorkingBeatmapCache workingBeatmapCache = null!;

        private BeatmapInfo importedBeatmapInfo = null!;
        private BeatmapSetInfo detachedSetWithoutFiles = null!;
        private BeatmapInfo detachedTargetWithoutFiles = null!;
        private WorkingBeatmapCache warmPanelWorkingBeatmapCache = null!;
        private RulesetInfo osuRulesetInfo = null!;

        private Func<BeatmapInfo, WorkingBeatmapCache, WorkingBeatmap> createWorkingBeatmap = null!;
        private Func<WorkingBeatmap, IBeatmap> invokeGetBeatmap = null!;
        private Func<WorkingBeatmap, Storyboard> invokeGetStoryboard = null!;
        private Func<BeatmapInfo, BeatmapSetInfo, BeatmapInfo?> cloneWithManagedSet = null!;
        private Func<BeatmapInfo, string, System.Collections.Generic.IList<RealmNamedFileUsage>, BeatmapInfo?> cloneWithCachedFiles = null!;
        private WorkingBeatmap warmWorkingBeatmap = null!;

        public override void SetUp()
        {
            using (var resources = new DllResourceStore(typeof(TestResources).Assembly))
            using (var archive = resources.GetStream("Resources/Archives/241526 Soleily - Renatus.osz"))
            using (var reader = new ZipArchiveReader(archive))
            using (var osuStream = reader.GetStream("Soleily - Renatus (Gamu) [Insane].osu"))
            using (var ms = new MemoryStream())
            {
                osuStream.CopyTo(ms);
                bundledOsuBytes = ms.ToArray();
            }

            storage = new TemporaryNativeStorage("real-beatmap-load-benchmark");
            storage.DeleteDirectory(string.Empty);

            realm = new RealmAccess(storage, OsuGameBase.CLIENT_DATABASE_FILENAME);
            rulesetStore = new RealmRulesetStore(realm, storage);
            Decoder.RegisterDependencies(rulesetStore);

            fileStore = new RealmFileStore(realm, storage);
            var importer = new BeatmapImporter(storage, realm);

            using var archiveStream = TestResources.GetTestBeatmapStream();
            var importedSet = importer.Import(new ImportTask(archiveStream, "241526 Soleily - Renatus.osz"))
                                      .GetAwaiter()
                                      .GetResult()!;

            Guid insaneId = importedSet.PerformRead(s =>
                (s.Beatmaps.FirstOrDefault(b => b.DifficultyName == "Insane") ?? s.Beatmaps.First()).ID);

            importedBeatmapInfo = realm.Run(r => r.Find<BeatmapInfo>(insaneId)!.Detach());
            osuRulesetInfo = new OsuRuleset().RulesetInfo;

            detachedSetWithoutFiles = realm.Run(r => r.Find<BeatmapSetInfo>(importedSet.ID)!.Detach());
            detachedTargetWithoutFiles = detachedSetWithoutFiles.Beatmaps.First(b => b.ID == insaneId);

            workingBeatmapCache = new WorkingBeatmapCache(null, null, null, fileStore.Store, null, null, realm);
            warmPanelWorkingBeatmapCache = new WorkingBeatmapCache(null, null, null, fileStore.Store, null, null, realm);
            _ = warmPanelWorkingBeatmapCache.GetPanelWorkingBeatmap(detachedTargetWithoutFiles).BackgroundFileHash;

            var workingType = typeof(WorkingBeatmapCache).GetNestedType("BeatmapManagerWorkingBeatmap", BindingFlags.NonPublic)
                              ?? throw new InvalidOperationException("BeatmapManagerWorkingBeatmap nested type not found.");
            var resourceProviderInterface = typeof(WorkingBeatmapCache).GetInterfaces().First(i => i.Name == "IBeatmapResourceProvider");
            var ctor = workingType.GetConstructor(new[] { typeof(BeatmapInfo), resourceProviderInterface })
                       ?? throw new InvalidOperationException("BeatmapManagerWorkingBeatmap constructor not found.");

            var infoParam = Expression.Parameter(typeof(BeatmapInfo), "info");
            var cacheParam = Expression.Parameter(typeof(WorkingBeatmapCache), "cache");
            var newExpr = Expression.Convert(Expression.New(ctor, infoParam, Expression.Convert(cacheParam, resourceProviderInterface)), typeof(WorkingBeatmap));
            createWorkingBeatmap = Expression.Lambda<Func<BeatmapInfo, WorkingBeatmapCache, WorkingBeatmap>>(newExpr, infoParam, cacheParam).Compile();

            var getBeatmapMethod = typeof(WorkingBeatmap).GetMethod("GetBeatmap", BindingFlags.Instance | BindingFlags.NonPublic)!;
            invokeGetBeatmap = (Func<WorkingBeatmap, IBeatmap>)Delegate.CreateDelegate(typeof(Func<WorkingBeatmap, IBeatmap>), getBeatmapMethod);

            var getStoryboardMethod = typeof(WorkingBeatmap).GetMethod("GetStoryboard", BindingFlags.Instance | BindingFlags.NonPublic)!;
            invokeGetStoryboard = (Func<WorkingBeatmap, Storyboard>)Delegate.CreateDelegate(typeof(Func<WorkingBeatmap, Storyboard>), getStoryboardMethod);

            var cloneManagedMethod = typeof(RealmObjectExtensions).GetMethod("CloneWithFiles", BindingFlags.Static | BindingFlags.NonPublic, new[] { typeof(BeatmapInfo), typeof(BeatmapSetInfo) })!;
            cloneWithManagedSet = (Func<BeatmapInfo, BeatmapSetInfo, BeatmapInfo?>)Delegate.CreateDelegate(typeof(Func<BeatmapInfo, BeatmapSetInfo, BeatmapInfo?>), cloneManagedMethod);

            var cloneCachedMethod = typeof(RealmObjectExtensions).GetMethod("CloneWithFiles", BindingFlags.Static | BindingFlags.NonPublic, new[] { typeof(BeatmapInfo), typeof(string), typeof(System.Collections.Generic.IList<RealmNamedFileUsage>) })!;
            cloneWithCachedFiles = (Func<BeatmapInfo, string, System.Collections.Generic.IList<RealmNamedFileUsage>, BeatmapInfo?>)Delegate.CreateDelegate(typeof(Func<BeatmapInfo, string, System.Collections.Generic.IList<RealmNamedFileUsage>, BeatmapInfo?>), cloneCachedMethod);

            warmWorkingBeatmap = createWorkingBeatmap(importedBeatmapInfo, workingBeatmapCache);
            _ = invokeGetBeatmap(warmWorkingBeatmap);

            sampleManiaSkinBytes = System.Text.Encoding.UTF8.GetBytes("""
                [General]
                Name: Test Skin
                Author: Author
                Version: 2.5

                [Colours]
                Combo1: 255,128,64
                SongSelectActiveText: 255,255,255

                [Mania]
                Keys: 4
                ColumnWidth: 30,30,30,30
                ColumnSpacing: 0,5,5,0
                ColumnLineWidth: 2,2,2,2,2
                BarlineHeight: 1.2
                HitPosition: 402
                LightPosition: 413
                ScorePosition: 325
                ComboPosition: 111
                JudgementLine: 1
                UpsideDown: 0
                NoteBodyStyle: Stretch
                """);
        }

        [Benchmark]
        public Beatmap DecodeBundledBeatmapStream()
        {
            using var ms = new MemoryStream(bundledOsuBytes, writable: false);
            using var reader = new LineBufferedReader(ms);
            return Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
        }

        [Benchmark]
        public IBeatmap WorkingBeatmapColdGetBeatmap()
        {
            var working = createWorkingBeatmap(importedBeatmapInfo, workingBeatmapCache);
            return invokeGetBeatmap(working);
        }

        [Benchmark]
        public IBeatmap WorkingBeatmapWarmGetBeatmap()
        {
            return invokeGetBeatmap(warmWorkingBeatmap);
        }

        [Benchmark]
        public Storyboard WorkingBeatmapColdGetStoryboard()
        {
            var working = createWorkingBeatmap(importedBeatmapInfo, workingBeatmapCache);
            return invokeGetStoryboard(working);
        }

        [Benchmark]
        public SkinConfiguration DecodeBeatmapSkinConfig()
        {
            using var ms = new MemoryStream(bundledOsuBytes, writable: false);
            using var reader = new LineBufferedReader(ms);
            return new LegacySkinDecoder().Decode(reader);
        }

        [Benchmark]
        public System.Collections.Generic.List<LegacyManiaSkinConfiguration> DecodeManiaSkinConfig()
        {
            using var ms = new MemoryStream(sampleManiaSkinBytes, writable: false);
            using var reader = new LineBufferedReader(ms);
            return new LegacyManiaSkinDecoder().Decode(reader);
        }

        [Benchmark]
        public IBeatmap WorkingBeatmapColdOpenForPlay()
        {
            var working = createWorkingBeatmap(importedBeatmapInfo, workingBeatmapCache);
            _ = invokeGetStoryboard(working);
            return working.GetPlayableBeatmap(osuRulesetInfo);
        }

        [Benchmark]
        public int RulesetStoreLookups1000()
        {
            int acc = 0;

            for (int i = 0; i < 200; i++)
            {
                acc += rulesetStore.GetRuleset(0)?.OnlineID ?? 0;
                acc += rulesetStore.GetRuleset(1)?.OnlineID ?? 0;
                acc += rulesetStore.GetRuleset(2)?.OnlineID ?? 0;
                acc += rulesetStore.GetRuleset(3)?.OnlineID ?? 0;
                acc += rulesetStore.GetRuleset("osu")?.OnlineID ?? 0;
            }

            return acc;
        }

        [Benchmark]
        public BeatmapInfo RealmFullDetachBeatmapById()
        {
            Guid id = detachedTargetWithoutFiles.ID;
            return realm.Run(r => r.Find<BeatmapInfo>(id)!.Detach());
        }

        [Benchmark]
        public BeatmapInfo RealmCloneWithFilesOnly()
        {
            Guid setId = detachedSetWithoutFiles.ID;
            return realm.Run(r => cloneWithManagedSet(detachedTargetWithoutFiles, r.Find<BeatmapSetInfo>(setId)!)!);
        }

        [Benchmark]
        public BeatmapInfo SiblingCloneWithCachedFilesMemory()
        {
            return cloneWithCachedFiles(detachedTargetWithoutFiles, detachedSetWithoutFiles.Hash, importedBeatmapInfo.BeatmapSet!.Files)!;
        }

        [Benchmark]
        public string? PanelWorkingBeatmapColdBackgroundHash()
        {
            workingBeatmapCache.Invalidate(detachedSetWithoutFiles);
            var panel = workingBeatmapCache.GetPanelWorkingBeatmap(detachedTargetWithoutFiles);
            return panel.BackgroundFileHash;
        }

        [Benchmark]
        public bool PanelWorkingBeatmapWarmBackgroundHash()
        {
            var panel = warmPanelWorkingBeatmapCache.GetPanelWorkingBeatmap(detachedTargetWithoutFiles);
            return panel.TryGetCachedBackgroundFileHash(out _);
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
