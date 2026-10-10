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
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Components
{
    /// <summary>
    /// A dashboard row representing a generator, with an on/off toggle nub,
    /// info tooltips, and an expandable drawer for fine-grained generator settings.
    /// </summary>
    public partial class GeneratorRow : CompositeDrawable, IHasTooltip
    {
        public readonly RelevantObjectsGenerator Generator;
        public string Title { get; private set; }
        public string Description { get; private set; }
        public readonly GeneratorType Type;

        private static readonly Colour4 drawer_background_colour = Colour4.FromHex("18181b");
        private static readonly Colour4 sources_title_colour = Colour4.FromHex("94a3b8");

        private readonly Colour4 categoryColor;
        private readonly Action<GeneratorRow>? onExpandRequested;
        private readonly Action<GeneratorRow>? onCollapseRequested;

        private readonly Box background;
        private readonly TruncatingSpriteText titleText;
        private readonly TruncatingSpriteText descText;
        private readonly Nub nub;
        private readonly IconButton settingsButton;
        private readonly Container settingsDrawer;
        private GeneratorResetButton? resetGeneratorButton;

        private AdvancedSettingsToggleRow? advancedToggle;
        private CompactToggleRow? seqToggle;
        private CompactToggleRow? deepToggle;
        private CompactToggleRow? inheritableToggle;
        private CompactSliderRow? relevancySlider;
        private CompactSliderRow? angleSlider;
        private CompactSliderRow? scalarSlider;
        private CompactSliderRow? radiusSlider;
        private CompactSliderRow? densitySlider;
        private FilterToggleChip? selectedChip;
        private FilterToggleChip? lockedChip;
        private OsuSpriteText? sourcesTitleText;
        private FilterToggleChip? thisGenChip;
        private FilterToggleChip? otherGenChip;

        private readonly IBindable<bool> isActive = new BindableBool();
        private bool isExpanded;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        public LocalisableString TooltipText { get; private set; }

        public GeneratorRow(
            RelevantObjectsGenerator gen,
            string title,
            string description,
            IconUsage icon,
            Colour4 color,
            Action<GeneratorRow>? onExpand = null,
            Action<GeneratorRow>? onCollapse = null)
        {
            Generator = gen;
            Title = title;
            Description = description;
            Type = gen.GeneratorType;
            categoryColor = color;
            onExpandRequested = onExpand;
            onCollapseRequested = onCollapse;
            TooltipText = $"{title}\n{description}";

            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;

            FillFlowContainer drawerFlow;

            InternalChild = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 2),
                Children =
                [
                    new TopRowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        Height = 36,
                        CornerRadius = 5,
                        Masking = true,
                        Action = () => gen.Settings.IsActive.Value = !gen.Settings.IsActive.Value,
                        OnRightClick = toggleSettings,
                        OnHoverStateChanged = updateVisualState,
                        Children =
                        [
                            background = new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Alpha = 0
                            },
                            // Left Icon Pill
                            new Container
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Size = new Vector2(26, 26),
                                Margin = new MarginPadding { Left = 5 },
                                CornerRadius = 5,
                                Masking = true,
                                Children =
                                [
                                    new Box
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Colour = color.Opacity(0.18f)
                                    },
                                    new SpriteIcon
                                    {
                                        Anchor = Anchor.Centre,
                                        Origin = Anchor.Centre,
                                        Icon = icon,
                                        Size = new Vector2(13),
                                        Colour = color
                                    }
                                ]
                            },
                            // Middle Title + Description
                            new FillFlowContainer
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 1),
                                Padding = new MarginPadding { Left = 38, Right = 76 },
                                Children =
                                [
                                    titleText = new TruncatingSpriteText
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        ShowTooltip = false,
                                        Font = OsuFont.GetFont(size: 11, weight: FontWeight.SemiBold),
                                        Text = title
                                    },
                                    descText = new TruncatingSpriteText
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        ShowTooltip = false,
                                        Font = OsuFont.GetFont(size: 9),
                                        Text = description
                                    }
                                ]
                            },
                            // Right Controls (Settings Gear/Sliders button + Nub toggle)
                            new FillFlowContainer
                            {
                                Anchor = Anchor.CentreRight,
                                Origin = Anchor.CentreRight,
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(4, 0),
                                Margin = new MarginPadding { Right = 4 },
                                Children =
                                [
                                    settingsButton = new IconButton
                                    {
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        Icon = FontAwesome.Solid.SlidersH,
                                        Size = new Vector2(24),
                                        IconScale = new Vector2(0.55f),
                                        Action = toggleSettings,
                                        TooltipText = GeometryDashboardStrings.GeneratorSettingsTooltip
                                    },
                                    nub = new Nub(30)
                                    {
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        Current = { BindTarget = gen.Settings.IsActive }
                                    }
                                ]
                            }
                        ]
                    },
                    // Settings Drawer Card
                    settingsDrawer = new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Alpha = 0,
                        BypassAutoSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Left = 6, Right = 4, Top = 2, Bottom = 4 },
                        Child = new Container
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
                                    Colour = drawer_background_colour.Opacity(0.96f)
                                },
                                new Box
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    RelativeSizeAxes = Axes.Y,
                                    Width = 3.5f,
                                    Colour = color
                                },
                                drawerFlow = new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Spacing = new Vector2(0, 4),
                                    Padding = new MarginPadding { Left = 12, Right = 8, Top = 8, Bottom = 8 }
                                }
                            ]
                        }
                    }
                ]
            };

            populateDrawer(drawerFlow, gen, color);
        }

        private void populateDrawer(FillFlowContainer flow, RelevantObjectsGenerator gen, Colour4 color)
        {
            // 1. Generator-specific Properties (Primary Level - displayed at top for direct access!)
            if (gen.Settings is ScaleRotateGeneratorSettings sr)
            {
                flow.Add(angleSlider = new CompactSliderRow(
                    GeometryDashboardStrings.SettingAngleCaption,
                    sr.Angle,
                    color,
                    step: 5f,
                    formatter: val => $"{val:0}°"
                ));
                flow.Add(scalarSlider = new CompactSliderRow(
                    GeometryDashboardStrings.SettingScalarCaption,
                    sr.Scalar,
                    color,
                    step: 0.25f,
                    formatter: val => $"{val.ToString("0.00", CultureInfo.InvariantCulture)}x"
                ));
            }
            else if (gen.Settings is SinglePointCircleGeneratorSettings spc)
            {
                flow.Add(radiusSlider = new CompactSliderRow(
                    GeometryDashboardStrings.SettingRadiusCaption,
                    spc.Radius,
                    color,
                    step: 5f,
                    formatter: val => $"{val:0} px"
                ));
            }
            else if (gen.Settings is SliderPathGeneratorSettings spg)
            {
                flow.Add(densitySlider = new CompactSliderRow(
                    GeometryDashboardStrings.SettingPointDensityCaption,
                    spg.PointDensity,
                    color,
                    step: 0.05f
                ));
            }

            // 2. Quick Input Filters: Selected only & Locked only (50% / 50% split)
            flow.Add(new GridContainer
            {
                RelativeSizeAxes = Axes.X,
                Height = 24,
                Margin = new MarginPadding { Top = 2, Bottom = 3 },
                RowDimensions = [new Dimension(GridSizeMode.Absolute, 24)],
                ColumnDimensions =
                [
                    new Dimension(GridSizeMode.Distributed),
                    new Dimension(GridSizeMode.Absolute, 4),
                    new Dimension(GridSizeMode.Distributed)
                ],
                Content = new[]
                {
                    new Drawable[]
                    {
                        selectedChip = new FilterToggleChip(
                            GeometryDashboardStrings.PredicateNeedSelectedShort,
                            FontAwesome.Solid.MousePointer,
                            gen.Settings.PredicateNeedSelected,
                            GeometryDashboardStrings.PredicateNeedSelected
                        ),
                        new Container(),
                        lockedChip = new FilterToggleChip(
                            GeometryDashboardStrings.PredicateNeedLockedShort,
                            FontAwesome.Solid.Lock,
                            gen.Settings.PredicateNeedLocked,
                            GeometryDashboardStrings.PredicateNeedLocked
                        )
                    }
                }
            });

            // 3. Advanced Settings Spoiler Toggle & Collapsible Submenu
            bool isAdvancedExpanded = false;
            FillFlowContainer advancedFlow;
            Box treeGuideLine;

            var advancedContainer = new Container
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Alpha = 0,
                BypassAutoSizeAxes = Axes.Both,
                Margin = new MarginPadding { Top = 2, Bottom = 4 },
                Padding = new MarginPadding { Left = 10, Right = 2 },
                Children =
                [
                    treeGuideLine = new Box
                    {
                        Anchor = Anchor.TopLeft,
                        Origin = Anchor.TopLeft,
                        RelativeSizeAxes = Axes.Y,
                        BypassAutoSizeAxes = Axes.Y,
                        Width = 1.5f,
                        Colour = Colour4.White.Opacity(0.08f)
                    },
                    advancedFlow = new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 4),
                        Padding = new MarginPadding { Left = 8 }
                    }
                ]
            };

            flow.Add(advancedToggle = new AdvancedSettingsToggleRow(
                () =>
                {
                    isAdvancedExpanded = !isAdvancedExpanded;
                    advancedContainer.FadeTo(isAdvancedExpanded ? 1 : 0, 180, Easing.OutQuint);
                    advancedContainer.BypassAutoSizeAxes = isAdvancedExpanded ? Axes.None : Axes.Both;
                },
                GeometryDashboardStrings.AdvancedSettingsToggleHint
            ));

            flow.Add(advancedContainer);

            // Advanced Items:
            // 4a. Sequential & Deep search toggles (2-column Grid)
            seqToggle = new CompactToggleRow(
                GeometryDashboardStrings.GeneratorSettingSequential,
                FontAwesome.Solid.SortNumericDown,
                gen.Settings.IsSequential,
                GeometryDashboardStrings.GeneratorSettingSequentialHint,
                height: 25
            );

            if (gen.RequiresDeepSearch)
            {
                if (!gen.Settings.IsDeep.Disabled)
                {
                    gen.Settings.IsDeep.Value = true;
                    gen.Settings.IsDeep.Disabled = true;
                }
            }

            deepToggle = new CompactToggleRow(
                GeometryDashboardStrings.GeneratorSettingDeep,
                FontAwesome.Solid.LayerGroup,
                gen.Settings.IsDeep,
                gen.RequiresDeepSearch
                    ? GeometryDashboardStrings.GeneratorSettingDeepForcedHint
                    : GeometryDashboardStrings.GeneratorSettingDeepHint,
                height: 25
            );

            advancedFlow.Add(new GridContainer
            {
                RelativeSizeAxes = Axes.X,
                Height = 25,
                RowDimensions = [new Dimension(GridSizeMode.Absolute, 25)],
                ColumnDimensions =
                [
                    new Dimension(GridSizeMode.Distributed),
                    new Dimension(GridSizeMode.Absolute, 4),
                    new Dimension(GridSizeMode.Distributed)
                ],
                Content = new[]
                {
                    new Drawable[]
                    {
                        seqToggle,
                        new Container(),
                        deepToggle
                    }
                }
            });

            // 4b. Generates Inheritable
            advancedFlow.Add(inheritableToggle = new CompactToggleRow(
                GeometryDashboardStrings.GeneratorSettingGeneratesInheritable,
                FontAwesome.Solid.CodeBranch,
                gen.Settings.GeneratesInheritable,
                GeometryDashboardStrings.GeneratorSettingGeneratesInheritableHint,
                height: 25
            ));

            // 4c. Relevancy Ratio Slider
            advancedFlow.Add(relevancySlider = new CompactSliderRow(
                GeometryDashboardStrings.GeneratorSettingRelevancyRatio,
                gen.Settings.RelevancyRatio,
                color,
                GeometryDashboardStrings.GeneratorSettingRelevancyRatioHint,
                step: 0.05f
            ));

            // 4d. Object Sources Sub-header & Filter Chips
            advancedFlow.Add(new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 18,
                Margin = new MarginPadding { Top = 4, Bottom = 1 },
                Child = sourcesTitleText = new OsuSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Text = GeometryDashboardStrings.PredicateSourcesTitle,
                    Font = OsuFont.GetFont(size: 9.5f, weight: FontWeight.SemiBold),
                    Colour = sources_title_colour
                }
            });

            advancedFlow.Add(new GridContainer
            {
                RelativeSizeAxes = Axes.X,
                Height = 24,
                RowDimensions = [new Dimension(GridSizeMode.Absolute, 24)],
                ColumnDimensions =
                [
                    new Dimension(GridSizeMode.Distributed),
                    new Dimension(GridSizeMode.Absolute, 4),
                    new Dimension(GridSizeMode.Distributed)
                ],
                Content = new[]
                {
                    new Drawable[]
                    {
                        thisGenChip = new FilterToggleChip(
                            GeometryDashboardStrings.PredicateNeedGeneratedByThisShort,
                            FontAwesome.Solid.Bullseye,
                            gen.Settings.PredicateNeedGeneratedByThis,
                            GeometryDashboardStrings.PredicateNeedGeneratedByThis,
                            height: 24
                        ),
                        new Container(),
                        otherGenChip = new FilterToggleChip(
                            GeometryDashboardStrings.PredicateNeedGeneratedNotByThisShort,
                            FontAwesome.Solid.ExchangeAlt,
                            gen.Settings.PredicateNeedGeneratedNotByThis,
                            GeometryDashboardStrings.PredicateNeedGeneratedNotByThis,
                            height: 24
                        )
                    }
                }
            });

            // 4. Footer: Subtle divider & dedicated Reset Generator Button
            flow.Add(new Box
            {
                RelativeSizeAxes = Axes.X,
                Height = 1,
                Colour = Colour4.White.Opacity(0.06f),
                Margin = new MarginPadding { Top = 4, Bottom = 2 }
            });

            flow.Add(resetGeneratorButton = new GeneratorResetButton(
                resetThisGeneratorSettings,
                GeometryDashboardStrings.ResetGeneratorTooltip
            ));
        }

        private void resetThisGeneratorSettings() => Generator.ResetSettingsToDefaults();

        public void Expand()
        {
            if (!isExpanded) toggleSettings();
        }

        public void Collapse()
        {
            if (isExpanded) toggleSettings();
        }

        private void toggleSettings()
        {
            isExpanded = !isExpanded;

            if (isExpanded)
                onExpandRequested?.Invoke(this);
            else
                onCollapseRequested?.Invoke(this);

            settingsDrawer.FadeTo(isExpanded ? 1 : 0, 180, Easing.OutQuint);
            settingsDrawer.BypassAutoSizeAxes = isExpanded ? Axes.None : Axes.Both;

            settingsButton.Icon = isExpanded ? FontAwesome.Solid.ChevronUp : FontAwesome.Solid.SlidersH;
            if (IsLoaded)
                settingsButton.Colour = isExpanded ? colourProvider.Highlight1 : colourProvider.Light3;

            updateVisualState(IsHovered);
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            background.Colour = colourProvider.Background4;
            titleText.Colour = colourProvider.Content1;
            descText.Colour = colourProvider.Light3;
            settingsButton.Colour = isExpanded ? colourProvider.Highlight1 : colourProvider.Light3;

            isActive.BindTo(Generator.Settings.IsActive);
            isActive.BindValueChanged(_ => updateVisualState(IsHovered), true);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            isActive.UnbindAll();
        }

        public void RefreshLanguage()
        {
            var (newTitle, newDesc) = GeometryDashboardStrings.GetGeneratorTexts(Generator);
            Title = newTitle;
            Description = newDesc;
            titleText.Text = newTitle;
            descText.Text = newDesc;
            TooltipText = $"{newTitle}\n{newDesc}";
            settingsButton.TooltipText = GeometryDashboardStrings.GeneratorSettingsTooltip;
            resetGeneratorButton?.RefreshLanguage();

            selectedChip?.UpdateTexts(GeometryDashboardStrings.PredicateNeedSelectedShort, GeometryDashboardStrings.PredicateNeedSelected);
            lockedChip?.UpdateTexts(GeometryDashboardStrings.PredicateNeedLockedShort, GeometryDashboardStrings.PredicateNeedLocked);

            advancedToggle?.UpdateTexts(GeometryDashboardStrings.AdvancedSettingsToggle, GeometryDashboardStrings.AdvancedSettingsToggleHint);

            seqToggle?.UpdateTexts(GeometryDashboardStrings.GeneratorSettingSequential, GeometryDashboardStrings.GeneratorSettingSequentialHint);
            deepToggle?.UpdateTexts(GeometryDashboardStrings.GeneratorSettingDeep, Generator.RequiresDeepSearch
                ? GeometryDashboardStrings.GeneratorSettingDeepForcedHint
                : GeometryDashboardStrings.GeneratorSettingDeepHint);
            inheritableToggle?.UpdateTexts(GeometryDashboardStrings.GeneratorSettingGeneratesInheritable, GeometryDashboardStrings.GeneratorSettingGeneratesInheritableHint);
            relevancySlider?.UpdateTexts(GeometryDashboardStrings.GeneratorSettingRelevancyRatio, GeometryDashboardStrings.GeneratorSettingRelevancyRatioHint);

            angleSlider?.UpdateCaption(GeometryDashboardStrings.SettingAngleCaption);
            scalarSlider?.UpdateCaption(GeometryDashboardStrings.SettingScalarCaption);
            radiusSlider?.UpdateCaption(GeometryDashboardStrings.SettingRadiusCaption);
            densitySlider?.UpdateCaption(GeometryDashboardStrings.SettingPointDensityCaption);

            if (sourcesTitleText != null)
                sourcesTitleText.Text = GeometryDashboardStrings.PredicateSourcesTitle;

            thisGenChip?.UpdateTexts(GeometryDashboardStrings.PredicateNeedGeneratedByThisShort, GeometryDashboardStrings.PredicateNeedGeneratedByThis);
            otherGenChip?.UpdateTexts(GeometryDashboardStrings.PredicateNeedGeneratedNotByThisShort, GeometryDashboardStrings.PredicateNeedGeneratedNotByThis);
        }

        private void updateVisualState(bool isHovered)
        {
            if (!IsLoaded) return;

            bool isActive = Generator.Settings.IsActive.Value;

            if (isExpanded)
            {
                background.FadeColour(categoryColor.Opacity(0.22f), 120);
                background.FadeTo(1f, 120);
            }
            else
            {
                background.FadeColour(colourProvider.Background4, 120);
                float targetAlpha = isHovered ? 0.45f : (isActive ? 0.18f : 0f);
                background.FadeTo(targetAlpha, 120);
            }

            nub.Glowing = isHovered;
        }

        private partial class AdvancedSettingsToggleRow : OsuClickableContainer
        {
            private readonly Box hoverBackground;
            private readonly SpriteIcon chevron;
            private readonly OsuSpriteText labelText;
            private readonly SpriteIcon cogIcon;
            private readonly Box dividerLine;
            private bool isExpanded;

            public override LocalisableString TooltipText { get; set; }

            [Resolved]
            private OverlayColourProvider colourProvider { get; set; } = null!;

            public AdvancedSettingsToggleRow(Action onToggle, LocalisableString tooltip = default)
                : base(HoverSampleSet.Button)
            {
                TooltipText = tooltip;
                RelativeSizeAxes = Axes.X;
                Height = 24;
                CornerRadius = 4;
                Masking = true;
                Margin = new MarginPadding { Top = 6, Bottom = 4 };

                Action = () =>
                {
                    isExpanded = !isExpanded;
                    chevron.RotateTo(isExpanded ? 180 : 0, 180, Easing.OutQuint);
                    updateVisuals();
                    onToggle();
                };

                Children =
                [
                    hoverBackground = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Colour4.Transparent
                    },
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 4 },
                        RowDimensions = [new Dimension(GridSizeMode.Distributed)],
                        ColumnDimensions =
                        [
                            new Dimension(GridSizeMode.AutoSize),
                            new Dimension(GridSizeMode.Absolute, 8),
                            new Dimension(GridSizeMode.Distributed),
                            new Dimension(GridSizeMode.Absolute, 8),
                            new Dimension(GridSizeMode.Absolute, 16)
                        ],
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                new FillFlowContainer
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    AutoSizeAxes = Axes.Both,
                                    Direction = FillDirection.Horizontal,
                                    Spacing = new Vector2(6, 0),
                                    Children =
                                    [
                                        cogIcon = new SpriteIcon
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                            Icon = FontAwesome.Solid.Cog,
                                            Size = new Vector2(10f)
                                        },
                                        labelText = new OsuSpriteText
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                            Text = GeometryDashboardStrings.AdvancedSettingsToggle,
                                            Font = OsuFont.GetFont(size: 10f, weight: FontWeight.SemiBold)
                                        }
                                    ]
                                },
                                new Container(),
                                dividerLine = new Box
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    RelativeSizeAxes = Axes.X,
                                    Height = 1,
                                    Colour = Colour4.White.Opacity(0.08f)
                                },
                                new Container(),
                                new Container
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Size = new Vector2(16, 16),
                                    Child = chevron = new SpriteIcon
                                    {
                                        Anchor = Anchor.Centre,
                                        Origin = Anchor.Centre,
                                        Icon = FontAwesome.Solid.ChevronDown,
                                        Size = new Vector2(9f)
                                    }
                                }
                            }
                        }
                    }
                ];
            }

            public void UpdateLabel(string newLabel) => labelText.Text = newLabel;

            public void UpdateTexts(string newLabel, LocalisableString newTooltip)
            {
                labelText.Text = newLabel;
                TooltipText = newTooltip;
            }

            protected override bool OnHover(HoverEvent e)
            {
                updateVisuals();
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                base.OnHoverLost(e);
                updateVisuals();
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                updateVisuals();
            }

            private void updateVisuals()
            {
                if (!IsLoaded) return;

                hoverBackground.FadeColour(IsHovered ? colourProvider.Background4.Opacity(0.35f) : Colour4.Transparent, 120);
                cogIcon.FadeColour(IsHovered || isExpanded ? colourProvider.Highlight1 : colourProvider.Light3, 120);
                labelText.FadeColour(IsHovered || isExpanded ? colourProvider.Highlight1 : colourProvider.Light2, 120);
                chevron.FadeColour(IsHovered || isExpanded ? colourProvider.Highlight1 : colourProvider.Light3, 120);
                dividerLine.FadeColour(IsHovered || isExpanded ? colourProvider.Highlight1.Opacity(0.25f) : Colour4.White.Opacity(0.08f), 120);
            }
        }

        private partial class GeneratorResetButton : OsuClickableContainer
        {
            private readonly Box background;
            private readonly SpriteIcon icon;
            private readonly OsuSpriteText label;

            public override LocalisableString TooltipText { get; set; }

            [Resolved]
            private OverlayColourProvider colourProvider { get; set; } = null!;

            public GeneratorResetButton(Action action, LocalisableString tooltip = default)
                : base(HoverSampleSet.DialogCancel)
            {
                Action = action;
                TooltipText = tooltip;
                RelativeSizeAxes = Axes.X;
                Height = 24;
                CornerRadius = 4;
                Masking = true;

                Children =
                [
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Colour4.Transparent
                    },
                    new FillFlowContainer
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(6, 0),
                        Children =
                        [
                            icon = new SpriteIcon
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Icon = FontAwesome.Solid.Undo,
                                Size = new Vector2(9.5f)
                            },
                            label = new OsuSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Text = GeometryDashboardStrings.ButtonResetGenerator,
                                Font = OsuFont.GetFont(size: 9.5f, weight: FontWeight.SemiBold)
                            }
                        ]
                    }
                ];
            }

            public void RefreshLanguage()
            {
                label.Text = GeometryDashboardStrings.ButtonResetGenerator;
                TooltipText = GeometryDashboardStrings.ResetGeneratorTooltip;
            }

            protected override bool OnHover(HoverEvent e)
            {
                updateVisuals();
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                base.OnHoverLost(e);
                updateVisuals();
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                updateVisuals();
            }

            private void updateVisuals()
            {
                if (!IsLoaded) return;

                background.FadeColour(colourProvider.Background5.Opacity(IsHovered ? 0.7f : 0.35f), 120);
                icon.FadeColour(IsHovered ? colourProvider.Highlight1 : colourProvider.Light3, 120);
                label.FadeColour(IsHovered ? colourProvider.Content1 : colourProvider.Light2, 120);
            }
        }

        private partial class TopRowContainer : OsuClickableContainer
        {
            public Action? OnRightClick;
            public Action<bool>? OnHoverStateChanged;

            public TopRowContainer()
                : base(HoverSampleSet.Default)
            {
            }

            protected override bool OnMouseDown(MouseDownEvent e)
            {
                if (e.Button == osuTK.Input.MouseButton.Right)
                {
                    OnRightClick?.Invoke();
                    return true;
                }

                return base.OnMouseDown(e);
            }

            protected override bool OnHover(HoverEvent e)
            {
                OnHoverStateChanged?.Invoke(true);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                OnHoverStateChanged?.Invoke(false);
                base.OnHoverLost(e);
            }
        }
    }
}
