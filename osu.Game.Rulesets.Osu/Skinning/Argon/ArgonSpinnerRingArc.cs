// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Utils;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu.Objects.Drawables;

namespace osu.Game.Rulesets.Osu.Skinning.Argon
{
    public partial class ArgonSpinnerRingArc : CompositeDrawable
    {
        private const float arc_fill = 0.31f;
        private const float arc_fill_complete = 0.50f;

        private const float arc_radius = 0.02f;

        private DrawableSpinner spinner = null!;
        private CircularProgress fill = null!;

        [BackgroundDependencyLoader]
        private void load(DrawableHitObject drawableHitObject)
        {
            RelativeSizeAxes = Axes.Both;

            spinner = (DrawableSpinner)drawableHitObject;
            InternalChild = fill = new CircularProgress
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                RelativeSizeAxes = Axes.Both,
                Progress = arc_fill,
                Rotation = -arc_fill * 180,
                InnerRadius = arc_radius,
                RoundedCaps = true,
            };
        }

        protected override void Update()
        {
            base.Update();

            bool completed = spinner.Progress >= 1;
            float elapsed = (float)Math.Abs(Time.Elapsed);

            double targetProgress = completed ? arc_fill_complete : arc_fill;
            if (Math.Abs(fill.Progress - targetProgress) > Precision.FLOAT_EPSILON)
            {
                double nextProgress = (float)Interpolation.DampContinuously(fill.Progress, targetProgress, 40f, elapsed);
                fill.Progress = Math.Abs(nextProgress - targetProgress) <= Precision.FLOAT_EPSILON ? targetProgress : nextProgress;
                fill.Rotation = (float)(-fill.Progress * 180);
            }
            else if (fill.Progress != targetProgress)
            {
                fill.Progress = targetProgress;
                fill.Rotation = (float)(-fill.Progress * 180);
            }

            float targetInnerRadius = completed ? arc_radius * 2.2f : arc_radius;
            if (Math.Abs(fill.InnerRadius - targetInnerRadius) > Precision.FLOAT_EPSILON)
            {
                float nextInnerRadius = (float)Interpolation.DampContinuously(fill.InnerRadius, targetInnerRadius, 40f, elapsed);
                fill.InnerRadius = Math.Abs(nextInnerRadius - targetInnerRadius) <= Precision.FLOAT_EPSILON ? targetInnerRadius : nextInnerRadius;
            }
            else if (fill.InnerRadius != targetInnerRadius)
            {
                fill.InnerRadius = targetInnerRadius;
            }
        }
    }
}
