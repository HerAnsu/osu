// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BenchmarkDotNet.Attributes;
using Microsoft.Data.Sqlite;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Database;
using osu.Game.IO;
using osu.Game.IO.Legacy;
using osu.Game.Models;
using osu.Game.Replays;
using osu.Game.Replays.Legacy;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Scoring.Legacy;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;
using osu.Game.Utils;
using osuTK.Graphics;

namespace osu.Game.Benchmarks
{
    public class BenchmarkCodecsAndStorage : BenchmarkTest
    {
        private TemporaryNativeStorage storage = null!;
        private RealmAccess realm = null!;

        private string[] existingFilenames = null!;

        private Score scoreToEncode = null!;
        private IBeatmap scoreBeatmap = null!;

        private byte[] collectionDbBytes = null!;
        private LegacyCollectionImporter collectionImporter = null!;

        private LocalCachedBeatmapMetadataSource metadataSource = null!;
        private BeatmapInfo[] metadataLookupBeatmaps = null!;

        private LegacySkin skinToEncode = null!;

        public override void SetUp()
        {
            storage = new TemporaryNativeStorage("codecs-storage-benchmark");
            storage.DeleteDirectory(string.Empty);

            realm = new RealmAccess(storage, OsuGameBase.CLIENT_DATABASE_FILENAME);

            // 1. NamingUtils: 500 existing exports with conflicts.
            existingFilenames = Enumerable.Range(0, 500)
                                          .Select(i => i < 100
                                              ? (i == 0 ? "241526 Soleily - Renatus.osz" : $"241526 Soleily - Renatus ({i}).osz")
                                              : $"Other Beatmap {i}.osz")
                                          .ToArray();

            // 2. LegacyScoreEncoder: 5,000-frame replay + 500 health points.
            var ruleset = new OsuRuleset().RulesetInfo;
            var scoreInfo = TestResources.CreateTestScoreInfo(ruleset);
            scoreInfo.BeatmapInfo!.MD5Hash = "0123456789abcdef0123456789abcdef";
            scoreInfo.Statistics = new Dictionary<HitResult, int>
            {
                [HitResult.Great] = 500,
                [HitResult.Ok] = 10,
                [HitResult.Meh] = 2,
                [HitResult.Miss] = 1,
            };
            scoreInfo.HealthGraph = Enumerable.Range(0, 500)
                                              .Select(i => new HealthValue(i * 500, 0.5 + (i % 50) * 0.01))
                                              .ToList();

            var replay = new Replay();
            for (int i = 0; i < 5000; i++)
            {
                replay.Frames.Add(new LegacyReplayFrame(
                    i * 16,
                    100 + (i * 7 % 312),
                    80 + (i * 11 % 224),
                    (i & 3) == 0 ? ReplayButtonState.Left1 : ReplayButtonState.None));
            }

            scoreToEncode = new Score { ScoreInfo = scoreInfo, Replay = replay };
            scoreBeatmap = new Beatmap { BeatmapInfo = scoreInfo.BeatmapInfo };

            // 3. LegacyCollectionImporter: 10 collections x 400 MD5 hashes already present in Realm (merge / re-import).
            collectionImporter = new LegacyCollectionImporter(realm);
            collectionDbBytes = buildCollectionDb(collectionCount: 10, hashesPerCollection: 400);

            using (var ms = new MemoryStream(collectionDbBytes, writable: false))
                collectionImporter.Import(ms).GetAwaiter().GetResult();

            // 4. LocalCachedBeatmapMetadataSource: SQLite online.db (v4) with 2,000 beatmaps.
            createLocalMetadataSqliteDb(storage.GetFullPath("online.db", true), 2000);
            metadataSource = new LocalCachedBeatmapMetadataSource(storage);

            var set = new BeatmapSetInfo();
            metadataLookupBeatmaps = new BeatmapInfo[100];
            for (int i = 0; i < metadataLookupBeatmaps.Length; i++)
            {
                int id = i * 19 + 1;
                string sha = $"{id:x64}";
                set.Files.Add(new RealmNamedFileUsage(new RealmFile { Hash = sha }, $"map_{id}.osu"));

                metadataLookupBeatmaps[i] = new BeatmapInfo
                {
                    BeatmapSet = set,
                    Hash = sha,
                    MD5Hash = $"{id:x32}",
                };
            }

            // 5. LegacySkinEncoder: realistic skin decoded from skin.ini with General, Colours, Fonts, CatchTheBeat, and Mania 4K.
            const string sample_skin_ini = """
                [General]
                Name: Benchmark Skin
                Author: Mapper
                Version: latest
                SliderBallFlip: 1
                CursorRotate: 1
                CursorExpand: 0
                CursorCentre: 1
                HitCircleOverlayAboveNumber: 1
                AnimationFramerate: 60

                [Colours]
                Combo1: 255,128,64
                Combo2: 64,192,255
                Combo3: 180,255,96
                Combo4: 255,96,220
                SliderTrackOverride: 20,20,30
                SliderBorder: 255,255,255

                [Fonts]
                HitCirclePrefix: default
                HitCircleOverlap: 2

                [CatchTheBeat]
                HyperDash: 255,0,0

                [Mania]
                Keys: 4
                ColumnWidth: 35,35,35,35
                ColumnLineWidth: 2,2,2,2,2
                HitPosition: 402
                """;

            var skinInfo = new SkinInfo { Name = "Benchmark Skin", Creator = "Mapper" };
            using (var iniStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(sample_skin_ini)))
            using (var iniReader = new LineBufferedReader(iniStream))
            {
                skinToEncode = new LegacySkin(skinInfo, null!)
                {
                    Configuration = new LegacySkinDecoder().Decode(iniReader)
                };
            }
        }

