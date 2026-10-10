// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Core;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.SliderCompletion
{
    /// <summary>
    /// [Domain of Orchestration O]: Orchestrates the Slider Completion tool.
    ///
    /// [Doc Triad]:
    /// - Why: Automatically solves and synchronizes kinematic slider properties for selected sliders.
    /// - What: Retrieves selected sliders from <see cref="IToolContext"/>, computes desired target dimensions,
    ///   and mutates slider properties inside a registered editor change transaction.
    /// - How: Evaluates preconditions via <see cref="CanExecute"/> and dispatches calculations to <see cref="SliderCompletionMath"/>.
    /// </summary>
    public class SliderCompletionTool : IMappingTool
    {
        public LocalisableString Name => "Slider Completionator";
        public LocalisableString Description => "Calculates and aligns slider length, duration, and velocity.";
        public ToolCategory Category => ToolCategory.Sliders;
        public IconUsage Icon => FontAwesome.Solid.BezierCurve;

        public SliderCompletionOptions Options { get; set; } = new SliderCompletionOptions();

        public Popover? CreatePopover() => new SliderCompletionPopover();

        public IEnumerable<MenuItem> CreateContextMenuItems(IToolContext context)
        {
            if (!CanExecute(context))
                yield break;

            yield return new OsuMenuItem("Complete slider duration", MenuItemType.Standard, () =>
            {
                Execute(context);
            });

            yield return new OsuMenuItem("Quick align duration")
            {
                Items = new MenuItem[]
                {
                    new OsuMenuItem("1/1 Beat", MenuItemType.Standard, () => AlignDurationToBeats(context, 1.0)),
                    new OsuMenuItem("1/2 Beat", MenuItemType.Standard, () => AlignDurationToBeats(context, 0.5)),
                    new OsuMenuItem("1/4 Beat", MenuItemType.Standard, () => AlignDurationToBeats(context, 0.25)),
                    new OsuMenuItem("2 Beats", MenuItemType.Standard, () => AlignDurationToBeats(context, 2.0)),
                    new OsuMenuItem("4 Beats", MenuItemType.Standard, () => AlignDurationToBeats(context, 4.0)),
                }
            };

            yield return new OsuMenuItem("Snap duration to divisor", MenuItemType.Standard, () =>
            {
                SnapDurationToDivisor(context);
            });
        }

        public ToolResult AlignDurationToBeats(IToolContext context, double beats)
        {
            var prevOptions = Options;
            Options = Options with
            {
                DurationUnit = DurationUnit.Beats,
                TargetDuration = beats,
                FreeVariable = FreeVariable.Velocity
            };

            try
            {
                return Execute(context);
            }
            finally
            {
                Options = prevOptions;
            }
        }

        public ToolResult SnapDurationToDivisor(IToolContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            var sliders = new List<Slider>();
            var selected = context.SelectedHitObjects;
            for (int i = 0; i < selected.Count; i++)
            {
                if (selected[i] is Slider slider)
                    sliders.Add(slider);
            }

            if (sliders.Count == 0)
                return ToolResult.Failure("No sliders selected.");

            int count = 0;
            context.Mutate(() =>
            {
                for (int i = 0; i < sliders.Count; i++)
                {
                    var slider = sliders[i];
                    double currentDuration = slider.Duration;
                    double snappedEndTime = context.SnapTime(slider.StartTime + currentDuration, slider.StartTime);
                    double targetDuration = Math.Max(context.GetBeatLengthAtTime(slider.StartTime), snappedEndTime - slider.StartTime);

                    var timingPoint = context.TimingPointAt(slider.StartTime);
                    double beats = targetDuration / timingPoint.BeatLength;

                    var calc = SliderCompletionMath.Calculate(timingPoint.BeatLength, context.Difficulty.SliderMultiplier, new SliderCompletionOptions(
                        FreeVariable: FreeVariable.Velocity,
                        DurationUnit: DurationUnit.Beats,
                        TargetDuration: beats,
                        TargetLength: slider.Path.ExpectedDistance.Value ?? slider.Path.Distance
                    ));

                    if (calc.IsValid)
                    {
                        slider.SliderVelocityMultiplier = calc.SliderVelocity;
                        context.Update(slider);
                        count++;
                    }
                }
            });

            if (count > 0 && context.EditorBeatmap != null)
                OsuBeatmapProcessor.ApplyStacking(context.EditorBeatmap);

            return count > 0
                ? ToolResult.Success($"Snapped duration for {count} slider{(count > 1 ? "s" : "")}.")
                : ToolResult.Failure("Could not calculate snapped duration for selected sliders.");
        }

        public bool CanExecute(IToolContext context)
        {
            if (context == null) return false;

            var selected = context.SelectedHitObjects;
            for (int i = 0; i < selected.Count; i++)
            {
                if (selected[i] is Slider)
                    return true;
            }

            return false;
        }

        public ToolResult Execute(IToolContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            var selected = context.SelectedHitObjects;
            var sliders = new List<Slider>();
            for (int i = 0; i < selected.Count; i++)
            {
                if (selected[i] is Slider slider)
                    sliders.Add(slider);
            }

            if (sliders.Count == 0)
                return ToolResult.Failure("No sliders are currently selected.");

            int modifiedCount = 0;

            context.Mutate(() =>
            {
                for (int i = 0; i < sliders.Count; i++)
                {
                    var slider = sliders[i];
                    TimingControlPoint timingPoint = context.ControlPoints.TimingPointAt(slider.StartTime);
                    double beatLength = timingPoint.BeatLength;
                    double sliderMultiplier = context.Difficulty.SliderMultiplier;

                    // Derive current options based on slider if target was dynamic or use provided options
                    var effectiveOptions = Options with
                    {
                        TargetLength = Options.FreeVariable == FreeVariable.Length ? Options.TargetLength : (slider.Path.ExpectedDistance.Value ?? slider.Path.Distance)
                    };

                    var calc = SliderCompletionMath.Calculate(beatLength, sliderMultiplier, effectiveOptions);
                    if (!calc.IsValid)
                        continue;

                    switch (Options.FreeVariable)
                    {
                        case FreeVariable.Velocity:
                            slider.SliderVelocityMultiplier = calc.SliderVelocity;
                            break;

                        case FreeVariable.Length:
                            slider.Path.ExpectedDistance.Value = calc.Length;
                            break;

                        case FreeVariable.Duration:
                            // Duration in lazer is derived from Path.Distance and Velocity.
                            // To match target duration without altering length, we adjust velocity to match
                            slider.SliderVelocityMultiplier = calc.SliderVelocity;
                            break;
                    }

                    context.Update(slider);
                    modifiedCount++;
                }
            });

            if (modifiedCount > 0 && context.EditorBeatmap != null)
                OsuBeatmapProcessor.ApplyStacking(context.EditorBeatmap);

            if (modifiedCount == 0)
                return ToolResult.Failure("Failed to calculate valid completion values for selected sliders.");

            return ToolResult.Success($"Successfully completed {modifiedCount} slider{(modifiedCount > 1 ? "s" : "")}.");
        }
    }
}
