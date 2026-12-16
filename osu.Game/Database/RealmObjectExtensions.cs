// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Input.Bindings;
using osu.Game.Models;
using osu.Game.Rulesets;
using osu.Game.Scoring;
using osu.Game.Skinning;
using Realms;

namespace osu.Game.Database
{
    public static class RealmObjectExtensions
    {
        /// <summary>
        /// Create a detached copy of the each item in the collection.
        /// </summary>
        /// <remarks>
        /// Items which are already detached (ie. not managed by realm) will not be modified.
        /// </remarks>
        /// <param name="items">A list of managed <see cref="RealmObject"/>s to detach.</param>
        /// <typeparam name="T">The type of object.</typeparam>
        /// <returns>A list containing non-managed copies of provided items.</returns>
        public static List<T> Detach<T>(this IEnumerable<T> items) where T : RealmObjectBase
        {
            var list = items is IReadOnlyCollection<T> roc
                ? new List<T>(roc.Count)
                : (items is ICollection<T> col ? new List<T>(col.Count) : new List<T>());

            DetachContext? context = typeof(T) == typeof(BeatmapSetInfo)
                                     || typeof(T) == typeof(BeatmapInfo)
                                     || typeof(T) == typeof(ScoreInfo)
                                     || typeof(T) == typeof(BeatmapMetadata)
                ? new DetachContext()
                : null;

            foreach (var obj in items)
                list.Add(detach(obj, context));

            return list;
        }

        /// <summary>
        /// Create a detached copy of the item.
        /// </summary>
        /// <remarks>
        /// If the item if already detached (ie. not managed by realm) it will not be detached again and the original instance will be returned. This allows this method to be potentially called at multiple levels while only incurring the clone overhead once.
        /// </remarks>
        /// <param name="item">The managed <see cref="RealmObject"/> to detach.</param>
        /// <typeparam name="T">The type of object.</typeparam>
        /// <returns>A non-managed copy of provided item. Will return the provided item if already detached.</returns>
        public static T Detach<T>(this T item) where T : RealmObjectBase => detach(item, context: null);

        private static T detach<T>(T item, DetachContext? context) where T : RealmObjectBase
        {
            if (!item.IsManaged)
                return item;

            RealmObjectBase detached = item switch
            {
                BeatmapSetInfo beatmapSet => detachBeatmapSet(beatmapSet, includeFiles: false, existingBeatmap: null, context ?? (beatmapSet.Beatmaps.Count > 1 ? new DetachContext() : null)),
                BeatmapInfo beatmap => detachBeatmap(beatmap, parentSet: null, context ?? (beatmap.BeatmapSet != null ? new DetachContext() : null)),
                ScoreInfo score => detachScore(score, context),
                SkinInfo skin => detachSkin(skin),
                BeatmapCollection collection => detachBeatmapCollection(collection),
                RealmKeyBinding keyBinding => detachKeyBinding(keyBinding),
                RulesetInfo ruleset => detachRuleset(ruleset, context),
                BeatmapMetadata metadata => detachBeatmapMetadata(metadata, context),
                BeatmapDifficulty difficulty => detachBeatmapDifficulty(difficulty),
                BeatmapUserSettings userSettings => detachBeatmapUserSettings(userSettings),
                RealmUser user => detachRealmUser(user, context),
                RealmFile file => detachRealmFile(file),
                RealmNamedFileUsage fileUsage => detachRealmNamedFileUsage(fileUsage),
                RealmOnlineAsset onlineAsset => detachRealmOnlineAsset(onlineAsset),
                _ => throw new NotSupportedException($"Detaching Realm object of type {item.GetType().FullName} is not supported.")
            };

            return (T)detached;
        }

        internal sealed class DetachContext
        {
            private readonly HashSet<string> stringPool = new HashSet<string>(StringComparer.Ordinal);
            private Dictionary<string, RulesetInfo>? rulesetPool;

            public string Intern(string value)
            {
                if (value == null)
                    return null!;

                if (value.Length == 0)
                    return string.Empty;

                if (stringPool.TryGetValue(value, out string? existing))
                    return existing;

                stringPool.Add(value);
                return value;
            }

