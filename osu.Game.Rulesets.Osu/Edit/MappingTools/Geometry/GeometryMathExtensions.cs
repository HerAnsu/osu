// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Runtime.CompilerServices;
using osu.Framework.Utils;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry
{
    /// <summary>
    /// Core 2D geometric and vector utility extension methods shared across Mapping Tools.
    /// </summary>
    public static class GeometryMathExtensions
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2 PerpendicularLeft(this Vector2 v) => new(-v.Y, v.X);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector2 PerpendicularRight(this Vector2 v) => new(v.Y, -v.X);

        public static Vector2 Rotate(this Vector2 v, double angleRadians)
        {
            float cos = (float)System.Math.Cos(angleRadians);
            float sin = (float)System.Math.Sin(angleRadians);
            return new(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
        }

        public static Vector2 Mirror(this Vector2 v, Line2 axis)
        {
            Vector2 nearest = Line2.NearestPoint(axis, v);
            return v + 2 * (nearest - v);
        }

        public static Vector2 ComplexProduct(Vector2 left, Vector2 right) =>
            new(left.X * right.X - left.Y * right.Y,
                left.X * right.Y + left.Y * right.X);

        public static Vector2 ComplexQuotient(Vector2 left, Vector2 right)
        {
            float lenSq = right.LengthSquared;
            if (Precision.AlmostEquals(lenSq, 0))
                return Vector2.Zero;

            return new(
                (left.X * right.X + left.Y * right.Y) / lenSq,
                (left.Y * right.X - left.X * right.Y) / lenSq);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool AlmostEquals(double a, double b, double acceptableDifference = Precision.DOUBLE_EPSILON) =>
            System.Math.Abs(a - b) <= acceptableDifference;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsFinite(Vector2 a, Vector2 b) => IsFinite(a) && IsFinite(b);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsFinite(Vector2 a, Vector2 b, Vector2 c) => IsFinite(a) && IsFinite(b) && IsFinite(c);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsFinite(Vector2 a, Vector2 b, Vector2 c, Vector2 d) => IsFinite(a) && IsFinite(b) && IsFinite(c) && IsFinite(d);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsNonZeroAndFinite(Vector2 v, float minLengthSq = 1e-6f) =>
            IsFinite(v) && v.LengthSquared >= minLengthSq;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool AreDistinctAndFinite(Vector2 a, Vector2 b, float minDistanceSq = 1e-4f) =>
            IsFinite(a, b) && Vector2.DistanceSquared(a, b) >= minDistanceSq;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool AreDistinctAndFinite(Vector2 a, Vector2 b, Vector2 c, float minDistanceSq = 1e-4f) =>
            AreDistinctAndFinite(a, b, minDistanceSq) &&
            AreDistinctAndFinite(b, c, minDistanceSq) &&
            AreDistinctAndFinite(a, c, minDistanceSq);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool AreDistinctAndFinite(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float minDistanceSq = 1e-4f) =>
            AreDistinctAndFinite(a, b, c, minDistanceSq) &&
            AreDistinctAndFinite(a, d, minDistanceSq) &&
            AreDistinctAndFinite(b, d, minDistanceSq) &&
            AreDistinctAndFinite(c, d, minDistanceSq);

        /// <summary>
        /// Solves the quadratic equation a*t^2 + b*t + c = 0, returning real roots t1 and t2 if they exist.
        /// </summary>
        public static bool SolveQuadratic(double a, double b, double c, out double t1, out double t2)
        {
            if (Precision.AlmostEquals(a, 0))
            {
                t2 = double.NaN;
                if (Precision.AlmostEquals(b, 0))
                {
                    t1 = double.NaN;
                    return false;
                }

                t1 = -c / b;
                return true;
            }

            double disc = b * b - 4 * a * c;
            if (disc < 0)
            {
                t1 = t2 = double.NaN;
                return false;
            }

            double s = System.Math.Sqrt(disc);
            t1 = (-b + s) / (2 * a);
            t2 = (-b - s) / (2 * a);
            return true;
        }
    }
}
