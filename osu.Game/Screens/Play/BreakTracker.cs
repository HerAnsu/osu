// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Game.Beatmaps.Timing;
using osu.Game.Rulesets.Scoring;
using osu.Game.Utils;

namespace osu.Game.Screens.Play
{
    public partial class BreakTracker : Component
    {
        private readonly ScoreProcessor scoreProcessor;
        private readonly double gameplayStartTime;

        private PeriodTracker breaks = new PeriodTracker(Array.Empty<Period>());

        /// <summary>
        /// Whether the gameplay is currently in a break.
        /// </summary>
        public IBindable<bool> IsBreakTime => isBreakTime;

        private readonly BindableBool isBreakTime = new BindableBool(true);

        public readonly Bindable<Period?> CurrentPeriod = new Bindable<Period?>();

        public IReadOnlyList<BreakPeriod> Breaks
        {
            set
            {
                if (value == null || value.Count == 0)
                {
                    breaks = new PeriodTracker(Array.Empty<Period>());
                }
                else
                {
                    var periods = new List<Period>(value.Count);

                    for (int i = 0; i < value.Count; i++)
                    {
                        var b = value[i];
                        if (b.HasEffect)
                            periods.Add(new Period(b.StartTime, b.EndTime - BreakOverlay.BREAK_FADE_DURATION));
                    }

                    breaks = new PeriodTracker(periods);
                }

                if (IsLoaded)
                    updateBreakTime();
            }
        }

        public BreakTracker(double gameplayStartTime, ScoreProcessor scoreProcessor)
        {
            this.gameplayStartTime = gameplayStartTime;
            this.scoreProcessor = scoreProcessor;
        }

        protected override void Update()
        {
            base.Update();
            updateBreakTime();
        }

        private void updateBreakTime()
        {
            double time = Clock.CurrentTime;

            if (breaks.IsInAny(time, out var currentBreak))
            {
                CurrentPeriod.Value = currentBreak;
                isBreakTime.Value = true;
            }
            else
            {
                if (CurrentPeriod.Value != null)
                    CurrentPeriod.Value = null;

                isBreakTime.Value = time < gameplayStartTime || scoreProcessor.HasCompleted.Value;
            }
        }
    }
}
