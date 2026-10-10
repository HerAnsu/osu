// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure
{
    public interface IRelevantObject : IDisposable
    {
        double Time { get; set; }
        double Relevancy { get; set; }
        bool Disposed { get; set; }
        bool DoNotDispose { get; set; }
        bool DefinitelyDispose { get; set; }
        bool AutoPropagate { get; set; }
        bool IsSelected { get; set; }
        bool IsLocked { get; set; }
        bool IsInheritable { get; set; }

        RelevantObjectLayer? Layer { get; set; }
        RelevantObjectsGenerator? Generator { get; set; }

        HashSet<IRelevantObject> ParentObjects { get; set; }
        HashSet<IRelevantObject> ChildObjects { get; set; }

        HashSet<IRelevantObject> GetParentage(int level);
        HashSet<IRelevantObject> GetDescendants(int level);
        void UpdateRelevancy();
        void UpdateTime();
        IRelevantObject GetLockedRelevantObject();
        void Consume(IRelevantObject other);
        double DistanceTo(IRelevantObject relevantObject);
    }
}
