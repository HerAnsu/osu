// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Components
{
    /// <summary>
    /// Pill-shaped filter button used in the Generators tab toolbar
    /// (All, Active, Basic, Intermediate, Advanced).
    /// </summary>
    public partial class FilterPillButton : OsuClickableContainer
    {
        private readonly Box background;
        private readonly OsuSpriteText text;
        private readonly GeneratorFilterTab tab;
        private readonly Bindable<GeneratorFilterTab> currentTab = new Bindable<GeneratorFilterTab>();
        private readonly Action? onRefresh;

        public override LocalisableString TooltipText { get; set; }

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        public FilterPillButton(
            GeneratorFilterTab tab,
            Bindable<GeneratorFilterTab> currentTab,
            string label,
            LocalisableString tooltip = default,
            Action? onRefresh = null)
            : base(HoverSampleSet.ButtonSidebar)
        {
            this.tab = tab;
            this.currentTab.BindTo(currentTab);
            this.onRefresh = onRefresh;
            TooltipText = tooltip;

            RelativeSizeAxes = Axes.Both;
            CornerRadius = 4;
            Masking = true;

            Children =
            [
                background = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    AlwaysPresent = true
                },
                text = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Text = label,
                    Font = OsuFont.GetFont(size: 9.5f, weight: FontWeight.SemiBold)
                }
            ];

            Action = () =>
            {
                if (currentTab.Value == tab)
                    onRefresh?.Invoke();
                else
                    currentTab.Value = tab;
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            currentTab.BindValueChanged(_ => updateState(), true);
        }

        public void UpdateText(string newLabel) => text.Text = newLabel;

        protected override bool OnHover(HoverEvent e)
        {
            updateState();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            updateState();
            base.OnHoverLost(e);
        }

        private void updateState()
        {
            if (!IsLoaded) return;

            bool isActive = currentTab.Value == tab;

            if (isActive)
            {
                background.FadeColour(colourProvider.Highlight1, 120);
                text.FadeColour(colourProvider.Background5, 120);
            }
            else
            {
                background.FadeColour(colourProvider.Background4.Opacity(IsHovered ? 0.7f : 0.35f), 120);
                text.FadeColour(IsHovered ? colourProvider.Content1 : colourProvider.Light3, 120);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            currentTab.UnbindAll();
        }
    }
}
