// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Bindables;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    public class SinglePointCircleGeneratorSettings : GeneratorSettings
    {
        public BindableDouble Radius { get; } = new(100) { MinValue = 1, MaxValue = 1000 };

        public SinglePointCircleGeneratorSettings()
        {
        }

        public SinglePointCircleGeneratorSettings(RelevantObjectsGenerator? generator)
            : base(generator)
        {
        }

        protected override void CopyTo(GeneratorSettings target)
        {
            base.CopyTo(target);
            if (target is SinglePointCircleGeneratorSettings circleTarget)
                circleTarget.Radius.Value = Radius.Value;
        }

        public override object Clone()
        {
            SinglePointCircleGeneratorSettings clone = new(Generator);
            CopyTo(clone);
            return clone;
        }
    }
}
