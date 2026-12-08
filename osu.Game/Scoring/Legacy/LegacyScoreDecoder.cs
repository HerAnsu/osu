// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.IO.Legacy;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Replays;
using osu.Game.Replays.Legacy;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.Scoring;
using osuTK;
using SharpCompress.Compressors.LZMA;

namespace osu.Game.Scoring.Legacy
{
    public abstract class LegacyScoreDecoder
    {
        private IBeatmap currentBeatmap;
        private Ruleset currentRuleset;

        private long beatmapOffset;

        public Score Parse(Stream stream)
        {
            var score = new Score
            {
                Replay = new Replay()
            };

            WorkingBeatmap workingBeatmap;
            ScoreRank? decodedRank = null;

            using (SerializationReader sr = new SerializationReader(stream))
            {
                currentRuleset = GetRuleset(sr.ReadByte());
                var scoreInfo = new ScoreInfo { Ruleset = currentRuleset.RulesetInfo };

                score.ScoreInfo = scoreInfo;

                int version = sr.ReadInt32();

                scoreInfo.IsLegacyScore = version < LegacyScoreEncoder.FIRST_LAZER_VERSION;

                // TotalScoreVersion gets initialised to LATEST_VERSION.
                // In the case where the incoming score has either an osu!stable or old lazer version, we need
                // to mark it with the correct version increment to trigger reprocessing to new standardised scoring.
                scoreInfo.TotalScoreVersion = version < 30000002 ? 30000001 : version;

                string beatmapHash = sr.ReadString();

                workingBeatmap = GetBeatmap(beatmapHash);

                if (workingBeatmap is DummyWorkingBeatmap)
                    throw new BeatmapNotFoundException(beatmapHash);

                scoreInfo.User = new APIUser { Username = sr.ReadString() };

                // MD5Hash
                sr.ReadString();

                scoreInfo.SetCount300(sr.ReadUInt16());
                scoreInfo.SetCount100(sr.ReadUInt16());
                scoreInfo.SetCount50(sr.ReadUInt16());
                scoreInfo.SetCountGeki(sr.ReadUInt16());
                scoreInfo.SetCountKatu(sr.ReadUInt16());
                scoreInfo.SetCountMiss(sr.ReadUInt16());

                scoreInfo.TotalScore = sr.ReadInt32();
                scoreInfo.MaxCombo = sr.ReadUInt16();

                /* score.Perfect = */
                sr.ReadBoolean();

                scoreInfo.Mods = currentRuleset.ConvertFromLegacyMods((LegacyMods)sr.ReadInt32()).ToArray();

                // lazer replays get a really high version number.
                if (version < LegacyScoreEncoder.FIRST_LAZER_VERSION)
                    scoreInfo.Mods = scoreInfo.Mods.Append(currentRuleset.CreateMod<ModClassic>()).ToArray();

                currentBeatmap = workingBeatmap.GetPlayableBeatmap(currentRuleset.RulesetInfo, scoreInfo.Mods);
                scoreInfo.BeatmapInfo = currentBeatmap.BeatmapInfo;

                // As this is baked into hitobject timing (see `LegacyBeatmapDecoder`) we also need to apply this to replay frame timing.
                beatmapOffset = currentBeatmap.BeatmapVersion < 5 ? LegacyBeatmapDecoder.EARLY_VERSION_TIMING_OFFSET : 0;

                score.ScoreInfo.HealthGraph = readHealthGraph(sr.ReadString());

                scoreInfo.Date = sr.ReadDateTime();

                byte[] compressedReplay = sr.ReadByteArray();

                if (version >= 20140721)
                    scoreInfo.LegacyOnlineID = sr.ReadInt64();
                else if (version >= 20121008)
                    scoreInfo.LegacyOnlineID = sr.ReadInt32();

                if (scoreInfo.LegacyOnlineID == 0)
                    scoreInfo.LegacyOnlineID = -1;

                byte[] compressedScoreInfo = null;

                if (version >= 30000001)
                    compressedScoreInfo = sr.ReadByteArray();

                if (compressedReplay?.Length > 0)
                    readCompressedData(compressedReplay, (reader, outSize) => readLegacyReplay(score.Replay, reader, outSize));

                if (compressedScoreInfo?.Length > 0)
                {
                    readCompressedData(compressedScoreInfo, (reader, _) =>
                    {
                        LegacyReplaySoloScoreInfo readScore = JsonConvert.DeserializeObject<LegacyReplaySoloScoreInfo>(reader.ReadToEnd());

                        Debug.Assert(readScore != null);

                        score.ScoreInfo.OnlineID = readScore.OnlineID;
                        score.ScoreInfo.Statistics = readScore.Statistics;
                        score.ScoreInfo.MaximumStatistics = readScore.MaximumStatistics;
                        score.ScoreInfo.Mods = readScore.Mods.Select(m => m.ToMod(currentRuleset)).ToArray();
                        score.ScoreInfo.ClientVersion = readScore.ClientVersion;
                        decodedRank = readScore.Rank;
                        if (readScore.UserID > 1)
                            score.ScoreInfo.RealmUser.OnlineID = readScore.UserID;

                        if (readScore.TotalScoreWithoutMods is long totalScoreWithoutMods)
                            score.ScoreInfo.TotalScoreWithoutMods = totalScoreWithoutMods;
                        else
                            PopulateTotalScoreWithoutMods(score.ScoreInfo);

                        score.ScoreInfo.Pauses.AddRange(readScore.Pauses);
                    });
                }
            }

            PopulateMaximumStatistics(score.ScoreInfo, workingBeatmap);

            if (score.ScoreInfo.IsLegacyScore)
                score.ScoreInfo.LegacyTotalScore = score.ScoreInfo.TotalScore;

            StandardisedScoreMigrationTools.UpdateToLatestScoring(score.ScoreInfo, workingBeatmap);

            if (decodedRank != null)
                score.ScoreInfo.Rank = decodedRank.Value;

            // before returning for database import, we must restore the database-sourced BeatmapInfo.
            // if not, the clone operation in GetPlayableBeatmap will cause a dereference and subsequent database exception.
            score.ScoreInfo.BeatmapInfo = workingBeatmap.BeatmapInfo;
            score.ScoreInfo.BeatmapHash = workingBeatmap.BeatmapInfo.Hash;

            return score;
        }