            public RulesetInfo DetachRuleset(RulesetInfo source)
            {
                string shortName = Intern(source.ShortName);
                rulesetPool ??= new Dictionary<string, RulesetInfo>(4, StringComparer.Ordinal);

                if (rulesetPool.TryGetValue(shortName, out var existing))
                    return existing;

                var detached = new RulesetInfo
                {
                    ShortName = shortName,
                    OnlineID = source.OnlineID,
                    Name = Intern(source.Name),
                    InstantiationInfo = Intern(source.InstantiationInfo),
                    LastAppliedDifficultyVersion = source.LastAppliedDifficultyVersion,
                    Available = source.Available,
                };

                rulesetPool[shortName] = detached;
                return detached;
            }
        }

        private static BeatmapSetInfo detachBeatmapSet(BeatmapSetInfo source, bool includeFiles, BeatmapInfo? existingBeatmap, DetachContext? context)
        {
            var detached = new BeatmapSetInfo(source.ID)
            {
                OnlineID = source.OnlineID,
                DateAdded = source.DateAdded,
                DateSubmitted = source.DateSubmitted,
                DateRanked = source.DateRanked,
                StatusInt = source.StatusInt,
                DeletePending = source.DeletePending,
                Hash = normalizeEmpty(source.Hash),
                Protected = source.Protected,
                OnlineOffset = source.OnlineOffset,
            };

            var sourceBeatmaps = source.Beatmaps;
            int beatmapCount = sourceBeatmaps.Count;

            if (detached.Beatmaps is List<BeatmapInfo> detachedBeatmapsList)
                detachedBeatmapsList.Capacity = beatmapCount;

            for (int i = 0; i < beatmapCount; i++)
            {
                var sourceBeatmap = sourceBeatmaps[i];

                if (existingBeatmap != null && sourceBeatmap.ID == existingBeatmap.ID)
                {
                    existingBeatmap.BeatmapSet = detached;
                    detached.Beatmaps.Add(existingBeatmap);
                }
                else
                {
                    detached.Beatmaps.Add(detachBeatmap(sourceBeatmap, parentSet: detached, context));
                }
            }

            if (includeFiles)
                copyDetachedFiles(source.Files, detached.Files);

            return detached;
        }

        private static BeatmapInfo detachBeatmap(BeatmapInfo source, BeatmapSetInfo? parentSet, DetachContext? context)
        {
            string md5Hash = normalizeEmpty(source.MD5Hash);
            string onlineMD5Hash = source.OnlineMD5Hash;

            if (onlineMD5Hash != null)
            {
                if (onlineMD5Hash.Length == 0)
                    onlineMD5Hash = string.Empty;
                else if (onlineMD5Hash == md5Hash)
                    onlineMD5Hash = md5Hash;
            }

            string difficultyName = source.DifficultyName;
            if (context != null)
                difficultyName = context.Intern(difficultyName);
            else
                difficultyName = normalizeEmpty(difficultyName);

            var detached = new BeatmapInfo(
                source.ID,
                detachRuleset(source.Ruleset, context),
                detachBeatmapDifficulty(source.Difficulty),
                detachBeatmapMetadata(source.Metadata, context),
                source.UserSettings != null ? detachBeatmapUserSettings(source.UserSettings) : new BeatmapUserSettings())
            {
                DifficultyName = difficultyName,
                BeatmapSet = parentSet,
                StatusInt = source.StatusInt,
                OnlineID = source.OnlineID,
                Length = source.Length,
                BPM = source.BPM,
                Hash = normalizeEmpty(source.Hash),
                StarRating = source.StarRating,
                MD5Hash = md5Hash,
                OnlineMD5Hash = onlineMD5Hash!,
                LastLocalUpdate = source.LastLocalUpdate,
                LastOnlineUpdate = source.LastOnlineUpdate,
                Hidden = source.Hidden,
                EndTimeObjectCount = source.EndTimeObjectCount,
                TotalObjectCount = source.TotalObjectCount,
                LastPlayed = source.LastPlayed,
                BeatDivisor = source.BeatDivisor,
                EditorTimestamp = source.EditorTimestamp,
            };

            if (parentSet == null && source.BeatmapSet != null)
                detached.BeatmapSet = detachBeatmapSet(source.BeatmapSet, includeFiles: true, existingBeatmap: detached, context);

            return detached;
        }

