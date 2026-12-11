// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Buffers;
using System.IO;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.IO;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Rulesets;
using osu.Game.Scoring;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Users;

namespace osu.Game.Extensions
{
    public static class ModelExtensions
    {
        /// <summary>
        /// Get the relative path in osu! storage for this file.
        /// </summary>
        /// <param name="fileInfo">The file info.</param>
        /// <returns>A relative file path.</returns>
        public static string GetStoragePath(this IFileInfo fileInfo) => GetStoragePathFromHash(fileInfo.Hash) ?? string.Empty;

        /// <summary>
        /// Get the relative path in osu! storage for a file with the given SHA-256 hash.
        /// </summary>
        /// <param name="hash">The file hash.</param>
        /// <returns>A relative file path.</returns>
        public static string? GetStoragePathFromHash(string? hash)
        {
            if (string.IsNullOrEmpty(hash) || hash.Length < 3)
                return null;

            char sep = Path.DirectorySeparatorChar;
            return string.Create(hash.Length + 5, (hash, sep), static (span, state) =>
            {
                var (h, s) = state;
                span[0] = h[0];
                span[1] = s;
                span[2] = h[0];
                span[3] = h[1];
                span[4] = s;
                h.AsSpan().CopyTo(span.Slice(5));
            });
        }

        /// <summary>
        /// Returns a user-facing string representing the <paramref name="model"/>.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Non-interface types without special handling will fall back to <see cref="object.ToString()"/>.
        /// </para>
        /// <para>
        /// Warning: This method is _purposefully_ not called <c>GetDisplayTitle()</c> like the others, because otherwise
        /// extension method type inference rules cause this method to call itself and cause a stack overflow.
        /// </para>
        /// </remarks>
        public static string GetDisplayString(this object? model)
        {
            string? result = null;

            switch (model)
            {
                case IBeatmapSetInfo beatmapSetInfo:
                    result = beatmapSetInfo.Metadata.GetDisplayTitle();
                    break;

                case IBeatmapInfo beatmapInfo:
                    result = beatmapInfo.GetDisplayTitle();
                    break;

                case IBeatmapMetadataInfo metadataInfo:
                    result = metadataInfo.GetDisplayTitle();
                    break;

                case IScoreInfo scoreInfo:
                    result = scoreInfo.GetDisplayTitle();
                    break;

                case IRulesetInfo rulesetInfo:
                    result = rulesetInfo.Name;
                    break;

                case IUser user:
                    result = user.Username;
                    break;
            }

            // fallback in case none of the above happens to match.
            result ??= model?.ToString() ?? @"null";
            return result;
        }

        /// <summary>
        /// Check whether this <see cref="IRulesetInfo"/>'s online ID is within the range that defines it as a legacy ruleset (ie. either osu!, osu!taiko, osu!catch or osu!mania).
        /// </summary>
        public static bool IsLegacyRuleset(this IRulesetInfo ruleset) => ruleset.OnlineID >= 0 && ruleset.OnlineID <= ILegacyRuleset.MAX_LEGACY_RULESET_ID;

        /// <summary>
        /// Check whether the online ID of two <see cref="IBeatmapSetInfo"/>s match.
        /// </summary>
        /// <param name="instance">The instance to compare.</param>
        /// <param name="other">The other instance to compare against.</param>
        /// <returns>Whether online IDs match. If either instance is missing an online ID, this will return false.</returns>
        public static bool MatchesOnlineID(this IBeatmapSetInfo? instance, IBeatmapSetInfo? other) => matchesOnlineID(instance, other);

        /// <summary>
        /// Check whether the online ID of two <see cref="IBeatmapInfo"/>s match.
        /// </summary>
        /// <param name="instance">The instance to compare.</param>
        /// <param name="other">The other instance to compare against.</param>
        /// <returns>Whether online IDs match. If either instance is missing an online ID, this will return false.</returns>
        public static bool MatchesOnlineID(this IBeatmapInfo? instance, IBeatmapInfo? other) => matchesOnlineID(instance, other);