        private List<HealthValue> readHealthGraph(string graphData)
        {
            var result = new List<HealthValue>();

            if (string.IsNullOrWhiteSpace(graphData))
                return result;

            ReadOnlySpan<char> remaining = graphData.AsSpan();

            while (!remaining.IsEmpty)
            {
                int commaIndex = remaining.IndexOf(',');
                ReadOnlySpan<char> point;

                if (commaIndex < 0)
                {
                    point = remaining;
                    remaining = ReadOnlySpan<char>.Empty;
                }
                else
                {
                    point = remaining.Slice(0, commaIndex);
                    remaining = remaining.Slice(commaIndex + 1);
                }

                if (point.IsWhiteSpace())
                    continue;

                int pipeIndex = point.IndexOf('|');
                if (pipeIndex < 0)
                    throw new FormatException("Malformed health graph entry.");

                ReadOnlySpan<char> timeSpan = point.Slice(0, pipeIndex);
                ReadOnlySpan<char> healthSpan = point.Slice(pipeIndex + 1);

                int nextPipe = healthSpan.IndexOf('|');
                if (nextPipe >= 0)
                    healthSpan = healthSpan.Slice(0, nextPipe);

                result.Add(new HealthValue(
                    (float)decimal.Parse(timeSpan, CultureInfo.InvariantCulture),
                    (float)decimal.Parse(healthSpan, CultureInfo.InvariantCulture)));
            }

            return result;
        }

        private void readCompressedData(byte[] data, Action<StreamReader, long> readFunc)
        {
            using (var replayInStream = new MemoryStream(data))
            {
                byte[] properties = new byte[5];
                if (replayInStream.Read(properties, 0, 5) != 5)
                    throw new IOException("input .lzma is too short");

                long outSize = 0;

                for (int i = 0; i < 8; i++)
                {
                    int v = replayInStream.ReadByte();
                    if (v < 0)
                        throw new IOException("Can't Read 1");

                    outSize |= (long)(byte)v << (8 * i);
                }

                long compressedSize = replayInStream.Length - replayInStream.Position;

                using (var lzma = LzmaStream.Create(properties, replayInStream, compressedSize, outSize))
                using (var reader = new StreamReader(lzma))
                    readFunc(reader, outSize);
            }
        }

