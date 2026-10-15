// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using JetBrains.Annotations;
using osu.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Layout;
using osuTK;

namespace osu.Game.Screens.Edit.Compose.Components
{
    /// <summary>
    /// A box that displays the drag selection and provides selection events for users to handle.
    /// </summary>
    public partial class DragBox : CompositeDrawable, IStateful<Visibility>
    {
        public Drawable Box { get; private set; }

        /// <summary>
        /// Creates a new <see cref="DragBox"/>.
        /// </summary>
        public DragBox()
        {
            RelativeSizeAxes = Axes.Both;
            AlwaysPresent = true;
            Alpha = 0;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChild = Box = CreateBox();
        }

        protected virtual Drawable CreateBox() => new BoxWithBorders();

        /// <summary>
        /// Handle a forwarded mouse event.
        /// </summary>
        /// <param name="e">The mouse event.</param>
        public virtual void HandleDrag(MouseButtonEvent e)
        {
            Box.Position = Vector2.ComponentMin(e.MouseDownPosition, e.MousePosition);
            Box.Size = Vector2.ComponentMax(e.MouseDownPosition, e.MousePosition) - Box.Position;
        }

        private Visibility state;

        public Visibility State
        {
            get => state;
            set
            {
                if (value == state) return;

                state = value;
                this.FadeTo(state == Visibility.Hidden ? 0 : 1, 250, Easing.OutQuint);
                StateChanged?.Invoke(state);
            }
        }

        public override void Hide() => State = Visibility.Hidden;

        public override void Show() => State = Visibility.Visible;

        [CanBeNull]
        public event Action<Visibility> StateChanged;

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            StateChanged = null;
        }

        public partial class BoxWithBorders : CompositeDrawable
        {
            private readonly LayoutValue cache = new LayoutValue(Invalidation.RequiredParentSizeToFit);

            private readonly Box topLine;
            private readonly Box bottomLine;
            private readonly Box leftLine;
            private readonly Box rightLine;
            private readonly Box fillBox;

            public BoxWithBorders()
            {
                AddLayout(cache);

                InternalChildren = new Drawable[]
                {
                    topLine = new Box
                    {
                        RelativeSizeAxes = Axes.X,
                    },
                    bottomLine = new Box
                    {
                        RelativeSizeAxes = Axes.X,
                        Anchor = Anchor.BottomRight,
                        Origin = Anchor.BottomRight,
                    },
                    leftLine = new Box
                    {
                        RelativeSizeAxes = Axes.Y,
                    },
                    rightLine = new Box
                    {
                        RelativeSizeAxes = Axes.Y,
                        Anchor = Anchor.BottomRight,
                        Origin = Anchor.BottomRight,
                    },
                    fillBox = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Alpha = 0.1f
                    }
                };
            }

            protected override void Update()
            {
                base.Update();

                if (!cache.IsValid)
                {
                    updateLines();
                    cache.Validate();
                }
            }

            private void updateLines()
            {
                if (DrawSize == Vector2.Zero)
                {
                    topLine.Alpha = bottomLine.Alpha = leftLine.Alpha = rightLine.Alpha = fillBox.Alpha = 0;
                    return;
                }

                topLine.Alpha = bottomLine.Alpha = leftLine.Alpha = rightLine.Alpha = 1;
                fillBox.Alpha = 0.1f;

                // Make lines the same width independent of display resolution.
                float quadDim = DrawWidth > 0 ? ScreenSpaceDrawQuad.Width : ScreenSpaceDrawQuad.Height;
                float lineThickness = quadDim > 0 && float.IsFinite(quadDim)
                    ? (DrawWidth > 0 ? DrawWidth : DrawHeight) / quadDim * 2
                    : 2;

                if (!float.IsFinite(lineThickness) || lineThickness <= 0)
                    lineThickness = 2;

                Padding = new MarginPadding(-lineThickness / 2);

                topLine.Height = lineThickness;
                bottomLine.Height = lineThickness;
                leftLine.Width = lineThickness;
                rightLine.Width = lineThickness;
            }
        }
    }
}
