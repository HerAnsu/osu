// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace osu.Game.Utils
{
    /// <summary>
    /// Represents a tracking component used for whether a specific time instant falls into any of the provided periods.
    /// </summary>
    public class PeriodTracker
    {
        private readonly List<Period> periods;
        private int nearestIndex;

        public PeriodTracker(IEnumerable<Period> periods)
        {
            if (periods is IReadOnlyCollection<Period> { Count: 0 })
            {
                this.periods = new List<Period>();
                return;
            }

            var list = periods as List<Period> ?? periods.ToList();

            bool isSorted = true;
            for (int i = 1; i < list.Count; i++)
            {
                if (list[i].Start < list[i - 1].Start)
                {
                    isSorted = false;
                    break;
                }
            }

            if (!isSorted)
            {
                list = ReferenceEquals(list, periods) ? new List<Period>(list) : list;
                list.Sort((a, b) => a.Start.CompareTo(b.Start));
            }

            this.periods = list;
        }

        /// <summary>
        /// Whether the provided time is in any of the added periods.
        /// </summary>
        /// <param name="time">The time value to check.</param>
        public bool IsInAny(double time) => IsInAny(time, out _);

        /// <summary>
        /// Whether the provided time is in any of the added periods.
        /// </summary>
        /// <param name="time">The time value to check.</param>
        /// <param name="period">The period which matched.</param>
        public bool IsInAny(double time, [NotNullWhen(true)] out Period? period)
        {
            period = null;

            if (periods.Count == 0)
                return false;

            if (time > periods[nearestIndex].End)
            {
                while (time > periods[nearestIndex].End && nearestIndex < periods.Count - 1)
                    nearestIndex++;
            }
            else
            {
                while (time < periods[nearestIndex].Start && nearestIndex > 0)
                    nearestIndex--;
            }

            var nearest = periods[nearestIndex];
            bool isInAny = time >= nearest.Start && time <= nearest.End;

            if (isInAny)
            {
                period = nearest;
                return true;
            }

            return false;
        }
    }

    public readonly struct Period
    {
        /// <summary>
        /// The start time of this period.
        /// </summary>
        public readonly double Start;

        /// <summary>
        /// The end time of this period.
        /// </summary>
        public readonly double End;

        public double Duration => End - Start;

        public Period(double start, double end)
        {
            if (start >= end)
                throw new ArgumentException($"Invalid period provided, {nameof(start)} must be less than {nameof(end)}");

            Start = start;
            End = end;
        }
    }
}
