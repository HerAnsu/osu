// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Platform;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;
using osu.Game.Overlays;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Overlay;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Components;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Sections;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI
{
    /// <summary>
    /// Popover dialog for the Geometry Dashboard tool.
    /// Orchestrates top-level navigation between Settings and Generators tabs,
    /// hosting <see cref="HeaderSection"/>, <see cref="SettingsTabSection"/>, and <see cref="GeneratorsTabSection"/>.
    /// </summary>
    public partial class GeometryDashboardPopover : OsuPopover
    {
        private readonly GeometryDashboardOverlay? explicitOverlay;

        [Resolved(canBeNull: true)]
        private GeometryDashboardOverlay? resolvedOverlay { get; set; }

        private GeometryDashboardOverlay geometryOverlay = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private Storage? storage { get; set; }

        [Resolved(canBeNull: true)]
        private OsuGameBase? game { get; set; }

        private readonly Bindable<DashboardTab> currentTab = new Bindable<DashboardTab>(DashboardTab.Settings);
        private readonly IBindable<Language> gameLanguage = new Bindable<Language>();

        private HeaderSection headerSection = null!;
        private DashboardTabButton settingsTabButton = null!;
        private DashboardTabButton generatorsTabButton = null!;

        private Container settingsContainer = null!;
        private Container generatorsContainer = null!;
        private SettingsTabSection settingsTabSection = null!;
        private GeneratorsTabSection generatorsTabSection = null!;

        public GeometryDashboardPopover(GeometryDashboardOverlay? overlay = null)
            : base(false)
        {
            explicitOverlay = overlay;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            AllowableAnchors = [Anchor.CentreLeft, Anchor.CentreRight, Anchor.TopCentre, Anchor.BottomCentre];

            var resolved = explicitOverlay ?? resolvedOverlay;
            if (resolved is null)
            {
                Child = new OsuTextFlowContainer
                {
                    Width = 260,
                    AutoSizeAxes = Axes.Y,
                    Text = "Geometry Dashboard overlay is not active in this editor context."
                };
                return;
            }

            geometryOverlay = resolved;
            var presetManager = geometryOverlay.PresetManager;

            if (!string.IsNullOrEmpty(presetManager.SavedLanguage))
            {
                GeometryDashboardStrings.ActiveLanguage.Value =
                    presetManager.SavedLanguage.Equals("ru", StringComparison.OrdinalIgnoreCase) ? Language.ru : Language.en;
            }
            else if (game is not null)
            {
                GeometryDashboardStrings.ActiveLanguage.Value = game.CurrentLanguage.Value;
            }

            if (game is not null)
            {
                gameLanguage.BindTo(game.CurrentLanguage);
                gameLanguage.BindValueChanged(val =>
                {
                    if (string.IsNullOrEmpty(presetManager.SavedLanguage))
                    {
                        GeometryDashboardStrings.ActiveLanguage.Value = val.NewValue;
                        refreshLanguage();
                    }
                });
            }

            Child = new Container
            {
                Width = 470,
                Height = 650,
                Children =
                [
                    // Fixed top header (Title, quick actions, stats, and tab switcher)
                    new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Children =
                        [
                            new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 4),
                                Children =
                                [
                                    headerSection = new HeaderSection(geometryOverlay, Hide, refreshLanguage),
                                    // Segmented Tab Switcher (Settings & Generators)
                                    new Container
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        Height = 32,
                                        Padding = new MarginPadding { Horizontal = 12 },
                                        Child = new Container
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            CornerRadius = 6,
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
                                                        new Dimension(GridSizeMode.Distributed)
                                                    ],
                                                    Content = new[]
                                                    {
                                                        new Drawable[]
                                                        {
                                                            settingsTabButton = new DashboardTabButton(
                                                                DashboardTab.Settings,
                                                                currentTab,
                                                                FontAwesome.Solid.SlidersH,
                                                                GeometryDashboardStrings.TabSettings),
                                                            generatorsTabButton = new DashboardTabButton(
                                                                DashboardTab.Generators,
                                                                currentTab,
                                                                FontAwesome.Solid.Shapes,
                                                                GeometryDashboardStrings.TabGenerators(0, geometryOverlay.Generators.Count))
                                                        }
                                                    }
                                                }
                                            ]
                                        }
                                    }
                                ]
                            }
                        ]
                    },
                    // Content container
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Top = 108, Horizontal = 12, Bottom = 10 },
                        Children =
                        [
                            settingsContainer = new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Child = settingsTabSection = new SettingsTabSection(geometryOverlay)
                            },
                            generatorsContainer = new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Child = generatorsTabSection = new GeneratorsTabSection(geometryOverlay, onActiveCountChanged: (active, total) =>
                                    generatorsTabButton?.UpdateBadge(GeometryDashboardStrings.TabGenerators(active, total)))
                            }
                        ]
                    }
                ]
            };

            currentTab.BindValueChanged(e =>
            {
                if (e.NewValue == DashboardTab.Settings)
                {
                    generatorsTabSection.KillSearchFocus();
                    settingsContainer.FadeIn(200, Easing.OutQuint);
                    generatorsContainer.FadeOut(200, Easing.OutQuint);
                }
                else
                {
                    settingsContainer.FadeOut(200, Easing.OutQuint);
                    generatorsContainer.FadeIn(200, Easing.OutQuint);
                }
            }, true);
        }

        private void refreshLanguage()
        {
            headerSection?.RefreshLanguage();
            settingsTabButton?.UpdateText(GeometryDashboardStrings.TabSettings);
            settingsTabSection?.RefreshLanguage();
            generatorsTabSection?.RefreshLanguage();
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            currentTab.UnbindAll();
            gameLanguage.UnbindAll();
        }
    }
}
