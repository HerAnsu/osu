// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Edit;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.VelocityCurves
{
    public partial class VelocityCurvePopover : OsuPopover
    {
        // Persistent cache across popover invocations for stream recall
        private static VelocityCurveOptions? cachedOptions;
        private static readonly List<HitCircle> lastGeneratedStreamCircles = new List<HitCircle>();
        private static readonly ConditionalWeakTable<Slider, List<PathControlPoint>> originalSliderBackbones = new ConditionalWeakTable<Slider, List<PathControlPoint>>();

        // Mode switch buttons
        private ModeTabButton slideratorTabButton = null!;
        private ModeTabButton streamTabButton = null!;
        private VelocityCurveTarget currentTarget = VelocityCurveTarget.Sliderator;

        // Shared curve controls
        private FormEnumDropdown<CurveType> curveTypeInput = null!;
        private FormSliderBar<double> startVelocityInput = null!;
        private FormSliderBar<double> endVelocityInput = null!;

        // Stream specific controls
        private FormSliderBar<double> lengthBeatsInput = null!;
        private FormEnumDropdown<StreamSnapDivisor> stepDivisorInput = null!;
        private FormSliderBar<float> streamAngleInput = null!;
        private FormSliderBar<float> streamCurvatureInput = null!;
        private FormSliderBar<double> streamSpacingInput = null!;

        // Sliderator specific card
        private Container slideratorInfoCard = null!;
        private OsuSpriteText slideratorLengthText = null!;
        private OsuSpriteText slideratorSvText = null!;
        private OsuSpriteText slideratorAnchorsText = null!;

        // Visualizer Card
        private VelocityCurveVisualizer curveVisualizer = null!;
        private OsuSpriteText graphTitleBadge = null!;
        private OsuSpriteText graphStartBadge = null!;
        private OsuSpriteText graphAvgBadge = null!;
        private OsuSpriteText graphEndBadge = null!;

        // Dynamic scroll area
        private OsuScrollContainer scrollContainer = null!;
        private FillFlowContainer scrollContent = null!;

        private OsuTextFlowContainer statusText = null!;
        private RoundedButton commitButton = null!;

        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        [Resolved]
        private EditorClock editorClock { get; set; } = null!;

        [Resolved]
        private IEditorChangeHandler? changeHandler { get; set; }

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        private readonly List<HitCircle> previewCircles = new List<HitCircle>();
        private readonly List<HitCircle> existingStreamCircles = new List<HitCircle>();
        private readonly List<OriginalSliderSnapshot> originalSliderSnapshots = new List<OriginalSliderSnapshot>();

        private bool began;
        private bool committed;
        private double anchorTime;
        private Vector2 anchorPosition;

        private record struct OriginalSliderSnapshot(
            Slider Slider,
            List<PathControlPoint> OriginalPoints,
            double? OriginalExpectedDistance,
            double OriginalVelocityMultiplier
        );

        public VelocityCurvePopover()
            : base(withPadding: false)
        {
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            AllowableAnchors = new[] { Anchor.CentreLeft, Anchor.TopLeft, Anchor.BottomLeft, Anchor.CentreRight };

            // Initialize controls
            curveTypeInput = new FormEnumDropdown<CurveType>
            {
                Caption = "Curve Shape",
                Current = new Bindable<CurveType>(CurveType.EaseInOut)
            };
            startVelocityInput = new FormSliderBar<double>
            {
                Caption = "Start Speed",
                Current = new BindableNumber<double>(0.5)
                {
                    MinValue = 0.1,
                    MaxValue = 5.0,
                    Precision = 0.05
                },
                TabbableContentContainer = this
            };
            endVelocityInput = new FormSliderBar<double>
            {
                Caption = "End Speed",
                Current = new BindableNumber<double>(2.0)
                {
                    MinValue = 0.1,
                    MaxValue = 5.0,
                    Precision = 0.05
                },
                TabbableContentContainer = this
            };

            lengthBeatsInput = new FormSliderBar<double>
            {
                Caption = "Duration (Beats)",
                Current = new BindableNumber<double>(4.0)
                {
                    MinValue = 0.5,
                    MaxValue = 16.0,
                    Precision = 0.5
                },
                TabbableContentContainer = this
            };
            stepDivisorInput = new FormEnumDropdown<StreamSnapDivisor>
            {
                Caption = "Rhythm Divisor",
                Current = new Bindable<StreamSnapDivisor>(StreamSnapDivisor.Beat1_4)
            };
            streamAngleInput = new FormSliderBar<float>
            {
                Caption = "Direction Angle (°)",
                Current = new BindableNumber<float>(45f)
                {
                    MinValue = 0f,
                    MaxValue = 360f,
                    Precision = 5f
                },
                TabbableContentContainer = this
            };
            streamCurvatureInput = new FormSliderBar<float>
            {
                Caption = "Curvature / Arc (°)",
                Current = new BindableNumber<float>(6f)
                {
                    MinValue = -45f,
                    MaxValue = 45f,
                    Precision = 1f
                },
                TabbableContentContainer = this
            };
            streamSpacingInput = new FormSliderBar<double>
            {
                Caption = "Base Spacing (px)",
                Current = new BindableNumber<double>(40.0)
                {
                    MinValue = 15.0,
                    MaxValue = 120.0,
                    Precision = 2.0
                },
                TabbableContentContainer = this
            };

            slideratorInfoCard = new Container
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Masking = true,
                CornerRadius = 6,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = colourProvider.Background5
                    },
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Padding = new MarginPadding(7),
                        Spacing = new Vector2(2),
                        Direction = FillDirection.Vertical,
                        Children = new Drawable[]
                        {
                            new OsuSpriteText
                            {
                                Text = "SLIDERATOR DYNAMICS",
                                Font = OsuFont.Style.Caption2.With(weight: FontWeight.Bold),
                                Colour = colourProvider.Content2
                            },
                            slideratorLengthText = new OsuSpriteText
                            {
                                Font = OsuFont.Style.Caption2,
                                Colour = colourProvider.Content1,
                                Text = "Length: -"
                            },
                            slideratorSvText = new OsuSpriteText
                            {
                                Font = OsuFont.Style.Caption2,
                                Colour = colourProvider.Content1,
                                Text = "Velocity: -"
                            },
                            slideratorAnchorsText = new OsuSpriteText
                            {
                                Font = OsuFont.Style.Caption2,
                                Colour = colourProvider.Colour1,
                                Text = "Points: -"
                            }
                        }
                    }
                }
            };

            Child = new Container
            {
                Width = 310,
                AutoSizeAxes = Axes.Y,
                Padding = new MarginPadding(12),
                Child = new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Spacing = new Vector2(6),
                    Direction = FillDirection.Vertical,
                    Children = new Drawable[]
                    {
                        // 1. Top Mode Switcher (Pill Tabs)
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 32,
                            Masking = true,
                            CornerRadius = 6,
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = colourProvider.Background6
                                },
                                new GridContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    ColumnDimensions = new[]
                                    {
                                        new Dimension(GridSizeMode.Relative, 0.5f),
                                        new Dimension(GridSizeMode.Relative, 0.5f)
                                    },
                                    Content = new[]
                                    {
                                        new Drawable[]
                                        {
                                            slideratorTabButton = new ModeTabButton("Sliderator", VelocityCurveTarget.Sliderator, setTargetMode),
                                            streamTabButton = new ModeTabButton("Stream Pattern", VelocityCurveTarget.AcceleratingStream, setTargetMode)
                                        }
                                    }
                                }
                            }
                        },

                        // 2. Compact Velocity Profile Visualizer Card (70px)
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 70,
                            Masking = true,
                            CornerRadius = 6,
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = colourProvider.Background6
                                },
                                new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Padding = new MarginPadding(6),
                                    Direction = FillDirection.Vertical,
                                    Spacing = new Vector2(2),
                                    Children = new Drawable[]
                                    {
                                        // Header row inside card
                                        new Container
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Height = 13,
                                            Children = new Drawable[]
                                            {
                                                new OsuSpriteText
                                                {
                                                    Anchor = Anchor.CentreLeft,
                                                    Origin = Anchor.CentreLeft,
                                                    Font = OsuFont.Style.Caption2.With(weight: FontWeight.Bold),
                                                    Colour = colourProvider.Content2,
                                                    Text = "VELOCITY PROFILE"
                                                },
                                                graphTitleBadge = new OsuSpriteText
                                                {
                                                    Anchor = Anchor.CentreRight,
                                                    Origin = Anchor.CentreRight,
                                                    Font = OsuFont.Style.Caption2.With(weight: FontWeight.SemiBold),
                                                    Colour = colourProvider.Highlight1,
                                                    Text = "EaseInOut"
                                                }
                                            }
                                        },
                                        // 60fps instant curve visualizer
                                        curveVisualizer = new VelocityCurveVisualizer
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Height = 36
                                        },
                                        // Footer row inside card
                                        new Container
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Height = 13,
                                            Children = new Drawable[]
                                            {
                                                graphStartBadge = new OsuSpriteText
                                                {
                                                    Anchor = Anchor.CentreLeft,
                                                    Origin = Anchor.CentreLeft,
                                                    Font = OsuFont.Style.Caption2.With(weight: FontWeight.Bold),
                                                    Colour = colourProvider.Colour1,
                                                    Text = "Start: 0.50x"
                                                },
                                                graphAvgBadge = new OsuSpriteText
                                                {
                                                    Anchor = Anchor.Centre,
                                                    Origin = Anchor.Centre,
                                                    Font = OsuFont.Style.Caption2,
                                                    Colour = colourProvider.Content2,
                                                    Text = "Avg: 1.25x"
                                                },
                                                graphEndBadge = new OsuSpriteText
                                                {
                                                    Anchor = Anchor.CentreRight,
                                                    Origin = Anchor.CentreRight,
                                                    Font = OsuFont.Style.Caption2.With(weight: FontWeight.Bold),
                                                    Colour = colourProvider.Highlight1,
                                                    Text = "End: 2.00x"
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        },

                        // 3. Compact Scrollable Controls Area
                        scrollContainer = new OsuScrollContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 180,
                            ScrollbarVisible = true,
                            Child = scrollContent = new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Spacing = new Vector2(4),
                                Direction = FillDirection.Vertical,
                            }
                        },

                        // 4. Status Readout & Action Button
                        statusText = new OsuTextFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y
                        },
                        commitButton = new RoundedButton
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 36,
                            Text = "Apply to Map",
                            Action = commit
                        }
                    }
                }
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            anchorTime = editorClock.CurrentTime;
            anchorPosition = new Vector2(256, 192);

            // 1. Check for selected sliders
            var selectedObjects = editorBeatmap.SelectedHitObjects;
            var selectedSliders = new List<Slider>();
            for (int i = 0; i < selectedObjects.Count; i++)
            {
                if (selectedObjects[i] is Slider slider)
                    selectedSliders.Add(slider);
            }

            for (int i = 0; i < selectedSliders.Count; i++)
            {
                var slider = selectedSliders[i];
                var cleanBackbone = SlideratorMath.CleanDendrites(slider.Path.ControlPoints);
                originalSliderBackbones.AddOrUpdate(slider, cleanBackbone);

                var points = slider.Path.ControlPoints;
                var clonedPoints = new List<PathControlPoint>(points.Count);
                for (int pIdx = 0; pIdx < points.Count; pIdx++)
                    clonedPoints.Add(new PathControlPoint(points[pIdx].Position, points[pIdx].Type));

                originalSliderSnapshots.Add(new OriginalSliderSnapshot(
                    slider,
                    clonedPoints,
                    slider.Path.ExpectedDistance.Value,
                    slider.SliderVelocityMultiplier
                ));
            }

            // 2. Check for selected stream circles (enables stream recall and interactive manipulation)
            var selectedCircles = new List<HitCircle>();
            for (int i = 0; i < selectedObjects.Count; i++)
            {
                if (selectedObjects[i] is HitCircle circle)
                    selectedCircles.Add(circle);
            }

            if (selectedCircles.Count > 1)
                selectedCircles.Sort((a, b) => a.StartTime.CompareTo(b.StartTime));

            bool isEditingStream = selectedCircles.Count >= 2;

            if (isEditingStream)
            {
                existingStreamCircles.AddRange(selectedCircles);
                anchorTime = selectedCircles[0].StartTime;
                anchorPosition = selectedCircles[0].Position;
            }
            else
            {
                OsuHitObject? lastObj = null;
                var allHitObjects = editorBeatmap.HitObjects;
                for (int i = allHitObjects.Count - 1; i >= 0; i--)
                {
                    if (allHitObjects[i] is OsuHitObject osuObj && osuObj.StartTime <= anchorTime)
                    {
                        lastObj = osuObj;
                        break;
                    }
                }

                if (lastObj != null)
                    anchorPosition = lastObj.Position;
            }

            // 3. Restore cached stream options if available
            if (cachedOptions != null)
            {
                curveTypeInput.Current.Value = cachedOptions.CurveType;
                startVelocityInput.Current.Value = cachedOptions.StartVelocity;
                endVelocityInput.Current.Value = cachedOptions.EndVelocity;
                lengthBeatsInput.Current.Value = cachedOptions.LengthBeats;
                stepDivisorInput.Current.Value = StreamSnapDivisorExtensions.FromStepBeats(cachedOptions.StepBeats);
                streamAngleInput.Current.Value = cachedOptions.StreamAngleDeg;
                streamCurvatureInput.Current.Value = cachedOptions.StreamCurvatureDeg;
                streamSpacingInput.Current.Value = cachedOptions.StreamBaseSpacing;
            }

            // 4. Auto-detect operation mode
            if (originalSliderSnapshots.Count > 0)
                currentTarget = VelocityCurveTarget.Sliderator;
            else
                currentTarget = VelocityCurveTarget.AcceleratingStream;

            changeHandler?.BeginChange();
            began = true;

            // If editing an existing stream, temporarily remove original circles so preview circles replace them cleanly
            if (existingStreamCircles.Count > 0)
            {
                editorBeatmap.RemoveRange(existingStreamCircles);
            }

            curveTypeInput.Current.BindValueChanged(_ => Scheduler.AddOnce(updatePreviewAndVisuals));
            startVelocityInput.Current.BindValueChanged(_ => Scheduler.AddOnce(updatePreviewAndVisuals));
            endVelocityInput.Current.BindValueChanged(_ => Scheduler.AddOnce(updatePreviewAndVisuals));

            lengthBeatsInput.Current.BindValueChanged(_ => Scheduler.AddOnce(updatePreviewAndVisuals));
            stepDivisorInput.Current.BindValueChanged(_ => Scheduler.AddOnce(updatePreviewAndVisuals));
            streamAngleInput.Current.BindValueChanged(_ => Scheduler.AddOnce(updatePreviewAndVisuals));
            streamCurvatureInput.Current.BindValueChanged(_ => Scheduler.AddOnce(updatePreviewAndVisuals));
            streamSpacingInput.Current.BindValueChanged(_ => Scheduler.AddOnce(updatePreviewAndVisuals));

            setTargetMode(currentTarget);
        }

        private void setTargetMode(VelocityCurveTarget target)
        {
            currentTarget = target;
            slideratorTabButton.SetActive(target == VelocityCurveTarget.Sliderator, colourProvider);
            streamTabButton.SetActive(target == VelocityCurveTarget.AcceleratingStream, colourProvider);

            scrollContent.Clear();

            if (target == VelocityCurveTarget.Sliderator)
            {
                scrollContainer.Height = 175;
                scrollContent.AddRange(new Drawable[]
                {
                    curveTypeInput,
                    startVelocityInput,
                    endVelocityInput,
                    slideratorInfoCard
                });
            }
            else
            {
                scrollContainer.Height = 265;
                scrollContent.AddRange(new Drawable[]
                {
                    curveTypeInput,
                    startVelocityInput,
                    endVelocityInput,
                    lengthBeatsInput,
                    stepDivisorInput,
                    streamAngleInput,
                    streamCurvatureInput,
                    streamSpacingInput
                });
            }

            Scheduler.AddOnce(updatePreviewAndVisuals);
        }

        private void updatePreviewAndVisuals()
        {
            statusText.Clear();

            double stepBeats = stepDivisorInput.Current.Value.ToStepBeats();

            var options = new VelocityCurveOptions(
                Target: currentTarget,
                CurveType: curveTypeInput.Current.Value,
                StartVelocity: startVelocityInput.Current.Value,
                EndVelocity: endVelocityInput.Current.Value,
                LengthBeats: lengthBeatsInput.Current.Value,
                StepBeats: stepBeats,
                WaveFrequency: 1.0,
                StreamAngleDeg: streamAngleInput.Current.Value,
                StreamCurvatureDeg: streamCurvatureInput.Current.Value,
                StreamBaseSpacing: streamSpacingInput.Current.Value
            );

            // Update Header & Badges
            graphTitleBadge.Text = options.CurveType.ToString();
            graphStartBadge.Text = $"Start: {options.StartVelocity:F2}x";
            graphEndBadge.Text = $"End: {options.EndVelocity:F2}x";
            double avgV = 0.5 * (options.StartVelocity + options.EndVelocity);
            graphAvgBadge.Text = $"Avg: {avgV:F2}x";

            // Update Instant 60fps Visualizer
            TimingControlPoint timingPoint = editorBeatmap.ControlPointInfo.TimingPointAt(anchorTime);
            double beatLength = timingPoint.BeatLength;

            var samples = VelocityCurveMath.SampleCurve(beatLength, options);
            if (samples.Count > 1)
            {
                double minV = Math.Min(options.StartVelocity, options.EndVelocity);
                double maxV = Math.Max(options.StartVelocity, options.EndVelocity);
                curveVisualizer.UpdatePath(samples, minV, maxV);
            }

            // Clear previous preview stream circles if any
            if (previewCircles.Count > 0)
            {
                editorBeatmap.RemoveRange(previewCircles);
                previewCircles.Clear();
            }

            if (options.Target == VelocityCurveTarget.Sliderator)
            {
                if (originalSliderSnapshots.Count == 0)
                {
                    commitButton.Enabled.Value = false;
                    slideratorLengthText.Text = "No slider selected";
                    slideratorSvText.Text = "Select a slider in the editor";
                    slideratorAnchorsText.Text = "";
                    statusText.AddParagraph("Select at least one slider on the playfield to apply Sliderator.", s =>
                    {
                        s.Font = OsuFont.Style.Caption2;
                        s.Colour = colourProvider.Colour4;
                    });
                    return;
                }

                commitButton.Enabled.Value = true;
                int slideratedCount = 0;
                double totalLength = 0;
                int totalPoints = 0;
                double resultingSv = 1.0;

                for (int i = 0; i < originalSliderSnapshots.Count; i++)
                {
                    var snapshot = originalSliderSnapshots[i];
                    originalSliderBackbones.TryGetValue(snapshot.Slider, out var cleanBackbone);

                    var res = SlideratorMath.Generate(snapshot.Slider, options, cleanBackbone, snapshot.OriginalVelocityMultiplier);
                    if (!res.IsSuccess)
                        continue;

                    snapshot.Slider.Path.ControlPoints.Clear();
                    snapshot.Slider.Path.ControlPoints.AddRange(res.ControlPoints);
                    snapshot.Slider.Path.ExpectedDistance.Value = null;
                    snapshot.Slider.SliderVelocityMultiplier = res.NewVelocityMultiplier;
                    editorBeatmap.Update(snapshot.Slider);

                    slideratedCount++;
                    totalLength = res.NewExpectedDistance;
                    totalPoints = res.GeneratedPointCount;
                    resultingSv = res.NewVelocityMultiplier;
                }

                slideratorLengthText.Text = $"Path Distance: {totalLength:F1} px";
                slideratorSvText.Text = $"Velocity Multiplier: {resultingSv:F2}x";
                slideratorAnchorsText.Text = $"Generated Points: {totalPoints} control points";

                statusText.AddParagraph($"Sliderator: {slideratedCount} slider{(slideratedCount > 1 ? "s" : "")} updated", s =>
                {
                    s.Font = OsuFont.Style.Caption2.With(weight: FontWeight.SemiBold);
                    s.Colour = colourProvider.Colour1;
                });
            }
            else
            {
                // Stream Generation / Interactive Manipulation Mode
                commitButton.Enabled.Value = true;

                var streamPositions = VelocityCurveMath.SampleStreamPositions(anchorPosition, beatLength, options);

                for (int i = 0; i < streamPositions.Count; i++)
                {
                    var pos = streamPositions[i];
                    if (!float.IsFinite(pos.Position.X) || !float.IsFinite(pos.Position.Y))
                        continue;

                    var circle = new HitCircle
                    {
                        Position = pos.Position,
                        StartTime = anchorTime + pos.TimeOffsetMs,
                    };
                    circle.Samples.Add(circle.CreateHitSampleInfo());
                    previewCircles.Add(circle);
                }

                editorBeatmap.AddRange(previewCircles);

                statusText.AddParagraph($"Stream: {previewCircles.Count} Circles ({options.StartVelocity:F2}x → {options.EndVelocity:F2}x)", s =>
                {
                    s.Font = OsuFont.Style.Caption2.With(weight: FontWeight.SemiBold);
                    s.Colour = colourProvider.Colour1;
                });
            }
        }

        private void commit()
        {
            cachedOptions = new VelocityCurveOptions(
                Target: currentTarget,
                CurveType: curveTypeInput.Current.Value,
                StartVelocity: startVelocityInput.Current.Value,
                EndVelocity: endVelocityInput.Current.Value,
                LengthBeats: lengthBeatsInput.Current.Value,
                StepBeats: stepDivisorInput.Current.Value.ToStepBeats(),
                WaveFrequency: 1.0,
                StreamAngleDeg: streamAngleInput.Current.Value,
                StreamCurvatureDeg: streamCurvatureInput.Current.Value,
                StreamBaseSpacing: streamSpacingInput.Current.Value
            );

            if (currentTarget == VelocityCurveTarget.Sliderator)
            {
                for (int i = 0; i < originalSliderSnapshots.Count; i++)
                    editorBeatmap.Update(originalSliderSnapshots[i].Slider);

                Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, editorBeatmap);
            }
            else if (previewCircles.Count > 0)
            {
                lastGeneratedStreamCircles.Clear();
                lastGeneratedStreamCircles.AddRange(previewCircles);

                // Select the new stream circles in the editor
                editorBeatmap.SelectedHitObjects.Clear();
                editorBeatmap.SelectedHitObjects.AddRange(previewCircles);

                Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, editorBeatmap);
            }

            changeHandler?.EndChange();
            committed = true;
            Hide();
        }

        protected override void PopOut()
        {
            base.PopOut();

            if (began && !committed)
            {
                if (previewCircles.Count > 0)
                {
                    editorBeatmap.RemoveRange(previewCircles);
                    previewCircles.Clear();
                }

                // If editing existing stream, restore original circles
                if (existingStreamCircles.Count > 0)
                {
                    editorBeatmap.AddRange(existingStreamCircles);
                    editorBeatmap.SelectedHitObjects.Clear();
                    editorBeatmap.SelectedHitObjects.AddRange(existingStreamCircles);
                }

                // Restore original slider paths
                for (int i = 0; i < originalSliderSnapshots.Count; i++)
                {
                    var snapshot = originalSliderSnapshots[i];
                    snapshot.Slider.Path.ControlPoints.Clear();
                    snapshot.Slider.Path.ControlPoints.AddRange(snapshot.OriginalPoints);
                    snapshot.Slider.Path.ExpectedDistance.Value = snapshot.OriginalExpectedDistance;
                    snapshot.Slider.SliderVelocityMultiplier = snapshot.OriginalVelocityMultiplier;
                    editorBeatmap.Update(snapshot.Slider);
                }

                changeHandler?.EndChange();
                began = false;
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            if (began && !committed)
            {
                if (previewCircles.Count > 0)
                {
                    editorBeatmap.RemoveRange(previewCircles);
                    previewCircles.Clear();
                }

                if (existingStreamCircles.Count > 0)
                {
                    editorBeatmap.AddRange(existingStreamCircles);
                    editorBeatmap.SelectedHitObjects.Clear();
                    editorBeatmap.SelectedHitObjects.AddRange(existingStreamCircles);
                }

                for (int i = 0; i < originalSliderSnapshots.Count; i++)
                {
                    var snapshot = originalSliderSnapshots[i];
                    snapshot.Slider.Path.ControlPoints.Clear();
                    snapshot.Slider.Path.ControlPoints.AddRange(snapshot.OriginalPoints);
                    snapshot.Slider.Path.ExpectedDistance.Value = snapshot.OriginalExpectedDistance;
                    snapshot.Slider.SliderVelocityMultiplier = snapshot.OriginalVelocityMultiplier;
                    editorBeatmap.Update(snapshot.Slider);
                }

                changeHandler?.EndChange();
                began = false;
            }

            base.Dispose(isDisposing);
        }

        /// <summary>
        /// Segmented pill tab button for clean, instant mode switching.
        /// </summary>
        private partial class ModeTabButton : CompositeDrawable
        {
            public readonly VelocityCurveTarget Target;
            private readonly Action<VelocityCurveTarget> onSelected;
            private readonly Box background;
            private readonly OsuSpriteText text;
            private bool isActive;

            public ModeTabButton(string label, VelocityCurveTarget target, Action<VelocityCurveTarget> onSelected)
            {
                Target = target;
                this.onSelected = onSelected;
                RelativeSizeAxes = Axes.Both;
                CornerRadius = 5;
                Masking = true;

                InternalChildren = new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Alpha = 0f
                    },
                    text = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Text = label,
                        Font = OsuFont.Torus.With(size: 13, weight: FontWeight.SemiBold)
                    }
                };
            }

            public void SetActive(bool active, OverlayColourProvider colourProvider)
            {
                isActive = active;
                background.FadeTo(active ? 1.0f : 0f, 150, Easing.OutQuint);
                background.Colour = colourProvider.Background3;
                text.Colour = active ? colourProvider.Content1 : colourProvider.Content2;
                text.Font = active
                    ? OsuFont.Torus.With(size: 13, weight: FontWeight.Bold)
                    : OsuFont.Torus.With(size: 13, weight: FontWeight.Medium);
            }

            protected override bool OnClick(ClickEvent e)
            {
                onSelected(Target);
                return true;
            }

            protected override bool OnHover(HoverEvent e)
            {
                if (!isActive)
                    background.FadeTo(0.35f, 120, Easing.OutQuint);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                if (!isActive)
                    background.FadeTo(0f, 120, Easing.OutQuint);
                base.OnHoverLost(e);
            }
        }

        /// <summary>
        /// Instantaneous 60fps velocity curve visualizer with baseline guide.
        /// </summary>
        private partial class VelocityCurveVisualizer : CompositeDrawable
        {
            private readonly Box baseline;
            private readonly SmoothPath curvePath;

            public VelocityCurveVisualizer()
            {
                Masking = true;
                CornerRadius = 4;
                InternalChildren = new Drawable[]
                {
                    baseline = new Box
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 1,
                        Alpha = 0.25f,
                        Colour = Color4.White
                    },
                    curvePath = new SmoothPath
                    {
                        AutoSizeAxes = Axes.None,
                        RelativeSizeAxes = Axes.Both,
                        PathRadius = 1.5f,
                        Colour = Color4.Cyan
                    }
                };
            }

            public void UpdatePath(IReadOnlyList<CurveSample> samples, double minV, double maxV)
            {
                if (samples == null || samples.Count < 2)
                    return;

                float w = DrawWidth;
                float h = DrawHeight;
                if (w <= 0 || h <= 0)
                    return;

                float padX = 5f;
                float padY = 5f;
                float usableW = w - padX * 2;
                float usableH = h - padY * 2;

                double diff = maxV - minV;
                bool isFlat = Math.Abs(diff) < 1e-4;

                curvePath.ClearVertices();
                for (int i = 0; i < samples.Count; i++)
                {
                    float x = padX + (float)i / (samples.Count - 1) * usableW;
                    float normY = isFlat ? 0.5f : (float)((samples[i].Velocity - minV) / diff);
                    float y = (h - padY) - normY * usableH;
                    curvePath.AddVertex(new Vector2(x, y));
                }

                if (!isFlat && minV <= 1.0 && maxV >= 1.0)
                {
                    baseline.Alpha = 0.25f;
                    float normBaseline = (float)((1.0 - minV) / diff);
                    baseline.Y = (h - padY) - normBaseline * usableH;
                }
                else
                {
                    baseline.Alpha = 0.08f;
                    baseline.Y = h * 0.5f;
                }
            }
        }
    }
}
