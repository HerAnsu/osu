// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Framework.Input.Events;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Overlay;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.SliderCompletion;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.VelocityCurves;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Core
{
    /// <summary>
    /// Central registry and catalog of all available mapping tools in the osu! editor.
    /// Provides extensibility, key dispatching, and runtime tool registration.
    /// </summary>
    public class MappingToolsRegistry
    {
        private readonly List<IMappingTool> tools = new();

        public IReadOnlyList<IMappingTool> Tools => tools;

        public MappingToolsRegistry()
        {
        }

        public MappingToolsRegistry(IEnumerable<IMappingTool> initialTools)
        {
            tools.AddRange(initialTools);
        }

        public void Register(IMappingTool tool)
        {
            tools.Add(tool);
        }

        /// <summary>
        /// Dispatches a keyboard event across registered tools until handled.
        /// </summary>
        public bool HandleKeyDown(KeyDownEvent e, IToolContext context)
        {
            for (int i = 0; i < tools.Count; i++)
            {
                if (tools[i].HandleKeyDown(e, context))
                    return true;
            }

            return false;
        }

        public static MappingToolsRegistry CreateDefault(GeometryDashboardOverlay? overlay = null)
        {
            var registry = new MappingToolsRegistry();
            registry.Register(new SliderCompletionTool());
            registry.Register(new VelocityCurveTool());
            registry.Register(new GeometryDashboardTool(overlay));
            return registry;
        }
    }
}