        /// <summary>
        /// Clones an already-detached <see cref="BeatmapInfo"/> (along with its detached sibling difficulties and metadata in memory)
        /// while copying <see cref="BeatmapSetInfo.Files"/> from <paramref name="managedSet"/>.
        /// Returns <c>null</c> if the detached snapshot does not match <paramref name="managedSet"/>, allowing callers to fall back to a full detach.
        /// </summary>
        internal static BeatmapInfo? CloneWithFiles(this BeatmapInfo detachedSource, BeatmapSetInfo managedSet)
        {
            var clonedSet = cloneBeatmapSetWithoutFiles(detachedSource, managedSet.Hash, managedSet.ID, out BeatmapInfo? clonedTarget);
            if (clonedSet == null || clonedTarget == null)
                return null;

            copyDetachedFiles(managedSet.Files, clonedSet.Files);
            return clonedTarget;
        }

        /// <summary>
        /// Clones an already-detached <see cref="BeatmapInfo"/> (along with its detached sibling difficulties and metadata in memory)
        /// while copying <see cref="BeatmapSetInfo.Files"/> from an already-detached <paramref name="sourceFiles"/> snapshot.
        /// Returns <c>null</c> if the detached snapshot hash does not match <paramref name="expectedSetHash"/>.
        /// </summary>
        internal static BeatmapInfo? CloneWithFiles(this BeatmapInfo detachedSource, string expectedSetHash, IList<RealmNamedFileUsage> sourceFiles)
        {
            var clonedSet = cloneBeatmapSetWithoutFiles(detachedSource, expectedSetHash, expectedSetId: null, out BeatmapInfo? clonedTarget);
            if (clonedSet == null || clonedTarget == null)
                return null;

            copyDetachedFiles(sourceFiles, clonedSet.Files);
            return clonedTarget;
        }

        /// <summary>
        /// Clones an already-detached <see cref="BeatmapInfo"/> (along with its detached sibling difficulties and metadata in memory)
        /// while populating <see cref="BeatmapSetInfo.Files"/> from a compact cached <see cref="CachedSetFile"/> array.
        /// Returns <c>null</c> if the detached snapshot hash does not match <paramref name="expectedSetHash"/>.
        /// </summary>
        internal static BeatmapInfo? CloneWithFiles(this BeatmapInfo detachedSource, string expectedSetHash, CachedSetFile[] sourceFiles)
        {
            var clonedSet = cloneBeatmapSetWithoutFiles(detachedSource, expectedSetHash, expectedSetId: null, out BeatmapInfo? clonedTarget);
            if (clonedSet == null || clonedTarget == null)
                return null;

            copyCachedSetFiles(sourceFiles, clonedSet.Files);
            return clonedTarget;
        }

        private static BeatmapSetInfo? cloneBeatmapSetWithoutFiles(BeatmapInfo detachedSource, string rawExpectedSetHash, Guid? expectedSetId, out BeatmapInfo? clonedTarget)
        {
            clonedTarget = null;

            var sourceSet = detachedSource.BeatmapSet;
            if (detachedSource.IsManaged || sourceSet == null || sourceSet.IsManaged)
                return null;

            if (expectedSetId != null && sourceSet.ID != expectedSetId.Value)
                return null;

            string expectedSetHash = normalizeEmpty(rawExpectedSetHash);

            if (!string.Equals(sourceSet.Hash, expectedSetHash, StringComparison.Ordinal))
                return null;

            var sourceBeatmaps = sourceSet.Beatmaps;
            int beatmapCount = sourceBeatmaps.Count;
            if (beatmapCount == 0)
                return null;

            var clonedSet = new BeatmapSetInfo(sourceSet.ID)
            {
                OnlineID = sourceSet.OnlineID,
                DateAdded = sourceSet.DateAdded,
                DateSubmitted = sourceSet.DateSubmitted,
                DateRanked = sourceSet.DateRanked,
                StatusInt = sourceSet.StatusInt,
                DeletePending = sourceSet.DeletePending,
                Hash = expectedSetHash,
                Protected = sourceSet.Protected,
                OnlineOffset = sourceSet.OnlineOffset,
            };

            if (clonedSet.Beatmaps is List<BeatmapInfo> clonedBeatmapsList)
                clonedBeatmapsList.Capacity = beatmapCount;

            for (int i = 0; i < beatmapCount; i++)
            {
                var sourceBeatmap = sourceBeatmaps[i];
                var clonedBeatmap = detachBeatmap(sourceBeatmap, parentSet: clonedSet, context: null);
                clonedSet.Beatmaps.Add(clonedBeatmap);

                if (sourceBeatmap.ID == detachedSource.ID)
                    clonedTarget = clonedBeatmap;
            }

            return clonedTarget != null ? clonedSet : null;
        }

