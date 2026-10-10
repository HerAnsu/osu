// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Core;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.VelocityCurves
{
    /// <summary>
    /// [Domain of Orchestration O]: Orchestrates the generation of Velocity Curves, Sliderator sliders, and accelerating streams.
    ///
    /// [Doc Triad]:
    /// - Why: Automates precision application of internal slider speed dynamics (Sliderator) and geometric stream patterns.
    /// - What: Computes curve trajectories via <see cref="SlideratorMath"/> and <see cref="VelocityCurveMath"/> and executes transactional mutations.
    /// - How: Evaluates target mode (Sliderator vs Stream) and assigns values inside an editor change transaction.
    /// </summary>
    public class VelocityCurveTool : IMappingTool
    {
        public LocalisableString Name => "Velocity Curves & Streams";
        public LocalisableString Description => "Generates Sliderator variable-velocity sliders and accelerating/curved streams.";
        public ToolCategory Category => ToolCategory.Timing;
        public IconUsage Icon => FontAwesome.Solid.ChartLine;

        public VelocityCurveOptions Options { get; set; } = new VelocityCurveOptions();

        public Popover? CreatePopover() => new VelocityCurvePopover();

        public IEnumerable<MenuItem> CreateContextMenuItems(IToolContext context)
        {
            if (context == null || context.SelectedHitObjects.Count == 0)
                yield break;

            bool hasSliders = false;
            var selected = context.SelectedHitObjects;
            for (int i = 0; i < selected.Count; i++)
            {
                if (selected[i] is Slider)
                {
                    hasSliders = true;
                    break;
                }
            }

            if (hasSliders)
            {
                yield return new OsuMenuItem("Generate Sliderator curve", MenuItemType.Standard, () =>
                {
                    Options = Options with { Target = VelocityCurveTarget.Sliderator };
                    Execute(context);
                });

                yield return new OsuMenuItem("Sliderator Presets")
                {
                    Items = new MenuItem[]
                    {
                        new OsuMenuItem("Accelerating (Ease In 0.5x -> 2.0x)", MenuItemType.Standard, () => ApplySlideratorPreset(context, CurveType.EaseIn, 0.5, 2.0)),
                        new OsuMenuItem("Decelerating (Ease Out 2.0x -> 0.5x)", MenuItemType.Standard, () => ApplySlideratorPreset(context, CurveType.EaseOut, 2.0, 0.5)),
                        new OsuMenuItem("Smooth S-Curve (0.5x -> 2.0x)", MenuItemType.Standard, () => ApplySlideratorPreset(context, CurveType.EaseInOut, 0.5, 2.0)),
                        new OsuMenuItem("Exponential Ramp (0.2x -> 2.5x)", MenuItemType.Standard, () => ApplySlideratorPreset(context, CurveType.Exponential, 0.2, 2.5)),
                    }
                };
            }
        }

        public ToolResult ApplySlideratorPreset(IToolContext context, CurveType curveType, double startVelocity, double endVelocity)
        {
            var prevOptions = Options;
            Options = Options with
            {
                Target = VelocityCurveTarget.Sliderator,
                CurveType = curveType,
                StartVelocity = startVelocity,
                EndVelocity = endVelocity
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

        public bool CanExecute(IToolContext context) => context != null;

        public ToolResult Execute(IToolContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            if (Options.Target == VelocityCurveTarget.Sliderator)
            {
                var selected = context.SelectedHitObjects;
                var sliders = new List<Slider>();
                for (int i = 0; i < selected.Count; i++)
                {
                    if (selected[i] is Slider slider)
                        sliders.Add(slider);
                }

                if (sliders.Count == 0)
                    return ToolResult.Failure("Select at least one slider to apply Sliderator.");

                int successCount = 0;

                context.Mutate(() =>
                {
                    for (int i = 0; i < sliders.Count; i++)
                    {
                        var slider = sliders[i];
                        var res = SlideratorMath.Generate(slider, Options);
                        if (!res.IsSuccess)
                            continue;

                        slider.Path.ControlPoints.Clear();
                        slider.Path.ControlPoints.AddRange(res.ControlPoints);
                        slider.Path.ExpectedDistance.Value = null;
                        slider.SliderVelocityMultiplier = res.NewVelocityMultiplier;
                        context.Update(slider);
                        successCount++;
                    }
                });

                if (successCount > 0 && context.EditorBeatmap != null)
                    OsuBeatmapProcessor.ApplyStacking(context.EditorBeatmap);

                if (successCount == 0)
                    return ToolResult.Failure("Could not generate sliderated path for selected slider(s).");

                return ToolResult.Success($"Successfully sliderated {successCount} slider{(successCount > 1 ? "s" : "")}.");
            }
            else
            {
                return ToolResult.Success("Stream generation completed via interactive popover.");
            }
        }
    }
}
