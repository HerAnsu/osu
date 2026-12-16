// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Audio.Track;
using osu.Framework.Graphics.Containers;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;

namespace osu.Game.Graphics.Containers
{
    /// <summary>
    /// A container which fires a callback when a new beat is reached.
    /// Consumes a parent <see cref="IBeatSyncProvider"/>.
    /// </summary>
    /// <remarks>
    /// This container does not set its own clock to the source used for beat matching.
    /// This means that if the beat source clock is playing faster or slower, animations may unexpectedly overlap.
    /// Make sure this container's Clock is also set to the expected source (or within a parent element which provides this).
    ///
    /// This container will also trigger beat events when the beat matching clock is paused at <see cref="TimingControlPoint.DEFAULT"/>'s BPM.
    /// </remarks>
    public partial class BeatSyncedContainer : Container
    {
        private int lastBeat;

        private TimingControlPoint? lastTimingPoint { get; set; }

        private ControlPointInfo? cachedControlPoints;
        private int cachedControlPointsVersion;

        private TimingControlPoint cachedTimingPoint = TimingControlPoint.DEFAULT;
        private double cachedTimingValidFrom = double.PositiveInfinity;
        private double cachedTimingValidUntil = double.NegativeInfinity;

        private EffectControlPoint cachedEffectPoint = EffectControlPoint.DEFAULT;
        private double cachedEffectValidFrom = double.PositiveInfinity;
        private double cachedEffectValidUntil = double.NegativeInfinity;

        private double cachedRawBeatLength = double.NaN;
        private int cachedDivisor;
        private double cachedMinimumBeatLength = double.NaN;
        private double cachedBeatLength;

        protected bool IsKiaiTime { get; private set; }

        /// <summary>
        /// The amount of time before a beat we should fire <see cref="OnNewBeat(int, TimingControlPoint, EffectControlPoint, ChannelAmplitudes)"/>.
        /// This allows for adding easing to animations that may be synchronised to the beat.
        /// </summary>
        public double EarlyActivationMilliseconds { get; set; }

        /// <summary>
        /// While this container automatically applied an animation delay (meaning any animations inside a <see cref="OnNewBeat"/> implementation will
        /// always be correctly timed), the event itself can potentially fire away from the related beat.
        ///
        /// By setting this to false, cases where the event is to be fired more than <see cref="MISTIMED_ALLOWANCE"/> from the related beat will be skipped.
        /// </summary>
        public bool AllowMistimedEventFiring { get; set; } = true;

        /// <summary>
        /// The maximum deviance from the actual beat that an <see cref="OnNewBeat"/> can fire when <see cref="AllowMistimedEventFiring"/> is set to false.
        /// </summary>
        public const double MISTIMED_ALLOWANCE = 16;

        /// <summary>
        /// The time in milliseconds until the next beat.
        /// </summary>
        public double TimeUntilNextBeat { get; private set; }

        /// <summary>
        /// The time in milliseconds since the last beat
        /// </summary>
        public double TimeSinceLastBeat { get; private set; }

        /// <summary>
        /// How many beats per beatlength to trigger. Defaults to 1.
        /// </summary>
        public int Divisor { get; set; } = 1;

        /// <summary>
        /// The minimum beat length to sync to.
        /// If the current beat length is below this, it will be multiplied by two until falling into the valid range.
        ///
        /// Defaults to 50 ms as a sane minimum.
        /// </summary>
        public double MinimumBeatLength { get; set; } = 50;

        /// <summary>
        /// Whether this container is currently tracking a beat sync provider.
        /// </summary>
        protected bool IsBeatSyncedWithTrack { get; private set; }

        /// <summary>
        /// The most valid timing point, updated every frame.
        /// </summary>
        protected TimingControlPoint TimingPoint { get; private set; } = TimingControlPoint.DEFAULT;

        /// <summary>
        /// The most valid effect point, updated every frame.
        /// </summary>
        protected EffectControlPoint EffectPoint { get; private set; } = EffectControlPoint.DEFAULT;

        [Resolved]
        protected IBeatSyncProvider BeatSyncSource { get; private set; } = null!;

        public event Action? NewBeat;

        protected virtual void OnNewBeat(int beatIndex, TimingControlPoint timingPoint, EffectControlPoint effectPoint, ChannelAmplitudes amplitudes)
        {
        }