        internal static ScoreInfo Detach(this ScoreInfo source, BeatmapInfo? sharedBeatmap, DetachContext? context)
        {
            if (!source.IsManaged)
                return source;

            return detachScore(source, context, sharedBeatmap);
        }

        private static ScoreInfo detachScore(ScoreInfo source, DetachContext? context, BeatmapInfo? sharedBeatmap = null)
        {
            var detached = new ScoreInfo(
                source.ID,
                sharedBeatmap ?? (source.BeatmapInfo != null ? detachBeatmap(source.BeatmapInfo, parentSet: null, context) : null),
                detachRuleset(source.Ruleset, context),
                source.RealmUser != null ? detachRealmUser(source.RealmUser, context) : new RealmUser())
            {
                ClientVersion = source.ClientVersion,
                BeatmapHash = source.BeatmapHash,
                Hash = source.Hash,
                DeletePending = source.DeletePending,
                TotalScore = source.TotalScore,
                TotalScoreWithoutMods = source.TotalScoreWithoutMods,
                TotalScoreVersion = source.TotalScoreVersion,
                LegacyTotalScore = source.LegacyTotalScore,
                BackgroundReprocessingFailed = source.BackgroundReprocessingFailed,
                MaxCombo = source.MaxCombo,
                Accuracy = source.Accuracy,
                Date = source.Date,
                PP = source.PP,
                OnlineID = source.OnlineID,
                LegacyOnlineID = source.LegacyOnlineID,
                ModsJson = source.ModsJson,
                StatisticsJson = source.StatisticsJson,
                MaximumStatisticsJson = source.MaximumStatisticsJson,
                RankInt = source.RankInt,
                Combo = source.Combo,
                IsLegacyScore = source.IsLegacyScore,
            };

            copyDetachedFiles(source.Files, detached.Files);

            var sourcePauses = source.Pauses;
            int pauseCount = sourcePauses.Count;

            if (pauseCount > 0)
            {
                if (detached.Pauses is List<int> detachedPausesList)
                    detachedPausesList.Capacity = pauseCount;

                for (int i = 0; i < pauseCount; i++)
                    detached.Pauses.Add(sourcePauses[i]);
            }

            return detached;
        }

        private static SkinInfo detachSkin(SkinInfo source)
        {
            var detached = new SkinInfo(source.ID, source.Name, source.Creator, source.InstantiationInfo)
            {
                Hash = source.Hash,
                Protected = source.Protected,
                DeletePending = source.DeletePending,
            };

            copyDetachedFiles(source.Files, detached.Files);

            return detached;
        }

        private static BeatmapCollection detachBeatmapCollection(BeatmapCollection source)
        {
            var detached = new BeatmapCollection(source.ID, source.Name, source.LastModified);

            var sourceHashes = source.BeatmapMD5Hashes;
            int hashCount = sourceHashes.Count;

            if (hashCount > 0)
            {
                if (detached.BeatmapMD5Hashes is List<string> detachedHashesList)
                    detachedHashesList.Capacity = hashCount;

                for (int i = 0; i < hashCount; i++)
                    detached.BeatmapMD5Hashes.Add(sourceHashes[i]);
            }

            return detached;
        }

        private static RealmKeyBinding detachKeyBinding(RealmKeyBinding source)
            => new RealmKeyBinding(source.ID, source.ActionInt, source.KeyCombinationString, source.RulesetName, source.Variant);

        private static string normalizeEmpty(string value) => value != null && value.Length == 0 ? string.Empty : value!;

