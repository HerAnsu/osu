// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Extensions;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Localisation;
using osu.Game.Overlays;
using osuTK.Graphics;

namespace osu.Game.Beatmaps.Drawables
{
    public partial class BeatmapSetOnlineStatusPill : CircularContainer, IHasTooltip
    {
        /// <summary>
        /// Whether to show <see cref="BeatmapOnlineStatus.None"/> as "unknown" instead of fading out.
        /// </summary>
        public bool ShowUnknownStatus { get; init; }

        /// <summary>
        /// Whether changing status performs transition transforms.
        /// </summary>
        public bool Animated { get; init; } = true;

        public BeatmapOnlineStatus Status
        {
            get => status;
            set
            {
                if (status == value)
                    return;

                status = value;

                if (IsLoaded)
                    updateState();
            }
        }

        private BeatmapOnlineStatus status;

        public float TextSize
        {
            init => statusText.Font = statusText.Font.With(size: value);
        }

        public MarginPadding TextPadding
        {
            init => statusText.Padding = value;
        }

        private readonly OsuSpriteText statusText;
        private readonly Box background;

        private Color4? lastInstantTextColour;
        private Color4? lastInstantBackgroundColour;
        private BeatmapOnlineStatus? lastDisplayedTextStatus;

        private const double animation_duration = 400;

        private static readonly int min_status;
        private static readonly LocalisableString?[] cached_uppercase_descriptions = createCachedUppercaseDescriptions(out min_status);

        private static LocalisableString?[] createCachedUppercaseDescriptions(out int minStatus)
        {
            var values = Enum.GetValues<BeatmapOnlineStatus>();
            int min = int.MaxValue;
            int max = int.MinValue;

            for (int i = 0; i < values.Length; i++)
            {
                int val = (int)values[i];
                if (val < min) min = val;
                if (val > max) max = val;
            }

            minStatus = min;
            var cache = new LocalisableString?[max - min + 1];

            for (int i = 0; i < values.Length; i++)
            {
                var status = values[i];
                cache[(int)status - min] = status.GetLocalisableDescription().ToUpper();
            }

            return cache;
        }

        private static LocalisableString getUppercaseDescription(BeatmapOnlineStatus status)
        {
            int index = (int)status - min_status;
            var cache = cached_uppercase_descriptions;

            if ((uint)index < (uint)cache.Length && cache[index] is { } cached)
                return cached;

            return status.GetLocalisableDescription().ToUpper();
        }

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private OverlayColourProvider? colourProvider { get; set; }

        public BeatmapSetOnlineStatusPill()
        {
            AutoSizeAxes = Axes.Both;
            Masking = true;

            Alpha = 0;

            Children = new Drawable[]
            {
                background = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4.Black,
                },
                statusText = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Font = OsuFont.GetFont(weight: FontWeight.Bold)
                },
            };

            Status = BeatmapOnlineStatus.None;
            TextPadding = new MarginPadding { Horizontal = 4, Bottom = 1 };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            updateState();
            FinishTransforms(true);
        }

        private void updateState()
        {
            if (!Animated)
            {
                updateStateInstant();
                return;
            }

            double duration = animation_duration;

            if (Status == BeatmapOnlineStatus.None && !ShowUnknownStatus)
            {
                this.FadeOut(duration, Easing.OutQuint);
                return;
            }

            // The autosize animation on this component is intended to animate horizontal sizing only.
            // To avoid vertical autosize animating from zero to non-zero, only apply the duration
            // after we have a valid size.
            if (Height > 0)
            {
                AutoSizeDuration = (float)duration;
                AutoSizeEasing = Easing.OutQuint;
            }

            this.FadeIn(duration, Easing.OutQuint);

            // Handle the case where transition from hidden to non-hidden may cause
            // a fade from a colour that doesn't make sense (due to not being able to see the previous colour).
            if (Alpha == 0)
                duration = 0;

            statusText.FadeColour(getStatusTextColour(), duration, Easing.OutQuint);
            background.FadeColour(getBackgroundColour(), duration, Easing.OutQuint);

            updateStatusText();
        }

        private void updateStateInstant()
        {
            if (status == BeatmapOnlineStatus.None && !ShowUnknownStatus)
            {
                if (Alpha != 0)
                    Alpha = 0;

                return;
            }

            if (Alpha != 1)
                Alpha = 1;

            Color4 statusTextColour = getStatusTextColour();
            if (lastInstantTextColour != statusTextColour)
            {
                lastInstantTextColour = statusTextColour;
                statusText.Colour = statusTextColour;
            }

            Color4 backgroundColour = getBackgroundColour();
            if (lastInstantBackgroundColour != backgroundColour)
            {
                lastInstantBackgroundColour = backgroundColour;
                background.Colour = backgroundColour;
            }

            updateStatusText();
        }

        private void updateStatusText()
        {
            if (lastDisplayedTextStatus == status)
                return;

            lastDisplayedTextStatus = status;
            statusText.Text = getUppercaseDescription(status);
        }

        private Color4 getStatusTextColour()
        {
            if (colourProvider != null)
                return status == BeatmapOnlineStatus.Graveyard ? colourProvider.Background1 : colourProvider.Background3;

            return status == BeatmapOnlineStatus.Graveyard ? colours.GreySeaFoamLight : Color4.Black;
        }

        private Color4 getBackgroundColour() =>
            OsuColour.ForBeatmapSetOnlineStatus(Status) ?? colourProvider?.Light1 ?? colours.GreySeaFoamLighter;

        public LocalisableString TooltipText
        {
            get
            {
                switch (Status)
                {
                    case BeatmapOnlineStatus.LocallyModified:
                        return SongSelectStrings.LocallyModifiedTooltip;
                }

                return string.Empty;
            }
        }
    }
}
