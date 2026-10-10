// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Edit;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.SliderCompletion
{
    public partial class SliderCompletionPopover : OsuPopover
    {
        private FormSliderBar<double> durationBeatsInput = null!;
        private FormSliderBar<double> velocityInput = null!;
        private FormEnumDropdown<FreeVariable> freeVariableInput = null!;
        private RoundedButton commitButton = null!;
        private OsuTextFlowContainer statusText = null!;

        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        [Resolved]
        private IEditorChangeHandler? changeHandler { get; set; }

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        private readonly List<OriginalSliderSnapshot> originalSnapshots = new List<OriginalSliderSnapshot>();
        private bool began;
        private bool committed;

        private record struct OriginalSliderSnapshot(
            Slider Slider,
            double VelocityMultiplier,
            double? ExpectedDistance
        );

        [BackgroundDependencyLoader]
        private void load()
        {
            AllowableAnchors = new[] { Anchor.CentreLeft, Anchor.CentreRight, Anchor.TopCentre, Anchor.BottomCentre };

            Child = new FillFlowContainer
            {
                Width = 260,
                AutoSizeAxes = Axes.Y,
                Spacing = new Vector2(6),
                Children = new Drawable[]
                {
                    freeVariableInput = new FormEnumDropdown<FreeVariable>
                    {
                        Caption = "Calculate",
                        Current = new Bindable<FreeVariable>(FreeVariable.Velocity)
                    },
                    durationBeatsInput = new FormSliderBar<double>
                    {
                        Caption = "Target Duration (Beats)",
                        Current = new BindableNumber<double>(1.0)
                        {
                            MinValue = 0.25,
                            MaxValue = 16.0,
                            Precision = 0.25
                        },
                        TabbableContentContainer = this
                    },
                    velocityInput = new FormSliderBar<double>
                    {
                        Caption = "Target Velocity",
                        Current = new BindableNumber<double>(1.0)
                        {
                            MinValue = 0.1,
                            MaxValue = 5.0,
                            Precision = 0.05
                        },
                        TabbableContentContainer = this
                    },
                    statusText = new OsuTextFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                    },
                    commitButton = new RoundedButton
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 35,
                        Text = "Apply to Selection",
                        Action = commit
                    }
                }
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            var selectedObjects = editorBeatmap.SelectedHitObjects;
            var selectedSliders = new List<Slider>();
            for (int i = 0; i < selectedObjects.Count; i++)
            {
                if (selectedObjects[i] is Slider slider)
                    selectedSliders.Add(slider);
            }

            if (selectedSliders.Count == 0)
            {
                statusText.AddParagraph("No sliders selected.", s => s.Colour = colourProvider.Content2);
                commitButton.Enabled.Value = false;
                return;
            }

            for (int i = 0; i < selectedSliders.Count; i++)
            {
                var slider = selectedSliders[i];
                originalSnapshots.Add(new OriginalSliderSnapshot(
                    slider,
                    slider.SliderVelocityMultiplier,
                    slider.Path.ExpectedDistance.Value
                ));
            }

            // Derive initial input values from first selected slider
            var firstSlider = selectedSliders[0];
            TimingControlPoint timingPoint = editorBeatmap.ControlPointInfo.TimingPointAt(firstSlider.StartTime);
            double beatLength = timingPoint.BeatLength;
            double currentDurationBeats = Math.Round((firstSlider.Duration / (firstSlider.RepeatCount + 1)) / beatLength * 4) / 4.0;
            if (currentDurationBeats > 0 && currentDurationBeats <= 16)
                durationBeatsInput.Current.Value = currentDurationBeats;

            velocityInput.Current.Value = Math.Clamp(firstSlider.SliderVelocityMultiplier, 0.1, 5.0);

            changeHandler?.BeginChange();
            began = true;

            durationBeatsInput.Current.BindValueChanged(_ => Scheduler.AddOnce(updatePreview));
            velocityInput.Current.BindValueChanged(_ => Scheduler.AddOnce(updatePreview));
            freeVariableInput.Current.BindValueChanged(_ =>
            {
                velocityInput.Alpha = freeVariableInput.Current.Value == FreeVariable.Velocity ? 0.4f : 1.0f;
                Scheduler.AddOnce(updatePreview);
            }, true);

            updatePreview();
        }

        private void updatePreview()
        {
            if (originalSnapshots.Count == 0)
                return;

            statusText.Clear();

            var options = new SliderCompletionOptions(
                FreeVariable: freeVariableInput.Current.Value,
                DurationUnit: DurationUnit.Beats,
                TargetDuration: durationBeatsInput.Current.Value,
                TargetLength: 100.0,
                TargetVelocity: velocityInput.Current.Value
            );

            double sliderMultiplier = editorBeatmap.Difficulty.SliderMultiplier;
            int appliedCount = 0;
            SliderCompletionResult lastResult = default;

            for (int i = 0; i < originalSnapshots.Count; i++)
            {
                var snapshot = originalSnapshots[i];
                var slider = snapshot.Slider;
                TimingControlPoint timingPoint = editorBeatmap.ControlPointInfo.TimingPointAt(slider.StartTime);

                double baseLength = snapshot.ExpectedDistance ?? slider.Path.Distance;
                var currentOptions = options with { TargetLength = baseLength };

                var calc = SliderCompletionMath.Calculate(timingPoint.BeatLength, sliderMultiplier, currentOptions);
                if (!calc.IsValid)
                    continue;

                lastResult = calc;

                switch (options.FreeVariable)
                {
                    case FreeVariable.Velocity:
                        slider.SliderVelocityMultiplier = calc.SliderVelocity;
                        break;

                    case FreeVariable.Length:
                        slider.Path.ExpectedDistance.Value = calc.Length;
                        break;

                    case FreeVariable.Duration:
                        slider.SliderVelocityMultiplier = calc.SliderVelocity;
                        break;
                }

                appliedCount++;
            }

            if (appliedCount > 0 && lastResult.IsValid)
            {
                commitButton.Enabled.Value = true;
                statusText.AddParagraph($"SV: {lastResult.SliderVelocity:F2}x | Len: {lastResult.Length:F1}px", s =>
                {
                    s.Font = OsuFont.Style.Caption2.With(weight: FontWeight.SemiBold);
                    s.Colour = colourProvider.Colour1;
                });
                statusText.AddParagraph($"Duration: {lastResult.DurationBeats:F2} beats ({lastResult.DurationMs:F0}ms)", s =>
                {
                    s.Font = OsuFont.Style.Caption2;
                    s.Colour = colourProvider.Content1;
                });
            }
            else
            {
                commitButton.Enabled.Value = false;
                statusText.AddParagraph("Cannot solve for given constraints.", s =>
                {
                    s.Font = OsuFont.Style.Caption2;
                    s.Colour = colourProvider.Colour4;
                });
            }
        }

        private void commit()
        {
            changeHandler?.EndChange();
            committed = true;
            Hide();
        }

        protected override void PopOut()
        {
            base.PopOut();

            if (began && !committed)
            {
                for (int i = 0; i < originalSnapshots.Count; i++)
                {
                    var snapshot = originalSnapshots[i];
                    snapshot.Slider.SliderVelocityMultiplier = snapshot.VelocityMultiplier;
                    snapshot.Slider.Path.ExpectedDistance.Value = snapshot.ExpectedDistance;
                }

                changeHandler?.EndChange();
            }
        }
    }
}
