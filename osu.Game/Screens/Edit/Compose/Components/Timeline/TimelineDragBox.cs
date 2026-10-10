// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;

namespace osu.Game.Screens.Edit.Compose.Components.Timeline
{
    public partial class TimelineDragBox : DragBox
    {
        public double MinTime { get; private set; }

        public double MaxTime { get; private set; }

        private double? startTime;

        [Resolved]
        private Timeline timeline { get; set; } = null!;

        protected override Drawable CreateBox() => new Box
        {
            RelativeSizeAxes = Axes.Y,
            Alpha = 0.3f
        };

        public override void HandleDrag(MouseButtonEvent e)
        {
            if (!float.IsFinite(e.MouseDownPosition.X) || !float.IsFinite(e.MousePosition.X))
                return;

            double calculatedStart = startTime ?? timeline.TimeAtPosition(e.MouseDownPosition.X);
            double endTime = timeline.TimeAtPosition(e.MousePosition.X);

            if (!double.IsFinite(calculatedStart) || !double.IsFinite(endTime))
                return;

            startTime = calculatedStart;
            MinTime = Math.Min(calculatedStart, endTime);
            MaxTime = Math.Max(calculatedStart, endTime);

            float startX = timeline.PositionAtTime(MinTime);
            float endX = timeline.PositionAtTime(MaxTime);

            if (float.IsFinite(startX) && float.IsFinite(endX))
            {
                Box.X = startX;
                Box.Width = Math.Max(0, endX - startX);
            }
        }

        public override void Hide()
        {
            base.Hide();
            startTime = null;
        }
    }
}
