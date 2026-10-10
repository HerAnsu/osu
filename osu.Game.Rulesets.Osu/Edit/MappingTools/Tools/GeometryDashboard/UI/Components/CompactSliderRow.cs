// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Globalization;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Components
{
    /// <summary>
    /// A reusable, compact slider control row with title, live value label, and accent-colored slider bar.
    /// Used across dashboard settings and generator parameters.
    /// Includes a revert-to-default button when the value is modified.
    /// </summary>
    public partial class CompactSliderRow : CompositeDrawable, IHasTooltip
    {
        private readonly Box cardBackground;
        private readonly OsuSpriteText titleText;
        private readonly OsuSpriteText valueText;
        private readonly RevertToDefaultButton<double> revertButton;
        private readonly RoundedSliderBar<double> sliderBar;
        private readonly Colour4 accentColour;
        private readonly Func<double, string>? formatter;
        private readonly BindableDouble current = new BindableDouble();

        public LocalisableString TooltipText { get; set; }

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        private readonly bool isSubItem;

        public CompactSliderRow(
            string caption,
            BindableDouble current,
            Colour4 accent,
            LocalisableString tooltip = default,
            float step = 0.25f,
            Func<double, string>? formatter = null,
            bool isSubItem = false)
        {
            this.current.BindTo(current);
            this.current.Precision = step;
            accentColour = accent;
            this.formatter = formatter;
            this.isSubItem = isSubItem;
            TooltipText = tooltip;

            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;

            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                CornerRadius = 4,
                Masking = true,
                Children =
                [
                    cardBackground = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Colour4.Transparent
                    },
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 3),
                        Padding = new MarginPadding { Horizontal = 8, Vertical = 5 },
                        Children =
                        [
                            new Container
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 16,
                                Children =
                                [
                                    titleText = new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Text = caption,
                                        Font = OsuFont.GetFont(size: 9.5f, weight: FontWeight.SemiBold)
                                    },
                                    new FillFlowContainer
                                    {
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Horizontal,
                                        Spacing = new Vector2(5, 0),
                                        Children =
                                        [
                                            valueText = new OsuSpriteText
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Font = OsuFont.GetFont(size: 10, weight: FontWeight.Bold),
                                                Colour = accentColour
                                            },
                                            revertButton = new RevertToDefaultButton<double>
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Current = this.current,
                                                Size = new Vector2(13)
                                            }
                                        ]
                                    }
                                ]
                            },
                            sliderBar = new RoundedSliderBar<double>
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 12,
                                Current = this.current,
                                KeyboardStep = step,
                                AccentColour = accentColour
                            }
                        ]
                    }
                ]
            };

            this.current.BindValueChanged(val =>
            {
                valueText.Text = this.formatter != null
                    ? this.formatter(val.NewValue)
                    : val.NewValue.ToString("0.00", CultureInfo.InvariantCulture);
            }, true);
        }

        public void UpdateCaption(string newCaption) => titleText.Text = newCaption;

        public void UpdateTexts(string newCaption, LocalisableString newTooltip)
        {
            titleText.Text = newCaption;
            TooltipText = newTooltip;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            cardBackground.Colour = isSubItem
                ? colourProvider.Background5.Opacity(0.35f)
                : colourProvider.Background5.Opacity(0.5f);
            titleText.Colour = colourProvider.Content1;
            sliderBar.AccentColour = accentColour;
            sliderBar.BackgroundColour = colourProvider.Background6;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            current.UnbindAll();
        }
    }
}
