// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using DiffPlex;
using osu.Framework.Audio.Track;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Textures;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.Extensions;
using osu.Game.IO;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Skinning;
using Decoder = osu.Game.Beatmaps.Formats.Decoder;

namespace osu.Game.Screens.Edit
{
    /// <summary>
    /// Patches an <see cref="EditorBeatmap"/> based on the difference between two legacy (.osu) states.
    /// </summary>
    public class LegacyEditorBeatmapPatcher
    {
        private readonly EditorBeatmap editorBeatmap;

        public LegacyEditorBeatmapPatcher(EditorBeatmap editorBeatmap)
        {
            this.editorBeatmap = editorBeatmap;
        }

        public void Patch(byte[] currentState, byte[] newState)
        {
            string oldText = readString(currentState);
            string newText = readString(newState);

            string[] oldArr = getLines(oldText);
            string[] newArr = getLines(newText);

            string[] oldHitObjects = extractSectionLines(oldArr, LegacyDecoder<Beatmap>.Section.HitObjects);
            string[] newHitObjects = extractSectionLines(newArr, LegacyDecoder<Beatmap>.Section.HitObjects);

            findChangedHitObjectIndices(oldHitObjects, newHitObjects, out var removedIndices, out var addedIndices);

            string[] oldTimingPoints = extractSectionLines(oldArr, LegacyDecoder<Beatmap>.Section.TimingPoints);
            string[] newTimingPoints = extractSectionLines(newArr, LegacyDecoder<Beatmap>.Section.TimingPoints);

            string[] oldEvents = extractSectionLines(oldArr, LegacyDecoder<Beatmap>.Section.Events);
            string[] newEvents = extractSectionLines(newArr, LegacyDecoder<Beatmap>.Section.Events);

            string oldBookmarks = extractBookmarks(oldArr);
            string newBookmarks = extractBookmarks(newArr);

            string[] oldDifficulty = extractSectionLines(oldArr, LegacyDecoder<Beatmap>.Section.Difficulty);
            string[] newDifficulty = extractSectionLines(newArr, LegacyDecoder<Beatmap>.Section.Difficulty);

            string[] oldColours = extractSectionLines(oldArr, LegacyDecoder<Beatmap>.Section.Colours);
            string[] newColours = extractSectionLines(newArr, LegacyDecoder<Beatmap>.Section.Colours);

            string[] oldGeneral = extractSectionLines(oldArr, LegacyDecoder<Beatmap>.Section.General);
            string[] newGeneral = extractSectionLines(newArr, LegacyDecoder<Beatmap>.Section.General);

            string[] oldEditor = extractSectionLines(oldArr, LegacyDecoder<Beatmap>.Section.Editor);
            string[] newEditor = extractSectionLines(newArr, LegacyDecoder<Beatmap>.Section.Editor);

            bool hitObjectsChanged = removedIndices.Count > 0 || addedIndices.Count > 0;
            bool timingPointsChanged = !arraysEqual(oldTimingPoints, newTimingPoints);
            bool eventsChanged = !arraysEqual(oldEvents, newEvents);
            bool bookmarksChanged = !string.Equals(oldBookmarks, newBookmarks, StringComparison.Ordinal);
            bool difficultyChanged = !arraysEqual(oldDifficulty, newDifficulty);
            bool coloursChanged = !arraysEqual(oldColours, newColours);
            bool generalChanged = !arraysEqual(oldGeneral, newGeneral);
            bool editorChanged = !arraysEqual(oldEditor, newEditor);

            if (!hitObjectsChanged && !timingPointsChanged && !eventsChanged && !bookmarksChanged
                && !difficultyChanged && !coloursChanged && !generalChanged && !editorChanged)
                return;

            IBeatmap newBeatmap = null;

            editorBeatmap.BeginChange();
            try
            {
                if (hitObjectsChanged)
                    processHitObjects(removedIndices, addedIndices, () => newBeatmap ??= readBeatmap(newState));

                if (timingPointsChanged)
                    processTimingPoints(() => newBeatmap ??= readBeatmap(newState));

                if (eventsChanged)
                    processBreaks(() => newBeatmap ??= readBeatmap(newState));

                if (bookmarksChanged)
                    processBookmarks(() => newBeatmap ??= readBeatmap(newState));

                if (difficultyChanged)
                    processDifficulty(() => newBeatmap ??= readBeatmap(newState));

                if (coloursChanged)
                    processColours(newState);

                if (generalChanged)
                    processGeneral(() => newBeatmap ??= readBeatmap(newState));

                if (editorChanged)
                    processEditorSettings(() => newBeatmap ??= readBeatmap(newState));

                if (timingPointsChanged || hitObjectsChanged)
                    processHitObjectLocalData(() => newBeatmap ??= readBeatmap(newState));

                if (timingPointsChanged)
                    editorBeatmap.UpdateAllHitObjects();
            }
            finally
            {
                editorBeatmap.EndChange();
            }
        }