        private static RulesetInfo detachRuleset(RulesetInfo source, DetachContext? context)
        {
            if (context != null)
                return context.DetachRuleset(source);

            return new RulesetInfo
            {
                ShortName = normalizeEmpty(source.ShortName),
                OnlineID = source.OnlineID,
                Name = normalizeEmpty(source.Name),
                InstantiationInfo = normalizeEmpty(source.InstantiationInfo),
                LastAppliedDifficultyVersion = source.LastAppliedDifficultyVersion,
                Available = source.Available,
            };
        }

        private static BeatmapMetadata detachBeatmapMetadata(BeatmapMetadata source, DetachContext? context)
        {
            var detached = new BeatmapMetadata(source.Author != null ? detachRealmUser(source.Author, context) : new RealmUser())
            {
                Title = context != null ? context.Intern(source.Title) : normalizeEmpty(source.Title),
                TitleUnicode = context != null ? context.Intern(source.TitleUnicode) : normalizeEmpty(source.TitleUnicode),
                Artist = context != null ? context.Intern(source.Artist) : normalizeEmpty(source.Artist),
                ArtistUnicode = context != null ? context.Intern(source.ArtistUnicode) : normalizeEmpty(source.ArtistUnicode),
                Source = context != null ? context.Intern(source.Source) : normalizeEmpty(source.Source),
                Tags = context != null ? context.Intern(source.Tags) : normalizeEmpty(source.Tags),
                PreviewTime = source.PreviewTime,
                AudioFile = context != null ? context.Intern(source.AudioFile) : normalizeEmpty(source.AudioFile),
                BackgroundFile = context != null ? context.Intern(source.BackgroundFile) : normalizeEmpty(source.BackgroundFile),
            };

            var sourceTags = source.UserTags;
            int tagCount = sourceTags.Count;

            if (tagCount > 0)
            {
                if (detached.UserTags is List<string> detachedTagsList)
                    detachedTagsList.Capacity = tagCount;

                for (int i = 0; i < tagCount; i++)
                    detached.UserTags.Add(context != null ? context.Intern(sourceTags[i]) : normalizeEmpty(sourceTags[i]));
            }

            return detached;
        }

        private static BeatmapDifficulty detachBeatmapDifficulty(BeatmapDifficulty source) => new BeatmapDifficulty
        {
            DrainRate = source.DrainRate,
            CircleSize = source.CircleSize,
            OverallDifficulty = source.OverallDifficulty,
            ApproachRate = source.ApproachRate,
            SliderMultiplier = source.SliderMultiplier,
            SliderTickRate = source.SliderTickRate,
        };

        private static BeatmapUserSettings detachBeatmapUserSettings(BeatmapUserSettings source) => new BeatmapUserSettings
        {
            Offset = source.Offset,
        };

        private static RealmUser detachRealmUser(RealmUser source, DetachContext? context) => new RealmUser
        {
            OnlineID = source.OnlineID,
            Username = context != null ? context.Intern(source.Username) : normalizeEmpty(source.Username),
            CountryString = context != null ? context.Intern(source.CountryString) : normalizeEmpty(source.CountryString),
        };

        private static RealmFile detachRealmFile(RealmFile source) => new RealmFile
        {
            Hash = source.Hash,
        };

        private static RealmNamedFileUsage detachRealmNamedFileUsage(RealmNamedFileUsage source)
            => new RealmNamedFileUsage(detachRealmFile(source.File), source.Filename);

        private static RealmOnlineAsset detachRealmOnlineAsset(RealmOnlineAsset source)
            => new RealmOnlineAsset(detachRealmFile(source.File.File), source.File.Filename)
            {
                LastAccessed = source.LastAccessed,
            };

        private static void copyDetachedFiles(IList<RealmNamedFileUsage> sourceFiles, IList<RealmNamedFileUsage> destinationFiles)
        {
            int count = sourceFiles.Count;
            if (count == 0)
                return;

            if (destinationFiles is List<RealmNamedFileUsage> list)
                list.Capacity = count;

            for (int i = 0; i < count; i++)
                destinationFiles.Add(detachRealmNamedFileUsage(sourceFiles[i]));
        }

