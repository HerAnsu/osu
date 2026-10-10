// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Overlay
{
    public enum SelectedHitObjectMode
    {
        [Description("Выделенные (или предыдущие)")]
        RecentOrSelected,

        [Description("Предыдущие ноты (к курсору)")]
        RecentNotes,

        [Description("Выделенные (или видимые)")]
        VisibleOrSelected,

        [Description("Только выделенные")]
        OnlySelected,

        [Description("Всегда все видимые")]
        AlwaysAllVisible
    }
}
