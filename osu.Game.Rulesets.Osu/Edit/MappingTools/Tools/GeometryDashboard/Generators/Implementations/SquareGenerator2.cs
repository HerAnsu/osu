// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class SquareGenerator2 : RelevantObjectsGenerator
    {
        public override string Name => "Square from Two Points (Type II)";
        public override string Tooltip => "Takes a pair of virtual points and generates a pair of virtual points on each side to make two squares in total.";
        public override GeneratorType GeneratorType => GeneratorType.Intermediate;

        public SquareGenerator2()
        {
            ConfigureSettings(isSequential: true, generatesInheritable: false, minRelevancy: 0.5, needSelected: true);
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantPoint[] GetRelevantObjects(RelevantPoint point1, RelevantPoint point2)
        {
            if (!GeometryMathExtensions.AreDistinctAndFinite(point1.Child, point2.Child))
                return [];

            float dist = Vector2.Distance(point1.Child, point2.Child);
            if (dist is < 10f or > 800f)
                return [];

            var diff = point2.Child - point1.Child;
            var rotated = diff.Rotate(System.Math.PI / 2);

            return
            [
                new(point1.Child - rotated),
                new(point1.Child + rotated),
                new(point2.Child - rotated),
                new(point2.Child + rotated)
            ];
        }
    }
}
