// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Core;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Overlay;
using osu.Game.Screens.Edit.Components;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.UI
{
    /// <summary>
    /// Editor toolbox group displaying native mapping tools in the compose screen's right toolbox.
    /// Dynamically renders registered <see cref="IMappingTool"/> instances into <see cref="EditorToolButton"/> controls.
    /// </summary>
    public partial class MappingToolsToolboxGroup : EditorToolboxGroup
    {
        [Resolved(canBeNull: true)]
        private GeometryDashboardOverlay? resolvedGeometryOverlay { get; set; }

        private readonly GeometryDashboardOverlay? explicitOverlay;
        private readonly MappingToolsRegistry? customRegistry;

        private GeometryDashboardOverlay? effectiveGeometryOverlay => explicitOverlay ?? resolvedGeometryOverlay;

        public MappingToolsToolboxGroup(GeometryDashboardOverlay? geometryOverlay = null)
            : base("Mapping Tools")
        {
            explicitOverlay = geometryOverlay;
        }

        public MappingToolsToolboxGroup(MappingToolsRegistry registry)
            : base("Mapping Tools")
        {
            customRegistry = registry;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            var registry = customRegistry ?? MappingToolsRegistry.CreateDefault(effectiveGeometryOverlay);

            var flow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Spacing = new Vector2(5),
            };

            foreach (var tool in registry.Tools)
            {
                flow.Add(new EditorToolButton(
                    tool.Name,
                    () => new SpriteIcon { Icon = tool.Icon },
                    tool.CreatePopover)
                {
                    TooltipText = tool.Description,
                });
            }

            Child = flow;
        }
    }
}
