// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input;
using osu.Framework.Layout;
using osu.Framework.Utils;
using osu.Game.Configuration;
using osuTK;

namespace osu.Game.Graphics.Containers
{
    public partial class ParallaxContainer : Container, IRequireHighFrequencyMousePosition
    {
        public const float DEFAULT_PARALLAX_AMOUNT = 0.02f;

        /// <summary>
        /// The amount of parallax movement. Negative values will reverse the direction of parallax relative to user input.
        /// </summary>
        public float ParallaxAmount { get; set; } = DEFAULT_PARALLAX_AMOUNT;

        private Bindable<float> parallaxScale;

        private const float parallax_duration = 100;
        private static readonly double log_base_factor = Math.Log(0.999f);

        private bool geometryDirty = true;
        private float lastAmount = float.NaN;
        private bool lastHasMouse;
        private Vector2 lastMousePosition;
        private Vector2 targetOffset;
        private Vector2 targetScale = Vector2.One;

        public ParallaxContainer()
        {
            RelativeSizeAxes = Axes.Both;
            AddInternal(content = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre
            });
        }

        private readonly Container content;
        private InputManager input;

        protected override Container<Drawable> Content => content;

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            parallaxScale = config.GetBindable<float>(OsuSetting.MenuParallaxScale);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            input = GetContainingInputManager();
        }

        protected override bool OnInvalidate(Invalidation invalidation, InvalidationSource source)
        {
            if (source != InvalidationSource.Child && (invalidation & (Invalidation.DrawInfo | Invalidation.DrawSize)) != 0)
                geometryDirty = true;

            return base.OnInvalidate(invalidation, source);
        }

        protected override void Update()
        {
            base.Update();

            float amount = ParallaxAmount * parallaxScale.Value;

            if (amount == 0 && content.Position == Vector2.Zero && content.Scale == Vector2.One)
            {
                lastAmount = 0;
                targetOffset = Vector2.Zero;
                targetScale = Vector2.One;
                return;
            }

            var mouse = input?.CurrentState.Mouse;
            bool hasMouse = mouse != null;
            Vector2 mousePosition = hasMouse ? mouse.Position : Vector2.Zero;

            if (geometryDirty
                || amount != lastAmount
                || hasMouse != lastHasMouse
                || (hasMouse && mousePosition != lastMousePosition))
            {
                geometryDirty = false;
                lastAmount = amount;
                lastHasMouse = hasMouse;
                lastMousePosition = mousePosition;

                targetScale = new Vector2(1 + Math.Abs(amount));

                if (amount != 0 && hasMouse && DrawSize.X > 0 && DrawSize.Y > 0)
                {
                    Vector2 sizeDiv2 = DrawSize * 0.5f;
                    Vector2 relativeAmount = ToLocalSpace(mousePosition) - sizeDiv2;

                    if (float.IsFinite(relativeAmount.X) && float.IsFinite(relativeAmount.Y))
                    {
                        float x = relativeAmount.X;
                        if (x != 0)
                        {
                            double dampX = 1 - Math.Exp(Math.Abs(x) * log_base_factor);
                            relativeAmount.X = (float)(x > 0 ? dampX : -dampX);
                        }

                        float y = relativeAmount.Y;
                        if (y != 0)
                        {
                            double dampY = 1 - Math.Exp(Math.Abs(y) * log_base_factor);
                            relativeAmount.Y = (float)(y > 0 ? dampY : -dampY);
                        }

                        targetOffset = relativeAmount * sizeDiv2 * amount;
                    }
                    else
                    {
                        targetOffset = Vector2.Zero;
                    }
                }
                else
                {
                    targetOffset = Vector2.Zero;
                }
            }

            Vector2 currentPosition = content.Position;
            Vector2 currentScale = content.Scale;

            if (currentPosition == targetOffset && currentScale == targetScale)
                return;

            double elapsed = Math.Clamp(Clock.ElapsedFrameTime, 0, parallax_duration);

            if (currentPosition != targetOffset)
            {
                content.Position = Precision.AlmostEquals(currentPosition, targetOffset)
                    ? targetOffset
                    : Interpolation.ValueAt(elapsed, currentPosition, targetOffset, 0, parallax_duration, Easing.OutQuint);
            }

            if (currentScale != targetScale)
            {
                content.Scale = Precision.AlmostEquals(currentScale, targetScale)
                    ? targetScale
                    : Interpolation.ValueAt(elapsed, currentScale, targetScale, 0, 1000, Easing.OutQuint);
            }
        }
    }
}
