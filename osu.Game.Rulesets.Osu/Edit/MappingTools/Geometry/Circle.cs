// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Utils;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry
{
    /// <summary>
    /// Represents a 2D circle defined by a center point and radius.
    /// </summary>
    public struct Circle : IEquatable<Circle>
    {
        public Vector2 Centre;
        public double Radius;

        public Circle(Vector2 centre, double radius)
        {
            Centre = centre;
            Radius = radius;
        }

        public Circle(Vector2 centre, Vector2 outerPoint)
        {
            Centre = centre;
            Radius = Vector2.Distance(centre, outerPoint);
        }

        public static readonly Circle UnitCircle = new(Vector2.Zero, 1);

        public static bool FromPoints(Vector2 a, Vector2 b, Vector2 c, out Circle circle)
        {
            if (!GeometryMathExtensions.IsFinite(a, b, c))
            {
                circle = default;
                return false;
            }

            var arc = new CircularArcProperties([a, b, c]);
            if (!arc.IsValid || !GeometryMathExtensions.IsFinite(arc.Centre) || !double.IsFinite(arc.Radius) || arc.Radius is <= 0 or > 50000)
            {
                circle = default;
                return false;
            }

            circle = new Circle(arc.Centre, arc.Radius);
            return true;
        }

        public static bool Intersection(Circle left, Line2 right, out Vector2[] intersections)
        {
            if (!GeometryMathExtensions.IsFinite(left.Centre) || !double.IsFinite(left.Radius) || left.Radius <= 0)
            {
                intersections = [];
                return false;
            }

            double p1 = right.PositionVector.X;
            double p2 = right.PositionVector.Y;
            double d1 = right.DirectionVector.X;
            double d2 = right.DirectionVector.Y;
            double c1 = left.Centre.X;
            double c2 = left.Centre.Y;
            double r = left.Radius;

            double a = d1 * d1 + d2 * d2;
            if (Precision.AlmostEquals(a, 0))
            {
                intersections = [];
                return false;
            }

            double b = 2 * (d1 * (p1 - c1) + d2 * (p2 - c2));
            double c = (p1 - c1) * (p1 - c1) + (p2 - c2) * (p2 - c2) - r * r;
            double discriminant = b * b - 4 * a * c;

            if (discriminant < -Precision.DOUBLE_EPSILON)
            {
                intersections = [];
                return false;
            }

            if (Precision.AlmostEquals(discriminant, 0))
            {
                double t = -b / (2 * a);
                intersections = [right.PointOnLine(t)];
                return true;
            }

            double sqrtDisc = System.Math.Sqrt(discriminant);
            double t1 = (-b + sqrtDisc) / (2 * a);
            double t2 = (-b - sqrtDisc) / (2 * a);
            intersections = [right.PointOnLine(t1), right.PointOnLine(t2)];
            return true;
        }

        public static bool Intersection(Circle left, Circle right, out Vector2[] intersections)
        {
            if (!GeometryMathExtensions.IsFinite(left.Centre, right.Centre) ||
                !double.IsFinite(left.Radius) || !double.IsFinite(right.Radius) ||
                left.Radius <= 0 || right.Radius <= 0)
            {
                intersections = [];
                return false;
            }

            double d = Vector2.Distance(left.Centre, right.Centre);
            if (d > left.Radius + right.Radius || d < System.Math.Abs(left.Radius - right.Radius) || Precision.AlmostEquals(d, 0))
            {
                intersections = [];
                return false;
            }

            double a = (left.Radius * left.Radius - right.Radius * right.Radius + d * d) / (2 * d);
            double hSq = left.Radius * left.Radius - a * a;
            if (hSq < -Precision.DOUBLE_EPSILON)
            {
                intersections = [];
                return false;
            }

            double h = System.Math.Sqrt(System.Math.Max(0, hSq));
            Vector2 p2 = left.Centre + (float)(a / d) * (right.Centre - left.Centre);

            if (Precision.AlmostEquals(h, 0))
            {
                intersections = [p2];
                return true;
            }

            Vector2 offset = new(
                (float)(h * (right.Centre.Y - left.Centre.Y) / d),
                (float)(h * (right.Centre.X - left.Centre.X) / d));

            intersections =
            [
                new(p2.X + offset.X, p2.Y - offset.Y),
                new(p2.X - offset.X, p2.Y + offset.Y)
            ];
            return true;
        }

        public double Distance(Vector2 point) =>
            System.Math.Abs(Vector2.Distance(Centre, point) - Radius);

        public double DistanceTo(Vector2 point) => Distance(point);

        public bool AlmostEquals(Circle other, double acceptableDifference = Precision.DOUBLE_EPSILON) =>
            Precision.AlmostEquals(Centre.X, other.Centre.X, acceptableDifference) &&
            Precision.AlmostEquals(Centre.Y, other.Centre.Y, acceptableDifference) &&
            Precision.AlmostEquals(Radius, other.Radius, acceptableDifference);

        public Vector2 NearestPoint(Vector2 point)
        {
            if (!GeometryMathExtensions.IsFinite(point))
                return Centre + new Vector2((float)Radius, 0);

            Vector2 dir = point - Centre;
            if (dir.LengthSquared < 1e-6f)
                return Centre + new Vector2((float)Radius, 0);

            return Centre + dir.Normalized() * (float)Radius;
        }

        public Vector2[] TangentPoints(Vector2 point)
        {
            double d = Vector2.Distance(Centre, point);
            if (d < Radius - Precision.DOUBLE_EPSILON)
                return [];

            if (Precision.AlmostEquals(d, Radius))
                return [point];

            double angle = System.Math.Acos(Radius / d);
            Vector2 baseDir = (point - Centre).Normalized();

            return
            [
                Centre + baseDir.Rotate(angle) * (float)Radius,
                Centre + baseDir.Rotate(-angle) * (float)Radius
            ];
        }

        public static bool TangentCircles(Circle circle, Vector2 p1, Vector2 p2, out Circle c1, out Circle c2)
        {
            c1 = default;
            c2 = default;

            if (Precision.AlmostEquals(Vector2.DistanceSquared(p1, p2), 0))
                return false;

            Vector2 middle = (p1 + p2) / 2;
            Vector2 xAxis = (p2 - p1).Normalized();
            Vector2 yAxis = xAxis.PerpendicularLeft();

            Matrix2 transform = new(xAxis, yAxis);

            var p1t = Matrix2.Mult(transform, p1 - middle);
            var p2t = Matrix2.Mult(transform, p2 - middle);
            var centret = Matrix2.Mult(transform, circle.Centre - middle);

            double d1 = p2t.X;
            double r = circle.Radius;
            double x3 = centret.X;
            double y3 = centret.Y;

            double a = 4 * d1 * d1 - 4 * x3 * x3 - 4 * y3 * y3;
            double b = 4 * y3 * (d1 * d1 - r * r + x3 * x3 + y3 * y3);
            double c = 4 * d1 * d1 * r * r - System.Math.Pow(d1 * d1 - r * r + x3 * x3 + y3 * y3, 2);

            double disc = b * b - 4 * a * c;
            if (disc < 0)
                return false;

            double sqrtDisc = System.Math.Sqrt(disc);
            double yt1 = (-b + sqrtDisc) / (2 * a);
            double yt2 = (-b - sqrtDisc) / (2 * a);

            var c1Centre = new Vector2(0, (float)yt1);
            var c2Centre = new Vector2(0, (float)yt2);

            c1 = new Circle(Matrix2.Mult(transform, c1Centre) + middle, Vector2.Distance(c1Centre, p1t));
            c2 = new Circle(Matrix2.Mult(transform, c2Centre) + middle, Vector2.Distance(c2Centre, p1t));
            return true;
        }

        public bool Equals(Circle other) =>
            Centre.Equals(other.Centre) && Precision.AlmostEquals(Radius, other.Radius);

        public override bool Equals(object? obj) => obj is Circle other && Equals(other);

        public override int GetHashCode()
        {
            int cx = (int)System.Math.Round(Centre.X * 100);
            int cy = (int)System.Math.Round(Centre.Y * 100);
            int r = (int)System.Math.Round(Radius * 100);
            return HashCode.Combine(cx, cy, r);
        }

        public static bool operator ==(Circle left, Circle right) => left.Equals(right);
        public static bool operator !=(Circle left, Circle right) => !left.Equals(right);

        public override string ToString() => $"Circle(Centre: {Centre}, Radius: {Radius:F2})";
    }
}