        /// <summary>
        /// Populates the <see cref="ScoreInfo.MaximumStatistics"/> for a given <see cref="ScoreInfo"/>.
        /// </summary>
        /// <param name="score">The score to populate the statistics of.</param>
        /// <param name="workingBeatmap">The corresponding <see cref="WorkingBeatmap"/>.</param>
        public static void PopulateMaximumStatistics(ScoreInfo score, WorkingBeatmap workingBeatmap)
        {
            Debug.Assert(score.BeatmapInfo != null);

            int maxStatsSum = 0;
            foreach (var kvp in score.MaximumStatistics)
                maxStatsSum += kvp.Value;

            if (maxStatsSum > 0)
                return;

            var rulesetInstance = score.Ruleset.GetCachedInstance() ?? score.Ruleset.Detach().CreateInstance();
            var scoreProcessor = rulesetInstance.CreateScoreProcessor();

            // Populate the maximum statistics.
            HitResult maxBasicResult = rulesetInstance.GetHitResultsForDisplay()
                                                      .Select(h => h.result)
                                                      .Where(h => h.IsBasic()).MaxBy(scoreProcessor.GetBaseScoreForResult);

            foreach ((HitResult result, int count) in score.Statistics)
            {
                switch (result)
                {
                    case HitResult.LargeTickHit:
                    case HitResult.LargeTickMiss:
                        score.MaximumStatistics[HitResult.LargeTickHit] = score.MaximumStatistics.GetValueOrDefault(HitResult.LargeTickHit) + count;
                        break;

                    case HitResult.SmallTickHit:
                    case HitResult.SmallTickMiss:
                        score.MaximumStatistics[HitResult.SmallTickHit] = score.MaximumStatistics.GetValueOrDefault(HitResult.SmallTickHit) + count;
                        break;

                    case HitResult.IgnoreHit:
                    case HitResult.IgnoreMiss:
                    case HitResult.SmallBonus:
                    case HitResult.LargeBonus:
                        break;

                    default:
                        score.MaximumStatistics[maxBasicResult] = score.MaximumStatistics.GetValueOrDefault(maxBasicResult) + count;
                        break;
                }
            }

            if (!score.IsLegacyScore)
                return;

#pragma warning disable CS0618
            // In osu! and osu!mania, some judgements affect combo but aren't stored to scores.
            // A special hit result is used to pad out the combo value to match, based on the max combo from the difficulty attributes.
            var calculator = rulesetInstance.CreateDifficultyCalculator(workingBeatmap);
            var attributes = calculator.Calculate(score.Mods);

            int maxComboFromStatistics = 0;
            foreach (var kvp in score.MaximumStatistics)
            {
                if (kvp.Key.AffectsCombo())
                    maxComboFromStatistics += kvp.Value;
            }

            if (attributes.MaxCombo > maxComboFromStatistics)
                score.MaximumStatistics[HitResult.LegacyComboIncrease] = attributes.MaxCombo - maxComboFromStatistics;
#pragma warning restore CS0618
        }

        public static void PopulateTotalScoreWithoutMods(ScoreInfo score)
        {
            Debug.Assert(score.BeatmapInfo != null);

            var ruleset = score.Ruleset.GetCachedInstance() ?? score.Ruleset.CreateInstance();
            var scoreMultiplierCalculator = ruleset.CreateScoreMultiplierCalculator(new ScoreMultiplierContext(score.BeatmapInfo.Difficulty, score));
            double modMultiplier = scoreMultiplierCalculator.CalculateFor(score.Mods);

            score.TotalScoreWithoutMods = (long)Math.Round(score.TotalScore / modMultiplier);
        }

        private struct RawLegacyFrame
        {
            public double Time;
            public float MouseX;
            public float MouseY;
            public ReplayButtonState ButtonState;
        }