        private void processTimingPoints(Func<IBeatmap> getNewBeatmap)
        {
            ControlPointInfo newControlPoints = EditorBeatmap.ConvertControlPoints(getNewBeatmap().ControlPointInfo);

            // Remove all groups from the current beatmap which don't have a corresponding equal group in the new beatmap.
            var currentGroups = editorBeatmap.ControlPointInfo.Groups;
            for (int i = currentGroups.Count - 1; i >= 0; i--)
            {
                var oldGroup = currentGroups[i];
                var newGroup = newControlPoints.GroupAt(oldGroup.Time);

                if (!oldGroup.Equals(newGroup))
                    editorBeatmap.ControlPointInfo.RemoveGroup(oldGroup);
            }

            // Add all groups from the new beatmap which don't have a corresponding equal group in the old beatmap.
            foreach (var newGroup in newControlPoints.Groups)
            {
                var oldGroup = editorBeatmap.ControlPointInfo.GroupAt(newGroup.Time);

                if (!newGroup.Equals(oldGroup))
                {
                    foreach (var point in newGroup.ControlPoints)
                        editorBeatmap.ControlPointInfo.Add(newGroup.Time, point);
                }
            }
        }

        private void processBreaks(Func<IBeatmap> getNewBeatmap)
        {
            var newBreaks = getNewBeatmap().Breaks;

            for (int i = editorBeatmap.Breaks.Count - 1; i >= 0; i--)
            {
                var oldBreak = editorBeatmap.Breaks[i];
                bool found = false;

                for (int j = 0; j < newBreaks.Count; j++)
                {
                    if (newBreaks[j].Equals(oldBreak))
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                    editorBeatmap.Breaks.RemoveAt(i);
            }

            for (int i = 0; i < newBreaks.Count; i++)
            {
                var newBreak = newBreaks[i];
                bool found = false;

                for (int j = 0; j < editorBeatmap.Breaks.Count; j++)
                {
                    if (editorBeatmap.Breaks[j].Equals(newBreak))
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                    editorBeatmap.Breaks.Add(newBreak);
            }
        }

        private void processBookmarks(Func<IBeatmap> getNewBeatmap)
        {
            var newBookmarksList = getNewBeatmap().Bookmarks;
            var newBookmarks = new HashSet<int>(newBookmarksList);

            for (int i = editorBeatmap.Bookmarks.Count - 1; i >= 0; i--)
            {
                int oldBookmark = editorBeatmap.Bookmarks[i];
                if (!newBookmarks.Contains(oldBookmark))
                    editorBeatmap.Bookmarks.RemoveAt(i);
            }

            for (int i = 0; i < newBookmarksList.Length; i++)
            {
                int newBookmark = newBookmarksList[i];
                if (editorBeatmap.Bookmarks.Contains(newBookmark))
                    continue;

                int idx = editorBeatmap.Bookmarks.BinarySearch(newBookmark);
                if (idx < 0)
                    editorBeatmap.Bookmarks.Insert(~idx, newBookmark);
            }
        }

        private void processDifficulty(Func<IBeatmap> getNewBeatmap)
        {
            var newDiff = getNewBeatmap().Difficulty;
            if (newDiff == null)
                return;

            editorBeatmap.Difficulty.CircleSize = newDiff.CircleSize;
            editorBeatmap.Difficulty.DrainRate = newDiff.DrainRate;
            editorBeatmap.Difficulty.ApproachRate = newDiff.ApproachRate;
            editorBeatmap.Difficulty.OverallDifficulty = newDiff.OverallDifficulty;
            editorBeatmap.Difficulty.SliderMultiplier = newDiff.SliderMultiplier;
            editorBeatmap.Difficulty.SliderTickRate = newDiff.SliderTickRate;

            if (editorBeatmap.BeatmapInfo?.Difficulty != null && !ReferenceEquals(editorBeatmap.BeatmapInfo.Difficulty, editorBeatmap.Difficulty))
            {
                editorBeatmap.BeatmapInfo.Difficulty.CircleSize = newDiff.CircleSize;
                editorBeatmap.BeatmapInfo.Difficulty.DrainRate = newDiff.DrainRate;
                editorBeatmap.BeatmapInfo.Difficulty.ApproachRate = newDiff.ApproachRate;
                editorBeatmap.BeatmapInfo.Difficulty.OverallDifficulty = newDiff.OverallDifficulty;
                editorBeatmap.BeatmapInfo.Difficulty.SliderMultiplier = newDiff.SliderMultiplier;
                editorBeatmap.BeatmapInfo.Difficulty.SliderTickRate = newDiff.SliderTickRate;
            }

            editorBeatmap.UpdateAllHitObjects();
        }

        private void processColours(byte[] newState)
        {
            if (editorBeatmap.BeatmapSkin == null)
                return;

            SkinConfiguration skinConfig;
            using (var stream = new MemoryStream(newState))
            using (var reader = new LineBufferedReader(stream, true))
                skinConfig = new LegacySkinDecoder().Decode(reader);

            var newColours = new List<Colour4>();
            if (skinConfig.CustomComboColours.Count > 0)
            {
                for (int i = 0; i < skinConfig.CustomComboColours.Count; ++i)
                    newColours.Add(skinConfig.CustomComboColours[(i + 1) % skinConfig.CustomComboColours.Count]);
            }

            if (!coloursEqual(editorBeatmap.BeatmapSkin.ComboColours, newColours))
            {
                editorBeatmap.BeatmapSkin.ComboColours.Clear();
                editorBeatmap.BeatmapSkin.ComboColours.AddRange(newColours);
            }

            editorBeatmap.BeatmapSkin.Skin.Configuration.CustomColours.Clear();
            foreach (var kvp in skinConfig.CustomColours)
                editorBeatmap.BeatmapSkin.Skin.Configuration.CustomColours[kvp.Key] = kvp.Value;

            editorBeatmap.BeatmapSkin.InvokeSkinChanged();
            editorBeatmap.UpdateAllHitObjects();
        }

        private void processGeneral(Func<IBeatmap> getNewBeatmap)
        {
            var newBeatmap = getNewBeatmap();

            bool stackLeniencyChanged = editorBeatmap.StackLeniency != newBeatmap.StackLeniency;

            editorBeatmap.StackLeniency = newBeatmap.StackLeniency;
            editorBeatmap.Countdown = newBeatmap.Countdown;
            editorBeatmap.CountdownOffset = newBeatmap.CountdownOffset;
            editorBeatmap.LetterboxInBreaks = newBeatmap.LetterboxInBreaks;
            editorBeatmap.EpilepsyWarning = newBeatmap.EpilepsyWarning;
            editorBeatmap.SpecialStyle = newBeatmap.SpecialStyle;
            editorBeatmap.WidescreenStoryboard = newBeatmap.WidescreenStoryboard;
            editorBeatmap.SamplesMatchPlaybackRate = newBeatmap.SamplesMatchPlaybackRate;
            editorBeatmap.AudioLeadIn = newBeatmap.AudioLeadIn;

            if (newBeatmap.BeatmapInfo?.Metadata != null && editorBeatmap.BeatmapInfo?.Metadata != null)
                editorBeatmap.BeatmapInfo.Metadata.PreviewTime = newBeatmap.BeatmapInfo.Metadata.PreviewTime;

            if (stackLeniencyChanged)
                editorBeatmap.UpdateAllHitObjects();
        }

        private void processEditorSettings(Func<IBeatmap> getNewBeatmap)
        {
            var newBeatmap = getNewBeatmap();

            editorBeatmap.DistanceSpacing = newBeatmap.DistanceSpacing;
            editorBeatmap.GridSize = newBeatmap.GridSize;
            editorBeatmap.GridType = newBeatmap.GridType;
            editorBeatmap.GridOffset = newBeatmap.GridOffset;
            editorBeatmap.GridRotation = newBeatmap.GridRotation;
            editorBeatmap.TimelineZoom = newBeatmap.TimelineZoom;

            if (!doublesEqual(editorBeatmap.SliderVelocityPresets, newBeatmap.SliderVelocityPresets))
            {
                editorBeatmap.SliderVelocityPresets.Clear();
                editorBeatmap.SliderVelocityPresets.AddRange(newBeatmap.SliderVelocityPresets);
            }
        }

        private void processHitObjects(List<int> removedIndices, List<int> addedIndices, Func<IBeatmap> getNewBeatmap)
        {
            for (int i = removedIndices.Count - 1; i >= 0; i--)
                editorBeatmap.RemoveAt(removedIndices[i]);

            if (addedIndices.Count > 0)
            {
                var newBeatmap = getNewBeatmap();

                foreach (int i in addedIndices)
                    editorBeatmap.Insert(i, newBeatmap.HitObjects[i]);
            }
        }

        private void processHitObjectLocalData(Func<IBeatmap> getNewBeatmap)
        {
            // This method handles data that are stored in control points in the legacy format,
            // but were moved to the hitobjects themselves in lazer.
            // Specifically, the data being referred to here consists of: slider velocity and sample information.

            // For simplicity, this implementation relies on the editor beatmap already having the same hitobjects in sequence as the new beatmap.
            // To guarantee that, `processHitObjects()` must be ran prior to this method for correct operation.
            // This is done to avoid the necessity of reimplementing/reusing parts of LegacyBeatmapDecoder that already treat this data correctly.

            var oldObjects = editorBeatmap.HitObjects;
            var newObjects = getNewBeatmap().HitObjects;

            Debug.Assert(oldObjects.Count == newObjects.Count);

            for (int i = 0; i < oldObjects.Count; i++)
            {
                var oldObject = oldObjects[i];
                var newObject = newObjects[i];

                // if `oldObject` and `newObject` are the same, it means that `oldObject` was inserted into `editorBeatmap` by `processHitObjects()`.
                // in that case, there is nothing to do (and some of the subsequent changes may even prove destructive).
                if (ReferenceEquals(oldObject, newObject))
                    continue;

                bool changed = false;

                if (oldObject is IHasSliderVelocity oldWithVelocity && newObject is IHasSliderVelocity newWithVelocity)
                {
                    if (oldWithVelocity.SliderVelocityMultiplier != newWithVelocity.SliderVelocityMultiplier)
                    {
                        oldWithVelocity.SliderVelocityMultiplier = newWithVelocity.SliderVelocityMultiplier;
                        changed = true;
                    }
                }

                if (!samplesEqual(oldObject.Samples, newObject.Samples))
                {
                    oldObject.Samples = newObject.Samples;
                    changed = true;
                }

                if (oldObject is IHasRepeats oldWithRepeats && newObject is IHasRepeats newWithRepeats)
                {
                    if (!nodeSamplesEqual(oldWithRepeats.NodeSamples, newWithRepeats.NodeSamples))
                    {
                        oldWithRepeats.NodeSamples.Clear();
                        oldWithRepeats.NodeSamples.AddRange(newWithRepeats.NodeSamples);
                        changed = true;
                    }
                }

                if (changed)
                    editorBeatmap.Update(oldObject);
            }
        }

        private static bool samplesEqual(IList<HitSampleInfo> first, IList<HitSampleInfo> second)
        {
            if (first.Count != second.Count)
                return false;

            for (int i = 0; i < first.Count; i++)
            {
                var a = first[i];
                var b = second[i];

                if (a.Volume != b.Volume ||
                    a.Name != b.Name ||
                    a.Bank != b.Bank ||
                    a.Suffix != b.Suffix ||
                    a.UseBeatmapSamples != b.UseBeatmapSamples ||
                    a.EditorAutoBank != b.EditorAutoBank)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool nodeSamplesEqual(IList<IList<HitSampleInfo>> first, IList<IList<HitSampleInfo>> second)
        {
            if (first.Count != second.Count)
                return false;

            for (int i = 0; i < first.Count; i++)
            {
                if (!samplesEqual(first[i], second[i]))
                    return false;
            }

            return true;
        }

        private static bool arraysEqual(string[] first, string[] second)
        {
            if (ReferenceEquals(first, second))
                return true;

            if (first.Length != second.Length)
                return false;

            for (int i = 0; i < first.Length; i++)
            {
                if (!string.Equals(first[i], second[i], StringComparison.Ordinal))
                    return false;
            }

            return true;
        }

        private static bool coloursEqual(IReadOnlyList<Colour4> first, IReadOnlyList<Colour4> second)
        {
            if (first.Count != second.Count)
                return false;

            for (int i = 0; i < first.Count; i++)
            {
                if (first[i] != second[i])
                    return false;
            }

            return true;
        }

        private static bool doublesEqual(IReadOnlyList<double> first, IReadOnlyList<double> second)
        {
            if (first.Count != second.Count)
                return false;

            for (int i = 0; i < first.Count; i++)
            {
                if (first[i] != second[i])
                    return false;
            }

            return true;
        }

        private static void findChangedHitObjectIndices(
            string[] oldLines,
            string[] newLines,
            out List<int> removedIndices,
            out List<int> addedIndices)
        {
            removedIndices = new List<int>();
            addedIndices = new List<int>();

            int oldLen = oldLines.Length;
            int newLen = newLines.Length;

            int prefix = 0;
            while (prefix < oldLen && prefix < newLen && string.Equals(oldLines[prefix], newLines[prefix], StringComparison.Ordinal))
                prefix++;

            int suffix = 0;
            while (suffix < (oldLen - prefix) && suffix < (newLen - prefix) &&
                   string.Equals(oldLines[oldLen - 1 - suffix], newLines[newLen - 1 - suffix], StringComparison.Ordinal))
                suffix++;

            int oldMidLen = oldLen - prefix - suffix;
            int newMidLen = newLen - prefix - suffix;

            if (oldMidLen == 0 && newMidLen == 0)
                return;

            if (oldMidLen == 0)
            {
                for (int i = 0; i < newMidLen; i++)
                    addedIndices.Add(prefix + i);
                return;
            }

            if (newMidLen == 0)
            {
                for (int i = 0; i < oldMidLen; i++)
                    removedIndices.Add(prefix + i);
                return;
            }

            if (oldMidLen == 1 && newMidLen == 1)
            {
                removedIndices.Add(prefix);
                addedIndices.Add(prefix);
                return;
            }

            string oldMidText = string.Join('\n', oldLines.AsSpan(prefix, oldMidLen));
            string newMidText = string.Join('\n', newLines.AsSpan(prefix, newMidLen));

            var diff = new Differ().CreateLineDiffs(oldMidText, newMidText, true, false);

            foreach (var block in diff.DiffBlocks)
            {
                for (int i = 0; i < block.DeleteCountA; i++)
                    removedIndices.Add(prefix + block.DeleteStartA + i);

                for (int i = 0; i < block.InsertCountB; i++)
                    addedIndices.Add(prefix + block.InsertStartB + i);
            }

            removedIndices.Sort();
            addedIndices.Sort();
        }

        private static string[] extractSectionLines(string[] allLines, LegacyDecoder<Beatmap>.Section section)
        {
            string header = section switch
            {
                LegacyDecoder<Beatmap>.Section.HitObjects => "[HitObjects]",
                LegacyDecoder<Beatmap>.Section.TimingPoints => "[TimingPoints]",
                LegacyDecoder<Beatmap>.Section.Events => "[Events]",
                LegacyDecoder<Beatmap>.Section.Difficulty => "[Difficulty]",
                LegacyDecoder<Beatmap>.Section.Colours => "[Colours]",
                LegacyDecoder<Beatmap>.Section.General => "[General]",
                LegacyDecoder<Beatmap>.Section.Editor => "[Editor]",
                _ => $"[{section}]"
            };

            int start = Array.IndexOf(allLines, header);
            if (start == -1)
                return Array.Empty<string>();

            int contentStart = start + 1;
            int end = Array.FindIndex(allLines, contentStart, s => s.Length > 0 && s[0] == '[' && s.EndsWith(']'));
            if (end == -1)
                end = allLines.Length;

            if (section == LegacyDecoder<Beatmap>.Section.HitObjects)
            {
                while (end > contentStart && string.IsNullOrWhiteSpace(allLines[end - 1]))
                    end--;
            }

            int length = end - contentStart;
            if (length <= 0)
                return Array.Empty<string>();

            string[] sectionLines = new string[length];
            Array.Copy(allLines, contentStart, sectionLines, 0, length);
            return sectionLines;
        }

        private static string extractBookmarks(string[] lines)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].StartsWith("Bookmarks:", StringComparison.Ordinal))
                    return lines[i];
            }

            return string.Empty;
        }