        private static void copyCachedSetFiles(CachedSetFile[] sourceFiles, IList<RealmNamedFileUsage> destinationFiles)
        {
            if (sourceFiles.Length == 0)
                return;

            if (destinationFiles is List<RealmNamedFileUsage> list)
                list.Capacity = sourceFiles.Length;

            for (int i = 0; i < sourceFiles.Length; i++)
            {
                var src = sourceFiles[i];
                destinationFiles.Add(new RealmNamedFileUsage(new RealmFile { Hash = src.Hash }, src.Filename));
            }
        }

        /// <summary>
        /// Copy changes in a detached beatmap back to realm.
        /// This is a temporary method to handle existing flows only. It should not be used going forward if we can avoid it.
        /// </summary>
        /// <param name="source">The detached beatmap to copy from.</param>
        /// <param name="destination">The live beatmap to copy to.</param>
        public static void CopyChangesToRealm(this BeatmapSetInfo source, BeatmapSetInfo destination)
        {
            destination.OnlineID = source.OnlineID;
            destination.DateAdded = source.DateAdded;
            destination.DateSubmitted = source.DateSubmitted;
            destination.DateRanked = source.DateRanked;
            destination.StatusInt = source.StatusInt;
            destination.DeletePending = source.DeletePending;
            destination.Hash = source.Hash;
            destination.Protected = source.Protected;
            destination.OnlineOffset = source.OnlineOffset;

            var realm = destination.Realm!;

            foreach (var beatmap in source.Beatmaps)
            {
                // Importantly, search all of realm for the beatmap (not just the set's beatmaps).
                // It may have gotten detached, and if that's the case let's use this opportunity to fix
                // things up.
                var existingBeatmap = realm.Find<BeatmapInfo>(beatmap.ID);

                if (existingBeatmap != null)
                {
                    // As above, reattach if it happens to not be in the set's beatmaps.
                    if (!destination.Beatmaps.Contains(existingBeatmap))
                    {
                        Debug.Fail("Beatmaps should never become detached under normal circumstances. If this ever triggers, it should be investigated further.");
                        Logger.Log("WARNING: One of the difficulties in a beatmap was detached from its set. Please save a copy of logs and report this to devs.", LoggingTarget.Database,
                            LogLevel.Important);
                        destination.Beatmaps.Add(existingBeatmap);
                    }

                    copyBeatmapChangesToRealm(beatmap, existingBeatmap, realm);
                }
                else
                {
                    var newBeatmap = new BeatmapInfo
                    {
                        ID = beatmap.ID,
                        BeatmapSet = destination,
                        Ruleset = realm.Find<RulesetInfo>(beatmap.Ruleset.ShortName)!
                    };

                    destination.Beatmaps.Add(newBeatmap);
                    copyBeatmapChangesToRealm(beatmap, newBeatmap, realm);
                }
            }
        }

        private static void copyBeatmapChangesToRealm(BeatmapInfo source, BeatmapInfo destination, Realm realm)
        {
            destination.DifficultyName = source.DifficultyName;
            destination.StatusInt = source.StatusInt;
            destination.OnlineID = source.OnlineID;
            destination.Length = source.Length;
            destination.BPM = source.BPM;
            destination.Hash = source.Hash;
            destination.StarRating = source.StarRating;
            destination.MD5Hash = source.MD5Hash;
            destination.OnlineMD5Hash = source.OnlineMD5Hash;
            destination.LastLocalUpdate = source.LastLocalUpdate;
            destination.LastOnlineUpdate = source.LastOnlineUpdate;
            destination.Hidden = source.Hidden;
            destination.EndTimeObjectCount = source.EndTimeObjectCount;
            destination.TotalObjectCount = source.TotalObjectCount;
            destination.LastPlayed = source.LastPlayed;
            destination.BeatDivisor = source.BeatDivisor;
            destination.EditorTimestamp = source.EditorTimestamp;

            if (destination.Ruleset == null || destination.Ruleset.ShortName != source.Ruleset.ShortName)
                destination.Ruleset = realm.Find<RulesetInfo>(source.Ruleset.ShortName)!;

            copyDifficultyChangesToRealm(source.Difficulty, destination.Difficulty);
            copyMetadataChangesToRealm(source.Metadata, destination.Metadata);
        }