        private static byte[] buildCollectionDb(int collectionCount, int hashesPerCollection)
        {
            using var ms = new MemoryStream();
            using (var sw = new SerializationWriter(ms, leaveOpen: true))
            {
                sw.Write(20240101);
                sw.Write(collectionCount);

                for (int c = 0; c < collectionCount; c++)
                {
                    sw.Write($"Collection {c}");
                    sw.Write(hashesPerCollection);

                    for (int h = 0; h < hashesPerCollection; h++)
                        sw.Write($"{c:x8}{h:x24}");
                }
            }

            return ms.ToArray();
        }

        private static void createLocalMetadataSqliteDb(string dbPath, int rowCount)
        {
            if (File.Exists(dbPath))
                File.Delete(dbPath);

            using var conn = new SqliteConnection($"Data Source={dbPath}");
            conn.Open();

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText =
                    """
                    CREATE TABLE schema_version (number INTEGER NOT NULL);
                    INSERT INTO schema_version (number) VALUES (4);

                    CREATE TABLE osu_beatmapsets (
                        beatmapset_id INTEGER PRIMARY KEY,
                        submit_date TEXT NOT NULL,
                        approved_date TEXT NOT NULL,
                        offset INTEGER NOT NULL
                    );

                    CREATE TABLE osu_beatmaps (
                        beatmap_id INTEGER PRIMARY KEY,
                        beatmapset_id INTEGER NOT NULL,
                        approved INTEGER NOT NULL,
                        user_id INTEGER NOT NULL,
                        checksum TEXT NOT NULL,
                        filename TEXT NOT NULL,
                        last_update TEXT NOT NULL
                    );

                    CREATE INDEX idx_beatmaps_checksum ON osu_beatmaps (checksum);
                    CREATE INDEX idx_beatmaps_filename ON osu_beatmaps (filename);

                    CREATE TABLE tags (id INTEGER PRIMARY KEY, name TEXT NOT NULL);
                    CREATE TABLE beatmap_tags (beatmap_id INTEGER NOT NULL, tag_id INTEGER NOT NULL);
                    CREATE INDEX idx_beatmap_tags_beatmap_id ON beatmap_tags (beatmap_id);

                    INSERT INTO tags (id, name) VALUES (1, 'tech'), (2, 'streams');
                    """;
                cmd.ExecuteNonQuery();
            }

