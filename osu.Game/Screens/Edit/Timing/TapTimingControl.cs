// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osuTK;

namespace osu.Game.Screens.Edit.Timing
{
    public partial class TapTimingControl : CompositeDrawable
    {
        [Resolved]
        private EditorClock editorClock { get; set; } = null!;

        [Resolved]
        private EditorBeatmap beatmap { get; set; } = null!;

        [Resolved]
        private OsuConfigManager configManager { get; set; } = null!;

        [Resolved]
        private Bindable<ControlPointGroup?> selectedGroup { get; set; } = null!;

        private readonly BindableNumberWithCurrent<double> currentBeatLength = new BindableNumberWithCurrent<double>(TimingControlPoint.DEFAULT_BEAT_LENGTH)
        {
            MinValue = 6,
            MaxValue = 60000
        };

        private readonly BindableBool isHandlingTapping = new BindableBool();

        private MetronomeDisplay metronome = null!;
        private FormDiscreteAdjustmentControl<double> offsetControl = null!;
        private FormDiscreteAdjustmentControl<double> bpmControl = null!;

        [BackgroundDependencyLoader]
        private void load(OverlayColourProvider colourProvider)
        {
            const float padding = 10;

            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;

            CornerRadius = LabelledDrawable<Drawable>.CORNER_RADIUS;
            Masking = true;

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    Colour = colourProvider.Background4,
                    RelativeSizeAxes = Axes.Both,
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    RowDimensions = new[]
                    {
                        new Dimension(GridSizeMode.Absolute, 200),
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(GridSizeMode.AutoSize),
                        new Dimension(GridSizeMode.Absolute, TapButton.SIZE + padding),
                    },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            new GridContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding(padding),
                                ColumnDimensions = new[]
                                {
                                    new Dimension(GridSizeMode.AutoSize),
                                    new Dimension()
                                },
                                Content = new[]
                                {
                                    new Drawable[]
                                    {
                                        metronome = new MetronomeDisplay
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                        },
                                        new WaveformComparisonDisplay()
                                    }
                                },
                            }
                        },
                        new Drawable[]
                        {
                            offsetControl = new FormDiscreteAdjustmentControl<double>(1)
                            {
                                Caption = "Offset",
                                Current = new BindableDouble
                                {
                                    Precision = 1,
                                },
                                Margin = new MarginPadding { Bottom = padding },
                            },
                        },
                        new Drawable[]
                        {
                            bpmControl = new FormDiscreteAdjustmentControl<double>(0.1)
                            {
                                Caption = "BPM",
                                Margin = new MarginPadding { Bottom = padding },
                            },
                        },
                        new Drawable[]
                        {
                            new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding { Bottom = padding, Horizontal = padding },
                                Children = new Drawable[]
                                {
                                    new Container
                                    {
                                        RelativeSizeAxes = Axes.Y,
                                        Anchor = Anchor.Centre,
                                        Origin = Anchor.CentreRight,
                                        Height = 0.98f,
                                        Width = TapButton.SIZE / 1.3f,
                                        Masking = true,
                                        CornerRadius = 15,
                                        Children = new Drawable[]
                                        {
                                            new InlineButton(FontAwesome.Solid.Stop, Anchor.TopLeft)
                                            {
                                                BackgroundColour = colourProvider.Background1,
                                                RelativeSizeAxes = Axes.Both,
                                                Height = 0.49f,
                                                Action = reset,
                                            },
                                            new InlineButton(FontAwesome.Solid.Play, Anchor.BottomLeft)
                                            {
                                                BackgroundColour = colourProvider.Background1,
                                                RelativeSizeAxes = Axes.Both,
                                                Height = 0.49f,
                                                Anchor = Anchor.BottomLeft,
                                                Origin = Anchor.BottomLeft,
                                                Action = start,
                                            },
                                        },
                                    },
                                    new TapButton
                                    {
                                        Anchor = Anchor.Centre,
                                        Origin = Anchor.Centre,
                                        IsHandlingTapping = { BindTarget = isHandlingTapping }
                                    }
                                }
                            },
                        },
                    }
                },
            };
        }

        private IBindable<ControlPointGroup?>? selectedGroupCopy;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            isHandlingTapping.BindValueChanged(handling =>
            {
                metronome.EnableClicking = !handling.NewValue;

                if (handling.NewValue)
                    start();
            }, true);

            currentBeatLength.BindValueChanged(_ => bpmControl.Current.Value = currentBeatLength.Value > 0 && double.IsFinite(currentBeatLength.Value) ? 60000 / currentBeatLength.Value : 0);

            selectedGroupCopy = selectedGroup.GetBoundCopy();
            selectedGroupCopy.BindValueChanged(_ => onGroupChanged(), true);

            offsetControl.Current.BindValueChanged(setOffset);
            bpmControl.Current.BindValueChanged(setBpm);
        }

        private bool changingGroup;

        private void onGroupChanged()
        {
            if (selectedGroup.Value == null)
            {
                currentBeatLength.UnbindBindings();
                return;
            }

            changingGroup = true;

            if (double.IsFinite(selectedGroup.Value.Time))
                offsetControl.Current.Value = selectedGroup.Value.Time;
            if (getTimingControlPoint(selectedGroup.Value) is TimingControlPoint timingControlPoint)
                currentBeatLength.Current = timingControlPoint.BeatLengthBindable;
            else
                currentBeatLength.UnbindBindings();

            changingGroup = false;
        }

        private static TimingControlPoint? getTimingControlPoint(ControlPointGroup? group)
        {
            if (group == null)
                return null;

            var points = group.ControlPoints;
            for (int i = 0; i < points.Count; i++)
            {
                if (points[i] is TimingControlPoint tcp)
                    return tcp;
            }

            return null;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            selectedGroupCopy?.UnbindAll();
            currentBeatLength.UnbindBindings();
            currentBeatLength.UnbindAll();
            isHandlingTapping.UnbindAll();
            offsetControl?.Current.UnbindAll();
            bpmControl?.Current.UnbindAll();
        }

        private void start()
        {
            if (selectedGroup.Value == null || !double.IsFinite(selectedGroup.Value.Time))
                return;

            editorClock.Seek(selectedGroup.Value.Time);
            editorClock.Start();
        }

        private void reset()
        {
            if (selectedGroup.Value == null || !double.IsFinite(selectedGroup.Value.Time))
                return;

            editorClock.Stop();
            editorClock.Seek(selectedGroup.Value.Time);
        }

        private readonly System.Collections.Generic.List<ControlPoint> currentGroupItems = new System.Collections.Generic.List<ControlPoint>();

        private void setOffset(ValueChangedEvent<double> offsetChange)
        {
            if (changingGroup || selectedGroup.Value == null || !double.IsFinite(offsetChange.NewValue))
                return;

            bool wasAtStart = double.IsFinite(editorClock.CurrentTimeAccurate) && editorClock.CurrentTimeAccurate == selectedGroup.Value.Time;

            currentGroupItems.Clear();
            var points = selectedGroup.Value.ControlPoints;
            for (int i = 0; i < points.Count; i++)
                currentGroupItems.Add(points[i]);

            double newOffset = offsetChange.NewValue;

            beatmap.BeginChange();
            try
            {
                beatmap.ControlPointInfo.RemoveGroup(selectedGroup.Value);

                foreach (var cp in currentGroupItems)
                {
                    if (cp is TimingControlPoint tp && configManager.Get<bool>(OsuSetting.EditorAdjustExistingObjectsOnTimingChanges))
                    {
                        double delta = offsetChange.NewValue - offsetChange.OldValue;
                        if (double.IsFinite(delta))
                        {
                            TimingSectionAdjustments.AdjustHitObjectOffset(beatmap, tp, delta);
                            beatmap.UpdateAllHitObjects();
                        }
                    }

                    beatmap.ControlPointInfo.Add(newOffset, cp);
                }

                // the control point might not necessarily exist yet, if currentGroupItems was empty.
                selectedGroup.Value = beatmap.ControlPointInfo.GroupAt(newOffset, true);
            }
            finally
            {
                beatmap.EndChange();
            }

            if (!editorClock.IsRunning && wasAtStart)
                editorClock.Seek(newOffset);
        }

        private void setBpm(ValueChangedEvent<double> bpmChange)
        {
            if (changingGroup || !double.IsFinite(bpmChange.NewValue) || bpmChange.NewValue <= 0)
                return;

            var timing = getTimingControlPoint(selectedGroup.Value);

            if (timing == null)
                return;

            beatmap.BeginChange();
            try
            {
                double oldBeatLength = timing.BeatLength;
                timing.BeatLength = Math.Clamp(60000 / Math.Max(0.001, bpmChange.NewValue), 6, 60000);

                if (configManager.Get<bool>(OsuSetting.EditorAdjustExistingObjectsOnTimingChanges))
                {
                    TimingSectionAdjustments.SetHitObjectBPM(beatmap, timing, oldBeatLength);
                    beatmap.UpdateAllHitObjects();
                }
            }
            finally
            {
                beatmap.EndChange();
            }
        }

        private partial class InlineButton : OsuButton
        {
            private readonly IconUsage icon;
            private readonly Anchor anchor;

            private SpriteIcon spriteIcon = null!;

            [Resolved]
            private OverlayColourProvider colourProvider { get; set; } = null!;

            public InlineButton(IconUsage icon, Anchor anchor)
            {
                this.icon = icon;
                this.anchor = anchor;
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                Content.CornerRadius = 0;
                Content.Masking = false;

                BackgroundColour = colourProvider.Background2;

                Content.Add(new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding(15),
                    Children = new Drawable[]
                    {
                        spriteIcon = new SpriteIcon
                        {
                            Icon = icon,
                            Size = new Vector2(22),
                            Anchor = anchor,
                            Origin = anchor,
                            Colour = colourProvider.Background1,
                        },
                    }
                });
            }

            protected override bool OnMouseDown(MouseDownEvent e)
            {
                // scale looks bad so don't call base.
                return false;
            }

            protected override bool OnHover(HoverEvent e)
            {
                spriteIcon.FadeColour(colourProvider.Content2, 200, Easing.OutQuint);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                spriteIcon.FadeColour(colourProvider.Background1, 200, Easing.OutQuint);
                base.OnHoverLost(e);
            }
        }
    }
}
