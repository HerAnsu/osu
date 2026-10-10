// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Bindables;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    public class ScaleRotateGeneratorSettings : GeneratorSettings
    {
        public BindableDouble Angle { get; } = new(180) { MinValue = -360, MaxValue = 360, Precision = 5 };
        public BindableDouble Scalar { get; } = new(1.0) { MinValue = 0.01, MaxValue = 10.0, Precision = 0.25 };

        public SelectionPredicateCollection OriginInputPredicate { get; set; } = new();
        public SelectionPredicateCollection OtherInputPredicate { get; set; } = new();

        protected internal override SelectionPredicateCollection PrimaryPredicateCollection => OriginInputPredicate;

        public ScaleRotateGeneratorSettings()
        {
        }

        public ScaleRotateGeneratorSettings(RelevantObjectsGenerator? generator)
            : base(generator)
        {
        }

        protected override void CopyTo(GeneratorSettings target)
        {
            base.CopyTo(target);
            if (target is ScaleRotateGeneratorSettings scaleRotateTarget)
            {
                scaleRotateTarget.Angle.Value = Angle.Value;
                scaleRotateTarget.Scalar.Value = Scalar.Value;
                scaleRotateTarget.OriginInputPredicate = (SelectionPredicateCollection)OriginInputPredicate.Clone();
                scaleRotateTarget.OtherInputPredicate = (SelectionPredicateCollection)OtherInputPredicate.Clone();
            }
        }

        public override object Clone()
        {
            ScaleRotateGeneratorSettings clone = new(Generator);
            CopyTo(clone);
            return clone;
        }
    }
}
