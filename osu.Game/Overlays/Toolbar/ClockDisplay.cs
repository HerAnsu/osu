// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics.Containers;
using osu.Framework.Timing;

namespace osu.Game.Overlays.Toolbar
{
    public abstract partial class ClockDisplay : CompositeDrawable
    {
        private const int min_check_interval_ms = 15;
        private const int max_check_interval_ms = 250;

        private int lastSecond = -1;
        private long nextCheckTick;
        private IFrameBasedClock? lastClock;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            var now = DateTimeOffset.Now;
            lastSecond = now.Second;
            lastClock = Clock;
            scheduleNextCheck(now, Environment.TickCount64);

            UpdateDisplay(now);
            FinishTransforms(true);
        }

        protected override void Update()
        {
            base.Update();

            long currentTick = Environment.TickCount64;
            bool clockChanged = !ReferenceEquals(Clock, lastClock);

            if (!clockChanged && currentTick < nextCheckTick)
                return;

            lastClock = Clock;

            var now = DateTimeOffset.Now;
            scheduleNextCheck(now, currentTick);

            if (clockChanged || now.Second != lastSecond)
            {
                lastSecond = now.Second;
                UpdateDisplay(now);
            }
        }

        private void scheduleNextCheck(DateTimeOffset now, long currentTick)
        {
            int msUntilNextSecond = 1000 - now.Millisecond;
            nextCheckTick = currentTick + Math.Clamp(msUntilNextSecond, min_check_interval_ms, max_check_interval_ms);
        }

        protected abstract void UpdateDisplay(DateTimeOffset now);
    }
}
