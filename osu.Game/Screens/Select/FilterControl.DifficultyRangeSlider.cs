// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Layout;
using osu.Framework.Localisation;
using osu.Framework.Utils;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Overlays;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Utils;
using osuTK.Graphics;

namespace osu.Game.Screens.Select
{
    public partial class FilterControl
    {
        public partial class DifficultyRangeSlider : ShearedRangeSlider
        {
            private Container borderContainer = null!;

            private readonly LayoutValue drawSizeLayout = new LayoutValue(Invalidation.DrawSize);

            private static readonly (float, Color4)[] spectrum = createSpectrum();

            private static (float, Color4)[] createSpectrum()
            {
                var source = OsuColour.STAR_DIFFICULTY_SPECTRUM;
                var result = new (float, Color4)[source.Length];
                result[0] = (0.0f, source[1].Item2);

                for (int i = 1; i < source.Length; i++)
                    result[i] = source[i];

                return result;
            }

            public DifficultyRangeSlider()
                : base(BeatmapsetsStrings.ShowStatsStars)
            {
                NubWidth = ShearedNub.HEIGHT * 1.16f;
                DefaultStringUpperBound = "∞";

                AddLayout(drawSizeLayout);
            }

            private static Box[] createSpectrumBoxes()
            {
                var boxes = new Box[spectrum.Length - 1];

                for (int i = 0; i < boxes.Length; i++)
                {
                    var first = spectrum[i];
                    var second = spectrum[i + 1];

                    boxes[i] = new Box
                    {
                        RelativePositionAxes = Axes.X,
                        X = first.Item1 / 10f,
                        RelativeSizeAxes = Axes.Both,
                        Width = (second.Item1 - first.Item1) / 10f,
                        Colour = ColourInfo.GradientHorizontal(first.Item2, second.Item2),
                    };
                }

                return boxes;
            }

            [BackgroundDependencyLoader]
            private void load(OverlayColourProvider colourProvider)
            {
                SliderContainer.AddRange(new Drawable[]
                {
                    new Container
                    {
                        Depth = 1,
                        RelativeSizeAxes = Axes.Both,
                        Shear = OsuGame.SHEAR,
                        CornerRadius = 5f,
                        Masking = true,
                        ChildrenEnumerable = createSpectrumBoxes(),
                    },
                    borderContainer = new Container
                    {
                        Depth = -1,
                        RelativePositionAxes = Axes.X,
                        RelativeSizeAxes = Axes.Both,
                        Child = new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            BorderColour = colourProvider.Highlight1,
                            BorderThickness = 2,
                            Masking = true,
                            Shear = OsuGame.SHEAR,
                            CornerRadius = 5f,
                            Child = new Box
                            {
                                Colour = Color4.Transparent,
                                RelativeSizeAxes = Axes.Both,
                            }
                        },
                    }
                });
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                LowerBoundSlider.Current.ValueChanged += _ => updateBorderDisplay(false);
                UpperBoundSlider.Current.ValueChanged += _ => updateBorderDisplay(false);
            }

            protected override void UpdateAfterChildren()
            {
                base.UpdateAfterChildren();

                if (!drawSizeLayout.IsValid)
                {
                    updateBorderDisplay(true);
                    drawSizeLayout.Validate();
                }
            }

            private void updateBorderDisplay(bool instant)
            {
                float borderStart = LowerBoundSlider.NormalizedValue * LowerBoundSlider.UsableWidth / LowerBoundSlider.DrawWidth;
                float borderEnd = UpperBoundSlider.NormalizedValue * UpperBoundSlider.UsableWidth / UpperBoundSlider.DrawWidth;
                borderEnd += UpperBoundSlider.NubWidth / UpperBoundSlider.DrawWidth;

                borderContainer.MoveToX(borderStart, instant ? 0 : 250, Easing.OutQuint);
                borderContainer.ResizeWidthTo(borderEnd - borderStart, instant ? 0 : 250, Easing.OutQuint);
            }

            protected override BoundSliderBar CreateBoundSlider(bool isUpper) => new DifficultyBoundSliderBar(this, isUpper);

            private partial class DifficultyBoundSliderBar : BoundSliderBar
            {
                private readonly bool isUpper;

                protected override bool FocusIndicator => false;

                public override LocalisableString TooltipText
                {
                    get
                    {
                        if (Current.IsDefault && isUpper)
                            return UserInterfaceStrings.NoLimit;

                        return SongSelectStrings.Stars(Current.Value.ToLocalisableString(@"0.##"));
                    }
                }

                public DifficultyBoundSliderBar(ShearedRangeSlider slider, bool isUpper)
                    : base(slider, isUpper)
                {
                    this.isUpper = isUpper;
                }

                [Resolved]
                private OsuColour colours { get; set; } = null!;

                protected override void LoadComplete()
                {
                    base.LoadComplete();

                    if (isUpper)
                    {
                        LeftBox.Colour = OsuColour.Gray(0.4f).Opacity(0.2f);
                        RightBox.Colour = OsuColour.Gray(0.05f).Opacity(0.7f);
                    }
                    else
                    {
                        LeftBox.Colour = OsuColour.Gray(0.05f).Opacity(0.7f);
                        RightBox.Colour = OsuColour.Gray(0.4f).Opacity(0.2f);
                    }
                }

                protected override void UpdateDisplay(double value)
                {
                    Colour4 nubColour = ColourUtils.SampleFromLinearGradient(spectrum, (float)Math.Round(value, 2, MidpointRounding.AwayFromZero));

                    // Handle edge case colors for color harmony
                    if (value >= 7.5 && value < 8.0)
                        nubColour = Interpolation.ValueAt<Colour4>(value, nubColour, colours.Gray4, 7.5, 8.0);
                    else if (value >= 8.0)
                        nubColour = colours.Gray4;

                    Nub.AccentColour = nubColour;
                    Nub.GlowingAccentColour = nubColour.Lighten(0.1f);
                    Nub.ShadowColour = Color4.Black.Opacity(0.2f);
                    NubText.Colour = colours.ForStarDifficultyText(value);
                    // Except for infinity, which should be white
                    if (Current.IsDefault && isUpper)
                        NubText.Colour = OsuColour.ForegroundTextColourFor(nubColour);

                    base.UpdateDisplay(value);
                }
            }
        }
    }
}
