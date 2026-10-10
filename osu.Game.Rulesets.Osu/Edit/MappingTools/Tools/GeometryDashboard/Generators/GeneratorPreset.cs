// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.ComponentModel;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    public enum GeneratorPreset
    {
        [Description("По умолчанию")]
        Default,

        [Description("Потоковый маппинг (Flow & Jumps)")]
        FlowAndJumps,

        [Description("Одеяла и дуги (Blankets & Circles)")]
        BlanketsAndCircles,

        [Description("Симметрия и фигуры (Polygons)")]
        PolygonsAndSymmetry,

        [Description("Клонирование паттернов (Transforms)")]
        PatternTransforms,

        [Description("Минимальный (только линии)")]
        MinimalLines
    }
}
