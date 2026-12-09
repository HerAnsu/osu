// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Utils;
using osu.Game.Graphics;
using osuTK;

namespace osu.Game.Screens.Play.HUD
{
    public partial class ArgonSongProgressBar : SongProgressBar, IHasTooltip
    {
        // Parent will handle restricting the area of valid input.
        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => true;

        private readonly float barHeight;

        private readonly RoundedBar playfieldBar;
        private readonly RoundedBar audioBar;

        private readonly Box background;

        private readonly ColourInfo mainColour;
        private ColourInfo catchUpColour;

        public double Progress { get; set; }

        private double trackTime => (EndTime - StartTime) * Progress;

        private float lastMouseX;

        public LocalisableString TooltipText
        {
            get
            {
                if (!Interactive)
                    return default;

                double progress = Math.Clamp(lastMouseX, 0, DrawWidth) / DrawWidth;

                TimeSpan currentSpan = TimeSpan.FromMilliseconds(Math.Round((EndTime - StartTime) * progress));

                int seconds = currentSpan.Duration().Seconds;
                int minutes = (int)Math.Floor(currentSpan.Duration().TotalMinutes);

                return $"{minutes}:{seconds:D2} ({progress:P0})";
            }
        }

        public ArgonSongProgressBar(float barHeight)
        {
            RelativeSizeAxes = Axes.X;
            Height = this.barHeight = barHeight;

            CornerRadius = 5;
            Masking = true;

            InternalChildren = new Drawable[]
            {
                background = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Alpha = 0,
                    Colour = OsuColour.Gray(0.2f),
                    Depth = float.MaxValue,
                },
                audioBar = new RoundedBar
                {
                    Name = "Audio bar",
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    CornerRadius = 5,
                    RelativeSizeAxes = Axes.Both
                },
                playfieldBar = new RoundedBar
                {
                    Name = "Playfield bar",
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    CornerRadius = 5,
                    AccentColour = mainColour = OsuColour.Gray(0.9f),
                    RelativeSizeAxes = Axes.Both
                },
            };
        }

        [BackgroundDependencyLoader]
        private void load(OsuColour colours)
        {
            catchUpColour = colours.BlueDark;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            background.FadeTo(0.3f, 200, Easing.In);
            playfieldBar.TransformTo(nameof(playfieldBar.AccentColour), mainColour, 200, Easing.In);
        }

        protected override bool OnMouseMove(MouseMoveEvent e)
        {
            base.OnMouseMove(e);

            lastMouseX = e.MousePosition.X;
            return false;
        }

        protected override bool OnHover(HoverEvent e)
        {
            if (Interactive)
                this.ResizeHeightTo(barHeight * 3.5f, 200, Easing.Out);

            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            this.ResizeHeightTo(barHeight, 800, Easing.OutQuint);
            base.OnHoverLost(e);
        }

        private float lastAudioColourDelta = float.NaN;

        protected override void Update()
        {
            base.Update();

            double lerpFactor = Math.Clamp(Time.Elapsed / 40, 0, 1);

            float targetProgress = (float)Progress;
            if (playfieldBar.Length != targetProgress)
            {
                playfieldBar.Length = Precision.AlmostEquals(playfieldBar.Length, targetProgress, 1e-5f)
                    ? targetProgress
                    : (float)Interpolation.Lerp(playfieldBar.Length, Progress, lerpFactor);
            }

            float targetAudioProgress = (float)AudioProgress;
            if (audioBar.Length != targetAudioProgress)
            {
                audioBar.Length = Precision.AlmostEquals(audioBar.Length, targetAudioProgress, 1e-5f)
                    ? targetAudioProgress
                    : (float)Interpolation.Lerp(audioBar.Length, AudioProgress, lerpFactor);
            }

            double currentTrackTime = trackTime;
            double currentAudioTime = AudioTime;

            float targetDepth = currentTrackTime > currentAudioTime ? -1 : 1;
            if (audioBar.Depth != targetDepth)
                ChangeInternalChildDepth(audioBar, targetDepth);

            const float colour_transition_threshold = 20000;
            float clampedDelta = Math.Min((float)Math.Abs(currentAudioTime - currentTrackTime), colour_transition_threshold);

            if (clampedDelta != lastAudioColourDelta)
            {
                lastAudioColourDelta = clampedDelta;
                audioBar.AccentColour = clampedDelta == 0
                    ? mainColour
                    : Interpolation.ValueAt(
                        clampedDelta,
                        mainColour,
                        catchUpColour,
                        0, colour_transition_threshold,
                        Easing.OutQuint);
            }
        }

        private partial class RoundedBar : Container
        {
            private readonly Box fill;
            private float length;

            public RoundedBar()
            {
                Masking = true;
                RelativeSizeAxes = Axes.Both;
                Child = fill = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Colour4.White
                };
            }

            public float Length
            {
                get => length;
                set
                {
                    if (length == value)
                        return;

                    length = value;
                    Width = value;
                }
            }

            public ColourInfo AccentColour
            {
                get => fill.Colour;
                set => fill.Colour = value;
            }
        }
    }
}
