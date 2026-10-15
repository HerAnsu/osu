// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Utils;
using osuTK;

namespace osu.Game.Screens.Edit.Compose.Components
{
    public partial class CircularPositionSnapGrid : PositionSnapGrid
    {
        /// <summary>
        /// The spacing between grid lines of this <see cref="CircularPositionSnapGrid"/>.
        /// </summary>
        public BindableFloat Spacing { get; } = new BindableFloat(1f)
        {
            MinValue = 1f,
        };

        public CircularPositionSnapGrid()
        {
            Spacing.BindValueChanged(_ => GridCache.Invalidate());
        }

        protected override void CreateContent()
        {
            var drawSize = DrawSize;

            float spacing = float.IsFinite(Spacing.Value) && Spacing.Value >= 1f ? Spacing.Value : 1f;

            if (!float.IsFinite(StartPosition.Value.X) || !float.IsFinite(StartPosition.Value.Y)
                || !float.IsFinite(DrawWidth) || !float.IsFinite(DrawHeight))
                return;

            // Calculate the required number of circles based on the maximum distance from the origin to the edge of the grid.
            float dx = Math.Max(StartPosition.Value.X, DrawWidth - StartPosition.Value.X);
            float dy = Math.Max(StartPosition.Value.Y, DrawHeight - StartPosition.Value.Y);
            if (!float.IsFinite(dx) || !float.IsFinite(dy))
                return;

            float maxDistance = new Vector2(dx, dy).Length;
            if (!float.IsFinite(maxDistance))
                return;

            // We need to add one because the first circle starts at zero radius.
            int requiredCircles = Math.Clamp((int)(maxDistance / spacing) + 1, 1, 1000);

            generateCircles(requiredCircles);
            GenerateOutline(drawSize);
        }

        private void generateCircles(int count)
        {
            // Make lines the same width independent of display resolution.
            float lineWidth = ScreenSpaceDrawQuad.Width > 0 && float.IsFinite(ScreenSpaceDrawQuad.Width) && float.IsFinite(DrawWidth) ? 2 * DrawWidth / ScreenSpaceDrawQuad.Width : 2f;
            if (!float.IsFinite(lineWidth) || lineWidth <= 0)
                lineWidth = 2f;

            float spacing = float.IsFinite(Spacing.Value) && Spacing.Value >= 1f ? Spacing.Value : 1f;

            List<CircularProgress> generatedCircles = new List<CircularProgress>(count);

            for (int i = 0; i < count; i++)
            {
                // Add a minimum diameter so the center circle is clearly visible.
                float diameter = MathF.Max(lineWidth * 1.5f, i * spacing * 2);

                var gridCircle = new CircularProgress
                {
                    Position = StartPosition.Value,
                    Origin = Anchor.Centre,
                    Size = new Vector2(diameter),
                    InnerRadius = diameter > 0 ? Math.Clamp(lineWidth * 1f / diameter, 0f, 1f) : 0f,
                    Colour = Colour4.White,
                    Alpha = 0.2f,
                    Progress = 1,
                };

                generatedCircles.Add(gridCircle);
            }

            if (generatedCircles.Count == 0)
                return;

            generatedCircles[0].Alpha = 0.8f;

            AddInternal(new Container
            {
                Masking = true,
                RelativeSizeAxes = Axes.Both,
                Children = generatedCircles,
            });
        }

        public override Vector2 GetSnappedPosition(Vector2 original)
        {
            if (!float.IsFinite(original.X) || !float.IsFinite(original.Y))
                return StartPosition.Value;

            Vector2 relativeToStart = original - StartPosition.Value;

            if (relativeToStart.LengthSquared < Precision.FLOAT_EPSILON)
                return StartPosition.Value;

            float length = relativeToStart.Length;
            if (length < Precision.FLOAT_EPSILON || !float.IsFinite(length))
                return StartPosition.Value;

            float spacing = float.IsFinite(Spacing.Value) && Spacing.Value >= 1f ? Spacing.Value : 1f;
            float wantedLength = MathF.Round(length / spacing) * spacing;
            if (!float.IsFinite(wantedLength))
                return StartPosition.Value;

            return StartPosition.Value + Vector2.Multiply(relativeToStart, wantedLength / length);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            Spacing.UnbindAll();
        }
    }
}