        /// <summary>
        /// Check whether the online ID of two <see cref="IRulesetInfo"/>s match.
        /// </summary>
        /// <param name="instance">The instance to compare.</param>
        /// <param name="other">The other instance to compare against.</param>
        /// <returns>Whether online IDs match. If either instance is missing an online ID, this will return false.</returns>
        public static bool MatchesOnlineID(this IRulesetInfo? instance, IRulesetInfo? other) => matchesOnlineID(instance, other);

        /// <summary>
        /// Check whether the online ID of two <see cref="APIUser"/>s match.
        /// </summary>
        /// <param name="instance">The instance to compare.</param>
        /// <param name="other">The other instance to compare against.</param>
        /// <returns>Whether online IDs match. If either instance is missing an online ID, this will return false.</returns>
        public static bool MatchesOnlineID(this IUser? instance, IUser? other) => matchesOnlineID(instance, other);

        /// <summary>
        /// Check whether the online ID of two <see cref="IScoreInfo"/>s match.
        /// </summary>
        /// <param name="instance">The instance to compare.</param>
        /// <param name="other">The other instance to compare against.</param>
        /// <returns>
        /// Whether online IDs match.
        /// Both <see cref="IHasOnlineID{T}.OnlineID"/> and <see cref="IScoreInfo.LegacyOnlineID"/> are checked, in that order.
        /// If either instance is missing an online ID, this will return false.
        /// </returns>
        public static bool MatchesOnlineID(this IScoreInfo? instance, IScoreInfo? other)
        {
            if (matchesOnlineID(instance, other))
                return true;

            if (instance == null || other == null)
                return false;

            if (instance.LegacyOnlineID < 0 || other.LegacyOnlineID < 0)
                return false;

            return instance.LegacyOnlineID.Equals(other.LegacyOnlineID);
        }

        private static bool matchesOnlineID(this IHasOnlineID<long>? instance, IHasOnlineID<long>? other)
        {
            if (instance == null || other == null)
                return false;

            if (instance.OnlineID < 0 || other.OnlineID < 0)
                return false;

            return instance.OnlineID.Equals(other.OnlineID);
        }

        private static bool matchesOnlineID(this IHasOnlineID<int>? instance, IHasOnlineID<int>? other)
        {
            if (instance == null || other == null)
                return false;

            if (instance.OnlineID < 0 || other.OnlineID < 0)
                return false;

            return instance.OnlineID.Equals(other.OnlineID);
        }

        // intentionally chosen to match stable.
        // see https://referencesource.microsoft.com/#mscorlib/system/io/path.cs,88
        private static readonly char[] invalid_filename_chars =
        {
            '\"', '<', '>', '|', '\0', (char)1, (char)2, (char)3, (char)4, (char)5, (char)6, (char)7, (char)8, (char)9, (char)10, (char)11, (char)12, (char)13, (char)14, (char)15, (char)16, (char)17,
            (char)18, (char)19, (char)20, (char)21, (char)22, (char)23, (char)24, (char)25, (char)26, (char)27, (char)28, (char)29, (char)30, (char)31, ':', '*', '?', '\\', '/'
        };

        private static readonly SearchValues<char> invalid_filename_search_values = SearchValues.Create(invalid_filename_chars);

        /// <summary>
        /// Create a valid filename which should work across all platforms.
        /// </summary>
        /// <remarks>
        /// <para>
        /// We are using this in place of <see cref="Path.GetInvalidFileNameChars"/>
        /// as that function works per-platform, and therefore returns a different set of characters on different OSes.
        /// </para>
        /// <para>
        /// Note that the behaviour of this method is LOAD-BEARING for things such as interoperability of beatmap exports with stable,
        /// especially with respect to beatmap submission.
        /// DO NOT CHANGE THE SEMANTICS OF THIS METHOD unless you know well what you are doing.
        /// </para>
        /// </remarks>
        /// <seealso href="https://github.com/peppy/osu-stable-reference/blob/67795dba3c308e7d0493b296149dcb073ca47ecb/osu!common/Helpers/GeneralHelper.cs#L41-L46"/>
        public static string GetValidFilename(this string filename)
        {
            ReadOnlySpan<char> span = filename.AsSpan();
            if (!TryMeasureValidFilename(span, out int firstInvalid, out int validCount))
                return filename;

            if (validCount == 0)
                return string.Empty;

            return string.Create(validCount, (filename, firstInvalid), static (dest, state) =>
                WriteValidFilename(state.filename.AsSpan(), state.firstInvalid, dest));
        }

