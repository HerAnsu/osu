// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using BenchmarkDotNet.Attributes;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.Database;
using osu.Game.IO;
using osu.Game.IO.Archives;
using osu.Game.IO.Legacy;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Osu;
using osu.Game.Scoring;
using osu.Game.Scoring.Legacy;
using osu.Game.Tests.Resources;
using SharpCompress.Compressors.LZMA;
using Decoder = osu.Game.Beatmaps.Formats.Decoder;

namespace osu.Game.Benchmarks
{
    public class BenchmarkArchiveAndExport : BenchmarkTest
    {
        private TemporaryNativeStorage storage = null!;
        private RealmAccess realm = null!;
        private RealmRulesetStore rulesetStore = null!;
        private BeatmapImporter beatmapImporter = null!;
        private LegacyBeatmapExporter beatmapExporter = null!;

        private byte[] renatusOszBytes = null!;
        private byte[][] batchOszBytes = null!;
        private BeatmapSetInfo exportedBeatmapSet = null!;

        private byte[] syntheticReplayBytes = null!;
        private FlatWorkingBeatmap replayWorkingBeatmap = null!;
        private TestLegacyScoreDecoder scoreDecoder = null!;

        public override void SetUp()
        {
            storage = new TemporaryNativeStorage("archive-export-benchmark");
            storage.DeleteDirectory(string.Empty);

            realm = new RealmAccess(storage, OsuGameBase.CLIENT_DATABASE_FILENAME);
            rulesetStore = new RealmRulesetStore(realm, storage);
            beatmapImporter = new BeatmapImporter(storage, realm);
            beatmapExporter = new LegacyBeatmapExporter(storage);

            using (var stream = TestResources.GetTestBeatmapStream())
            using (var ms = new MemoryStream())
            {
                stream.CopyTo(ms);
                renatusOszBytes = ms.ToArray();
            }

            // Import renatus.osz once for export benchmark.
            using (var ms = new MemoryStream(renatusOszBytes, writable: false))
            {
                var imported = beatmapImporter.Import(new ImportTask(ms, "renatus.osz"))
                                              .GetAwaiter()
                                              .GetResult()!;

                exportedBeatmapSet = imported.PerformRead(s => s.Beatmaps[0].Detach().BeatmapSet!);
            }

            // Prepare 8 unique .osz archives (each with unique beatmap contents and unique audio bytes) for batch import.
            batchOszBytes = new byte[8][];
            for (int i = 0; i < batchOszBytes.Length; i++)
                batchOszBytes[i] = createUniqueOszVariant(renatusOszBytes, i);

            // Prepare a synthetic .osr replay with 5,000 frames + 200 health graph points.
            using (var zipMs = new MemoryStream(renatusOszBytes, writable: false))
            using (var reader = new ZipArchiveReader(zipMs))
            using (var osuStream = reader.GetStream("Soleily - Renatus (Gamu) [Insane].osu"))
            using (var lbr = new LineBufferedReader(osuStream))
            {
                var beatmap = Decoder.GetDecoder<Beatmap>(lbr).Decode(lbr);
                replayWorkingBeatmap = new FlatWorkingBeatmap(beatmap);
            }

            scoreDecoder = new TestLegacyScoreDecoder(replayWorkingBeatmap);
            syntheticReplayBytes = buildSyntheticReplayBytes(5000, 200);
        }

        private static byte[] createUniqueOszVariant(byte[] sourceOsz, int variantIndex)
        {
            using var srcMs = new MemoryStream(sourceOsz, writable: false);
            using var srcZip = new ZipArchive(srcMs, ZipArchiveMode.Read);
            using var dstMs = new MemoryStream(sourceOsz.Length + 4096);

            using (var dstZip = new ZipArchive(dstMs, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var entry in srcZip.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name))
                        continue;

                    var dstEntry = dstZip.CreateEntry(entry.FullName, CompressionLevel.Fastest);

                    using var inStream = entry.Open();
                    using var outStream = dstEntry.Open();

                    if (entry.FullName.EndsWith(".osu", StringComparison.OrdinalIgnoreCase))
                    {
                        using var sr = new StreamReader(inStream, Encoding.UTF8);
                        string text = sr.ReadToEnd()
                                        .Replace("BeatmapSetID:241526", $"BeatmapSetID:{900000 + variantIndex}", StringComparison.Ordinal)
                                        .Replace("Version:", $"Version:V{variantIndex}_", StringComparison.Ordinal);
                        byte[] bytes = Encoding.UTF8.GetBytes(text);
                        outStream.Write(bytes, 0, bytes.Length);
                    }
                    else
                    {
                        inStream.CopyTo(outStream);
                    }
                }
            }

