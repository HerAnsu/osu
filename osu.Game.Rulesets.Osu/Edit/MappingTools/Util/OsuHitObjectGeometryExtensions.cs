// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Utils;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;
using Box2 = osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry.Box2;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Util
{
    /// <summary>
    /// Extension methods providing spatial geometry extraction, arc detection,
    /// exit tangents, and path sampling for <see cref="OsuHitObject"/> instances across all mapping tools.
    /// </summary>
    public static class OsuHitObjectGeometryExtensions
    {
        /// <summary>
        /// Gets the starting playfield position of this hit object.
        /// </summary>
        public static Vector2 GetStartPosition(this OsuHitObject ho) => ho.Position;

        /// <summary>
        /// Computes the true physical tail position of this hit object on the playfield.
        /// For sliders, correctly evaluates path end geometry regardless of repeat/span count.
        /// </summary>
        public static Vector2 GetEndPosition(this OsuHitObject ho)
        {
            if (ho is Slider slider)
            {
                var endOffset = (Vector2)slider.Path.PositionAt(1.0);
                var endPos = ho.Position + endOffset;
                return GeometryMathExtensions.IsFinite(endPos) ? endPos : ho.Position;
            }

            return ho.Position;
        }

        /// <summary>
        /// Determines whether this hit object is a linear slider (either strictly linear type or a 2-point segment).
        /// </summary>
        public static bool IsLinearSlider(this OsuHitObject ho) =>
            ho is Slider { Path.ControlPoints: { Count: >= 2 } cps } &&
            (cps[0].Type == PathType.LINEAR || cps.Count == 2);

        /// <summary>
        /// Determines whether this hit object is a 3-point circular arc slider.
        /// </summary>
        public static bool IsPerfectCurveSlider(this OsuHitObject ho) =>
            ho is Slider { Path.ControlPoints: { Count: 3 } cps } &&
            cps[0].Type == PathType.PERFECT_CURVE;

        /// <summary>
        /// Extracts the absolute playfield control points for this hit object.
        /// </summary>
        public static IReadOnlyList<Vector2> GetControlPoints(this OsuHitObject ho)
        {
            if (ho is not Slider slider)
                return [ho.Position];

            var cps = slider.Path.ControlPoints;
            var list = new Vector2[cps.Count];
            var pos = ho.Position;
            for (int i = 0; i < cps.Count; i++)
                list[i] = pos + cps[i].Position;

            return list;
        }

        /// <summary>
        /// Resolves the defining <see cref="Circle"/> for a 3-point circular arc slider.
        /// Returns true if the slider is a valid circular arc and its geometry is finite.
        /// </summary>
        public static bool TryGetPerfectCurveCircle(this OsuHitObject ho, out Circle circle)
        {
            circle = default;
            if (ho is not Slider slider)
                return false;

            var cps = slider.Path.ControlPoints;
            if (cps.Count != 3 || cps[0].Type != PathType.PERFECT_CURVE)
                return false;

            var pos = ho.Position;
            var p0 = pos + cps[0].Position;
            var p1 = pos + cps[1].Position;
            var p2 = pos + cps[2].Position;

            return Circle.FromPoints(p0, p1, p2, out circle) &&
                   GeometryMathExtensions.IsFinite(circle.Centre) &&
                   double.IsFinite(circle.Radius) && circle.Radius is > 0 and <= 50000;
        }

        /// <summary>
        /// Calculates the normalized tangent vector in the flow direction exiting the tail of the slider.
        /// Falls back to the direction between the last two control points if the path tangent is degenerate.
        /// </summary>
        public static Vector2? GetExitFlowDirection(this OsuHitObject ho)
        {
            if (ho is not Slider slider)
                return null;

            var endPos = ho.Position + slider.CurvePositionAt(1.0);
            var preEndPos = ho.Position + slider.CurvePositionAt(0.95);

            if (!GeometryMathExtensions.IsFinite(endPos))
                return null;

            var dir = endPos - preEndPos;
            if (!GeometryMathExtensions.IsNonZeroAndFinite(dir))
            {
                var cps = slider.Path.ControlPoints;
                if (cps.Count >= 2)
                    dir = cps[^1].Position - cps[^2].Position;
            }

            if (!GeometryMathExtensions.IsNonZeroAndFinite(dir))
                return null;

            return dir.Normalized();
        }

        /// <summary>
        /// Safely samples positions along the slider path according to point density, capped at <paramref name="maxPoints"/>.
        /// </summary>
        public static List<Vector2> SamplePath(this Slider slider, double density, int maxPoints = 200) =>
            SamplePathPositions(slider, density, maxPoints);

        /// <summary>
        /// Safely samples positions along the slider path according to point density, capped at <paramref name="maxPoints"/>.
        /// </summary>
        public static List<Vector2> SamplePathPositions(this Slider slider, double density, int maxPoints = 200)
        {
            double pixelLength = slider.Path.Distance;
            if (!double.IsFinite(pixelLength) || pixelLength <= 0)
                return [];

            int numPoints = (int)(pixelLength * density);
            if (numPoints <= 1)
                return [];

            numPoints = System.Math.Min(numPoints, maxPoints);
            var list = new List<Vector2>(numPoints);
            var pos = slider.Position;

            for (int i = 0; i < numPoints; i++)
            {
                double progress = (double)i / (numPoints - 1);
                var p = pos + slider.Path.PositionAt(progress);
                if (GeometryMathExtensions.IsFinite(p))
                    list.Add(p);
            }

            return list;
        }

        /// <summary>
        /// Samples positions and their corresponding interpolated time along the slider path.
        /// </summary>
        public static List<(Vector2 Position, double Time)> SamplePathWithTime(this Slider slider, double density, int maxPoints = 200)
        {
            double pixelLength = slider.Path.Distance;
            if (!double.IsFinite(pixelLength) || pixelLength <= 0)
                return [];

            int numPoints = (int)(pixelLength * density);
            if (numPoints <= 1)
                return [];

            numPoints = System.Math.Min(numPoints, maxPoints);
            var list = new List<(Vector2 Position, double Time)>(numPoints);
            var pos = slider.Position;
            double spanDuration = double.IsFinite(slider.SpanDuration) && slider.SpanDuration > 0
                ? slider.SpanDuration
                : (double.IsFinite(slider.Duration) && slider.Duration > 0 ? slider.Duration / System.Math.Max(1, slider.RepeatCount + 1) : 0);
            double startTime = slider.StartTime;

            for (int i = 0; i < numPoints; i++)
            {
                double progress = (double)i / (numPoints - 1);
                var p = pos + slider.Path.PositionAt(progress);
                if (GeometryMathExtensions.IsFinite(p))
                {
                    double time = progress * spanDuration + startTime;
                    list.Add((p, double.IsFinite(time) ? time : startTime));
                }
            }

            return list;
        }

        /// <summary>
        /// Computes the playfield bounding box for this <see cref="OsuHitObject"/>, accounting for its hit circle radius.
        /// </summary>
        public static Box2 GetBoundingBox(this OsuHitObject ho)
        {
            float radius = (float)(ho.Radius > 0 ? ho.Radius : OsuHitObject.OBJECT_RADIUS);

            if (ho is Slider slider)
            {
                var cps = slider.Path.ControlPoints;
                var pos = ho.Position;
                float minX = pos.X;
                float minY = pos.Y;
                float maxX = pos.X;
                float maxY = pos.Y;

                for (int i = 0; i < cps.Count; i++)
                {
                    var p = pos + cps[i].Position;
                    if (p.X < minX) minX = p.X;
                    if (p.X > maxX) maxX = p.X;
                    if (p.Y < minY) minY = p.Y;
                    if (p.Y > maxY) maxY = p.Y;
                }

                double pixelLength = slider.Path.Distance;
                if (double.IsFinite(pixelLength) && pixelLength > 0)
                {
                    int numPoints = (int)(pixelLength * 0.1);
                    if (numPoints > 1)
                    {
                        numPoints = System.Math.Min(numPoints, 20);
                        for (int i = 0; i < numPoints; i++)
                        {
                            double progress = (double)i / (numPoints - 1);
                            var p = pos + (Vector2)slider.Path.PositionAt(progress);
                            if (GeometryMathExtensions.IsFinite(p))
                            {
                                if (p.X < minX) minX = p.X;
                                if (p.X > maxX) maxX = p.X;
                                if (p.Y < minY) minY = p.Y;
                                if (p.Y > maxY) maxY = p.Y;
                            }
                        }
                    }
                }

                return new Box2(minX - radius, minY - radius, maxX + radius, maxY + radius);
            }

            return Box2.FromDimensions(ho.Position.X - radius, ho.Position.Y - radius, radius * 2, radius * 2);
        }

        /// <summary>
        /// Computes the minimal Euclidean distance from a playfield point to this <see cref="OsuHitObject"/>'s position or path.
        /// </summary>
        public static double DistanceTo(this OsuHitObject ho, Vector2 point)
        {
            if (ho is Slider slider)
            {
                var cps = slider.Path.ControlPoints;
                var pos = ho.Position;

                if (cps.Count >= 2 && ho.IsLinearSlider())
                {
                    double minLineDist = double.MaxValue;
                    for (int i = 0; i < cps.Count - 1; i++)
                    {
                        var a = pos + cps[i].Position;
                        var b = pos + cps[i + 1].Position;
                        var ab = b - a;
                        float lenSq = ab.LengthSquared;
                        if (lenSq < 1e-4f)
                        {
                            minLineDist = System.Math.Min(minLineDist, Vector2.Distance(a, point));
                        }
                        else
                        {
                            float t = System.Math.Clamp(Vector2.Dot(point - a, ab) / lenSq, 0f, 1f);
                            var proj = a + ab * t;
                            minLineDist = System.Math.Min(minLineDist, Vector2.Distance(proj, point));
                        }
                    }
                    return minLineDist;
                }

                double pixelLength = slider.Path.Distance;
                if (double.IsFinite(pixelLength) && pixelLength > 0)
                {
                    int numPoints = (int)(pixelLength * 0.2);
                    if (numPoints > 1)
                    {
                        numPoints = System.Math.Min(numPoints, 50);
                        double minDist = double.MaxValue;
                        for (int i = 0; i < numPoints; i++)
                        {
                            double progress = (double)i / (numPoints - 1);
                            var p = pos + (Vector2)slider.Path.PositionAt(progress);
                            if (GeometryMathExtensions.IsFinite(p))
                            {
                                double d = Vector2.Distance(p, point);
                                if (d < minDist)
                                    minDist = d;
                            }
                        }

                        if (minDist < double.MaxValue)
                            return minDist;
                    }
                }
            }

            return Vector2.Distance(ho.Position, point);
        }

        /// <summary>
        /// Computes the collective bounding box for a sequence of hit objects.
        /// </summary>
        public static Box2 GetBoundingBox(this IEnumerable<OsuHitObject> objects)
        {
            float minX = float.MaxValue;
            float minY = float.MaxValue;
            float maxX = float.MinValue;
            float maxY = float.MinValue;
            bool any = false;

            foreach (var ho in objects)
            {
                var box = ho.GetBoundingBox();
                if (box.Left < minX) minX = (float)box.Left;
                if (box.Top < minY) minY = (float)box.Top;
                if (box.Right > maxX) maxX = (float)box.Right;
                if (box.Bottom > maxY) maxY = (float)box.Bottom;
                any = true;
            }

            return any ? new Box2(minX, minY, maxX, maxY) : Box2.Empty;
        }

        /// <summary>
        /// Computes the geometric center of a sequence of hit objects.
        /// </summary>
        public static Vector2 GetGeometricCenter(this IEnumerable<OsuHitObject> objects)
        {
            if (objects is IReadOnlyList<OsuHitObject> list)
            {
                if (list.Count == 0)
                    return Vector2.Zero;

                if (list.Count == 1 && list[0] is not Slider)
                    return list[0].Position;

                var b = list.GetBoundingBox();
                return b == Box2.Empty ? Vector2.Zero : b.Centre;
            }

            OsuHitObject? first = null;
            int count = 0;
            foreach (var ho in objects)
            {
                first ??= ho;
                count++;
                if (count > 1) break;
            }

            if (count == 0 || first == null)
                return Vector2.Zero;

            if (count == 1 && first is not Slider)
                return first.Position;

            var box = objects.GetBoundingBox();
            return box == Box2.Empty ? Vector2.Zero : box.Centre;
        }

        /// <summary>
        /// Translates this hit object by <paramref name="delta"/>.
        /// For sliders, all control points move along implicitly with the head.
        /// </summary>
        public static void Translate(this OsuHitObject ho, Vector2 delta)
        {
            if (!GeometryMathExtensions.IsFinite(delta) || delta == Vector2.Zero)
                return;

            ho.Position += delta;
        }

        /// <summary>
        /// Translates a sequence of hit objects by <paramref name="delta"/>.
        /// </summary>
        public static void Translate(this IEnumerable<OsuHitObject> objects, Vector2 delta)
        {
            if (!GeometryMathExtensions.IsFinite(delta) || delta == Vector2.Zero)
                return;

            foreach (var ho in objects)
                ho.Translate(delta);
        }

        /// <summary>
        /// Rotates this hit object around <paramref name="origin"/> by <paramref name="angleRadians"/>.
        /// For sliders, control points are rotated around the slider head.
        /// </summary>
        public static void Rotate(this OsuHitObject ho, Vector2 origin, double angleRadians)
        {
            if (!double.IsFinite(angleRadians) || Precision.AlmostEquals(angleRadians, 0))
                return;

            if (!GeometryMathExtensions.IsFinite(origin))
                return;

            ho.Position = (ho.Position - origin).Rotate(angleRadians) + origin;

            if (ho is Slider slider)
            {
                var cps = slider.Path.ControlPoints;
                for (int i = 0; i < cps.Count; i++)
                    cps[i].Position = cps[i].Position.Rotate(angleRadians);
            }
        }

        /// <summary>
        /// Rotates this hit object around <paramref name="origin"/> by <paramref name="angleDegrees"/>.
        /// </summary>
        public static void RotateDegrees(this OsuHitObject ho, Vector2 origin, float angleDegrees)
            => ho.Rotate(origin, float.DegreesToRadians(angleDegrees));

        /// <summary>
        /// Rotates a sequence of hit objects around <paramref name="origin"/> by <paramref name="angleRadians"/>.
        /// </summary>
        public static void Rotate(this IEnumerable<OsuHitObject> objects, Vector2 origin, double angleRadians)
        {
            if (!double.IsFinite(angleRadians) || Precision.AlmostEquals(angleRadians, 0))
                return;

            foreach (var ho in objects)
                ho.Rotate(origin, angleRadians);
        }

        /// <summary>
        /// Rotates a sequence of hit objects around <paramref name="origin"/> by <paramref name="angleDegrees"/>.
        /// </summary>
        public static void RotateDegrees(this IEnumerable<OsuHitObject> objects, Vector2 origin, float angleDegrees)
            => objects.Rotate(origin, float.DegreesToRadians(angleDegrees));

        /// <summary>
        /// Scales this hit object relative to <paramref name="origin"/> by <paramref name="scale"/>.
        /// For sliders, control points and expected length are scaled accordingly.
        /// </summary>
        public static void Scale(this OsuHitObject ho, Vector2 origin, Vector2 scale)
        {
            if (!GeometryMathExtensions.IsFinite(scale) || !GeometryMathExtensions.IsFinite(origin))
                return;

            if (scale == Vector2.One)
                return;

            ho.Position = origin + (ho.Position - origin) * scale;

            if (ho is Slider slider)
            {
                var cps = slider.Path.ControlPoints;
                for (int i = 0; i < cps.Count; i++)
                    cps[i].Position *= scale;

                if (slider.Path.ExpectedDistance.Value is double expectedDistance)
                {
                    if (Precision.AlmostEquals(scale.X, scale.Y))
                        slider.Path.ExpectedDistance.Value = expectedDistance * System.Math.Abs(scale.X);
                    else
                        slider.Path.ExpectedDistance.Value = slider.Path.CalculatedDistance;
                }
            }
        }

        /// <summary>
        /// Scales this hit object uniformly relative to <paramref name="origin"/> by <paramref name="scale"/>.
        /// </summary>
        public static void Scale(this OsuHitObject ho, Vector2 origin, float scale) =>
            ho.Scale(origin, new Vector2(scale));

        /// <summary>
        /// Scales a sequence of hit objects relative to <paramref name="origin"/> by <paramref name="scale"/>.
        /// </summary>
        public static void Scale(this IEnumerable<OsuHitObject> objects, Vector2 origin, Vector2 scale)
        {
            if (!GeometryMathExtensions.IsFinite(scale) || scale == Vector2.One)
                return;

            foreach (var ho in objects)
                ho.Scale(origin, scale);
        }

        /// <summary>
        /// Scales a sequence of hit objects uniformly relative to <paramref name="origin"/> by <paramref name="scale"/>.
        /// </summary>
        public static void Scale(this IEnumerable<OsuHitObject> objects, Vector2 origin, float scale) =>
            objects.Scale(origin, new Vector2(scale));

        /// <summary>
        /// Flips this hit object horizontally across the vertical axis <paramref name="axisX"/>.
        /// </summary>
        public static void FlipHorizontally(this OsuHitObject ho, float axisX)
        {
            if (!float.IsFinite(axisX))
                return;

            ho.Position = new Vector2(2 * axisX - ho.Position.X, ho.Position.Y);

            if (ho is Slider slider)
            {
                var cps = slider.Path.ControlPoints;
                for (int i = 0; i < cps.Count; i++)
                    cps[i].Position = new Vector2(-cps[i].Position.X, cps[i].Position.Y);
            }
        }

        /// <summary>
        /// Flips this hit object vertically across the horizontal axis <paramref name="axisY"/>.
        /// </summary>
        public static void FlipVertically(this OsuHitObject ho, float axisY)
        {
            if (!float.IsFinite(axisY))
                return;

            ho.Position = new Vector2(ho.Position.X, 2 * axisY - ho.Position.Y);

            if (ho is Slider slider)
            {
                var cps = slider.Path.ControlPoints;
                for (int i = 0; i < cps.Count; i++)
                    cps[i].Position = new Vector2(cps[i].Position.X, -cps[i].Position.Y);
            }
        }

        /// <summary>
        /// Flips a sequence of hit objects horizontally across <paramref name="axisX"/> (or their collective center if omitted).
        /// </summary>
        public static void FlipHorizontally(this IEnumerable<OsuHitObject> objects, float? axisX = null)
        {
            var list = objects as IReadOnlyList<OsuHitObject> ?? objects.ToList();
            if (list.Count == 0) return;

            float axis = axisX ?? list.GetGeometricCenter().X;
            foreach (var ho in list)
                ho.FlipHorizontally(axis);
        }

        /// <summary>
        /// Flips a sequence of hit objects vertically across <paramref name="axisY"/> (or their collective center if omitted).
        /// </summary>
        public static void FlipVertically(this IEnumerable<OsuHitObject> objects, float? axisY = null)
        {
            var list = objects as IReadOnlyList<OsuHitObject> ?? objects.ToList();
            if (list.Count == 0) return;

            float axis = axisY ?? list.GetGeometricCenter().Y;
            foreach (var ho in list)
                ho.FlipVertically(axis);
        }
    }
}
