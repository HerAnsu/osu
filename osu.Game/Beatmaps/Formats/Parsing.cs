// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace osu.Game.Beatmaps.Formats
{
    /// <summary>
    /// Helper methods to parse from string to number and perform very basic validation.
    /// </summary>
    public static class Parsing
    {
        public const int MAX_COORDINATE_VALUE = 131072;

        public const double MAX_PARSE_VALUE = int.MaxValue;

        // Exact IEEE-754 powers of 10 (5^22 < 2^53 for double; 5^10 < 2^24 for float).
        // Dividing an exact integer mantissa by an exact power of 10 performs a single correctly-rounded IEEE-754 division,
        // producing results bit-for-bit identical to double.Parse / float.Parse.
        private static readonly double[] pow10_double =
        [
            1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10,
            1e11, 1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22
        ];

        private static readonly float[] pow10_float =
        [
            1e0f, 1e1f, 1e2f, 1e3f, 1e4f, 1e5f, 1e6f, 1e7f, 1e8f, 1e9f, 1e10f
        ];

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ParseFloat(string input, float parseLimit = (float)MAX_PARSE_VALUE, bool allowNaN = false)
            => ParseFloat(input.AsSpan(), parseLimit, allowNaN);

        public static float ParseFloat(ReadOnlySpan<char> input, float parseLimit = (float)MAX_PARSE_VALUE, bool allowNaN = false)
        {
            if (input.Length > 0)
            {
                bool negative = input[0] == '-';
                int i = negative ? 1 : 0;

                if (i < input.Length)
                {
                    uint mantissa = 0;
                    int fracDigits = 0;
                    bool seenDot = false;
                    bool anyDigit = false;
                    bool fastValid = true;

                    for (; i < input.Length; i++)
                    {
                        char c = input[i];
                        uint d = (uint)(c - '0');

                        if (d <= 9)
                        {
                            anyDigit = true;

                            if (seenDot)
                            {
                                if (++fracDigits > 10)
                                {
                                    fastValid = false;
                                    break;
                                }
                            }

                            uint next = mantissa * 10u + d;
                            if (next > 16777216u)
                            {
                                fastValid = false;
                                break;
                            }

                            mantissa = next;
                        }
                        else if (c == '.' && !seenDot)
                        {
                            seenDot = true;
                        }
                        else
                        {
                            fastValid = false;
                            break;
                        }
                    }

                    if (fastValid && anyDigit)
                    {
                        float result = fracDigits == 0 ? (float)mantissa : (float)mantissa / pow10_float[fracDigits];
                        if (negative)
                            result = -result;

                        if (result < -parseLimit) throw new OverflowException("Value is too low");
                        if (result > parseLimit) throw new OverflowException("Value is too high");
                        return result;
                    }
                }
            }

            float output = float.Parse(input, CultureInfo.InvariantCulture);

            if (output < -parseLimit) throw new OverflowException("Value is too low");
            if (output > parseLimit) throw new OverflowException("Value is too high");

            if (!allowNaN && float.IsNaN(output)) throw new FormatException("Not a number");

            return output;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double ParseDouble(string input, double parseLimit = MAX_PARSE_VALUE, bool allowNaN = false)
            => ParseDouble(input.AsSpan(), parseLimit, allowNaN);

        public static double ParseDouble(ReadOnlySpan<char> input, double parseLimit = MAX_PARSE_VALUE, bool allowNaN = false)
        {
            if (input.Length > 0)
            {
                bool negative = input[0] == '-';
                int i = negative ? 1 : 0;

                if (i < input.Length)
                {
                    ulong mantissa = 0;
                    int sigDigits = 0;
                    int fracDigits = 0;
                    bool seenDot = false;
                    bool anyDigit = false;
                    bool fastValid = true;

                    for (; i < input.Length; i++)
                    {
                        char c = input[i];
                        uint d = (uint)(c - '0');

                        if (d <= 9)
                        {
                            anyDigit = true;

                            if (seenDot)
                            {
                                if (++fracDigits > 22)
                                {
                                    fastValid = false;
                                    break;
                                }
                            }

                            if (mantissa != 0 || d != 0)
                            {
                                if (++sigDigits > 15)
                                {
                                    fastValid = false;
                                    break;
                                }

                                mantissa = mantissa * 10ul + d;
                            }
                        }
                        else if (c == '.' && !seenDot)
                        {
                            seenDot = true;
                        }
                        else
                        {
                            fastValid = false;
                            break;
                        }
                    }

                    if (fastValid && anyDigit)
                    {
                        double result = fracDigits == 0 ? (double)mantissa : (double)mantissa / pow10_double[fracDigits];
                        if (negative)
                            result = -result;

                        if (result < -parseLimit) throw new OverflowException("Value is too low");
                        if (result > parseLimit) throw new OverflowException("Value is too high");
                        return result;
                    }
                }
            }

            double output = double.Parse(input, CultureInfo.InvariantCulture);

            if (output < -parseLimit) throw new OverflowException("Value is too low");
            if (output > parseLimit) throw new OverflowException("Value is too high");

            if (!allowNaN && double.IsNaN(output)) throw new FormatException("Not a number");

            return output;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ParseInt(string input, int parseLimit = (int)MAX_PARSE_VALUE)
            => ParseInt(input.AsSpan(), parseLimit);

        public static int ParseInt(ReadOnlySpan<char> input, int parseLimit = (int)MAX_PARSE_VALUE)
        {
            if (input.Length > 0 && input.Length <= 10)
            {
                bool negative = input[0] == '-';
                int start = negative ? 1 : 0;

                if (start < input.Length && input.Length - start <= 9)
                {
                    int val = 0;
                    bool allDigits = true;

                    for (int i = start; i < input.Length; i++)
                    {
                        uint d = (uint)(input[i] - '0');
                        if (d > 9)
                        {
                            allDigits = false;
                            break;
                        }

                        val = val * 10 + (int)d;
                    }

                    if (allDigits)
                    {
                        int result = negative ? -val : val;
                        if (result > parseLimit) throw new OverflowException("Value is too high");
                        if (result < -parseLimit) throw new OverflowException("Value is too low");
                        return result;
                    }
                }
            }

            int output = int.Parse(input, CultureInfo.InvariantCulture);

            if (output < -parseLimit) throw new OverflowException("Value is too low");
            if (output > parseLimit) throw new OverflowException("Value is too high");

            return output;
        }
    }
}
