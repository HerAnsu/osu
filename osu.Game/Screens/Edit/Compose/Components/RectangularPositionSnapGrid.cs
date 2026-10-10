// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Bindables;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Screens.Edit.Compose.Components
{
    public partial class RectangularPositionSnapGrid : LinedPositionSnapGrid
    {
        /// <summary>
        /// The spacing between grid lines of this <see cref="RectangularPositionSnapGrid"/>.
        /// </summary>
        public Bindable<Vector2> Spacing { get; } = new Bindable<Vector2>(Vector2.One);

        /// <summary>
        /// The rotation in degrees of the grid lines of this <see cref="RectangularPositionSnapGrid"/>.
        /// </summary>
        public BindableFloat GridLineRotation { get; } = new BindableFloat();

        public RectangularPositionSnapGrid()
        {
            Spacing.BindValueChanged(_ => GridCache.Invalidate());
            GridLineRotation.BindValueChanged(_ => GridCache.Invalidate());
        }

        protected override void CreateContent()
        {
            var drawSize = DrawSize;
            float rotation = float.IsFinite(GridLineRotation.Value) ? GridLineRotation.Value : 0f;
            var rot = Quaternion.FromAxisAngle(Vector3.UnitZ, MathHelper.DegreesToRadians(rotation));

            Vector2 spacingVal = Spacing.Value;
            float sx = float.IsFinite(spacingVal.X) && spacingVal.X >= 1f ? spacingVal.X : 1f;
            float sy = float.IsFinite(spacingVal.Y) && spacingVal.Y >= 1f ? spacingVal.Y : 1f;
            Vector2 spacing = new Vector2(sx, sy);

            GenerateGridLines(Vector2.Transform(new Vector2(0, -spacing.Y), rot), drawSize);
            GenerateGridLines(Vector2.Transform(new Vector2(0, spacing.Y), rot), drawSize);

            GenerateGridLines(Vector2.Transform(new Vector2(-spacing.X, 0), rot), drawSize);
            GenerateGridLines(Vector2.Transform(new Vector2(spacing.X, 0), rot), drawSize);

            GenerateOutline(drawSize);
        }

        public override Vector2 GetSnappedPosition(Vector2 original)
        {
            if (!float.IsFinite(original.X) || !float.IsFinite(original.Y))
                return StartPosition.Value;

            Vector2 spacingVal = Spacing.Value;
            float sx = float.IsFinite(spacingVal.X) && spacingVal.X >= 1f ? spacingVal.X : 1f;
            float sy = float.IsFinite(spacingVal.Y) && spacingVal.Y >= 1f ? spacingVal.Y : 1f;
            Vector2 spacing = new Vector2(sx, sy);

            float rotation = float.IsFinite(GridLineRotation.Value) ? GridLineRotation.Value : 0f;
            Vector2 relativeToStart = GeometryUtils.RotateVector(original - StartPosition.Value, rotation);
            Vector2 offset = Vector2.Divide(relativeToStart, spacing);
            if (!float.IsFinite(offset.X) || !float.IsFinite(offset.Y))
                return StartPosition.Value;

            Vector2 roundedOffset = new Vector2(MathF.Round(offset.X), MathF.Round(offset.Y));

            return StartPosition.Value + GeometryUtils.RotateVector(Vector2.Multiply(roundedOffset, spacing), -rotation);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            Spacing.UnbindAll();
            GridLineRotation.UnbindAll();
        }
    }
}
