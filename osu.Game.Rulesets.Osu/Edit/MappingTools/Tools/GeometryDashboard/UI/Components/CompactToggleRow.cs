// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Components
{
    /// <summary>
    /// A compact, single-row interactive toggle control with an icon, label, and switch button.
    /// Clicking anywhere on the row toggles the associated <see cref="BindableBool"/>.
    /// </summary>
    public partial class CompactToggleRow : OsuClickableContainer
    {
        private static readonly Colour4 icon_default_colour = Colour4.FromHex("94a3b8");

        private readonly Box background;
        private readonly SpriteIcon icon;
        private readonly TruncatingSpriteText labelText;
        private readonly NonInteractiveSwitchButton switchButton;
        private readonly BindableBool current = new BindableBool();

        public override LocalisableString TooltipText { get; set; }

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        public CompactToggleRow(string label, IconUsage iconUsage, BindableBool bindTarget, LocalisableString tooltip = default, float height = 26)
            : base(HoverSampleSet.Default)
        {
            current.BindTo(bindTarget);
            TooltipText = tooltip;

            RelativeSizeAxes = Axes.X;
            Height = height;
            CornerRadius = 4;
            Masking = true;

            Children =
            [
                background = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    AlwaysPresent = true
                },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Left = 6, Right = 40 },
                    Children =
                    [
                        icon = new SpriteIcon
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Icon = iconUsage,
                            Size = new Vector2(10),
                            Colour = icon_default_colour
                        },
                        labelText = new TruncatingSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Text = label,
                            Font = OsuFont.GetFont(size: 9.5f, weight: FontWeight.SemiBold),
                            RelativeSizeAxes = Axes.X,
                            Padding = new MarginPadding { Left = 15 },
                            ShowTooltip = false
                        }
                    ]
                },
                switchButton = new NonInteractiveSwitchButton
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    Margin = new MarginPadding { Right = 4 },
                    Scale = new Vector2(0.58f),
                    Current = { BindTarget = current }
                }
            ];

            Action = () =>
            {
                if (!current.Disabled)
                {
                    current.Value = !current.Value;
                    switchButton.PlaySample(current.Value);
                }
            };
        }

        public void UpdateLabel(string newLabel) => labelText.Text = newLabel;

        public void UpdateTexts(string newLabel, LocalisableString newTooltip)
        {
            labelText.Text = newLabel;
            TooltipText = newTooltip;
        }

        protected override HoverSounds CreateHoverSounds(HoverSampleSet sampleSet) =>
            new HoverSounds(sampleSet) { Enabled = { BindTarget = Enabled } };

        protected override void LoadComplete()
        {
            base.LoadComplete();
            current.BindValueChanged(_ => updateVisualState(), true);
        }

        protected override bool OnHover(HoverEvent e)
        {
            updateVisualState();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            base.OnHoverLost(e);
            updateVisualState();
        }

        private void updateVisualState()
        {
            if (!IsLoaded) return;

            bool isActive = current.Value;

            if (isActive)
            {
                background.FadeColour(colourProvider.Highlight1.Opacity(IsHovered ? 0.25f : 0.14f), 120);
                labelText.FadeColour(colourProvider.Content1, 120);
                icon.FadeColour(colourProvider.Highlight1, 120);
            }
            else
            {
                background.FadeColour(colourProvider.Background5.Opacity(IsHovered ? 0.5f : 0.25f), 120);
                labelText.FadeColour(IsHovered ? colourProvider.Content1 : colourProvider.Light2, 120);
                icon.FadeColour(IsHovered ? colourProvider.Light2 : colourProvider.Light4, 120);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            current.UnbindAll();
        }

        private partial class NonInteractiveSwitchButton : SwitchButton
        {
            public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => false;
            protected override bool Handle(UIEvent e) => false;
        }
    }
}
