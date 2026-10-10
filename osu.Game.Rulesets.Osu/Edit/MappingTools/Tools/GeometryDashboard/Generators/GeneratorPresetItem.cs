// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    public class GeneratorPresetItem : IEquatable<GeneratorPresetItem>
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool IsCustom { get; set; }
        public GeneratorPreset? BuiltInType { get; set; }
        public List<string> ActiveGeneratorTypeNames { get; set; } = [];

        public override string ToString() => IsCustom ? $"★ {Name}" : Name;

        public bool Equals(GeneratorPresetItem? other) => other is not null && Id == other.Id;
        public override bool Equals(object? obj) => obj is GeneratorPresetItem other && Equals(other);
        public override int GetHashCode() => Id.GetHashCode();
    }
}