        private static string[] getLines(string text)
        {
            var lines = new List<string>();
            using (var reader = new StringReader(text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                    lines.Add(line);
            }

            return lines.ToArray();
        }

        private string readString(byte[] state) => Encoding.UTF8.GetString(state);

        private IBeatmap readBeatmap(byte[] state)
        {
            using (var stream = new MemoryStream(state))
            using (var reader = new LineBufferedReader(stream, true))
            {
                var decoded = Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
                decoded.BeatmapInfo.Ruleset = editorBeatmap.BeatmapInfo.Ruleset;
                return new PassThroughWorkingBeatmap(decoded).GetPlayableBeatmap(editorBeatmap.BeatmapInfo.Ruleset);
            }
        }

        private class PassThroughWorkingBeatmap : WorkingBeatmap
        {
            private readonly IBeatmap beatmap;

            public PassThroughWorkingBeatmap(IBeatmap beatmap)
                : base(beatmap.BeatmapInfo, null)
            {
                this.beatmap = beatmap;
            }

            protected override IBeatmap GetBeatmap() => beatmap;

            public override Texture GetBackground() => throw new NotImplementedException();

            protected override Track GetBeatmapTrack() => throw new NotImplementedException();

            protected internal override ISkin GetSkin() => throw new NotImplementedException();

            public override Stream GetStream(string storagePath) => throw new NotImplementedException();
        }
    }
}
