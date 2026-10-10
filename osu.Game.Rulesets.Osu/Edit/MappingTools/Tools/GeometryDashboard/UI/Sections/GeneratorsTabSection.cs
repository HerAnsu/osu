// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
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
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Overlay;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Components;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Sections
{
    /// <summary>
    /// Generators tab view for the Geometry Dashboard Popover.
    /// Hosts the search &amp; filter toolbar, preset management drawer, category sections, and generator rows.
    /// </summary>
    public partial class GeneratorsTabSection : CompositeDrawable
    {
        private readonly GeometryDashboardOverlay overlay;
        private readonly GeometryDashboardPresetManager presetManager;
        private readonly Action<int, int>? onActiveCountChanged;

        private static readonly Colour4 basic_category_colour = Colour4.FromHex("38bdf8");
        private static readonly Colour4 intermediate_category_colour = Colour4.FromHex("34d399");
        private static readonly Colour4 advanced_category_colour = Colour4.FromHex("fbbf24");

        private readonly int basicCount;
        private readonly int intermediateCount;
        private readonly int advancedCount;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        private BasicSearchTextBox searchTextBox = null!;
        private Container notFoundContainer = null!;
        private OsuSpriteText notFoundText = null!;

        private bool isPresetsExpanded;
        private Container presetsSectionContainer = null!;
        private SpriteIcon presetsChevron = null!;
        private OsuSpriteText presetsSummaryText = null!;
        private FormDropdown<GeneratorPresetItem> presetDropdown = null!;
        private readonly Bindable<GeneratorPresetItem> selectedPresetItem = new Bindable<GeneratorPresetItem>();
        private bool isInitialisingPreset;

        private Container savePresetCard = null!;
        private OsuSpriteText savePresetCardTitle = null!;
        private BasicSearchTextBox savePresetNameBox = null!;
        private CompactButton savePresetButton = null!;
        private CompactButton cancelPresetButton = null!;

        private CompactButton newPresetButton = null!;
        private CompactButton updatePresetButton = null!;
        private CompactButton deletePresetButton = null!;

        private CompactButton enableAllButton = null!;
        private CompactButton disableAllButton = null!;
        private CompactButton resetButton = null!;

        private readonly Bindable<GeneratorFilterTab> currentFilterTab = new Bindable<GeneratorFilterTab>(GeneratorFilterTab.All);

        private FilterPillButton filterAllPill = null!;
        private FilterPillButton filterActivePill = null!;
        private FilterPillButton filterBasicPill = null!;
        private FilterPillButton filterInterPill = null!;
        private FilterPillButton filterAdvPill = null!;

        private OsuScrollContainer listScrollContainer = null!;
        private FillFlowContainer listFlow = null!;
        private GeneratorRow? currentlyExpandedRow;
        private readonly List<(CategoryHeader Header, List<GeneratorRow> Rows)> categorySections = [];
        private readonly List<IBindable<bool>> generatorActiveBindings = [];

        public GeneratorsTabSection(GeometryDashboardOverlay overlay, Action<int, int>? onActiveCountChanged = null)
        {
            this.overlay = overlay;
            presetManager = overlay.PresetManager;
            this.onActiveCountChanged = onActiveCountChanged;

            for (int i = 0; i < overlay.Generators.Count; i++)
            {
                switch (overlay.Generators[i].GeneratorType)
                {
                    case GeneratorType.Basic:
                        basicCount++;
                        break;

                    case GeneratorType.Intermediate:
                        intermediateCount++;
                        break;

                    case GeneratorType.Advanced:
                        advancedCount++;
                        break;
                }
            }

            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Action onFilterTabChanged = () => filterGenerators(searchTextBox?.Text);

            InternalChild = new GridContainer
            {
                RelativeSizeAxes = Axes.Both,
                RowDimensions =
                [
                    new Dimension(GridSizeMode.AutoSize),
                    new Dimension(GridSizeMode.Distributed)
                ],
                Content = new[]
                {
                    new Drawable[]
                    {
                        // Fixed search & actions toolbar in Row 0
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Padding = new MarginPadding { Bottom = 6 },
                            Children =
                            [
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    BypassAutoSizeAxes = Axes.Both,
                                    Colour = colourProvider.Background5
                                },
                                new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Spacing = new Vector2(0, 6),
                                    Padding = new MarginPadding { Top = 4, Bottom = 6, Horizontal = 4 },
                                    Children =
                                    [
                                        searchTextBox = new BasicSearchTextBox
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Height = 28,
                                            PlaceholderText = GeometryDashboardStrings.SearchPlaceholder
                                        },
                                        // Collapsible Presets Header (24px)
                                        new OsuClickableContainer(HoverSampleSet.Button)
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Height = 24,
                                            CornerRadius = 4,
                                            Masking = true,
                                            Action = togglePresets,
                                            Children =
                                            [
                                                new Box
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    Colour = colourProvider.Background4.Opacity(0.5f)
                                                },
                                                new Container
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    Padding = new MarginPadding { Horizontal = 8 },
                                                    Children =
                                                    [
                                                        new FillFlowContainer
                                                        {
                                                            Anchor = Anchor.CentreLeft,
                                                            Origin = Anchor.CentreLeft,
                                                            AutoSizeAxes = Axes.Both,
                                                            Direction = FillDirection.Horizontal,
                                                            Spacing = new Vector2(6, 0),
                                                            Children =
                                                            [
                                                                new SpriteIcon
                                                                {
                                                                    Anchor = Anchor.CentreLeft,
                                                                    Origin = Anchor.CentreLeft,
                                                                    Icon = FontAwesome.Solid.SlidersH,
                                                                    Size = new Vector2(10),
                                                                    Colour = colourProvider.Highlight1
                                                                },
                                                                presetsSummaryText = new OsuSpriteText
                                                                {
                                                                    Anchor = Anchor.CentreLeft,
                                                                    Origin = Anchor.CentreLeft,
                                                                    Text = GeometryDashboardStrings.PresetDropdownCaption + ": " + (selectedPresetItem.Value?.Name ?? string.Empty),
                                                                    Font = OsuFont.GetFont(size: 9.5f, weight: FontWeight.SemiBold),
                                                                    Colour = colourProvider.Content1
                                                                }
                                                            ]
                                                        },
                                                        presetsChevron = new SpriteIcon
                                                        {
                                                            Anchor = Anchor.CentreRight,
                                                            Origin = Anchor.CentreRight,
                                                            Icon = FontAwesome.Solid.ChevronDown,
                                                            Size = new Vector2(9),
                                                            Colour = colourProvider.Light3,
                                                            Rotation = isPresetsExpanded ? 180 : 0
                                                        }
                                                    ]
                                                }
                                            ]
                                        },
                                        presetsSectionContainer = new Container
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Alpha = isPresetsExpanded ? 1 : 0,
                                            BypassAutoSizeAxes = isPresetsExpanded ? Axes.None : Axes.Both,
                                            Child = new FillFlowContainer
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                                Direction = FillDirection.Vertical,
                                                Spacing = new Vector2(0, 5),
                                                Children =
                                                [
                                                    presetDropdown = new FormDropdown<GeneratorPresetItem>
                                                    {
                                                        Caption = GeometryDashboardStrings.PresetDropdownCaption,
                                                        HintText = GeometryDashboardStrings.PresetDropdownHint,
                                                        Current = selectedPresetItem
                                                    },
                                                    new GridContainer
                                                    {
                                                        RelativeSizeAxes = Axes.X,
                                                        Height = 26,
                                                        RowDimensions = [new Dimension(GridSizeMode.Absolute, 26)],
                                                        ColumnDimensions =
                                                        [
                                                            new Dimension(GridSizeMode.Distributed),
                                                            new Dimension(GridSizeMode.Absolute, 6),
                                                            new Dimension(GridSizeMode.Distributed),
                                                            new Dimension(GridSizeMode.Absolute, 6),
                                                            new Dimension(GridSizeMode.Distributed)
                                                        ],
                                                        Content = new[]
                                                        {
                                                            new Drawable[]
                                                            {
                                                                newPresetButton = new CompactButton
                                                                {
                                                                    Text = GeometryDashboardStrings.ButtonNewPreset,
                                                                    Action = showSavePresetCard,
                                                                    TooltipText = GeometryDashboardStrings.ButtonNewPresetTooltip
                                                                },
                                                                new Container(),
                                                                updatePresetButton = new CompactButton
                                                                {
                                                                    Text = GeometryDashboardStrings.ButtonUpdatePreset,
                                                                    Action = updateCurrentCustomPreset,
                                                                    TooltipText = GeometryDashboardStrings.ButtonUpdatePresetTooltip
                                                                },
                                                                new Container(),
                                                                deletePresetButton = new CompactButton
                                                                {
                                                                    Text = GeometryDashboardStrings.ButtonDeletePreset,
                                                                    Action = deleteCurrentCustomPreset,
                                                                    TooltipText = GeometryDashboardStrings.ButtonDeletePresetTooltip
                                                                }
                                                            }
                                                        }
                                                    },
                                                    savePresetCard = new Container
                                                    {
                                                        RelativeSizeAxes = Axes.X,
                                                        AutoSizeAxes = Axes.Y,
                                                        Alpha = 0,
                                                        BypassAutoSizeAxes = Axes.Both,
                                                        Masking = true,
                                                        CornerRadius = 6,
                                                        Children =
                                                        [
                                                            new Box
                                                            {
                                                                RelativeSizeAxes = Axes.Both,
                                                                BypassAutoSizeAxes = Axes.Both,
                                                                Colour = colourProvider.Background4
                                                            },
                                                            new FillFlowContainer
                                                            {
                                                                RelativeSizeAxes = Axes.X,
                                                                AutoSizeAxes = Axes.Y,
                                                                Direction = FillDirection.Vertical,
                                                                Spacing = new Vector2(0, 6),
                                                                Padding = new MarginPadding(8),
                                                                Children =
                                                                [
                                                                    savePresetCardTitle = new OsuSpriteText
                                                                    {
                                                                        Text = GeometryDashboardStrings.SavePresetCardTitle,
                                                                        Font = OsuFont.GetFont(size: 12, weight: FontWeight.SemiBold),
                                                                        Colour = colourProvider.Content1
                                                                    },
                                                                    savePresetNameBox = new BasicSearchTextBox
                                                                    {
                                                                        RelativeSizeAxes = Axes.X,
                                                                        Height = 28,
                                                                        PlaceholderText = GeometryDashboardStrings.SavePresetCardPlaceholder
                                                                    },
                                                                    new GridContainer
                                                                    {
                                                                        RelativeSizeAxes = Axes.X,
                                                                        Height = 26,
                                                                        RowDimensions = [new Dimension(GridSizeMode.Absolute, 26)],
                                                                        ColumnDimensions =
                                                                        [
                                                                            new Dimension(GridSizeMode.Distributed),
                                                                            new Dimension(GridSizeMode.Absolute, 6),
                                                                            new Dimension(GridSizeMode.Distributed)
                                                                        ],
                                                                        Content = new[]
                                                                        {
                                                                            new Drawable[]
                                                                            {
                                                                                savePresetButton = new CompactButton
                                                                                {
                                                                                    Text = GeometryDashboardStrings.ButtonSave,
                                                                                    Action = saveNewPreset
                                                                                },
                                                                                new Container(),
                                                                                cancelPresetButton = new CompactButton
                                                                                {
                                                                                    Text = GeometryDashboardStrings.ButtonCancel,
                                                                                    Action = hideSavePresetCard
                                                                                }
                                                                            }
                                                                        }
                                                                    }
                                                                ]
                                                            }
                                                        ]
                                                    }
                                                ]
                                            }
                                        },
                                        // Category filter pills
                                        new GridContainer
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Height = 24,
                                            RowDimensions = [new Dimension(GridSizeMode.Absolute, 24)],
                                            ColumnDimensions =
                                            [
                                                new Dimension(GridSizeMode.Distributed),
                                                new Dimension(GridSizeMode.Absolute, 4),
                                                new Dimension(GridSizeMode.Distributed),
                                                new Dimension(GridSizeMode.Absolute, 4),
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
                                                    filterAllPill = new FilterPillButton(GeneratorFilterTab.All, currentFilterTab, GeometryDashboardStrings.FilterAll(overlay.Generators.Count), GeometryDashboardStrings.FilterAllTooltip, onFilterTabChanged),
                                                    new Container(),
                                                    filterActivePill = new FilterPillButton(GeneratorFilterTab.Active, currentFilterTab, GeometryDashboardStrings.FilterActive(0), GeometryDashboardStrings.FilterActiveTooltip, onFilterTabChanged),
                                                    new Container(),
                                                    filterBasicPill = new FilterPillButton(GeneratorFilterTab.Basic, currentFilterTab, GeometryDashboardStrings.FilterBasic(basicCount), GeometryDashboardStrings.FilterBasicTooltip, onFilterTabChanged),
                                                    new Container(),
                                                    filterInterPill = new FilterPillButton(GeneratorFilterTab.Intermediate, currentFilterTab, GeometryDashboardStrings.FilterIntermediate(intermediateCount), GeometryDashboardStrings.FilterIntermediateTooltip, onFilterTabChanged),
                                                    new Container(),
                                                    filterAdvPill = new FilterPillButton(GeneratorFilterTab.Advanced, currentFilterTab, GeometryDashboardStrings.FilterAdvanced(advancedCount), GeometryDashboardStrings.FilterAdvancedTooltip, onFilterTabChanged)
                                                }
                                            }
                                        },
                                        new GridContainer
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Height = 26,
                                            RowDimensions = [new Dimension(GridSizeMode.Absolute, 26)],
                                            ColumnDimensions =
                                            [
                                                new Dimension(GridSizeMode.Distributed),
                                                new Dimension(GridSizeMode.Absolute, 6),
                                                new Dimension(GridSizeMode.Distributed),
                                                new Dimension(GridSizeMode.Absolute, 6),
                                                new Dimension(GridSizeMode.Distributed)
                                            ],
                                            Content = new[]
                                            {
                                                new Drawable[]
                                                {
                                                    enableAllButton = new CompactButton
                                                    {
                                                        Text = GeometryDashboardStrings.ButtonEnableAll,
                                                        Action = () => setAllActive(true)
                                                    },
                                                    new Container(),
                                                    disableAllButton = new CompactButton
                                                    {
                                                        Text = GeometryDashboardStrings.ButtonDisableAll,
                                                        Action = () => setAllActive(false)
                                                    },
                                                    new Container(),
                                                    resetButton = new CompactButton
                                                    {
                                                        Text = GeometryDashboardStrings.ButtonReset,
                                                        Action = () =>
                                                        {
                                                            var allPresets = presetManager.GetAllPresetItems();
                                                            GeneratorPresetItem? defaultItem = null;
                                                            for (int i = 0; i < allPresets.Count; i++)
                                                            {
                                                                if (allPresets[i].Id == "builtin_default")
                                                                {
                                                                    defaultItem = allPresets[i];
                                                                    break;
                                                                }
                                                            }

                                                            if (defaultItem != null)
                                                            {
                                                                overlay.CurrentPresetId.Value = defaultItem.Id;
                                                                selectedPresetItem.Value = defaultItem;
                                                                presetManager.ApplyPreset(defaultItem, overlay.Generators);
                                                            }

                                                            updateAllCounts();
                                                        }
                                                    }
                                                }
                                            }
                                        }
                                    ]
                                }
                            ]
                        }
                    },
                    new Drawable[]
                    {
                        // Scrollable category list strictly in Row 1
                        listScrollContainer = new OsuScrollContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            ScrollbarVisible = true,
                            Masking = true,
                            Padding = new MarginPadding { Top = 4, Right = 14, Left = 2, Bottom = 10 },
                            Child = listFlow = new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 4),
                                Padding = new MarginPadding { Top = 4, Right = 4 }
                            }
                        }
                    }
                }
            };

            searchTextBox.Current.BindValueChanged(e => filterGenerators(e.NewValue));
            currentFilterTab.BindValueChanged(_ => filterGenerators(searchTextBox.Text));
            savePresetNameBox.OnCommit += (_, _) => saveNewPreset();

            presetManager.PresetsChanged += () => Schedule(() =>
            {
                if (presetDropdown == null) return;
                refreshPresetDropdown(selectedPresetItem.Value);
            });

            isInitialisingPreset = true;

            selectedPresetItem.BindValueChanged(preset =>
            {
                if (isInitialisingPreset || preset.NewValue == null) return;

                overlay.CurrentPresetId.Value = preset.NewValue.Id;
                presetManager.ApplyPreset(preset.NewValue, overlay.Generators);
                updateAllCounts();
                updatePresetActionButtons();
            });

            refreshPresetDropdown();

            isInitialisingPreset = false;

            buildGeneratorList();
        }

        private void buildGeneratorList()
        {
            foreach (var b in generatorActiveBindings)
                b.UnbindAll();
            generatorActiveBindings.Clear();

            categorySections.Clear();
            listFlow.Clear();

            buildCategorySection(listFlow, GeometryDashboardStrings.CategoryBasic, GeneratorType.Basic, basic_category_colour);
            buildCategorySection(listFlow, GeometryDashboardStrings.CategoryIntermediate, GeneratorType.Intermediate, intermediate_category_colour);
            buildCategorySection(listFlow, GeometryDashboardStrings.CategoryAdvanced, GeneratorType.Advanced, advanced_category_colour);

            listFlow.Add(notFoundContainer = new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 80,
                Alpha = 0,
                Children =
                [
                    new FillFlowContainer
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 4),
                        Children =
                        [
                            new SpriteIcon
                            {
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                                Icon = FontAwesome.Solid.Search,
                                Size = new Vector2(18),
                                Colour = colourProvider.Light3
                            },
                            notFoundText = new OsuSpriteText
                            {
                                Anchor = Anchor.TopCentre,
                                Origin = Anchor.TopCentre,
                                Text = GeometryDashboardStrings.NotFoundText,
                                Font = OsuFont.GetFont(size: 11, weight: FontWeight.SemiBold),
                                Colour = colourProvider.Light3
                            }
                        ]
                    }
                ]
            });

            filterGenerators(searchTextBox.Text);
            updateAllCounts();
        }

        private CategoryHeader? buildCategorySection(FillFlowContainer target, string title, GeneratorType type, Colour4 color)
        {
            var generators = new List<RelevantObjectsGenerator>();
            for (int i = 0; i < overlay.Generators.Count; i++)
            {
                var g = overlay.Generators[i];
                if (g.GeneratorType == type)
                    generators.Add(g);
            }
            if (generators.Count == 0) return null;

            IconUsage categoryIcon = type switch
            {
                GeneratorType.Basic => FontAwesome.Solid.Shapes,
                GeneratorType.Intermediate => FontAwesome.Solid.DraftingCompass,
                GeneratorType.Advanced => FontAwesome.Solid.ProjectDiagram,
                _ => FontAwesome.Solid.Shapes
            };

            var header = new CategoryHeader(title, categoryIcon, color);
            header.OnExpandedChanged += _ => filterGenerators(searchTextBox.Text, resetScroll: false);
            target.Add(header);

            var rows = new List<GeneratorRow>();

            foreach (var gen in generators)
            {
                var (genTitle, genDesc) = GeometryDashboardStrings.GetGeneratorTexts(gen);
                var genIcon = GetGeneratorIcon(gen);
                var row = new GeneratorRow(gen, genTitle, genDesc, genIcon, color, onRowExpanded, onRowCollapsed);
                target.Add(row);
                rows.Add(row);

                var boundActive = gen.Settings.IsActive.GetBoundCopy();
                boundActive.BindValueChanged(_ =>
                {
                    updateAllCounts();
                    if (currentFilterTab.Value == GeneratorFilterTab.Active)
                        filterGenerators(searchTextBox.Text, resetScroll: false);
                });
                generatorActiveBindings.Add(boundActive);
            }

            categorySections.Add((header, rows));
            return header;
        }

        private void onRowExpanded(GeneratorRow row)
        {
            if (currentlyExpandedRow is not null && currentlyExpandedRow != row)
                currentlyExpandedRow.Collapse();

            currentlyExpandedRow = row;

            ScheduleAfterChildren(() => listScrollContainer.ScrollIntoView(row, true, 20));
        }

        private void onRowCollapsed(GeneratorRow row)
        {
            if (currentlyExpandedRow == row)
                currentlyExpandedRow = null;
        }

        private void filterGenerators(string? query, bool resetScroll = true)
        {
            query = query?.Trim() ?? string.Empty;
            bool hasQuery = !string.IsNullOrEmpty(query);
            var filter = currentFilterTab.Value;

            int matchingCount = 0;

            foreach (var (header, rows) in categorySections)
            {
                int categoryMatching = 0;

                foreach (var row in rows)
                {
                    bool matchesQuery = !hasQuery ||
                                        row.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                                        row.Description.Contains(query, StringComparison.OrdinalIgnoreCase);

                    bool matchesFilter = filter switch
                    {
                        GeneratorFilterTab.All => true,
                        GeneratorFilterTab.Active => row.Generator.Settings.IsActive.Value,
                        GeneratorFilterTab.Basic => row.Type == GeneratorType.Basic,
                        GeneratorFilterTab.Intermediate => row.Type == GeneratorType.Intermediate,
                        GeneratorFilterTab.Advanced => row.Type == GeneratorType.Advanced,
                        _ => true
                    };

                    bool isVisible = matchesQuery && matchesFilter;

                    if (isVisible)
                    {
                        categoryMatching++;
                        matchingCount++;

                        if (hasQuery || header.IsExpanded)
                        {
                            row.Alpha = 1;
                            row.BypassAutoSizeAxes = Axes.None;
                        }
                        else
                        {
                            row.Alpha = 0;
                            row.BypassAutoSizeAxes = Axes.Both;
                        }
                    }
                    else
                    {
                        row.Alpha = 0;
                        row.BypassAutoSizeAxes = Axes.Both;
                    }
                }

                bool showHeader = categoryMatching > 0;
                header.Alpha = showHeader ? 1 : 0;
                header.BypassAutoSizeAxes = showHeader ? Axes.None : Axes.Both;
            }

            if (notFoundContainer is not null)
            {
                notFoundContainer.Alpha = matchingCount == 0 ? 1 : 0;
                notFoundContainer.BypassAutoSizeAxes = matchingCount == 0 ? Axes.None : Axes.Both;
            }

            if (resetScroll)
                listScrollContainer?.ScrollToStart(false);

            listFlow?.Invalidate(Invalidation.DrawSize | Invalidation.MiscGeometry);
        }

        private void updateAllCounts()
        {
            int totalActive = 0;

            for (int i = 0; i < categorySections.Count; i++)
            {
                var (header, rows) = categorySections[i];
                int active = 0;
                for (int j = 0; j < rows.Count; j++)
                {
                    if (rows[j].Generator.Settings.IsActive.Value)
                        active++;
                }
                totalActive += active;
                header.UpdateCount(active, rows.Count);
            }

            onActiveCountChanged?.Invoke(totalActive, overlay.Generators.Count);

            filterAllPill?.UpdateText(GeometryDashboardStrings.FilterAll(overlay.Generators.Count));
            filterActivePill?.UpdateText(GeometryDashboardStrings.FilterActive(totalActive));
            filterBasicPill?.UpdateText(GeometryDashboardStrings.FilterBasic(basicCount));
            filterInterPill?.UpdateText(GeometryDashboardStrings.FilterIntermediate(intermediateCount));
            filterAdvPill?.UpdateText(GeometryDashboardStrings.FilterAdvanced(advancedCount));
        }

        public void KillSearchFocus() => searchTextBox?.KillFocus();

        public void RefreshLanguage()
        {
            if (searchTextBox is not null)
                searchTextBox.PlaceholderText = GeometryDashboardStrings.SearchPlaceholder;

            if (savePresetCardTitle is not null)
                savePresetCardTitle.Text = GeometryDashboardStrings.SavePresetCardTitle;
            if (savePresetNameBox is not null)
                savePresetNameBox.PlaceholderText = GeometryDashboardStrings.SavePresetCardPlaceholder;
            if (savePresetButton is not null)
                savePresetButton.Text = GeometryDashboardStrings.ButtonSave;
            if (cancelPresetButton is not null)
                cancelPresetButton.Text = GeometryDashboardStrings.ButtonCancel;

            if (newPresetButton is not null)
            {
                newPresetButton.Text = GeometryDashboardStrings.ButtonNewPreset;
                newPresetButton.TooltipText = GeometryDashboardStrings.ButtonNewPresetTooltip;
            }
            if (updatePresetButton is not null)
            {
                updatePresetButton.Text = GeometryDashboardStrings.ButtonUpdatePreset;
                updatePresetButton.TooltipText = GeometryDashboardStrings.ButtonUpdatePresetTooltip;
            }
            if (deletePresetButton is not null)
            {
                deletePresetButton.Text = GeometryDashboardStrings.ButtonDeletePreset;
                deletePresetButton.TooltipText = GeometryDashboardStrings.ButtonDeletePresetTooltip;
            }

            if (enableAllButton is not null)
                enableAllButton.Text = GeometryDashboardStrings.ButtonEnableAll;
            if (disableAllButton is not null)
                disableAllButton.Text = GeometryDashboardStrings.ButtonDisableAll;
            if (resetButton is not null)
                resetButton.Text = GeometryDashboardStrings.ButtonReset;

            if (notFoundText is not null)
                notFoundText.Text = GeometryDashboardStrings.NotFoundText;

            foreach (var (header, rows) in categorySections)
            {
                foreach (var row in rows)
                    row.RefreshLanguage();

                if (rows.Count > 0)
                    header.UpdateTitle(getCategoryTitle(rows[0].Type));
            }

            updateAllCounts();
            refreshPresetDropdown(selectedPresetItem.Value);
            filterGenerators(searchTextBox?.Text, resetScroll: false);
        }

        private void setAllActive(bool active)
        {
            var filter = currentFilterTab.Value;

            for (int i = 0; i < overlay.Generators.Count; i++)
            {
                var g = overlay.Generators[i];
                bool matches = filter switch
                {
                    GeneratorFilterTab.Basic => g.GeneratorType == GeneratorType.Basic,
                    GeneratorFilterTab.Intermediate => g.GeneratorType == GeneratorType.Intermediate,
                    GeneratorFilterTab.Advanced => g.GeneratorType == GeneratorType.Advanced,
                    _ => true
                };

                if (matches)
                    g.Settings.IsActive.Value = active;
            }

            updateAllCounts();
            if (filter == GeneratorFilterTab.Active)
                filterGenerators(searchTextBox?.Text, resetScroll: false);
        }

        private static string getCategoryTitle(GeneratorType type) => type switch
        {
            GeneratorType.Basic => GeometryDashboardStrings.CategoryBasic,
            GeneratorType.Intermediate => GeometryDashboardStrings.CategoryIntermediate,
            GeneratorType.Advanced => GeometryDashboardStrings.CategoryAdvanced,
            _ => string.Empty
        };

        private void togglePresets()
        {
            isPresetsExpanded = !isPresetsExpanded;
            presetsSectionContainer.FadeTo(isPresetsExpanded ? 1 : 0, 160, Easing.OutQuint);
            presetsSectionContainer.BypassAutoSizeAxes = isPresetsExpanded ? Axes.None : Axes.Both;
            presetsChevron.RotateTo(isPresetsExpanded ? 180 : 0, 180, Easing.OutQuint);
        }

        private void updatePresetActionButtons()
        {
            if (presetsSummaryText is not null)
                presetsSummaryText.Text = $"{GeometryDashboardStrings.PresetDropdownCaption}: {selectedPresetItem.Value?.Name ?? string.Empty}";

            bool isCustom = selectedPresetItem.Value?.IsCustom == true;
            updatePresetButton?.FadeTo(isCustom ? 1 : 0.35f, 150);
            if (updatePresetButton is not null)
                updatePresetButton.Enabled.Value = isCustom;

            deletePresetButton?.FadeTo(isCustom ? 1 : 0.35f, 150);
            if (deletePresetButton is not null)
                deletePresetButton.Enabled.Value = isCustom;
        }

        private void showSavePresetCard()
        {
            if (!isPresetsExpanded)
                togglePresets();

            savePresetCard.FadeIn(200);
            savePresetCard.BypassAutoSizeAxes = Axes.None;
            Schedule(() => savePresetNameBox.TakeFocus());
        }

        private void hideSavePresetCard()
        {
            savePresetCard.FadeOut(200);
            savePresetCard.BypassAutoSizeAxes = Axes.Both;
            savePresetNameBox.KillFocus();
            savePresetNameBox.Text = string.Empty;
        }

        private void saveNewPreset()
        {
            string name = savePresetNameBox.Text;
            if (string.IsNullOrWhiteSpace(name))
                name = GeometryDashboardStrings.IsRussian ? $"Пресет {DateTime.Now:HH:mm:ss}" : $"Preset {DateTime.Now:HH:mm:ss}";

            var item = presetManager.SaveCustomPreset(name, overlay.Generators);
            overlay.CurrentPresetId.Value = item.Id;

            hideSavePresetCard();
            refreshPresetDropdown(item);
            overlay.RequestSaveState();
        }

        private void updateCurrentCustomPreset()
        {
            var current = selectedPresetItem.Value;
            if (current is null || !current.IsCustom) return;

            presetManager.UpdateCustomPreset(current.Id, overlay.Generators);
            refreshPresetDropdown(current);
            overlay.RequestSaveState();
        }

        private void deleteCurrentCustomPreset()
        {
            var current = selectedPresetItem.Value;
            if (current is null || !current.IsCustom) return;

            presetManager.DeleteCustomPreset(current.Id);
            var allPresets = presetManager.GetAllPresetItems();
            var defaultItem = allPresets.Count > 0 ? allPresets[0] : null;
            if (defaultItem is not null)
                overlay.CurrentPresetId.Value = defaultItem.Id;

            refreshPresetDropdown(defaultItem);
            overlay.RequestSaveState();
        }

        private void refreshPresetDropdown(GeneratorPresetItem? selectItem = null)
        {
            if (presetDropdown is null) return;

            var allItems = presetManager.GetAllPresetItems();
            presetDropdown.Items = allItems;
            string targetId = selectItem?.Id ?? overlay.CurrentPresetId.Value;
            GeneratorPresetItem? target = null;
            for (int i = 0; i < allItems.Count; i++)
            {
                if (allItems[i].Id == targetId)
                {
                    target = allItems[i];
                    break;
                }
            }
            target ??= allItems.Count > 0 ? allItems[0] : null;

            if (target != null)
                selectedPresetItem.Value = target;
            updatePresetActionButtons();
        }

        public static IconUsage GetGeneratorIcon(RelevantObjectsGenerator gen) => gen switch
        {
            StartPointGenerator => FontAwesome.Solid.DotCircle,
            SliderEndGenerator => FontAwesome.Regular.Circle,
            AnchorPointGenerator => FontAwesome.Solid.MapMarkerAlt,
            LastAnchorGenerator => FontAwesome.Solid.EllipsisH,
            LinearLineGenerator => FontAwesome.Solid.ArrowsAltH,
            SliderPathGenerator => FontAwesome.Solid.BezierCurve,
            PerfectCircleGenerator => FontAwesome.Solid.CircleNotch,
            PerfectCircleBlanketGenerator => FontAwesome.Solid.Crosshairs,
            SliderTailFlowGenerator => FontAwesome.Solid.LongArrowAltRight,
            LineGenerator => FontAwesome.Solid.Minus,
            IntersectionGenerator => FontAwesome.Solid.Times,
            PointBisectorGenerator => FontAwesome.Solid.Minus,
            AngleBisectorGenerator => FontAwesome.Solid.DraftingCompass,
            AveragePointGenerator2 => FontAwesome.Solid.DotCircle,
            AveragePointGenerator3 => FontAwesome.Solid.DotCircle,
            PerpendicularGenerator => FontAwesome.Solid.ArrowsAltH,
            ParallelismGenerator => FontAwesome.Solid.Bars,
            EqualSpacingGenerator => FontAwesome.Solid.CircleNotch,
            SinglePointCircleGenerator => FontAwesome.Regular.Circle,
            TriangleGenerator => FontAwesome.Solid.DraftingCompass,
            TriangleGenerator2 => FontAwesome.Solid.DraftingCompass,
            SquareGenerator => FontAwesome.Solid.Square,
            SquareGenerator2 => FontAwesome.Solid.Square,
            TangentCircleGenerator => FontAwesome.Solid.CircleNotch,
            CircleTangentGenerator => FontAwesome.Solid.BezierCurve,
            SymmetryGenerator => FontAwesome.Solid.ExchangeAlt,
            ScaleRotateGenerator => FontAwesome.Solid.SyncAlt,
            SameTransformGenerator2 => FontAwesome.Solid.Clone,
            SameTransformGenerator3 => FontAwesome.Solid.Clone,
            SameTransformGenerator3Reversed => FontAwesome.Solid.Undo,
            SameTransformGenerator4 => FontAwesome.Solid.Clone,
            CircumcircleGenerator => FontAwesome.Solid.CircleNotch,
            DiameterCircleGenerator => FontAwesome.Solid.Circle,
            _ => FontAwesome.Solid.Shapes
        };

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            foreach (var b in generatorActiveBindings)
                b.UnbindAll();
            generatorActiveBindings.Clear();

            currentFilterTab.UnbindAll();
            selectedPresetItem.UnbindAll();
        }
    }
}
