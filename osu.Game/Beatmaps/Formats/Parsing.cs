// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Globalization;

namespace osu.Game.Beatmaps.Formats
{
    /// <summary>
    /// Helper methods to parse from string to number and perform very basic validation.
    /// </summary>
    public static class Parsing
    {
        public const int MAX_COORDINATE_VALUE = 131072;

        public const double MAX_PARSE_VALUE = int.MaxValue;

        public static float ParseFloat(string input, float parseLimit = (float)MAX_PARSE_VALUE, bool allowNaN = false)
            => ParseFloat(input.AsSpan(), parseLimit, allowNaN);

        public static float ParseFloat(ReadOnlySpan<char> input, float parseLimit = (float)MAX_PARSE_VALUE, bool allowNaN = false)
        {
            if (input.Length > 0 && input.Length <= 9)
            {
                bool negative = input[0] == '-';
                int start = negative ? 1 : 0;

                if (start < input.Length)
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

                    if (allDigits && val <= 16777216)
                    {
                        float result = negative ? (val == 0 ? -0f : -val) : val;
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

        public static double ParseDouble(string input, double parseLimit = MAX_PARSE_VALUE, bool allowNaN = false)
            => ParseDouble(input.AsSpan(), parseLimit, allowNaN);

        public static double ParseDouble(ReadOnlySpan<char> input, double parseLimit = MAX_PARSE_VALUE, bool allowNaN = false)
        {
            if (input.Length > 0 && input.Length <= 9)
            {
                bool negative = input[0] == '-';
                int start = negative ? 1 : 0;

                if (start < input.Length)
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
                        double result = negative ? (val == 0 ? -0.0 : -val) : val;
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