        private void readLegacyReplay(Replay replay, StreamReader reader, long uncompressedSize = -1)
        {
            long lastTime = beatmapOffset;

            if (uncompressedSize > 0)
            {
                int estimatedFrames = (int)Math.Clamp(uncompressedSize / 20, 16, 1_000_000);
                if (replay.Frames.Capacity < replay.Frames.Count + estimatedFrames)
                    replay.Frames.Capacity = replay.Frames.Count + estimatedFrames;
            }

            // In mania, mouseX encodes the pressed keys in the lower 20 bits
            int mouseXParseLimit = currentRuleset.RulesetInfo.OnlineID == 3 ? (1 << 20) - 1 : Parsing.MAX_COORDINATE_VALUE;

            // Buffer only the first 3 frames to apply stable's start-frame timestamp and sentinel fixups,
            // then stream all subsequent frames directly into replay.Frames without intermediate heap allocations.
            Span<RawLegacyFrame> initialFrames = stackalloc RawLegacyFrame[3];
            int initialCount = 0;
            bool initialFlushed = false;

            var reusableLegacyFrame = new LegacyReplayFrame(0, 0, 0, ReplayButtonState.None);
            ReplayFrame currentFrame = null;

            char[] buffer = ArrayPool<char>.Shared.Rent(16384);
            int bufferedLength = 0;

            try
            {
                while (true)
                {
                    int read = reader.Read(buffer, bufferedLength, buffer.Length - bufferedLength);
                    if (read == 0)
                        break;

                    int total = bufferedLength + read;
                    int pos = 0;

                    while (pos < total)
                    {
                        int commaOffset = buffer.AsSpan(pos, total - pos).IndexOf(',');
                        if (commaOffset < 0)
                            break;

                        processFrameSpan(buffer.AsSpan(pos, commaOffset), mouseXParseLimit, ref lastTime, initialFrames, ref initialCount, ref initialFlushed, replay, reusableLegacyFrame, ref currentFrame);
                        pos += commaOffset + 1;
                    }

                    bufferedLength = total - pos;

                    if (bufferedLength > 0)
                    {
                        if (pos > 0)
                        {
                            buffer.AsSpan(pos, bufferedLength).CopyTo(buffer);
                        }
                        else if (bufferedLength == buffer.Length)
                        {
                            char[] larger = ArrayPool<char>.Shared.Rent(buffer.Length * 2);
                            buffer.AsSpan(0, bufferedLength).CopyTo(larger);
                            ArrayPool<char>.Shared.Return(buffer);
                            buffer = larger;
                        }
                    }
                }

                if (bufferedLength > 0)
                    processFrameSpan(buffer.AsSpan(0, bufferedLength), mouseXParseLimit, ref lastTime, initialFrames, ref initialCount, ref initialFlushed, replay, reusableLegacyFrame, ref currentFrame);
            }
            finally
            {
                ArrayPool<char>.Shared.Return(buffer);
            }

            if (!initialFlushed && initialCount > 0)
                flushInitialFrames(initialFrames, initialCount, replay, reusableLegacyFrame, ref currentFrame);
        }

        private void processFrameSpan(ReadOnlySpan<char> frameSpan, int mouseXParseLimit, ref long lastTime, Span<RawLegacyFrame> initialFrames, ref int initialCount, ref bool initialFlushed, Replay replay, LegacyReplayFrame reusableLegacyFrame, ref ReplayFrame currentFrame)
        {
            int pipe1 = frameSpan.IndexOf('|');
            if (pipe1 < 0)
                return;

            ReadOnlySpan<char> rest1 = frameSpan.Slice(pipe1 + 1);
            int pipe2 = rest1.IndexOf('|');
            if (pipe2 < 0)
                return;

            ReadOnlySpan<char> rest2 = rest1.Slice(pipe2 + 1);
            int pipe3 = rest2.IndexOf('|');
            if (pipe3 < 0)
                return;

            ReadOnlySpan<char> field0 = frameSpan.Slice(0, pipe1);

            if (field0.SequenceEqual("-12345"))
            {
                // Todo: The seed is provided in split[3], which we'll need to use at some point
                return;
            }

            ReadOnlySpan<char> field1 = rest1.Slice(0, pipe2);
            ReadOnlySpan<char> field2 = rest2.Slice(0, pipe3);
            ReadOnlySpan<char> field3 = rest2.Slice(pipe3 + 1);

            int pipe4 = field3.IndexOf('|');
            if (pipe4 >= 0)
                field3 = field3.Slice(0, pipe4);

            // the legacy replay format as defined by stable expects frame delta times
            // ('delta time' here meaning the amount of time between consecutive frames)
            // to be integral and does not allow fractional values.
            // one particular reason why this matters is that integral deltas
            // avoid nasty floating point traps like accumulation error from summation or round-off error.
            // however, there was a period in lazer's lifetime wherein lazer emitted replays
            // with fractional (float) frame deltas, up until https://github.com/ppy/osu/pull/12583.
            // despite the fact that gameplay mechanics changed multiple times since
            // and the replay isn't going to play back anywhere near accurately anyway,
            // no mistakes are ever forgiven, thus this attempts to parse the delta as an integer once,
            // and if that fails, tries again as float.
            // notably this cannot just be `(int)Parsing.ParseFloat(split[0])`, because that can lose information
            // (`float` numbers have 24 bits of significand precision, which is not enough to accurately represent every possible value of `int`).
            int diff;
            if (!int.TryParse(field0, out diff))
                diff = (int)Math.Round(Parsing.ParseFloat(field0));

            float mouseX = Parsing.ParseFloat(field1, mouseXParseLimit);
            float mouseY = Parsing.ParseFloat(field2, Parsing.MAX_COORDINATE_VALUE);
            var buttonState = (ReplayButtonState)Parsing.ParseInt(field3);

            lastTime += diff;

            if (!initialFlushed)
            {
                initialFrames[initialCount++] = new RawLegacyFrame
                {
                    Time = lastTime,
                    MouseX = mouseX,
                    MouseY = mouseY,
                    ButtonState = buttonState
                };

                if (initialCount == 3)
                {
                    flushInitialFrames(initialFrames, initialCount, replay, reusableLegacyFrame, ref currentFrame);
                    initialFlushed = true;
                }

                return;
            }

            // never allow backwards time traversal in relation to the current frame.
            // this handles frames with negative delta.
            // this doesn't match stable 100% as stable will do something similar to adding an interpolated "intermediate frame"
            // at the point wherein time flow changes from backwards to forwards, but it'll do for now.
            if (currentFrame != null && lastTime < currentFrame.Time)
                return;

            reusableLegacyFrame.Time = lastTime;
            reusableLegacyFrame.MouseX = mouseX;
            reusableLegacyFrame.MouseY = mouseY;
            reusableLegacyFrame.ButtonState = buttonState;

            replay.Frames.Add(currentFrame = convertFrame(reusableLegacyFrame, currentFrame));
        }

