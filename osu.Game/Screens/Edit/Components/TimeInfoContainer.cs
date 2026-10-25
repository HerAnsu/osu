// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Extensions;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osuTK;

namespace osu.Game.Screens.Edit.Components
{
    public partial class TimeInfoContainer : BottomBarContainer
    {
        private OsuSpriteText bpm = null!;
        private OsuSpriteText progress = null!;

        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        [Resolved]
        private EditorClock editorClock { get; set; } = null!;

        [BackgroundDependencyLoader]
        private void load(OsuColour colours, OverlayColourProvider colourProvider)
        {
            Background.Colour = colourProvider.Background5;

            Children = new Drawable[]
            {
                new TimestampControl(),
                bpm = new OsuSpriteText
                {
                    Colour = colours.Orange1,
                    Font = OsuFont.Torus.With(size: 14, weight: FontWeight.SemiBold, fixedWidth: true),
                    Spacing = new Vector2(-1, 0),
                    Position = new Vector2(0, 4),
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.TopRight,
                },
                progress = new OsuSpriteText
                {
                    Colour = colours.Purple1,
                    Font = OsuFont.Torus.With(size: 14, weight: FontWeight.SemiBold, fixedWidth: true),
                    Spacing = new Vector2(-1, 0),
                    Anchor = Anchor.CentreLeft,
                    Position = new Vector2(2, 4),
                }
            };
        }

        private double? lastBPM;
        private double? lastProgress;
        private double? lastCurrentTime;
        private double? lastTrackLength;
        private TimingControlPoint? cachedTimingPoint;
        private double cachedStartTime = double.NegativeInfinity;
        private double cachedEndTime = double.NegativeInfinity;

        protected override void LoadComplete()
        {
            base.LoadComplete();
            editorBeatmap.ControlPointInfo.ControlPointsChanged += invalidateTiming;
        }

        private void invalidateTiming()
        {
            lastCurrentTime = null;
            cachedTimingPoint = null;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (editorBeatmap != null)
                editorBeatmap.ControlPointInfo.ControlPointsChanged -= invalidateTiming;
        }

        protected override void Update()
        {
            base.Update();

            double currentTime = editorClock.CurrentTime;
            double trackLength = editorClock.TrackLength;

            if (currentTime == lastCurrentTime && trackLength == lastTrackLength)
                return;

            lastCurrentTime = currentTime;
            lastTrackLength = trackLength;

            double currentBpm;

            if (cachedTimingPoint != null && currentTime >= cachedStartTime && currentTime < cachedEndTime)
            {
                currentBpm = cachedTimingPoint.BPM;
            }
            else
            {
                var controlPoints = editorBeatmap.ControlPointInfo;
                cachedTimingPoint = controlPoints.TimingPointAt(currentTime);
                currentBpm = cachedTimingPoint.BPM;

                var timingPoints = controlPoints.TimingPoints;
                int count = timingPoints.Count;

                if (count == 0)
                {
                    cachedStartTime = double.NegativeInfinity;
                    cachedEndTime = double.PositiveInfinity;
                }
                else
                {
                    cachedStartTime = ReferenceEquals(cachedTimingPoint, timingPoints[0])
                        ? double.NegativeInfinity
                        : cachedTimingPoint.Time;

                    var nextPoint = controlPoints.TimingPointAfter(currentTime);
                    cachedEndTime = nextPoint?.Time ?? double.PositiveInfinity;
                }
            }
            double newBPM = double.IsFinite(currentBpm) && currentBpm > 0 ? currentBpm : 0;
            double newProgress = trackLength > 0 && double.IsFinite(trackLength) && double.IsFinite(currentTime)
                ? Math.Clamp((int)(currentTime / trackLength * 100), 0, 100)
                : 0;

            if (lastBPM != newBPM)
            {
                lastBPM = newBPM;
                bpm.Text = newBPM > 0 ? @$"{newBPM:0} BPM" : "- BPM";
            }

            if (lastProgress != newProgress)
            {
                lastProgress = newProgress;
                progress.Text = @$"{newProgress:0}%";
            }
        }

        private partial class TimestampControl : OsuClickableContainer
        {
            private Container hoverLayer = null!;
            private OsuSpriteText trackTimer = null!;
            private OsuTextBox inputTextBox = null!;

            [Resolved]
            private Editor? editor { get; set; }

            [Resolved]
            private EditorClock editorClock { get; set; } = null!;

            public TimestampControl()
                : base(HoverSampleSet.Button)
            {
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                AutoSizeAxes = Axes.Both;

                AddRangeInternal(new Drawable[]
                {
                    hoverLayer = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding
                        {
                            Top = 4,
                            Bottom = 1,
                            Horizontal = -2
                        },
                        Child = new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            CornerRadius = 5,
                            Masking = true,
                            Children = new Drawable[]
                            {
                                new Box { RelativeSizeAxes = Axes.Both, },
                            }
                        },
                        Alpha = 0,
                    },
                    trackTimer = new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Spacing = new Vector2(-2, 0),
                        Font = OsuFont.Torus.With(size: 32, fixedWidth: true, weight: FontWeight.Light),
                    },
                    inputTextBox = new TimestampTextBox
                    {
                        Position = new Vector2(-2, 4),
                        Width = 128,
                        Height = 26,
                        Alpha = 0,
                        CommitOnFocusLost = true,
                    },
                });

                Action = () =>
                {
                    trackTimer.Alpha = 0;
                    inputTextBox.Alpha = 1;
                    inputTextBox.Text = editorClock.CurrentTime.ToEditorFormattedString();
                    Schedule(() =>
                    {
                        GetContainingFocusManager()!.ChangeFocus(inputTextBox);
                        inputTextBox.SelectAll();
                    });
                };

                inputTextBox.Current.BindValueChanged(val => editor?.HandleTimestamp(val.NewValue.Trim()));

                inputTextBox.OnCommit += (_, _) =>
                {
                    trackTimer.Alpha = 1;
                    inputTextBox.Alpha = 0;
                };
            }

            private double? lastTime;
            private bool showingHoverLayer;

            protected override void Update()
            {
                base.Update();

                if (lastTime != editorClock.CurrentTime)
                {
                    lastTime = editorClock.CurrentTime;
                    trackTimer.Text = editorClock.CurrentTime.ToEditorFormattedString();
                }

                bool shouldShowHoverLayer = IsHovered && inputTextBox.Alpha == 0;

                if (shouldShowHoverLayer != showingHoverLayer)
                {
                    hoverLayer.FadeTo(shouldShowHoverLayer ? 0.2f : 0, 400, Easing.OutQuint);
                    showingHoverLayer = shouldShowHoverLayer;
                }
            }

            private partial class TimestampTextBox : OsuTextBox
            {
                public TimestampTextBox()
                {
                    TextContainer.Height = 0.8f;
                }
            }
        }
    }
}
