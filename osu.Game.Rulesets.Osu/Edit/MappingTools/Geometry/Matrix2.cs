// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry
{
    /// <summary>
    /// Represents a 2x2 matrix for 2D transforms and rotations in Mapping Tools.
    /// </summary>
    public struct Matrix2 : IEquatable<Matrix2>
    {
        public Vector2 Row0;
        public Vector2 Row1;

        public static Matrix2 Identity => new(Vector2.UnitX, Vector2.UnitY);
        public static Matrix2 Zero => new(Vector2.Zero, Vector2.Zero);

        public Matrix2(Vector2 row0, Vector2 row1)
        {
            Row0 = row0;
            Row1 = row1;
        }

        public static Matrix2 CreateRotation(double radians)
        {
            float cos = (float)System.Math.Cos(radians);
            float sin = (float)System.Math.Sin(radians);
            return new(new(cos, -sin), new(sin, cos));
        }

        public static Vector2 Mult(Matrix2 m, Vector2 v) =>
            new(m.Row0.X * v.X + m.Row0.Y * v.Y,
                m.Row1.X * v.X + m.Row1.Y * v.Y);

        public void Transpose() => (Row0.Y, Row1.X) = (Row1.X, Row0.Y);

        public bool Equals(Matrix2 other) => Row0.Equals(other.Row0) && Row1.Equals(other.Row1);
        public override bool Equals(object? obj) => obj is Matrix2 other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Row0, Row1);
        public static bool operator ==(Matrix2 left, Matrix2 right) => left.Equals(right);
        public static bool operator !=(Matrix2 left, Matrix2 right) => !left.Equals(right);
    }
}
