// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Bindables;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    public class SliderPathGeneratorSettings : GeneratorSettings
    {
        public BindableDouble PointDensity { get; } = new(0.5) { MinValue = 0.05, MaxValue = 2.0 };

        public SliderPathGeneratorSettings()
        {
        }

        public SliderPathGeneratorSettings(RelevantObjectsGenerator? generator)
            : base(generator)
        {
        }

        protected override void CopyTo(GeneratorSettings target)
        {
            base.CopyTo(target);
            if (target is SliderPathGeneratorSettings sliderTarget)
                sliderTarget.PointDensity.Value = PointDensity.Value;
        }

        public override object Clone()
        {
            SliderPathGeneratorSettings clone = new(Generator);
            CopyTo(clone);
            return clone;
        }
    }
}
