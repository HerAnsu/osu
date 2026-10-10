// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Overlays;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Overlay;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Components;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Sections
{
    /// <summary>
    /// Top header bar for the Geometry Dashboard Popover.
    /// Hosts the title, quick action buttons (freeze, pin, language, close), and live geometry entity stats.
    /// </summary>
    public partial class HeaderSection : CompositeDrawable
    {
        private readonly GeometryDashboardOverlay overlay;
        private static readonly Colour4 point_stat_colour = Colour4.FromHex("38bdf8");
        private static readonly Colour4 line_stat_colour = Colour4.FromHex("34d399");
        private static readonly Colour4 circle_stat_colour = Colour4.FromHex("fbbf24");
        private static readonly Colour4 frozen_colour = Colour4.FromHex("f59e0b");
        private static readonly Colour4 pinned_colour = Colour4.FromHex("38bdf8");

        private readonly Action onClose;
        private readonly Action onLanguageChanged;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        private OsuSpriteText titleText = null!;
        private IconButton freezeHeaderButton = null!;
        private IconButton pinHeaderButton = null!;
        private LanguageToggleButton languageButton = null!;
        private IconButton closeButton = null!;

        private OsuSpriteText pointStatText = null!;
        private OsuSpriteText lineStatText = null!;
        private OsuSpriteText circleStatText = null!;

        private readonly IBindable<bool> isGeometryFrozen = new BindableBool();
        private readonly IBindable<bool> isSelectionPinned = new BindableBool();
        private readonly IBindable<int> pointCount = new BindableInt();
        private readonly IBindable<int> lineCount = new BindableInt();
        private readonly IBindable<int> circleCount = new BindableInt();

        public HeaderSection(GeometryDashboardOverlay overlay, Action onClose, Action onLanguageChanged)
        {
            this.overlay = overlay;
            this.onClose = onClose;
            this.onLanguageChanged = onLanguageChanged;

            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
            Padding = new MarginPadding { Horizontal = 12, Top = 10, Bottom = 4 };
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChild = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 6),
                Children =
                [
                    // 1. Title bar
                    new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 22,
                        Children =
                        [
                            new FillFlowContainer
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(8, 0),
                                Children =
                                [
                                    new SpriteIcon
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Icon = FontAwesome.Solid.DraftingCompass,
                                        Size = new Vector2(16),
                                        Colour = colourProvider.Highlight1
                                    },
                                    titleText = new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Text = GeometryDashboardStrings.DashboardTitle,
                                        Font = OsuFont.GetFont(size: 15, weight: FontWeight.Bold),
                                        Colour = colourProvider.Content1
                                    }
                                ]
                            },
                            new FillFlowContainer
                            {
                                Anchor = Anchor.CentreRight,
                                Origin = Anchor.CentreRight,
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(6, 0),
                                Children =
                                [
                                    freezeHeaderButton = new IconButton
                                    {
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        Icon = FontAwesome.Solid.LockOpen,
                                        Size = new Vector2(22),
                                        IconScale = new Vector2(0.6f),
                                        Action = () => overlay.ToggleFreezeGeometry(),
                                        TooltipText = GeometryDashboardStrings.FreezeGeometryTooltip
                                    },
                                    pinHeaderButton = new IconButton
                                    {
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        Icon = FontAwesome.Solid.Thumbtack,
                                        Size = new Vector2(22),
                                        IconScale = new Vector2(0.6f),
                                        Action = () => overlay.TogglePinSelection(),
                                        TooltipText = GeometryDashboardStrings.PinSelectionTooltip
                                    },
                                    languageButton = new LanguageToggleButton
                                    {
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        Action = () =>
                                        {
                                            var newLang = GeometryDashboardStrings.IsRussian ? Language.en : Language.ru;
                                            GeometryDashboardStrings.ActiveLanguage.Value = newLang;
                                            overlay.PresetManager.SaveLanguage(newLang);
                                            overlay.RequestSaveState();
                                            RefreshLanguage();
                                            onLanguageChanged?.Invoke();
                                        }
                                    },
                                    closeButton = new IconButton
                                    {
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        Icon = FontAwesome.Solid.Times,
                                        Size = new Vector2(22),
                                        IconScale = new Vector2(0.6f),
                                        Action = onClose,
                                        TooltipText = GeometryDashboardStrings.CloseTooltip
                                    }
                                ]
                            }
                        ]
                    },
                    // 2. Stats bar
                    new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 26,
                        CornerRadius = 5,
                        Masking = true,
                        Children =
                        [
                            new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = colourProvider.Background5
                            },
                            new GridContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                ColumnDimensions =
                                [
                                    new Dimension(GridSizeMode.Distributed),
                                    new Dimension(GridSizeMode.Distributed),
                                    new Dimension(GridSizeMode.Distributed)
                                ],
                                Content = new[]
                                {
                                    new Drawable[]
                                    {
                                        createStatCell(FontAwesome.Solid.DotCircle, point_stat_colour, out pointStatText),
                                        createStatCell(FontAwesome.Solid.ArrowsAltH, line_stat_colour, out lineStatText, 11),
                                        createStatCell(FontAwesome.Regular.Circle, circle_stat_colour, out circleStatText)
                                    }
                                }
                            }
                        ]
                    }
                ]
            };

            isGeometryFrozen.BindTo(overlay.IsGeometryFrozen);
            isGeometryFrozen.BindValueChanged(_ => updateHeaderButtons(), true);

            isSelectionPinned.BindTo(overlay.IsSelectionPinned);
            isSelectionPinned.BindValueChanged(_ => updateHeaderButtons(), true);

            pointCount.BindTo(overlay.PointCount);
            pointCount.BindValueChanged(_ => updateStats(), true);

            lineCount.BindTo(overlay.LineCount);
            lineCount.BindValueChanged(_ => updateStats(), true);

            circleCount.BindTo(overlay.CircleCount);
            circleCount.BindValueChanged(_ => updateStats(), true);
        }

        private void updateHeaderButtons()
        {
            if (freezeHeaderButton is not null)
            {
                bool isFrozen = isGeometryFrozen.Value;
                freezeHeaderButton.Icon = isFrozen ? FontAwesome.Solid.Lock : FontAwesome.Solid.LockOpen;
                freezeHeaderButton.IconColour = isFrozen ? frozen_colour : colourProvider.Light3;
                freezeHeaderButton.TooltipText = isFrozen ? GeometryDashboardStrings.UnfreezeGeometryTooltip : GeometryDashboardStrings.FreezeGeometryTooltip;
            }

            if (pinHeaderButton is not null)
            {
                bool isPinned = isSelectionPinned.Value;
                pinHeaderButton.IconColour = isPinned ? pinned_colour : colourProvider.Light3;
                pinHeaderButton.TooltipText = isPinned ? GeometryDashboardStrings.UnpinSelectionButton : GeometryDashboardStrings.PinSelectionTooltip;
            }
        }

        private void updateStats()
        {
            if (pointStatText is not null)
                pointStatText.Text = GeometryDashboardStrings.StatPoints(pointCount.Value);
            if (lineStatText is not null)
                lineStatText.Text = GeometryDashboardStrings.StatLines(lineCount.Value);
            if (circleStatText is not null)
                circleStatText.Text = GeometryDashboardStrings.StatCircles(circleCount.Value);
        }

        private static Drawable createStatCell(IconUsage icon, Colour4 colour, out OsuSpriteText statText, float iconSize = 10)
        {
            OsuSpriteText text;

            var cell = new FillFlowContainer
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(5, 0),
                Children =
                [
                    new SpriteIcon
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Icon = icon,
                        Size = new Vector2(iconSize),
                        Colour = colour
                    },
                    text = new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Font = OsuFont.GetFont(size: 11, weight: FontWeight.SemiBold),
                        Colour = colour
                    }
                ]
            };

            statText = text;
            return cell;
        }

        public void RefreshLanguage()
        {
            if (titleText is not null)
                titleText.Text = GeometryDashboardStrings.DashboardTitle;
            languageButton?.UpdateDisplay();
            if (closeButton is not null)
                closeButton.TooltipText = GeometryDashboardStrings.CloseTooltip;

            updateHeaderButtons();
            updateStats();
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            isGeometryFrozen.UnbindAll();
            isSelectionPinned.UnbindAll();
            pointCount.UnbindAll();
            lineCount.UnbindAll();
            circleCount.UnbindAll();
        }
    }
}
