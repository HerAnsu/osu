// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Lines;
using osu.Game.Rulesets.Osu.Skinning.Default;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Skinning
{
    public abstract partial class SliderBody : CompositeDrawable
    {
        private DrawableSliderPath path;

        protected Path Path => path;

        public virtual float PathRadius
        {
            get => path.PathRadius;
            set => path.PathRadius = value;
        }

        /// <summary>
        /// Offset in absolute coordinates from the start of the curve.
        /// </summary>
        public virtual Vector2 PathOffset => path.Vertices.Count > 0 ? path.PositionInBoundingBox(path.Vertices[0]) : Vector2.Zero;

        /// <summary>
        /// Offset in absolute coordinates from the end of the curve.
        /// </summary>
        public virtual Vector2 PathEndOffset => path.Vertices.Count > 0 ? path.PositionInBoundingBox(path.Vertices[^1]) : Vector2.Zero;

        /// <summary>
        /// Used to colour the path.
        /// </summary>
        public Color4 AccentColour
        {
            get => path.AccentColour;
            set
            {
                if (path.AccentColour == value)
                    return;

                path.AccentColour = value;
            }
        }

        /// <summary>
        /// Used to colour the path border.
        /// </summary>
        public new Color4 BorderColour
        {
            get => path.BorderColour;
            set
            {
                if (path.BorderColour == value)
                    return;

                path.BorderColour = value;
            }
        }

        /// <summary>
        /// Used to size the path border.
        /// </summary>
        public float BorderSize
        {
            get => path.BorderSize;
            set
            {
                if (path.BorderSize == value)
                    return;

                path.BorderSize = value;
            }
        }

        protected SliderBody()
        {
            RecyclePath();
        }

        /// <summary>
        /// Initialises a new <see cref="DrawableSliderPath"/>, releasing all resources retained by the old one.
        /// </summary>
        public virtual void RecyclePath() => recyclePath(preserveVertices: true);

        /// <summary>
        /// Clears vertices on return to pool, only replacing the underlying <see cref="DrawableSliderPath"/>
        /// when its buffered backing texture exceeds a modest area threshold, avoiding continuous
        /// <see cref="osu.Framework.Graphics.Lines.Path"/> and uniform-buffer recreation.
        /// </summary>
        public virtual void ReleasePathForPool()
        {
            if (path == null)
                return;

            const float max_retained_path_area = 256 * 256;

            if (path.DrawSize.X * path.DrawSize.Y > max_retained_path_area)
            {
                recyclePath(preserveVertices: false);
                return;
            }

            if (path.Vertices.Count > 0)
                path.ClearVertices();
        }

        private void recyclePath(bool preserveVertices)
        {
            if (path != null && path.Vertices.Count == 0 && !preserveVertices)
                return;

            var oldPath = path;

            InternalChild = path = CreateSliderPath().With(p =>
            {
                p.Position = oldPath?.Position ?? Vector2.Zero;
                p.PathRadius = oldPath?.PathRadius ?? 10;
                p.AccentColour = oldPath?.AccentColour ?? Color4.White;
                p.BorderColour = oldPath?.BorderColour ?? Color4.White;
                p.BorderSize = oldPath?.BorderSize ?? 1;
                p.Vertices = preserveVertices ? (oldPath?.Vertices ?? Array.Empty<Vector2>()) : Array.Empty<Vector2>();
            });
        }

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => path.ReceivePositionalInputAt(screenSpacePos);

        /// <summary>
        /// Sets the vertices of the path which should be drawn by this <see cref="SliderBody"/>.
        /// </summary>
        /// <param name="vertices">The vertices</param>
        protected void SetVertices(IReadOnlyList<Vector2> vertices) => path.Vertices = vertices;

        protected virtual DrawableSliderPath CreateSliderPath() => new DefaultDrawableSliderPath();

        private partial class DefaultDrawableSliderPath : DrawableSliderPath
        {
            private const float opacity_at_centre = 0.3f;
            private const float opacity_at_edge = 0.8f;
            private const float opacity_slope = (opacity_at_edge - opacity_at_centre) / GRADIENT_PORTION;

            protected override Color4 ColourAt(float position)
            {
                if (CalculatedBorderPortion != 0f && position <= CalculatedBorderPortion)
                    return BorderColour;

                position -= CalculatedBorderPortion;
                return new Color4(AccentColour.R, AccentColour.G, AccentColour.B, (opacity_at_edge - opacity_slope * position) * AccentColour.A);
            }
        }
    }
}
