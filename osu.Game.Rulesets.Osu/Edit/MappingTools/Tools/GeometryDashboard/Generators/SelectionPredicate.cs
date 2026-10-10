// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    public class SelectionPredicate : IEquatable<SelectionPredicate>, ICloneable
    {
        public bool NeedSelected { get; set; }
        public bool NeedLocked { get; set; }
        public bool NeedGeneratedByThis { get; set; }
        public bool NeedGeneratedNotByThis { get; set; }
        public double MinRelevancy { get; set; }

        public bool Check(IRelevantObject relevantObject, RelevantObjectsGenerator generator)
        {
            if (relevantObject is null) return false;

            if (NeedSelected && !relevantObject.IsSelected)
                return false;

            if (NeedLocked && !relevantObject.IsLocked) return false;
            if (NeedGeneratedByThis && relevantObject.Generator != generator) return false;
            if (NeedGeneratedNotByThis && relevantObject.Generator is not null && relevantObject.Generator == generator) return false;

            return relevantObject.Relevancy >= MinRelevancy;
        }

        public object Clone() => MemberwiseClone();

        public bool Equals(SelectionPredicate? other)
        {
            if (other is null) return false;
            if (ReferenceEquals(this, other)) return true;

            return NeedSelected == other.NeedSelected &&
                   NeedLocked == other.NeedLocked &&
                   NeedGeneratedByThis == other.NeedGeneratedByThis &&
                   NeedGeneratedNotByThis == other.NeedGeneratedNotByThis &&
                   MinRelevancy.Equals(other.MinRelevancy);
        }

        public override bool Equals(object? obj) => obj is SelectionPredicate other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(NeedSelected, NeedLocked, NeedGeneratedByThis, NeedGeneratedNotByThis, MinRelevancy);
    }
}