        private void flushInitialFrames(Span<RawLegacyFrame> initialFrames, int count, Replay replay, LegacyReplayFrame reusableLegacyFrame, ref ReplayFrame currentFrame)
        {
            // https://github.com/peppy/osu-stable-reference/blob/e53980dd76857ee899f66ce519ba1597e7874f28/osu!/GameModes/Play/ReplayWatcher.cs#L62-L67
            if (count >= 2 && initialFrames[1].Time < initialFrames[0].Time)
            {
                initialFrames[1].Time = initialFrames[0].Time;
                initialFrames[0].Time = 0;
            }

            // https://github.com/peppy/osu-stable-reference/blob/e53980dd76857ee899f66ce519ba1597e7874f28/osu!/GameModes/Play/ReplayWatcher.cs#L69-L71
            if (count >= 3 && initialFrames[0].Time > initialFrames[2].Time)
                initialFrames[0].Time = initialFrames[1].Time = initialFrames[2].Time;

            // at the start of the replay, stable places two replay frames, at time 0 and SkipBoundary - 1, respectively.
            // both frames use a position of (256, -500).
            // ignore these frames as they serve no real purpose (and can even mislead ruleset-specific handlers - see mania)
            if (count >= 2 && initialFrames[1].MouseX == 256 && initialFrames[1].MouseY == -500)
            {
                if (count == 3)
                    initialFrames[1] = initialFrames[2];
                count--;
            }

            if (count >= 1 && initialFrames[0].MouseX == 256 && initialFrames[0].MouseY == -500)
            {
                for (int i = 1; i < count; i++)
                    initialFrames[i - 1] = initialFrames[i];
                count--;
            }

            for (int i = 0; i < count; i++)
            {
                ref readonly var raw = ref initialFrames[i];

                if (currentFrame != null && raw.Time < currentFrame.Time)
                    continue;

                reusableLegacyFrame.Time = raw.Time;
                reusableLegacyFrame.MouseX = raw.MouseX;
                reusableLegacyFrame.MouseY = raw.MouseY;
                reusableLegacyFrame.ButtonState = raw.ButtonState;

                replay.Frames.Add(currentFrame = convertFrame(reusableLegacyFrame, currentFrame));
            }
        }

        private ReplayFrame convertFrame(LegacyReplayFrame currentFrame, ReplayFrame lastFrame)
        {
            var convertible = currentRuleset.CreateConvertibleReplayFrame();
            if (convertible == null)
                throw new InvalidOperationException($"Legacy replay cannot be converted for the ruleset: {currentRuleset.Description}");

            convertible.FromLegacy(currentFrame, currentBeatmap, lastFrame);

            var frame = (ReplayFrame)convertible;
            frame.Time = currentFrame.Time;

            return frame;
        }

        /// <summary>
        /// Retrieves the <see cref="Ruleset"/> for a specific id.
        /// </summary>
        /// <param name="rulesetId">The id.</param>
        /// <returns>The <see cref="Ruleset"/>.</returns>
        protected abstract Ruleset GetRuleset(int rulesetId);

        /// <summary>
        /// Retrieves the <see cref="WorkingBeatmap"/> corresponding to an MD5 hash.
        /// </summary>
        /// <param name="md5Hash">The MD5 hash.</param>
        /// <returns>The <see cref="WorkingBeatmap"/>.</returns>
        protected abstract WorkingBeatmap GetBeatmap(string md5Hash);

        public class BeatmapNotFoundException : Exception
        {
            public string Hash { get; }

            public BeatmapNotFoundException(string hash)
            {
                Hash = hash;
            }
        }
    }
}
