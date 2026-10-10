// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Utils;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry
{
    /// <summary>
    /// Represents an infinite 2D line defined by a position anchor and a direction vector.
    /// Interoperates seamlessly with osu.Framework's <see cref="Line"/>.
    /// </summary>
    public struct Line2 : IEquatable<Line2>
    {
        public Vector2 PositionVector;
        public Vector2 DirectionVector;

        public Line2(Vector2 positionVector, Vector2 directionVector)
        {
            PositionVector = positionVector;
            DirectionVector = directionVector;
        }

        public static Line2 FromPoints(Vector2 p1, Vector2 p2) =>
            new(p1, (p2 - p1).Normalized());

        /// <summary>
        /// Converts an <see cref="Line"/> segment into an infinite <see cref="Line2"/>.
        /// </summary>
        public static implicit operator Line2(Line line) => FromPoints(line.StartPoint, line.EndPoint);

        /// <summary>
        /// Creates a finite <see cref="Line"/> segment along this line starting at <see cref="PositionVector"/> with the given length.
        /// </summary>
        public Line ToLineSegment(float length) => new(PositionVector, PositionVector + DirectionVector * length);

        public Vector2 PointOnLine(double t) =>
            PositionVector + DirectionVector * (float)t;

        public static double Distance(Line2 line, Vector2 point)
        {
            double len = line.DirectionVector.Length;
            if (Precision.AlmostEquals(len, 0))
                return Vector2.Distance(line.PositionVector, point);

            return System.Math.Abs(
                line.DirectionVector.Y * point.X - line.DirectionVector.X * point.Y +
                line.PositionVector.Y * line.DirectionVector.X - line.PositionVector.X * line.DirectionVector.Y) / len;
        }

        public double DistanceTo(Vector2 point) => Distance(this, point);

        public static Vector2 NearestPoint(Line2 line, Vector2 point)
        {
            double lenSq = line.DirectionVector.LengthSquared;
            if (Precision.AlmostEquals(lenSq, 0))
                return line.PositionVector;

            float t = Vector2.Dot(point - line.PositionVector, line.DirectionVector) / (float)lenSq;
            return line.PositionVector + line.DirectionVector * t;
        }

        public Vector2 NearestPoint(Vector2 point) => NearestPoint(this, point);

        public static bool Intersection(Line2 left, Line2 right, out Vector2 result)
        {
            var p1 = left.PositionVector;
            var p2 = left.PositionVector + left.DirectionVector;
            var p3 = right.PositionVector;
            var p4 = right.PositionVector + right.DirectionVector;

            double denom = (p1.X - p2.X) * (p3.Y - p4.Y) - (p1.Y - p2.Y) * (p3.X - p4.X);
            if (Precision.AlmostEquals(denom, 0))
            {
                result = new Vector2(float.NaN);
                return false;
            }

            double t = ((p1.X - p3.X) * (p3.Y - p4.Y) - (p1.Y - p3.Y) * (p3.X - p4.X)) / denom;
            result = left.PointOnLine(t);
            return GeometryMathExtensions.IsFinite(result);
        }

        public static bool Intersection(Box2 box, Line2 line, out Vector2[] intersections)
        {
            var p1 = line.PositionVector;
            var d = line.DirectionVector;

            var list = new System.Collections.Generic.List<Vector2>(2);

            void tryAddIntersection(double t)
            {
                var pt = line.PointOnLine(t);
                if (pt.X >= box.Left - 1e-3 && pt.X <= box.Right + 1e-3 &&
                    pt.Y >= box.Top - 1e-3 && pt.Y <= box.Bottom + 1e-3)
                {
                    list.Add(pt);
                }
            }

            if (!Precision.AlmostEquals(d.X, 0))
            {
                tryAddIntersection((box.Left - p1.X) / d.X);
                tryAddIntersection((box.Right - p1.X) / d.X);
            }

            if (!Precision.AlmostEquals(d.Y, 0))
            {
                tryAddIntersection((box.Top - p1.Y) / d.Y);
                tryAddIntersection((box.Bottom - p1.Y) / d.Y);
            }

            for (int i = list.Count - 1; i > 0; i--)
            {
                for (int j = 0; j < i; j++)
                {
                    if (Vector2.DistanceSquared(list[i], list[j]) < 1e-4f)
                    {
                        list.RemoveAt(i);
                        break;
                    }
                }
            }

            intersections = [..list];
            return intersections.Length > 0;
        }

        public static bool TryGetBoundingSegment(Box2 box, Line2 line, out Vector2 p1, out Vector2 p2)
        {
            p1 = Vector2.Zero;
            p2 = Vector2.Zero;

            if (Intersection(box, line, out var intersections) && intersections.Length >= 2)
            {
                p1 = intersections[0];
                p2 = intersections[1];
                return true;
            }

            return false;
        }

        public bool Equals(Line2 other) =>
            PositionVector.Equals(other.PositionVector) && DirectionVector.Equals(other.DirectionVector);

        public override bool Equals(object? obj) => obj is Line2 other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(PositionVector, DirectionVector);

        public static bool operator ==(Line2 left, Line2 right) => left.Equals(right);
        public static bool operator !=(Line2 left, Line2 right) => !left.Equals(right);

        public override string ToString() => $"Line2(Pos: {PositionVector}, Dir: {DirectionVector})";
    }
}
