// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Globalization;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Overlay;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Components;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Sections
{
    /// <summary>
    /// Settings tab view for the Geometry Dashboard Popover.
    /// Provides controls for modes, selection filters, snapping/precision, visual preferences, and hotkey guidance.
    /// </summary>
    public partial class SettingsTabSection : CompositeDrawable
    {
        private readonly GeometryDashboardOverlay overlay;
        private static readonly Colour4 point_colour = Colour4.FromHex("38bdf8");
        private static readonly Colour4 line_colour = Colour4.FromHex("34d399");
        private static readonly Colour4 circle_colour = Colour4.FromHex("fbbf24");
        private static readonly Colour4 layer2_colour = Colour4.FromHex("c084fc");
        private static readonly Colour4 frozen_colour = Colour4.FromHex("f59e0b");

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        private Container contentHolder = null!;

        private Container stickySelectionContainer = null!;
        private Box stickySelectionBg = null!;
        private SpriteIcon stickySelectionIcon = null!;
        private OsuSpriteText stickySelectionText = null!;
        private RoundedButton pinCardButton = null!;
        private RoundedButton freezeCardButton = null!;
        private RoundedButton clearStickyCardButton = null!;

        private readonly IBindable<int> stickySelectionCount = new BindableInt();
        private readonly IBindable<bool> isGeometryFrozen = new BindableBool();
        private readonly IBindable<int> lockedObjectsCount = new BindableInt();
        private readonly IBindable<bool> isSelectionPinned = new BindableBool();
        private readonly IBindable<int> pinnedSelectionCount = new BindableInt();

        private readonly IBindable<double> pointSizeMultiplier = new BindableDouble();
        private readonly IBindable<double> pointOpacity = new BindableDouble();
        private readonly IBindable<double> lineThicknessMultiplier = new BindableDouble();
        private readonly IBindable<double> lineOpacity = new BindableDouble();
        private readonly IBindable<double> circleThicknessMultiplier = new BindableDouble();
        private readonly IBindable<double> circleOpacity = new BindableDouble();

        private CollapsibleSection? pointSection;
        private CollapsibleSection? lineSection;
        private CollapsibleSection? circleSection;

        public SettingsTabSection(GeometryDashboardOverlay overlay)
        {
            this.overlay = overlay;

            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChild = contentHolder = new Container
            {
                RelativeSizeAxes = Axes.Both
            };

            stickySelectionCount.BindTo(overlay.StickySelectionCount);
            stickySelectionCount.BindValueChanged(_ => updateSelectionCard());

            isGeometryFrozen.BindTo(overlay.IsGeometryFrozen);
            isGeometryFrozen.BindValueChanged(_ => updateSelectionCard());

            lockedObjectsCount.BindTo(overlay.LockedObjectsCount);
            lockedObjectsCount.BindValueChanged(_ => updateSelectionCard());

            isSelectionPinned.BindTo(overlay.IsSelectionPinned);
            isSelectionPinned.BindValueChanged(_ => updateSelectionCard());

            pinnedSelectionCount.BindTo(overlay.PinnedSelectionCount);
            pinnedSelectionCount.BindValueChanged(_ => updateSelectionCard());

            pointSizeMultiplier.BindTo(overlay.PointSizeMultiplier);
            pointSizeMultiplier.BindValueChanged(_ => pointSection?.UpdateSummary());

            pointOpacity.BindTo(overlay.PointOpacity);
            pointOpacity.BindValueChanged(_ => pointSection?.UpdateSummary());

            lineThicknessMultiplier.BindTo(overlay.LineThicknessMultiplier);
            lineThicknessMultiplier.BindValueChanged(_ => lineSection?.UpdateSummary());

            lineOpacity.BindTo(overlay.LineOpacity);
            lineOpacity.BindValueChanged(_ => lineSection?.UpdateSummary());

            circleThicknessMultiplier.BindTo(overlay.CircleThicknessMultiplier);
            circleThicknessMultiplier.BindValueChanged(_ => circleSection?.UpdateSummary());

            circleOpacity.BindTo(overlay.CircleOpacity);
            circleOpacity.BindValueChanged(_ => circleSection?.UpdateSummary());

            buildContent();
        }

        public void RefreshLanguage() => buildContent();

        private void buildContent()
        {
            contentHolder.Child = new OsuScrollContainer
            {
                RelativeSizeAxes = Axes.Both,
                ScrollbarVisible = true,
                Child = new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 6),
                    Padding = new MarginPadding { Right = 4 },
                    Children =
                    [
                        createSectionHeader(GeometryDashboardStrings.SectionModes, FontAwesome.Solid.ToggleOn),
                        new FormCheckBox
                        {
                            Caption = GeometryDashboardStrings.GeometryOverlayCaption,
                            HintText = GeometryDashboardStrings.GeometryOverlayHint,
                            Current = overlay.IsEnabled
                        },
                        new FormCheckBox
                        {
                            Caption = GeometryDashboardStrings.CursorSnappingCaption,
                            HintText = GeometryDashboardStrings.CursorSnappingHint,
                            Current = overlay.SnappingActive
                        },
                        new FormCheckBox
                        {
                            Caption = GeometryDashboardStrings.SmartRetentionCaption,
                            HintText = GeometryDashboardStrings.SmartRetentionHint,
                            Current = overlay.SmartRetentionEnabled
                        },

                        createSectionHeader(GeometryDashboardStrings.SectionGridSelection, FontAwesome.Solid.LayerGroup),
                        new FormEnumDropdown<SelectedHitObjectMode>
                        {
                            Caption = GeometryDashboardStrings.HitObjectFilterCaption,
                            HintText = GeometryDashboardStrings.HitObjectFilterHint,
                            Current = overlay.SelectionMode
                        },
                        new FormSliderBar<int>
                        {
                            Caption = GeometryDashboardStrings.RecentNotesCountCaption,
                            HintText = GeometryDashboardStrings.RecentNotesCountHint,
                            Current = overlay.RecentNotesCount
                        },
                        new FormSliderBar<double>
                        {
                            Caption = GeometryDashboardStrings.GeometryLifespanCaption,
                            HintText = GeometryDashboardStrings.GeometryLifespanHint,
                            Current = overlay.GeometryLifespanMs
                        },
                        stickySelectionContainer = createStickySelectionCard(),
                        new FormSliderBar<int>
                        {
                            Caption = GeometryDashboardStrings.ConstructionDepthCaption,
                            HintText = GeometryDashboardStrings.ConstructionDepthHint,
                            Current = overlay.InceptionLevel
                        },

                        createSectionHeader(GeometryDashboardStrings.SectionPrecision, FontAwesome.Solid.RulerCombined),
                        new FormSliderBar<double>
                        {
                            Caption = GeometryDashboardStrings.SnapRadiusCaption,
                            HintText = GeometryDashboardStrings.SnapRadiusHint,
                            Current = overlay.SnapProvider.SnapDistance
                        },
                        new FormSliderBar<double>
                        {
                            Caption = GeometryDashboardStrings.MergeToleranceCaption,
                            HintText = GeometryDashboardStrings.MergeToleranceHint,
                            Current = overlay.AcceptableDifference
                        },

                        createSectionHeader(GeometryDashboardStrings.SectionVisualPreferences, FontAwesome.Solid.PaintBrush),
                        pointSection = createVisualPreferenceSection(
                            GeometryDashboardStrings.VirtualPointPreferences,
                            FontAwesome.Solid.DotCircle,
                            point_colour,
                            GeometryDashboardStrings.PointSizeCaption,
                            overlay.PointSizeMultiplier,
                            GeometryDashboardStrings.PointSizeHint,
                            GeometryDashboardStrings.PointOpacityCaption,
                            overlay.PointOpacity,
                            GeometryDashboardStrings.PointOpacityHint
                        ),
                        lineSection = createVisualPreferenceSection(
                            GeometryDashboardStrings.VirtualLinePreferences,
                            FontAwesome.Solid.ArrowsAltH,
                            line_colour,
                            GeometryDashboardStrings.LineThicknessCaption,
                            overlay.LineThicknessMultiplier,
                            GeometryDashboardStrings.LineThicknessHint,
                            GeometryDashboardStrings.LineOpacityCaption,
                            overlay.LineOpacity,
                            GeometryDashboardStrings.LineOpacityHint
                        ),
                        circleSection = createVisualPreferenceSection(
                            GeometryDashboardStrings.VirtualCirclePreferences,
                            FontAwesome.Solid.CircleNotch,
                            circle_colour,
                            GeometryDashboardStrings.CircleThicknessCaption,
                            overlay.CircleThicknessMultiplier,
                            GeometryDashboardStrings.CircleThicknessHint,
                            GeometryDashboardStrings.CircleOpacityCaption,
                            overlay.CircleOpacity,
                            GeometryDashboardStrings.CircleOpacityHint
                        ),
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            CornerRadius = 6,
                            Masking = true,
                            Children =
                            [
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = colourProvider.Background5.Opacity(0.35f)
                                },
                                new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Padding = new MarginPadding(6),
                                    Spacing = new Vector2(0, 5),
                                    Children =
                                    [
                                        new CompactToggleRow(
                                            GeometryDashboardStrings.ColorByLayerCaption,
                                            FontAwesome.Solid.Palette,
                                            overlay.ColorByLayer,
                                            GeometryDashboardStrings.ColorByLayerHint
                                        ),
                                        new GridContainer
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Height = 22,
                                            RowDimensions = [new Dimension(GridSizeMode.Absolute, 22)],
                                            ColumnDimensions =
                                            [
                                                new Dimension(GridSizeMode.Distributed),
                                                new Dimension(GridSizeMode.Absolute, 4),
                                                new Dimension(GridSizeMode.Distributed),
                                                new Dimension(GridSizeMode.Absolute, 4),
                                                new Dimension(GridSizeMode.Distributed)
                                            ],
                                            Content = new[]
                                            {
                                                new Drawable[]
                                                {
                                                    createLayerBadge(GeometryDashboardStrings.Layer0Label, point_colour),
                                                    new Container(),
                                                    createLayerBadge(GeometryDashboardStrings.Layer1Label, circle_colour),
                                                    new Container(),
                                                    createLayerBadge(GeometryDashboardStrings.Layer2PlusLabel, layer2_colour)
                                                }
                                            }
                                        },
                                        new FillFlowContainer
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Direction = FillDirection.Horizontal,
                                            Spacing = new Vector2(5, 0),
                                            Padding = new MarginPadding { Horizontal = 4, Top = 1 },
                                            Children =
                                            [
                                                new SpriteIcon
                                                {
                                                    Anchor = Anchor.CentreLeft,
                                                    Origin = Anchor.CentreLeft,
                                                    Icon = FontAwesome.Solid.InfoCircle,
                                                    Size = new Vector2(9),
                                                    Colour = colourProvider.Light3
                                                },
                                                new TruncatingSpriteText
                                                {
                                                    Anchor = Anchor.CentreLeft,
                                                    Origin = Anchor.CentreLeft,
                                                    Text = GeometryDashboardStrings.ColorByLayerLegendNote,
                                                    Font = OsuFont.GetFont(size: 8.5f),
                                                    Colour = colourProvider.Light3,
                                                    RelativeSizeAxes = Axes.X,
                                                    Padding = new MarginPadding { Right = 14 },
                                                    ShowTooltip = true
                                                }
                                            ]
                                        }
                                    ]
                                }
                            ]
                        },

                        createSectionHeader(GeometryDashboardStrings.SectionHotkeys, FontAwesome.Solid.Keyboard),
                        createTipCard()
                    ]
                }
            };

            updateSelectionCard();
        }

        private Drawable createSectionHeader(string title, IconUsage icon) => new Container
        {
            RelativeSizeAxes = Axes.X,
            Height = 22,
            Margin = new MarginPadding { Top = 4, Bottom = 1 },
            Children =
            [
                new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(6, 0),
                    Children =
                    [
                        new SpriteIcon
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Icon = icon,
                            Size = new Vector2(11),
                            Colour = colourProvider.Highlight1
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Text = title.ToUpperInvariant(),
                            Font = OsuFont.GetFont(size: 11, weight: FontWeight.Bold),
                            Colour = colourProvider.Highlight1
                        }
                    ]
                }
            ]
        };

        private Drawable createLayerBadge(string label, Colour4 color) => new Container
        {
            RelativeSizeAxes = Axes.Both,
            CornerRadius = 3,
            Masking = true,
            Children =
            [
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = color.Opacity(0.18f)
                },
                new FillFlowContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(4, 0),
                    Children =
                    [
                        new CircularContainer
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Size = new Vector2(5),
                            Masking = true,
                            Child = new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = color
                            }
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Text = label,
                            Font = OsuFont.GetFont(size: 8.5f, weight: FontWeight.SemiBold),
                            Colour = color
                        }
                    ]
                }
            ]
        };

        private Container createStickySelectionCard() => new Container
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Margin = new MarginPadding { Top = 2, Bottom = 4 },
            CornerRadius = 6,
            Masking = true,
            Alpha = 0,
            BypassAutoSizeAxes = Axes.Both,
            Children =
            [
                stickySelectionBg = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = colourProvider.Background4
                },
                new Container
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Padding = new MarginPadding(8),
                    Children =
                    [
                        new FillFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Direction = FillDirection.Vertical,
                            Spacing = new Vector2(0, 6),
                            Children =
                            [
                                new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 20,
                                    Children =
                                    [
                                        stickySelectionIcon = new SpriteIcon
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                            Icon = FontAwesome.Solid.Thumbtack,
                                            Size = new Vector2(13),
                                            Colour = point_colour
                                        },
                                        stickySelectionText = new OsuSpriteText
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                            Margin = new MarginPadding { Left = 22 },
                                            Font = OsuFont.GetFont(size: 11, weight: FontWeight.SemiBold),
                                            Colour = colourProvider.Light1,
                                            Text = string.Empty
                                        }
                                    ]
                                },
                                new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 24,
                                    Direction = FillDirection.Horizontal,
                                    Spacing = new Vector2(6, 0),
                                    Children =
                                    [
                                        pinCardButton = new RoundedButton
                                        {
                                            Width = 120,
                                            Height = 24,
                                            Text = GeometryDashboardStrings.PinSelectionButton,
                                            Action = () => overlay.TogglePinSelection()
                                        },
                                        freezeCardButton = new RoundedButton
                                        {
                                            Width = 140,
                                            Height = 24,
                                            Text = GeometryDashboardStrings.FreezeGeometryButton,
                                            Action = () => overlay.ToggleFreezeGeometry()
                                        },
                                        clearStickyCardButton = new RoundedButton
                                        {
                                            Width = 90,
                                            Height = 24,
                                            Text = GeometryDashboardStrings.ClearStickySelection,
                                            Action = () =>
                                            {
                                                if (overlay.IsGeometryFrozen.Value)
                                                    overlay.ClearFrozenGeometry();
                                                if (overlay.IsSelectionPinned.Value)
                                                    overlay.UnpinSelection();
                                                overlay.ClearStickySelection();
                                            }
                                        }
                                    ]
                                }
                            ]
                        }
                    ]
                }
            ]
        };

        private CollapsibleSection createVisualPreferenceSection(
            string title,
            IconUsage icon,
            Colour4 color,
            string sizeCaption,
            BindableDouble sizeBindable,
            string sizeHint,
            string opacityCaption,
            BindableDouble opacityBindable,
            string opacityHint)
        {
            return new CollapsibleSection(
                title,
                icon,
                new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 4),
                    Children =
                    [
                        new CompactSliderRow(
                            sizeCaption,
                            sizeBindable,
                            color,
                            sizeHint,
                            step: 0.1f,
                            formatter: val => $"{val.ToString("0.0", CultureInfo.InvariantCulture)}x"
                        ),
                        new CompactSliderRow(
                            opacityCaption,
                            opacityBindable,
                            color,
                            opacityHint,
                            step: 0.05f,
                            formatter: val => $"{(int)System.Math.Round(val * 100)}%"
                        )
                    ]
                },
                colourProvider,
                color,
                summaryProvider: () => $"{sizeBindable.Value.ToString("0.0", CultureInfo.InvariantCulture)}x • {(int)System.Math.Round(opacityBindable.Value * 100)}%"
            );
        }

        private void updateSelectionCard()
        {
            if (stickySelectionContainer is null || stickySelectionText is null) return;

            bool isFrozen = isGeometryFrozen.Value;
            bool isPinned = isSelectionPinned.Value;
            int stickyCount = stickySelectionCount.Value;

            if (!isFrozen && !isPinned && stickyCount <= 0)
            {
                stickySelectionContainer.FadeOut(200);
                stickySelectionContainer.BypassAutoSizeAxes = Axes.Both;
                return;
            }

            stickySelectionContainer.FadeIn(200);
            stickySelectionContainer.BypassAutoSizeAxes = Axes.None;

            if (isFrozen)
            {
                stickySelectionBg.Colour = frozen_colour.Opacity(0.22f);
                stickySelectionIcon.Icon = FontAwesome.Solid.Lock;
                stickySelectionIcon.Colour = frozen_colour;
                stickySelectionText.Text = GeometryDashboardStrings.FrozenObjectsCount(lockedObjectsCount.Value);
                freezeCardButton.Text = GeometryDashboardStrings.UnfreezeGeometryButton;
                pinCardButton.Text = isPinned ? GeometryDashboardStrings.UnpinSelectionButton : GeometryDashboardStrings.PinSelectionButton;
            }
            else if (isPinned)
            {
                stickySelectionBg.Colour = point_colour.Opacity(0.22f);
                stickySelectionIcon.Icon = FontAwesome.Solid.Thumbtack;
                stickySelectionIcon.Colour = point_colour;
                stickySelectionText.Text = GeometryDashboardStrings.SelectionPinnedStatus(pinnedSelectionCount.Value);
                freezeCardButton.Text = GeometryDashboardStrings.FreezeGeometryButton;
                pinCardButton.Text = GeometryDashboardStrings.UnpinSelectionButton;
            }
            else
            {
                stickySelectionBg.Colour = colourProvider.Background4;
                stickySelectionIcon.Icon = FontAwesome.Solid.Thumbtack;
                stickySelectionIcon.Colour = point_colour;
                stickySelectionText.Text = GeometryDashboardStrings.StickySelectionMemory(stickyCount);
                freezeCardButton.Text = GeometryDashboardStrings.FreezeGeometryButton;
                pinCardButton.Text = GeometryDashboardStrings.PinSelectionButton;
            }
        }

        private Drawable createTipCard() => new Container
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Margin = new MarginPadding { Top = 4, Bottom = 6 },
            CornerRadius = 6,
            Masking = true,
            Children =
            [
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = colourProvider.Background4
                },
                new Container
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Padding = new MarginPadding(10),
                    Children =
                    [
                        new SpriteIcon
                        {
                            Anchor = Anchor.TopLeft,
                            Origin = Anchor.TopLeft,
                            Icon = FontAwesome.Solid.Lightbulb,
                            Size = new Vector2(13),
                            Colour = circle_colour,
                            Margin = new MarginPadding { Top = 1 }
                        },
                        new OsuTextFlowContainer(t =>
                        {
                            t.Font = OsuFont.GetFont(size: 10);
                            t.Colour = colourProvider.Light2;
                        })
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Padding = new MarginPadding { Left = 22 },
                            Text = GeometryDashboardStrings.TipCardBody
                        }
                    ]
                }
            ]
        };

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            stickySelectionCount.UnbindAll();
            isGeometryFrozen.UnbindAll();
            lockedObjectsCount.UnbindAll();
            isSelectionPinned.UnbindAll();
            pinnedSelectionCount.UnbindAll();

            pointSizeMultiplier.UnbindAll();
            pointOpacity.UnbindAll();
            lineThicknessMultiplier.UnbindAll();
            lineOpacity.UnbindAll();
            circleThicknessMultiplier.UnbindAll();
            circleOpacity.UnbindAll();
        }
    }
}