            return dstMs.ToArray();
        }

        private static byte[] buildSyntheticReplayBytes(int frameCount, int healthPoints)
        {
            var sb = new StringBuilder(frameCount * 24);
            for (int i = 0; i < frameCount; i++)
            {
                float x = 100 + (i * 7 % 312);
                float y = 80 + (i * 11 % 224);
                int buttons = (i & 3) == 0 ? 1 : 0;
                sb.Append("16|")
                  .Append(x.ToString("0.##", CultureInfo.InvariantCulture)).Append('|')
                  .Append(y.ToString("0.##", CultureInfo.InvariantCulture)).Append('|')
                  .Append(buttons).Append(',');
            }

            sb.Append("-12345|0|0|42,");

            byte[] rawReplayBytes = Encoding.UTF8.GetBytes(sb.ToString());
            byte[] compressedReplay;

            using (var compressedMs = new MemoryStream())
            {
                using (var lzma = LzmaStream.Create(new LzmaEncoderProperties(), false, compressedMs))
                {
                    compressedMs.Write(lzma.Properties, 0, lzma.Properties.Length);
                    long fileSize = rawReplayBytes.Length;
                    for (int i = 0; i < 8; i++)
                        compressedMs.WriteByte((byte)(fileSize >> (8 * i)));

                    lzma.Write(rawReplayBytes, 0, rawReplayBytes.Length);
                }

                compressedReplay = compressedMs.ToArray();
            }

            var healthSb = new StringBuilder(healthPoints * 14);
            for (int i = 0; i < healthPoints; i++)
                healthSb.Append(i * 500).Append('|').Append("0.95,");

            using var ms = new MemoryStream();
            using (var sw = new SerializationWriter(ms))
            {
                sw.Write((byte)0); // osu!
                sw.Write(LegacyScoreEncoder.LATEST_VERSION);
                sw.Write("fakehash");
                sw.Write("BenchmarkPlayer");
                sw.Write("scorehash");
                sw.Write((ushort)500);
                sw.Write((ushort)10);
                sw.Write((ushort)2);
                sw.Write((ushort)100);
                sw.Write((ushort)5);
                sw.Write((ushort)1);
                sw.Write(985000);
                sw.Write((ushort)450);
                sw.Write(false);
                sw.Write(0); // NoMod
                sw.Write(healthSb.ToString());
                sw.Write(DateTime.UtcNow);
                sw.WriteByteArray(compressedReplay);
                sw.Write(123456L);
                sw.WriteByteArray(Array.Empty<byte>());
            }

            return ms.ToArray();
        }

        [Benchmark]
        public long ZipArchiveReadCompressedOsz()
        {
            long totalBytes = 0;

            using var ms = new MemoryStream(renatusOszBytes, writable: false);
            using var reader = new ZipArchiveReader(ms, "renatus.osz");

            foreach (string filename in reader.Filenames)
            {
                using var stream = reader.GetStream(filename);
                totalBytes += stream.Length;
            }

            return totalBytes;
        }

        [Benchmark]
        public long LegacyBeatmapExportOsz()
        {
            using var output = new MemoryStream(renatusOszBytes.Length);
            beatmapExporter.ExportToStream(exportedBeatmapSet, output, null);
            return output.Length;
        }

        [Benchmark]
        public int BatchImport8Osz()
        {
            // Clean previously imported batch sets so every iteration performs a real 8-archive batch import.
            realm.Write(r =>
            {
                foreach (var set in r.All<BeatmapSetInfo>())
                {
                    if (set.ID == exportedBeatmapSet.ID)
                        continue;

                    foreach (var b in set.Beatmaps)
                    {
                        r.Remove(b.Metadata);
                        r.Remove(b);
                    }

                    r.Remove(set);
                }
            });

            var tasks = new ImportTask[batchOszBytes.Length];
            for (int i = 0; i < batchOszBytes.Length; i++)
                tasks[i] = new ImportTask(new MemoryStream(batchOszBytes[i], writable: false), $"batch_{i}.osz");

            var notification = new ProgressNotification();
            var imported = beatmapImporter.Import(notification, tasks, new ImportParameters { Batch = true })
                                          .GetAwaiter()
                                          .GetResult();

            int count = 0;
            foreach (var _ in imported)
                count++;

            return count;
        }

        [Benchmark]
        public int DecodeLegacyReplay5000Frames()
        {
            using var ms = new MemoryStream(syntheticReplayBytes, writable: false);
            var score = scoreDecoder.Parse(ms);
            return score.Replay.Frames.Count;
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            rulesetStore.Dispose();
            realm.Dispose();
            storage.Dispose();
        }

        private class TestLegacyScoreDecoder : LegacyScoreDecoder
        {
            private readonly WorkingBeatmap working;
            private readonly OsuRuleset osuRuleset = new OsuRuleset();

            public TestLegacyScoreDecoder(WorkingBeatmap working)
            {
                this.working = working;
            }

            protected override Ruleset GetRuleset(int rulesetId) => osuRuleset;

            protected override WorkingBeatmap GetBeatmap(string md5Hash) => working;
        }
    }
}
