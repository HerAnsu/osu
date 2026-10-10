// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    public class SelectionPredicateCollection : IEquatable<SelectionPredicateCollection>, ICloneable
    {
        public List<SelectionPredicate> Predicates { get; set; } = [];

        public bool Check(IRelevantObject relevantObject, RelevantObjectsGenerator generator)
        {
            if (Predicates.Count == 0)
                return true;

            for (int i = 0; i < Predicates.Count; i++)
            {
                if (Predicates[i].Check(relevantObject, generator))
                    return true;
            }

            return false;
        }

        public object Clone()
        {
            var cloned = new List<SelectionPredicate>(Predicates.Count);
            for (int i = 0; i < Predicates.Count; i++)
                cloned.Add((SelectionPredicate)Predicates[i].Clone());

            return new SelectionPredicateCollection { Predicates = cloned };
        }

        public bool Equals(SelectionPredicateCollection? other)
        {
            if (other is null) return false;
            if (ReferenceEquals(this, other)) return true;
            if (Predicates.Count != other.Predicates.Count) return false;

            for (int i = 0; i < Predicates.Count; i++)
            {
                if (!Predicates[i].Equals(other.Predicates[i]))
                    return false;
            }

            return true;
        }

        public override bool Equals(object? obj) => obj is SelectionPredicateCollection other && Equals(other);

        public override int GetHashCode()
        {
            HashCode hash = new();
            foreach (var pred in Predicates)
                hash.Add(pred);
            return hash.ToHashCode();
        }
    }
}
