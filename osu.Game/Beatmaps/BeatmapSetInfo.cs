// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using JetBrains.Annotations;
using Newtonsoft.Json;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Models;
using Realms;

namespace osu.Game.Beatmaps
{
    /// <summary>
    /// A realm model containing metadata for a beatmap set (containing multiple <see cref="BeatmapInfo"/>s).
    /// </summary>
    [MapTo("BeatmapSet")]
    public class BeatmapSetInfo : RealmObject, IHasGuidPrimaryKey, IHasRealmFiles, ISoftDelete, IEquatable<BeatmapSetInfo>, IBeatmapSetInfo
    {
        private static readonly BeatmapMetadata empty_metadata = new BeatmapMetadata();

        internal Screens.Select.GroupedBeatmapSet? CachedUngroupedModel;
        internal Screens.Select.GroupedBeatmapSet? CachedGroupedModel;
        internal BeatmapInfo? CachedLowestOnlineIDBeatmap;

        [PrimaryKey]
        public Guid ID { get; set; }

        [Indexed]
        public int OnlineID { get; set; } = -1;

        public DateTimeOffset DateAdded { get; set; }

        /// <summary>
        /// The date this beatmap set was first submitted.
        /// </summary>
        public DateTimeOffset? DateSubmitted { get; set; }

        /// <summary>
        /// The date this beatmap set was ranked.
        /// </summary>
        public DateTimeOffset? DateRanked { get; set; }

        [JsonIgnore]
        public IBeatmapMetadataInfo Metadata => Beatmaps.Count > 0 ? Beatmaps[0].Metadata : empty_metadata;

        public IList<BeatmapInfo> Beatmaps { get; } = null!;

        public IList<RealmNamedFileUsage> Files { get; } = null!;

        [Ignored]
        public BeatmapOnlineStatus Status
        {
            get => (BeatmapOnlineStatus)StatusInt;
            set => StatusInt = (int)value;
        }

        [MapTo(nameof(Status))]
        public int StatusInt { get; set; } = (int)BeatmapOnlineStatus.None;

        public bool DeletePending { get; set; }

        public string Hash { get; set; } = string.Empty;

        /// <summary>
        /// Whether deleting this beatmap set should be prohibited (due to it being a system requirement to be present).
        /// </summary>
        public bool Protected { get; set; }

        /// <summary>
        /// The offset in milliseconds applied to all beatmaps in the set via the website.
        /// </summary>
        public short OnlineOffset { get; set; }

        public double MaxStarDifficulty
        {
            get
            {
                var beatmaps = Beatmaps;
                int count = beatmaps.Count;
                if (count == 0) return 0;

                double max = beatmaps[0].StarRating;
                for (int i = 1; i < count; i++)
                {
                    double val = beatmaps[i].StarRating;
                    if (val > max)
                        max = val;
                }

                return max;
            }
        }

        public double MaxLength
        {
            get
            {
                var beatmaps = Beatmaps;
                int count = beatmaps.Count;
                if (count == 0) return 0;

                double max = beatmaps[0].Length;
                for (int i = 1; i < count; i++)
                {
                    double val = beatmaps[i].Length;
                    if (val > max)
                        max = val;
                }

                return max;
            }
        }

        public double MaxBPM
        {
            get
            {
                var beatmaps = Beatmaps;
                int count = beatmaps.Count;
                if (count == 0) return 0;

                double max = beatmaps[0].BPM;
                for (int i = 1; i < count; i++)
                {
                    double val = beatmaps[i].BPM;
                    if (val > max)
                        max = val;
                }

                return max;
            }
        }

        public BeatmapSetInfo(IEnumerable<BeatmapInfo>? beatmaps = null)
            : this()
        {
            ID = Guid.NewGuid();
            if (beatmaps != null)
                Beatmaps.AddRange(beatmaps);
        }

        internal BeatmapSetInfo(Guid id)
            : this()
        {
            ID = id;
        }

        [UsedImplicitly] // Realm
        private BeatmapSetInfo()
        {
        }

        public bool Equals(BeatmapSetInfo? other)
        {
            if (ReferenceEquals(this, other)) return true;
            if (other == null) return false;

            return ID == other.ID;
        }

        public override int GetHashCode()
        {
            // ReSharper disable once NonReadonlyMemberInGetHashCode
            return ID.GetHashCode();
        }

        public override string ToString() => Metadata.GetDisplayString();

        public bool Equals(IBeatmapSetInfo? other) => other is BeatmapSetInfo b && Equals(b);

        IEnumerable<IBeatmapInfo> IBeatmapSetInfo.Beatmaps => Beatmaps;

        IEnumerable<INamedFileUsage> IHasNamedFiles.Files => Files;

        public bool AllBeatmapsUpToDate
        {
            get
            {
                var beatmaps = Beatmaps;
                int count = beatmaps.Count;

                for (int i = 0; i < count; i++)
                {
                    if (!beatmaps[i].MatchesOnlineVersion)
                        return false;
                }

                return true;
            }
        }
    }
}
