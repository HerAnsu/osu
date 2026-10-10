// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    public class SymmetryGeneratorSettings : GeneratorSettings
    {
        public SelectionPredicateCollection AxisInputPredicate { get; set; } = new();
        public SelectionPredicateCollection OtherInputPredicate { get; set; } = new();

        protected internal override SelectionPredicateCollection PrimaryPredicateCollection => AxisInputPredicate;

        public SymmetryGeneratorSettings()
        {
        }

        public SymmetryGeneratorSettings(RelevantObjectsGenerator? generator)
            : base(generator)
        {
        }

        protected override void CopyTo(GeneratorSettings target)
        {
            base.CopyTo(target);
            if (target is SymmetryGeneratorSettings symTarget)
            {
                symTarget.AxisInputPredicate = (SelectionPredicateCollection)AxisInputPredicate.Clone();
                symTarget.OtherInputPredicate = (SelectionPredicateCollection)OtherInputPredicate.Clone();
            }
        }

        public override object Clone()
        {
            SymmetryGeneratorSettings clone = new(Generator);
            CopyTo(clone);
            return clone;
        }
    }
}
