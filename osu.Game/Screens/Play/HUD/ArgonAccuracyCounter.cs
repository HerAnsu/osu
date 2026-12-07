// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Globalization;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Localisation.SkinComponents;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Skinning;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Screens.Play.HUD
{
    public partial class ArgonAccuracyCounter : GameplayAccuracyCounter, ISerialisableDrawable
    {
        private static readonly string[] accuracy_strings = Enumerable.Range(0, 10001).Select(i => ((double)i / 10000).ToString("0.00%", CultureInfo.InvariantCulture)).ToArray();

        protected override double RollingDuration => 250;

        [SettingSource(typeof(SkinnableComponentStrings), nameof(SkinnableComponentStrings.WireframeOpacity), nameof(SkinnableComponentStrings.WireframeOpacityDescription))]
        public BindableFloat WireframeOpacity { get; } = new BindableFloat(0.25f)
        {
            Precision = 0.01f,
            MinValue = 0,
            MaxValue = 1,
        };

        [SettingSource(typeof(SkinnableComponentStrings), nameof(SkinnableComponentStrings.ShowLabel))]
        public Bindable<bool> ShowLabel { get; } = new BindableBool(true);

        public bool UsesFixedAnchor { get; set; }

        protected override LocalisableString FormatCount(double count)
        {
            double floored = count.FloorToDecimalDigits(4);
            int basisPoints = (int)Math.Round(floored * 10000);

            if (basisPoints >= 0 && basisPoints < accuracy_strings.Length)
                return accuracy_strings[basisPoints];

            return count.FormatAccuracy();
        }

        protected override IHasText CreateText() => new ArgonAccuracyTextComponent
        {
            WireframeOpacity = { BindTarget = WireframeOpacity },
            ShowLabel = { BindTarget = ShowLabel },
        };

        internal partial class ArgonAccuracyTextComponent : CompositeDrawable, IHasText
        {
            private static readonly string[] whole_cache = Enumerable.Range(0, 1001).Select(i => i.ToString()).ToArray();
            private static readonly string[] fraction_cache = Enumerable.Range(0, 100).Select(i => $".{i:D2}").ToArray();

            private readonly ArgonCounterTextComponent wholePart;
            private readonly ArgonCounterTextComponent fractionPart;
            private readonly ArgonCounterTextComponent percentText;

            internal ArgonCounterTextComponent WholePart => wholePart;
            internal ArgonCounterTextComponent FractionPart => fractionPart;

            public IBindable<float> WireframeOpacity { get; } = new BindableFloat();

            public Bindable<bool> ShowLabel { get; } = new BindableBool();

            public LocalisableString Text
            {
                get => wholePart.Text;
                set
                {
                    string str = value.ToString();
                    if (string.IsNullOrEmpty(str))
                    {
                        wholePart.Text = string.Empty;
                        fractionPart.Text = string.Empty;
                        return;
                    }

                    ReadOnlySpan<char> span = str.AsSpan().Trim();
                    if (span.EndsWith('%'))
                        span = span[..^1].Trim();

                    int dotIndex = span.IndexOfAny('.', ',');
                    if (dotIndex >= 0)
                    {
                        var wholeSpan = span[..dotIndex];
                        var fracSpan = span[(dotIndex + 1)..];

                        if (uint.TryParse(wholeSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint whole) && whole < whole_cache.Length)
                            wholePart.Text = whole_cache[whole];
                        else
                            wholePart.Text = wholeSpan.ToString();

                        if (fracSpan.Length == 2 && uint.TryParse(fracSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint frac) && frac < fraction_cache.Length)
                            fractionPart.Text = fraction_cache[frac];
                        else if (fracSpan.Length == 1 && uint.TryParse(fracSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint single) && single < 10)
                            fractionPart.Text = fraction_cache[single * 10];
                        else
                            fractionPart.Text = '.' + fracSpan.ToString();
                    }
                    else
                    {
                        if (uint.TryParse(span, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint whole) && whole < whole_cache.Length)
                            wholePart.Text = whole_cache[whole];
                        else
                            wholePart.Text = span.ToString();

                        fractionPart.Text = fraction_cache[0];
                    }
                }
            }

            public ArgonAccuracyTextComponent()
            {
                AutoSizeAxes = Axes.Both;

                InternalChild = new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            AutoSizeAxes = Axes.Both,
                            Child = wholePart = new ArgonCounterTextComponent(Anchor.TopRight, BeatmapsetsStrings.ShowScoreboardHeadersAccuracy.ToUpper())
                            {
                                WireframeOpacity = { BindTarget = WireframeOpacity },
                                WireframeTemplate = @"###",
                                ShowLabel = { BindTarget = ShowLabel },
                            }
                        },
                        fractionPart = new ArgonCounterTextComponent(Anchor.TopLeft)
                        {
                            WireframeOpacity = { BindTarget = WireframeOpacity },
                            WireframeTemplate = @".##",
                            Scale = new Vector2(0.5f),
                        },
                        percentText = new ArgonCounterTextComponent(Anchor.TopLeft)
                        {
                            Text = @"%",
                            WireframeTemplate = @"#",
                            WireframeOpacity = { BindTarget = WireframeOpacity }
                        },
                    }
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                ShowLabel.BindValueChanged(s =>
                {
                    fractionPart.Margin = new MarginPadding { Top = s.NewValue ? 12f * 2f + 4f : 4f }; // +4 to account for the extra spaces above the digits.
                    percentText.Margin = new MarginPadding { Top = s.NewValue ? 12f : 0 };
                }, true);
            }
        }
    }
}
