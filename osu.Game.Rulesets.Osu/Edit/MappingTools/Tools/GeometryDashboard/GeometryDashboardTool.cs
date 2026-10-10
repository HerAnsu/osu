// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Core;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Overlay;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard
{
    public class GeometryDashboardTool : IMappingTool
    {
        private readonly GeometryDashboardOverlay? overlay;

        public GeometryDashboardTool(GeometryDashboardOverlay? overlay = null)
        {
            this.overlay = overlay;
        }

        public LocalisableString Name => "Geometry Dashboard";
        public LocalisableString Description => "Geometric construction, guide overlays, and precision snapping engine.";
        public ToolCategory Category => ToolCategory.Utility;
        public IconUsage Icon => FontAwesome.Solid.DraftingCompass;

        public Popover? CreatePopover() => new GeometryDashboardPopover(overlay);

        public IEnumerable<MenuItem> CreateContextMenuItems(IToolContext context)
        {
            if (overlay == null || !overlay.IsEnabled.Value)
                yield break;

            if (context.SelectedHitObjects.Count > 0)
            {
                bool isPinned = overlay.IsSelectionPinnedFor(context.SelectedHitObjects);
                yield return new OsuMenuItem(isPinned ? "Unpin from Geometry Guides" : "Pin to Geometry Guides", MenuItemType.Standard, () =>
                {
                    overlay.TogglePinSelection();
                });
            }

            yield return new OsuMenuItem(overlay.IsGeometryFrozen.Value ? "Unfreeze Geometry" : "Freeze Geometry", MenuItemType.Standard, () =>
            {
                overlay.ToggleFreezeGeometry();
            });
        }

        public bool HandleKeyDown(KeyDownEvent e, IToolContext context) => overlay?.HandleKeyDown(e) ?? false;

        public bool CanExecute(IToolContext context) => true;

        public ToolResult Execute(IToolContext context) => ToolResult.Success("Geometry Dashboard active.");
    }
}
