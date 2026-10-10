// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations
{
    public class SinglePointCircleGenerator : RelevantObjectsGenerator
    {
        public override string Name => "Circle from Single Point";
        public override string Tooltip => "Generates circles with a configurable radius on every virtual point.";
        public override GeneratorType GeneratorType => GeneratorType.Intermediate;

        private SinglePointCircleGeneratorSettings MySettings => (SinglePointCircleGeneratorSettings)Settings;

        public SinglePointCircleGenerator()
            : base(new SinglePointCircleGeneratorSettings())
        {
            ConfigureSettings(generatesInheritable: false, minRelevancy: 0.5, needSelected: true);
            MySettings.Radius.Value = 100;
        }

        [RelevantObjectsGeneratorMethod]
        public RelevantCircle? GetRelevantObjects(RelevantPoint point)
        {
            if (!GeometryMathExtensions.IsFinite(point.Child) ||
                !double.IsFinite(MySettings.Radius.Value) || MySettings.Radius.Value is <= 0 or > 50000)
            {
                return null;
            }

            return new(new(point.Child, MySettings.Radius.Value));
        }
    }
}
