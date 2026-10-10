// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics.Primitives;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry
{
    /// <summary>
    /// Defines a 2D bounding box rectangle for geometric queries and clipping.
    /// Interoperates seamlessly with osu.Framework's <see cref="RectangleF"/>.
    /// </summary>
    public struct Box2 : IEquatable<Box2>
    {
        public double Left;
        public double Right;
        public double Top;
        public double Bottom;

        public Box2(double left, double top, double right, double bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        public Box2(Vector2 topLeft, Vector2 bottomRight)
        {
            Left = topLeft.X;
            Top = topLeft.Y;
            Right = bottomRight.X;
            Bottom = bottomRight.Y;
        }

        public static Box2 Empty => default;

        public static Box2 FromDimensions(double left, double top, double width, double height) =>
            new(left, top, left + width, top + height);

        public static Box2 FromPoints(Vector2 a, Vector2 b) =>
            new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

        public double Width => Math.Abs(Right - Left);
        public double Height => Math.Abs(Bottom - Top);
        public Vector2 Centre => new((float)(Left + Right) / 2, (float)(Top + Bottom) / 2);

        public bool Contains(Vector2 point) =>
            point.X >= Left && point.X <= Right && point.Y >= Top && point.Y <= Bottom;

        public Box2 Inflate(double amount) => Inflate(amount, amount);

        public Box2 Inflate(double horizontal, double vertical) =>
            new(Left - horizontal, Top - vertical, Right + horizontal, Bottom + vertical);

        public static implicit operator RectangleF(Box2 box) =>
            new((float)box.Left, (float)box.Top, (float)box.Width, (float)box.Height);

        public static implicit operator Box2(RectangleF rect) =>
            new(rect.Left, rect.Top, rect.Right, rect.Bottom);

        public bool Equals(Box2 other) =>
            Left.Equals(other.Left) && Right.Equals(other.Right) && Top.Equals(other.Top) && Bottom.Equals(other.Bottom);

        public override bool Equals(object? obj) => obj is Box2 other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Left, Right, Top, Bottom);

        public static bool operator ==(Box2 left, Box2 right) => left.Equals(right);
        public static bool operator !=(Box2 left, Box2 right) => !left.Equals(right);

        public override string ToString() => $"({Left}, {Top}, {Right}, {Bottom})";
    }
}