        private static void copyDifficultyChangesToRealm(BeatmapDifficulty source, BeatmapDifficulty destination)
        {
            destination.DrainRate = source.DrainRate;
            destination.CircleSize = source.CircleSize;
            destination.OverallDifficulty = source.OverallDifficulty;
            destination.ApproachRate = source.ApproachRate;
            destination.SliderMultiplier = source.SliderMultiplier;
            destination.SliderTickRate = source.SliderTickRate;
        }

        private static void copyMetadataChangesToRealm(BeatmapMetadata source, BeatmapMetadata destination)
        {
            destination.Title = source.Title;
            destination.TitleUnicode = source.TitleUnicode;
            destination.Artist = source.Artist;
            destination.ArtistUnicode = source.ArtistUnicode;
            destination.Source = source.Source;
            destination.Tags = source.Tags;
            destination.PreviewTime = source.PreviewTime;
            destination.AudioFile = source.AudioFile;
            destination.BackgroundFile = source.BackgroundFile;

            copyUserChangesToRealm(source.Author, destination.Author);
        }

        private static void copyUserChangesToRealm(RealmUser source, RealmUser destination)
        {
            destination.OnlineID = source.OnlineID;
            destination.Username = source.Username;
            destination.CountryString = source.CountryString;
        }

        public static List<Live<T>> ToLiveUnmanaged<T>(this IEnumerable<T> realmList)
            where T : RealmObject, IHasGuidPrimaryKey
        {
            return realmList.Select(l => new RealmLiveUnmanaged<T>(l)).Cast<Live<T>>().ToList();
        }

        public static Live<T> ToLiveUnmanaged<T>(this T realmObject)
            where T : RealmObject, IHasGuidPrimaryKey
        {
            return new RealmLiveUnmanaged<T>(realmObject);
        }

        public static Live<T> ToLive<T>(this T realmObject, RealmAccess realm)
            where T : RealmObject, IHasGuidPrimaryKey
        {
            return new RealmLive<T>(realmObject, realm);
        }

#pragma warning disable RS0030 // mentioning banned symbols in documentation
        /// <summary>
        /// Register a callback to be invoked each time this <see cref="IRealmCollection{T}" /> changes.
        /// </summary>
        /// <remarks>
        /// <para>
        /// This adds osu! specific thread and managed state safety checks on top of <see cref="IRealmCollection{T}.SubscribeForNotifications"/>.
        /// </para>
        /// <para>
        /// The first callback will be invoked with the initial <see cref="IRealmCollection{T}" /> after the asynchronous query completes,
        /// and then called again after each write transaction which changes either any of the objects in the collection, or
        /// which objects are in the collection. The <c>changes</c> parameter will
        /// be <c>null</c> the first time the callback is invoked with the initial results. For each call after that,
        /// it will contain information about which rows in the results were added, removed or modified.
        /// </para>
        /// <para>
        /// If a write transaction did not modify any objects in this <see cref="IRealmCollection{T}" />, the callback is not invoked at all.
        /// If an error occurs the callback will be invoked with <c>null</c> for the <c>sender</c> parameter and a non-<c>null</c> <c>error</c>.
        /// Currently, the only errors that can occur are when opening the <see cref="Realm" /> on the background worker thread.
        /// </para>
        /// <para>
        /// At the time when the block is called, the <see cref="IRealmCollection{T}" /> object will be fully evaluated
        /// and up-to-date, and as long as you do not perform a write transaction on the same thread
        /// or explicitly call <see cref="Realm.Refresh" />, accessing it will never perform blocking work.
        /// </para>
        /// <para>
        /// Notifications are delivered via the standard event loop, and so can't be delivered while the event loop is blocked by other activity.
        /// When notifications can't be delivered instantly, multiple notifications may be coalesced into a single notification.
        /// This can include the notification with the initial collection.
        /// </para>
        /// </remarks>
        /// <param name="collection">The <see cref="IRealmCollection{T}"/> to observe for changes.</param>
        /// <param name="callback">The callback to be invoked with the updated <see cref="IRealmCollection{T}" />.</param>
        /// <returns>
        /// A subscription token. It must be kept alive for as long as you want to receive change notifications.
        /// To stop receiving notifications, call <see cref="IDisposable.Dispose" />.
        /// </returns>
        /// <seealso cref="Realms.CollectionExtensions.SubscribeForNotifications{T}(IList{T}, NotificationCallbackDelegate{T},KeyPathsCollection?)" />
        /// <seealso cref="Realms.CollectionExtensions.SubscribeForNotifications{T}(IQueryable{T}, NotificationCallbackDelegate{T},KeyPathsCollection?)" />
#pragma warning restore RS0030
        public static IDisposable QueryAsyncWithNotifications<T>(this IRealmCollection<T> collection, NotificationCallbackDelegate<T> callback)
            where T : RealmObjectBase
        {
            if (!RealmAccess.CurrentThreadSubscriptionsAllowed)
                throw new InvalidOperationException($"Make sure to call {nameof(RealmAccess)}.{nameof(RealmAccess.RegisterForNotifications)}");

            bool initial = true;
            return collection.SubscribeForNotifications((sender, changes) =>
            {
                if (initial)
                {
                    initial = false;

                    // Realm might coalesce the initial callback, meaning we never receive a `ChangeSet` of `null` marking the first callback.
                    // Let's decouple it for simplicity in handling.
                    if (changes != null)
                    {
                        callback(sender, null);
                        return;
                    }
                }

                callback(sender, changes);
            });
        }