        internal static string GetValidFilenameFromSpan(ReadOnlySpan<char> filename)
        {
            if (filename.IsEmpty)
                return string.Empty;

            if (!TryMeasureValidFilename(filename, out int firstInvalid, out int validCount))
                return filename.ToString();

            if (validCount == 0)
                return string.Empty;

            char[]? rented = null;
            Span<char> dest = validCount <= 256 ? stackalloc char[validCount] : (rented = ArrayPool<char>.Shared.Rent(validCount));

            try
            {
                WriteValidFilename(filename, firstInvalid, dest[..validCount]);
                return new string(dest[..validCount]);
            }
            finally
            {
                if (rented != null)
                    ArrayPool<char>.Shared.Return(rented);
            }
        }

        internal static bool TryMeasureValidFilename(ReadOnlySpan<char> span, out int firstInvalid, out int validCount)
        {
            firstInvalid = span.IndexOfAny(invalid_filename_search_values);
            if (firstInvalid < 0)
            {
                validCount = span.Length;
                return false;
            }

            validCount = firstInvalid;

            for (int i = firstInvalid + 1; i < span.Length; i++)
            {
                if (!invalid_filename_search_values.Contains(span[i]))
                    validCount++;
            }

            return true;
        }

        internal static int CopyValidFilename(ReadOnlySpan<char> src, Span<char> dest)
        {
            if (!TryMeasureValidFilename(src, out int firstInvalid, out int validCount))
            {
                src.CopyTo(dest);
                return src.Length;
            }

            WriteValidFilename(src, firstInvalid, dest[..validCount]);
            return validCount;
        }

        internal static void WriteValidFilename(ReadOnlySpan<char> src, int firstInvalid, Span<char> dest)
        {
            src[..firstInvalid].CopyTo(dest);
            int writePos = firstInvalid;

            for (int i = firstInvalid + 1; i < src.Length; i++)
            {
                char c = src[i];
                if (!invalid_filename_search_values.Contains(c))
                    dest[writePos++] = c;
            }
        }

        /// <summary>
        /// Replaces Windows backslashes with standardised forward slashes without intermediate allocations.
        /// </summary>
        public static string StandardisePath(string path)
        {
            if (string.IsNullOrEmpty(path) || path.IndexOf('\\') < 0)
                return path;

            return string.Create(path.Length, path, static (dest, src) => CopyStandardisedPath(src.AsSpan(), dest));
        }

        /// <summary>
        /// Replaces Windows backslashes with standardised forward slashes directly from a <see cref="ReadOnlySpan{Char}"/>.
        /// </summary>
        public static string StandardisePath(ReadOnlySpan<char> path)
        {
            if (path.IsEmpty)
                return string.Empty;

            int backslashIdx = path.IndexOf('\\');
            if (backslashIdx < 0)
                return path.ToString();

            char[]? rented = null;
            Span<char> buf = path.Length <= 256 ? stackalloc char[path.Length] : (rented = ArrayPool<char>.Shared.Rent(path.Length));

            try
            {
                CopyStandardisedPath(path, buf);
                return new string(buf[..path.Length]);
            }
            finally
            {
                if (rented != null)
                    ArrayPool<char>.Shared.Return(rented);
            }
        }

        internal static void CopyStandardisedPath(ReadOnlySpan<char> src, Span<char> dest)
        {
            src.CopyTo(dest);

            int idx = dest[..src.Length].IndexOf('\\');
            while (idx >= 0)
            {
                dest[idx] = '/';
                int next = dest.Slice(idx + 1, src.Length - idx - 1).IndexOf('\\');
                if (next < 0)
                    break;

                idx += 1 + next;
            }
        }

        public static bool RequiresSupporter(this BeatmapLeaderboardScope scope, bool filterMods)
        {
            switch (scope)
            {
                case BeatmapLeaderboardScope.Local:
                    return false;

                case BeatmapLeaderboardScope.Country:
                case BeatmapLeaderboardScope.Friend:
                    return true;
            }

            return filterMods;
        }
    }
}
