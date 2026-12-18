// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Screens.Play.HUD
{
    public partial class BPMCounter : RollingCounter<double>, ISerialisableDrawable
    {
        private static readonly string[] bpm_strings = Enumerable.Range(0, 1001).Select(i => i.ToString()).ToArray();

        protected override double RollingDuration => 375;

        [Resolved]
        private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

        [Resolved]
        private IGameplayClock gameplayClock { get; set; } = null!;

        [BackgroundDependencyLoader]
        private void load(OsuColour colour)
        {
            Colour = colour.BlueLighter;
            Current.Value = DisplayedCount = 0;
        }

        private ControlPointInfo? cachedControlPoints;
        private int cachedControlPointsVersion;
        private TimingControlPoint cachedTimingPoint = TimingControlPoint.DEFAULT;
        private double cachedValidFrom = double.PositiveInfinity;
        private double cachedValidUntil = double.NegativeInfinity;

        protected override void Update()
        {
            base.Update();

            var controlPoints = beatmap.Value.Beatmap.ControlPointInfo;
            double currentTime = gameplayClock.CurrentTime;
            int version = controlPoints.Version;

            if (!ReferenceEquals(controlPoints, cachedControlPoints) || version != cachedControlPointsVersion)
            {
                cachedControlPoints = controlPoints;
                cachedControlPointsVersion = version;
                cachedValidFrom = double.PositiveInfinity;
                cachedValidUntil = double.NegativeInfinity;
            }

            if (!(currentTime >= cachedValidFrom && currentTime < cachedValidUntil))
                cachedTimingPoint = controlPoints.TimingPointAt(currentTime, out cachedValidFrom, out cachedValidUntil);

            // We want to check Rate every update to cover windup/down
            double targetBpm = cachedTimingPoint.BPM * gameplayClock.GetTrueGameplayRate();
            if (Current.Value != targetBpm)
                Current.Value = targetBpm;
        }

        protected override OsuSpriteText CreateSpriteText()
            => base.CreateSpriteText().With(s => s.Font = s.Font.With(size: 20f, fixedWidth: true));

        private int lastDisplayedRoundedBpm = int.MinValue;

        protected override bool ShouldUpdateDisplay(double oldValue, double newValue)
        {
            int rounded = (int)Math.Round(newValue);
            if (rounded == lastDisplayedRoundedBpm)
                return false;

            lastDisplayedRoundedBpm = rounded;
            return true;
        }

        protected override LocalisableString FormatCount(double count)
        {
            int rounded = (int)Math.Round(count);
            lastDisplayedRoundedBpm = rounded;

            if (rounded >= 0 && rounded < bpm_strings.Length)
                return bpm_strings[rounded];

            return $@"{count:0}";
        }

        protected override IHasText CreateText() => new TextComponent();

        private partial class TextComponent : CompositeDrawable, IHasText
        {
            public LocalisableString Text
            {
                get => text.Text;
                set => text.Text = value;
            }

            private readonly OsuSpriteText text;

            public TextComponent()
            {
                AutoSizeAxes = Axes.Both;

                InternalChild = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Spacing = new Vector2(2),
                    Children = new Drawable[]
                    {
                        text = new OsuSpriteText
                        {
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomLeft,
                            Font = OsuFont.Numeric.With(size: 16, fixedWidth: true)
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomLeft,
                            Font = OsuFont.Numeric.With(size: 8),
                            Text = @"BPM",
                            Padding = new MarginPadding { Bottom = 2f }, // align baseline better
                        }
                    }
                };
            }
        }

        public bool UsesFixedAnchor { get; set; }
    }
}