        /// <summary>
        /// A convenience method that casts <see cref="IQueryable{T}"/> to <see cref="IRealmCollection{T}"/> and subscribes for change notifications.
        /// </summary>
        /// <remarks>
        /// This adds osu! specific thread and managed state safety checks on top of <see cref="IRealmCollection{T}.SubscribeForNotifications"/>.
        /// </remarks>
        /// <param name="list">The <see cref="IQueryable{T}"/> to observe for changes.</param>
        /// <typeparam name="T">Type of the elements in the list.</typeparam>
        /// <seealso cref="IRealmCollection{T}.SubscribeForNotifications"/>
        /// <param name="callback">The callback to be invoked with the updated <see cref="IRealmCollection{T}"/>.</param>
        /// <returns>
        /// A subscription token. It must be kept alive for as long as you want to receive change notifications.
        /// To stop receiving notifications, call <see cref="IDisposable.Dispose"/>.
        ///
        /// May be null in the case the provided collection is not managed.
        /// </returns>
        public static IDisposable? QueryAsyncWithNotifications<T>(this IQueryable<T> list, NotificationCallbackDelegate<T> callback)
            where T : RealmObjectBase
        {
            // Subscribing to non-managed instances doesn't work.
            // In this usage, the instance may be non-managed in tests.
            if (!(list is IRealmCollection<T> realmCollection))
                return null;

            return QueryAsyncWithNotifications(realmCollection, callback);
        }

        /// <summary>
        /// A convenience method that casts <see cref="IList{T}"/> to <see cref="IRealmCollection{T}"/> and subscribes for change notifications.
        /// </summary>
        /// <remarks>
        /// This adds osu! specific thread and managed state safety checks on top of <see cref="IRealmCollection{T}.SubscribeForNotifications"/>.
        /// </remarks>
        /// <param name="list">The <see cref="IList{T}"/> to observe for changes.</param>
        /// <typeparam name="T">Type of the elements in the list.</typeparam>
        /// <seealso cref="IRealmCollection{T}.SubscribeForNotifications"/>
        /// <param name="callback">The callback to be invoked with the updated <see cref="IRealmCollection{T}"/>.</param>
        /// <returns>
        /// A subscription token. It must be kept alive for as long as you want to receive change notifications.
        /// To stop receiving notifications, call <see cref="IDisposable.Dispose"/>.
        ///
        /// May be null in the case the provided collection is not managed.
        /// </returns>
        public static IDisposable? QueryAsyncWithNotifications<T>(this IList<T> list, NotificationCallbackDelegate<T> callback)
            where T : RealmObjectBase
        {
            // Subscribing to non-managed instances doesn't work.
            // In this usage, the instance may be non-managed in tests.
            if (!(list is IRealmCollection<T> realmCollection))
                return null;

            return QueryAsyncWithNotifications(realmCollection, callback);
        }
    }

    internal readonly record struct CachedSetFile(string Filename, string Hash);
}
