// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;

namespace osu.Game.Utils
{
    public static class NamingUtils
    {
        /// <summary>
        /// Given a set of <paramref name="existingNames"/> and a target <paramref name="desiredName"/>,
        /// finds a "best" name closest to <paramref name="desiredName"/> that is not in <paramref name="existingNames"/>.
        /// </summary>
        /// <remarks>
        /// <para>
        /// This helper is most useful in scenarios when creating new objects in a set
        /// (such as adding new difficulties to a beatmap set, or creating a clone of an existing object that needs a unique name).
        /// If <paramref name="desiredName"/> is already present in <paramref name="existingNames"/>,
        /// this method will append the lowest possible number in brackets that doesn't conflict with <paramref name="existingNames"/>
        /// to <paramref name="desiredName"/> and return that.
        /// See <c>osu.Game.Tests.Utils.NamingUtilsTest</c> for concrete examples of behaviour.
        /// </para>
        /// <para>
        /// <paramref name="desiredName"/> and <paramref name="existingNames"/> are compared in a case-insensitive manner,
        /// so this method is safe to use for naming files in a platform-invariant manner.
        /// </para>
        /// </remarks>
        public static string GetNextBestName(IEnumerable<string> existingNames, string desiredName)
        {
            int bestNumber = findBestNumber(existingNames, desiredName.AsSpan(), ReadOnlySpan<char>.Empty);

            return bestNumber == 0
                ? desiredName
                : $"{desiredName} ({bestNumber})";
        }

        /// <summary>
        /// Given a set of <paramref name="existingFilenames"/> and a desired target <paramref name="desiredFilename"/>
        /// finds a filename closest to <paramref name="desiredFilename"/> that is not in <paramref name="existingFilenames"/>
        /// </summary>
        public static string GetNextBestFilename(IEnumerable<string> existingFilenames, string desiredFilename)
        {
            ReadOnlySpan<char> desiredSpan = desiredFilename.AsSpan();
            ReadOnlySpan<char> name = Path.GetFileNameWithoutExtension(desiredSpan);
            ReadOnlySpan<char> extension = Path.GetExtension(desiredSpan);

            int bestNumber = findBestNumber(existingFilenames, name, extension);

            return bestNumber == 0
                ? desiredFilename
                : $"{name} ({bestNumber}){extension}";
        }

        private static int findBestNumber(IEnumerable<string> existingNames, ReadOnlySpan<char> baseName, ReadOnlySpan<char> extension)
        {
            // Track copy numbers 0..63 in a single register bitmask to avoid allocating a HashSet in common cases.
            ulong smallTakenMask = 0;
            HashSet<int>? largeTaken = null;
            int minLength = baseName.Length + extension.Length;

            foreach (string existing in existingNames)
            {
                if (existing.Length < minLength)
                    continue;

                ReadOnlySpan<char> span = existing.AsSpan();

                if (!span.StartsWith(baseName, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!extension.IsEmpty && !span.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                    continue;

                ReadOnlySpan<char> middle = span.Slice(baseName.Length, span.Length - minLength);

                if (middle.IsEmpty)
                {
                    smallTakenMask |= 1UL;
                    continue;
                }

                // Match " ([1-9][0-9]*)"
                if (middle.Length < 4 || middle[0] != ' ' || middle[1] != '(' || middle[^1] != ')')
                    continue;

                ReadOnlySpan<char> digits = middle.Slice(2, middle.Length - 3);
                if (digits[0] < '1' || digits[0] > '9')
                    continue;

                bool allDigits = true;
                for (int i = 1; i < digits.Length; i++)
                {
                    char c = digits[i];
                    if (c < '0' || c > '9')
                    {
                        allDigits = false;
                        break;
                    }
                }

                if (!allDigits)
                    continue;

                int copyNumber = int.Parse(digits, CultureInfo.InvariantCulture);

                if ((uint)copyNumber < 64)
                {
                    smallTakenMask |= 1UL << copyNumber;
                }
                else
                {
                    largeTaken ??= new HashSet<int>();
                    largeTaken.Add(copyNumber);
                }
            }

            if (smallTakenMask != ulong.MaxValue)
                return BitOperations.TrailingZeroCount(~smallTakenMask);

            int bestNumber = 64;
            while (largeTaken != null && largeTaken.Contains(bestNumber))
                bestNumber++;

            return bestNumber;
        }
    }
}
