// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using osu.Game.Beatmaps;
using osu.Game.Extensions;
using osu.Game.Rulesets.Mods;
using osu.Game.Storyboards.Drawables;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Storyboards
{
    public class Storyboard
    {
        private readonly Dictionary<string, StoryboardLayer> layers = new Dictionary<string, StoryboardLayer>();
        public IEnumerable<StoryboardLayer> Layers => layers.Values;

        private BeatmapSetInfo? cachedFileLookupSet;
        private int cachedFileLookupCount = -1;
        private Dictionary<string, string>? filePathLookup;

        private BeatmapInfo? beatmapInfo;
        public BeatmapInfo BeatmapInfo
        {
            get => beatmapInfo ??= new BeatmapInfo();
            set => beatmapInfo = value;
        }

        public IBeatmap Beatmap { get; set; } = new Beatmap();

        /// <summary>
        /// Whether the storyboard should prefer textures from the current skin before using local storyboard textures.
        /// </summary>
        public bool UseSkinSprites { get; set; }

        internal bool HasAnyElements
        {
            get
            {
                foreach (var layer in layers.Values)
                {
                    if (layer.Elements.Count > 0)
                        return true;
                }

                return false;
            }
        }

        public bool HasDrawable
        {
            get
            {
                foreach (var layer in layers.Values)
                {
                    var elements = layer.Elements;
                    for (int i = 0; i < elements.Count; i++)
                    {
                        if (elements[i].IsDrawable)
                            return true;
                    }
                }

                return false;
            }
        }

        /// <summary>
        /// Across all layers, find the earliest point in time that a storyboard element exists at.
        /// Will return null if there are no elements.
        /// </summary>
        /// <remarks>
        /// This iterates all elements and as such should be used sparingly or stored locally.
        /// Sample events use their start time as "end time" during this calculation.
        /// Video and background events are not included to match stable.
        /// </remarks>
        public double? EarliestEventTime
        {
            get
            {
                double? earliest = null;

                foreach (var layer in layers.Values)
                {
                    var elements = layer.Elements;
                    for (int i = 0; i < elements.Count; i++)
                    {
                        var element = elements[i];
                        if (element is StoryboardVideo)
                            continue;

                        double startTime = element.StartTime;
                        if (!earliest.HasValue || startTime < earliest.Value)
                            earliest = startTime;
                    }
                }

                return earliest;
            }
        }

        /// <summary>
        /// Across all layers, find the latest point in time that a storyboard element ends at.
        /// Will return null if there are no elements.
        /// </summary>
        /// <remarks>
        /// This iterates all elements and as such should be used sparingly or stored locally.
        /// Sample events use their start time as "end time" during this calculation.
        /// Video and background events are not included to match stable.
        /// </remarks>
        public double? LatestEventTime
        {
            get
            {
                double? latest = null;

                foreach (var layer in layers.Values)
                {
                    var elements = layer.Elements;
                    for (int i = 0; i < elements.Count; i++)
                    {
                        var element = elements[i];
                        if (element is StoryboardVideo)
                            continue;

                        double endTime = element.GetEndTime();
                        if (!latest.HasValue || endTime > latest.Value)
                            latest = endTime;
                    }
                }

                return latest;
            }
        }

        public StoryboardVideo? PrimaryVideo
        {
            get
            {
                var elements = GetLayer(@"Video").Elements;
                for (int i = 0; i < elements.Count; i++)
                {
                    if (elements[i] is StoryboardVideo video)
                        return video;
                }

                return null;
            }
        }

        /// <summary>
        /// Depth of the currently front-most storyboard layer, excluding the overlay layer.
        /// </summary>
        private int minimumLayerDepth;

        public Storyboard()
        {
            layers.Add("Video", new StoryboardVideoLayer("Video", 4, false));
            layers.Add("Background", new StoryboardLayer("Background", 3));
            layers.Add("Fail", new StoryboardLayer("Fail", 2) { VisibleWhenPassing = false, });
            layers.Add("Pass", new StoryboardLayer("Pass", 1) { VisibleWhenFailing = false, });
            layers.Add("Foreground", new StoryboardLayer("Foreground", minimumLayerDepth = 0));

            layers.Add("Overlay", new StoryboardLayer("Overlay", int.MinValue));
        }

        public StoryboardLayer GetLayer(string name)
        {
            if (!layers.TryGetValue(name, out var layer))
                layers[name] = layer = new StoryboardLayer(name, --minimumLayerDepth);

            return layer;
        }

        /// <summary>
        /// Whether the beatmap's background should be hidden while this storyboard is being displayed.
        /// </summary>
        public bool ReplacesBackground
        {
            get
            {
                string backgroundPath = BeatmapInfo.Metadata.BackgroundFile;

                if (string.IsNullOrEmpty(backgroundPath))
                    return false;

                var elements = GetLayer("Background").Elements;
                for (int i = 0; i < elements.Count; i++)
                {
                    if (string.Equals(elements[i].Path, backgroundPath, StringComparison.OrdinalIgnoreCase))
                        return true;
                }

                return false;
            }
        }

        /// <summary>
        /// Offset to be applied to the beatmap background.
        /// TODO: Unused yet. See https://github.com/ppy/osu/issues/14238.
        /// </summary>
        public Vector2 BackgroundOffset { get; set; } = Vector2.Zero;

        public virtual DrawableStoryboard CreateDrawable(IReadOnlyList<Mod>? mods = null) =>
            new DrawableStoryboard(this, mods);

        private Dictionary<string, string>? getFilePathLookup()
        {
            var beatmapSet = BeatmapInfo.BeatmapSet;
            if (beatmapSet == null)
                return null;

            var files = beatmapSet.Files;
            int count = files.Count;

            if (filePathLookup != null && ReferenceEquals(cachedFileLookupSet, beatmapSet) && cachedFileLookupCount == count)
                return filePathLookup;

            var lookup = new Dictionary<string, string>(count, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < count; i++)
            {
                var f = files[i];
                lookup.TryAdd(f.Filename, f.File.GetStoragePath());
            }

            cachedFileLookupSet = beatmapSet;
            cachedFileLookupCount = count;
            return filePathLookup = lookup;
        }

        public virtual string? GetStoragePathFromStoryboardPath(string path)
        {
            var lookup = getFilePathLookup();
            if (lookup == null || lookup.Count == 0)
                return null;

            if (Path.HasExtension(path.AsSpan()))
                return lookup.TryGetValue(path, out string? resolved) ? resolved : null;

            // Some old storyboards don't include a file extension, so let's best guess at one.
            var altLookup = lookup.GetAlternateLookup<ReadOnlySpan<char>>();
            string[] extensions = SupportedExtensions.IMAGE_EXTENSIONS;
            int pathLen = path.Length;

            if (pathLen <= 240)
            {
                Span<char> buffer = stackalloc char[256];
                path.AsSpan().CopyTo(buffer);

                for (int i = 0; i < extensions.Length; i++)
                {
                    string ext = extensions[i];
                    if (pathLen + ext.Length <= buffer.Length)
                    {
                        ext.AsSpan().CopyTo(buffer.Slice(pathLen));
                        if (altLookup.TryGetValue(buffer.Slice(0, pathLen + ext.Length), out string? resolved))
                            return resolved;
                    }
                    else if (lookup.TryGetValue($"{path}{ext}", out string? resolved))
                    {
                        return resolved;
                    }
                }
            }
            else
            {
                for (int i = 0; i < extensions.Length; i++)
                {
                    if (lookup.TryGetValue($"{path}{extensions[i]}", out string? resolved))
                        return resolved;
                }
            }

            return null;
        }
    }
}
