// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

using osu.Game.Rulesets.Osu.Edit.MappingTools.Util;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure
{
    public class RelevantHitObject : RelevantObject
    {
        public OsuHitObject HitObject { get; }

        public override double Time
        {
            get => HitObject.StartTime;
            set
            {
                // HitObject.StartTime is controlled by the editor beatmap and should not be modified by geometry time propagation.
                if (ChildObjects is null) return;

                foreach (var relevantObject in ChildObjects)
                    relevantObject.UpdateTime();
            }
        }

        public double EndTime => HitObject.GetEndTime();
        public Vector2 Position => HitObject.Position;

        public bool IsSlider => HitObject is Slider;
        public bool IsCircle => HitObject is HitCircle;
        public Slider? Slider => HitObject as Slider;

        public Vector2 EndPosition => HitObject.GetEndPosition();

        public IReadOnlyList<Vector2> ControlPoints => HitObject.GetControlPoints();

        public bool IsLinearSlider => HitObject.IsLinearSlider();
        public bool IsPerfectCurveSlider => HitObject.IsPerfectCurveSlider();

        public RelevantHitObject(OsuHitObject hitObject)
        {
            HitObject = hitObject;
            IsSelected = true;
        }

        public override double DistanceTo(IRelevantObject relevantObject) => double.PositiveInfinity;

        public override string ToString() => $"RelevantHitObject({HitObject.GetType().Name} at {Time}ms)";
    }
}
