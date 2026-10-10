// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Core
{
    /// <summary>
    /// Contract defining an executable mapping tool in osu!lazer.
    /// Supports parameter execution, popover UI generation, context menus, and native editor integration.
    /// </summary>
    public interface IMappingTool
    {
        /// <summary>
        /// Display name of the tool.
        /// </summary>
        LocalisableString Name { get; }

        /// <summary>
        /// Description of what the tool accomplishes.
        /// </summary>
        LocalisableString Description { get; }

        /// <summary>
        /// Category for UI grouping.
        /// </summary>
        ToolCategory Category { get; }

        /// <summary>
        /// Icon displayed in the toolbox.
        /// </summary>
        IconUsage Icon { get; }

        /// <summary>
        /// Creates an interactive popover for configuration and execution of this tool, if supported.
        /// </summary>
        Popover? CreatePopover() => null;

        /// <summary>
        /// Creates contextual menu actions for selected objects in the editor canvas, if applicable.
        /// </summary>
        IEnumerable<MenuItem> CreateContextMenuItems(IToolContext context) => Enumerable.Empty<MenuItem>();

        /// <summary>
        /// Handles keyboard events when the editor composer is active.
        /// Returns <c>true</c> if the event was handled and should not propagate further.
        /// </summary>
        bool HandleKeyDown(KeyDownEvent e, IToolContext context) => false;

        /// <summary>
        /// Evaluates preconditions to determine if the tool can execute in the current editor state.
        /// </summary>
        bool CanExecute(IToolContext context);

        /// <summary>
        /// Executes the tool action against the active editor context.
        /// </summary>
        ToolResult Execute(IToolContext context);
    }
}