            using var tx = conn.BeginTransaction();
            using var setCmd = conn.CreateCommand();
            setCmd.CommandText = "INSERT INTO osu_beatmapsets (beatmapset_id, submit_date, approved_date, offset) VALUES (@id, '2024-01-01T00:00:00Z', '2024-02-01T00:00:00Z', 0)";
            var setIdParam = setCmd.Parameters.Add("@id", SqliteType.Integer);

            using var mapCmd = conn.CreateCommand();
            mapCmd.CommandText = "INSERT INTO osu_beatmaps (beatmap_id, beatmapset_id, approved, user_id, checksum, filename, last_update) VALUES (@id, @setId, 1, 100, @md5, @fn, '2024-03-01T00:00:00Z')";
            var mapIdParam = mapCmd.Parameters.Add("@id", SqliteType.Integer);
            var mapSetIdParam = mapCmd.Parameters.Add("@setId", SqliteType.Integer);
            var md5Param = mapCmd.Parameters.Add("@md5", SqliteType.Text);
            var fnParam = mapCmd.Parameters.Add("@fn", SqliteType.Text);

            using var tagCmd = conn.CreateCommand();
            tagCmd.CommandText = "INSERT INTO beatmap_tags (beatmap_id, tag_id) VALUES (@id, 1)";
            var tagMapIdParam = tagCmd.Parameters.Add("@id", SqliteType.Integer);

            for (int i = 1; i <= rowCount; i++)
            {
                setIdParam.Value = i;
                setCmd.ExecuteNonQuery();

                mapIdParam.Value = i;
                mapSetIdParam.Value = i;
                md5Param.Value = $"{i:x32}";
                fnParam.Value = $"map_{i}.osu";
                mapCmd.ExecuteNonQuery();

                if ((i & 3) == 0)
                {
                    tagMapIdParam.Value = i;
                    tagCmd.ExecuteNonQuery();
                }
            }

            tx.Commit();
            SqliteConnection.ClearAllPools();
        }

        [Benchmark]
        public int NamingUtilsGetNextBestFilename100()
        {
            int totalLen = 0;

            for (int i = 0; i < 100; i++)
            {
                string next = NamingUtils.GetNextBestFilename(existingFilenames, "241526 Soleily - Renatus.osz");
                totalLen += next.Length;
            }

            return totalLen;
        }

        [Benchmark]
        public long EncodeLegacyReplay5000Frames()
        {
            using var ms = new MemoryStream(65536);
            new LegacyScoreEncoder(scoreToEncode, scoreBeatmap).Encode(ms, leaveOpen: true);
            return ms.Length;
        }

        [Benchmark]
        public int ReimportCollections10x400()
        {
            using var ms = new MemoryStream(collectionDbBytes, writable: false);
            collectionImporter.Import(ms).GetAwaiter().GetResult();
            return collectionDbBytes.Length;
        }

        [Benchmark]
        public int LocalMetadataCacheLookup100()
        {
            int hits = 0;

            for (int i = 0; i < metadataLookupBeatmaps.Length; i++)
            {
                if (metadataSource.TryLookup(metadataLookupBeatmaps[i], out _))
                    hits++;
            }

            return hits;
        }

        [Benchmark]
        public long EncodeLegacySkinIni500()
        {
            long totalChars = 0;
            var encoder = new LegacySkinEncoder(skinToEncode);

            for (int i = 0; i < 500; i++)
            {
                using var sw = new StringWriter();
                encoder.Encode(sw);
                totalChars += sw.GetStringBuilder().Length;
            }

            return totalChars;
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            metadataSource.Dispose();
            SqliteConnection.ClearAllPools();
            realm.Dispose();
            storage.Dispose();
        }
    }
}