        protected override void Update()
        {
            var beatSyncClock = BeatSyncSource.Clock;
            var clock = Clock;

            IsBeatSyncedWithTrack = beatSyncClock.IsRunning;

            double currentTrackTime;

            if (IsBeatSyncedWithTrack)
            {
                double early = EarlyActivationMilliseconds;

                // In the case of gameplay, we are usually within a hierarchy with the correct rate applied to our `Drawable.Clock`.
                // This means that the amount of early adjustment is adjusted in line with audio track rate changes.
                // But other cases like the osu! logo at the main menu won't correctly have this rate information.
                // We can adjust here to ensure the applied early activation always matches expectations.
                if (clock.Rate > 0)
                    early *= beatSyncClock.Rate / clock.Rate;

                currentTrackTime = beatSyncClock.CurrentTime + early;

                var controlPoints = BeatSyncSource.ControlPoints;

                if (controlPoints == null)
                {
                    TimingPoint = TimingControlPoint.DEFAULT;
                    EffectPoint = EffectControlPoint.DEFAULT;
                }
                else
                {
                    int version = controlPoints.Version;

                    if (!ReferenceEquals(controlPoints, cachedControlPoints) || version != cachedControlPointsVersion)
                    {
                        cachedControlPoints = controlPoints;
                        cachedControlPointsVersion = version;
                        cachedTimingValidFrom = double.PositiveInfinity;
                        cachedTimingValidUntil = double.NegativeInfinity;
                        cachedEffectValidFrom = double.PositiveInfinity;
                        cachedEffectValidUntil = double.NegativeInfinity;
                    }

                    if (!(currentTrackTime >= cachedTimingValidFrom && currentTrackTime < cachedTimingValidUntil))
                        cachedTimingPoint = controlPoints.TimingPointAt(currentTrackTime, out cachedTimingValidFrom, out cachedTimingValidUntil);

                    if (!(currentTrackTime >= cachedEffectValidFrom && currentTrackTime < cachedEffectValidUntil))
                        cachedEffectPoint = controlPoints.EffectPointAt(currentTrackTime, out cachedEffectValidFrom, out cachedEffectValidUntil);

                    TimingPoint = cachedTimingPoint;
                    EffectPoint = cachedEffectPoint;
                }
            }
            else
            {
                // this may be the case where the beat syncing clock has been paused.
                // we still want to show an idle animation, so use this container's time instead.
                currentTrackTime = clock.CurrentTime + EarlyActivationMilliseconds;

                TimingPoint = TimingControlPoint.DEFAULT;
                EffectPoint = EffectControlPoint.DEFAULT;
            }

            double rawBeatLength = TimingPoint.BeatLength;
            int divisor = Divisor;
            double minimumBeatLength = MinimumBeatLength;

            if (rawBeatLength != cachedRawBeatLength || divisor != cachedDivisor || minimumBeatLength != cachedMinimumBeatLength)
            {
                double adjustedBeatLength = rawBeatLength / divisor;

                while (adjustedBeatLength < minimumBeatLength)
                    adjustedBeatLength *= 2;

                cachedRawBeatLength = rawBeatLength;
                cachedDivisor = divisor;
                cachedMinimumBeatLength = minimumBeatLength;
                cachedBeatLength = adjustedBeatLength;
            }

            double beatLength = cachedBeatLength;
            double delta = currentTrackTime - TimingPoint.Time;
            double rawBeats = delta / beatLength;

            int beatIndex = (int)rawBeats - (TimingPoint.OmitFirstBarLine ? 1 : 0);

            // The beats before the start of the first control point are off by 1, this should do the trick
            if (delta < 0)
                beatIndex--;

            double timeUntilNext = beatLength - (delta - Math.Floor(rawBeats) * beatLength);
            if (timeUntilNext <= 0)
                timeUntilNext += beatLength;
            else if (timeUntilNext > beatLength)
                timeUntilNext -= beatLength;

            TimeUntilNextBeat = timeUntilNext;
            TimeSinceLastBeat = beatLength - timeUntilNext;

            if (ReferenceEquals(TimingPoint, lastTimingPoint) && beatIndex == lastBeat)
                return;

            // as this event is sometimes used for sound triggers where `BeginDelayedSequence` has no effect, avoid firing it if too far away from the beat.
            // this can happen after a seek operation.
            if (AllowMistimedEventFiring || Math.Abs(TimeSinceLastBeat) < MISTIMED_ALLOWANCE)
            {
                using (BeginDelayedSequence(-TimeSinceLastBeat))
                {
                    Schedule(() => NewBeat?.Invoke());
                    OnNewBeat(beatIndex, TimingPoint, EffectPoint, BeatSyncSource.CurrentAmplitudes);
                }
            }

            lastBeat = beatIndex;
            lastTimingPoint = TimingPoint;

            IsKiaiTime = EffectPoint.KiaiMode;
        }
    }
}
