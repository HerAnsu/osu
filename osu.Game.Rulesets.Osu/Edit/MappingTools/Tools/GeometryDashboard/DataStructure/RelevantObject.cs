// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure
{
    public abstract class RelevantObject : IRelevantObject
    {
        public void Dispose()
        {
            if (Disposed)
                return;

            Layer?.Remove(this, false);
            Disposed = true;

            if (ParentObjects is not null)
            {
                foreach (var relevantObject in ParentObjects)
                    relevantObject.ChildObjects?.Remove(this);
            }

            if (ChildObjects is not null && ChildObjects.Count > 0)
            {
                var children = new List<IRelevantObject>(ChildObjects);
                ChildObjects.Clear();
                for (int i = 0; i < children.Count; i++)
                {
                    var t = children[i];
                    if (!t.IsLocked)
                        t.Dispose();
                    else
                        t.ParentObjects?.Remove(this);
                }
            }
        }

        private double time;

        public virtual double Time
        {
            get => time;
            set
            {
                if (osu.Framework.Utils.Precision.AlmostEquals(time, value)) return;

                time = value;
                if (ChildObjects is null) return;

                foreach (var relevantObject in ChildObjects)
                    relevantObject.UpdateTime();

                Layer?.SortTimes();
            }
        }

        private double customTime;

        public double CustomTime
        {
            get => customTime;
            set
            {
                customTime = value;
                if (Generator?.TemporalPositioning != GeneratorTemporalPositioning.Custom) return;

                UpdateTime();
            }
        }

        private double relevancy;

        public double Relevancy
        {
            get => relevancy;
            set
            {
                relevancy = value;
                if (ChildObjects is null) return;

                foreach (var relevantObject in ChildObjects)
                    relevantObject.UpdateRelevancy();
            }
        }

        public bool Disposed { get; set; }
        public bool DoNotDispose { get; set; }
        public bool DefinitelyDispose { get; set; }
        public bool AutoPropagate { get; set; } = true;

        private bool isSelected;

        public virtual bool IsSelected
        {
            get => isSelected;
            set
            {
                if (isSelected == value) return;

                isSelected = value;
                if (ChildObjects is not null)
                {
                    foreach (var relevantObject in ChildObjects)
                        relevantObject.UpdateRelevancy();
                }

                if (!AutoPropagate) return;

                Layer?.NextLayer?.GenerateNewObjects(true);
            }
        }

        private bool isLocked;

        public bool IsLocked
        {
            get => isLocked;
            set
            {
                if (isLocked == value) return;

                isLocked = value;
                if (!AutoPropagate) return;

                Layer?.NextLayer?.GenerateNewObjects(true);
            }
        }

        private bool isInheritable = true;

        public bool IsInheritable
        {
            get => isInheritable;
            set
            {
                if (isInheritable == value) return;

                isInheritable = value;
                if (!AutoPropagate) return;

                if (isInheritable)
                {
                    Layer?.NextLayer?.GenerateNewObjects(true);
                }
                else
                {
                    if (ChildObjects is not null && ChildObjects.Count > 0)
                    {
                        var objectsToDispose = new List<IRelevantObject>(ChildObjects);
                        for (int i = 0; i < objectsToDispose.Count; i++)
                            objectsToDispose[i].Dispose();
                    }

                    Layer?.NextLayer?.GenerateNewObjects(true);
                }
            }
        }

        public RelevantObjectLayer? Layer { get; set; }
        public RelevantObjectsGenerator? Generator { get; set; }

        public record Derivation(RelevantObjectsGenerator? Generator, HashSet<IRelevantObject> Parents);

        private readonly List<Derivation> derivations = [];
        public IReadOnlyList<Derivation> Derivations => derivations;

        public void ResetDerivations() => derivations.Clear();

        private HashSet<IRelevantObject> parentObjects = [];

        public HashSet<IRelevantObject> ParentObjects
        {
            get => parentObjects;
            set
            {
                parentObjects = value;
                derivations.Clear();
                if (parentObjects.Count > 0)
                    derivations.Add(new Derivation(Generator, [..parentObjects]));
                UpdateRelevancy();
                UpdateTime();
            }
        }

        public HashSet<IRelevantObject> ChildObjects { get; set; } = [];

        protected RelevantObject()
        {
            Relevancy = 1;
        }

        public HashSet<IRelevantObject> GetParentage(int level)
        {
            HashSet<IRelevantObject> parentageSet = [this];

            if (ParentObjects is null or { Count: 0 } || level == 0 || IsLocked)
                return parentageSet;

            foreach (var relevantObject in ParentObjects)
                parentageSet.UnionWith(relevantObject.GetParentage(level - 1));

            return parentageSet;
        }

        public HashSet<IRelevantObject> GetDescendants(int level)
        {
            HashSet<IRelevantObject> childrenSet = [this];

            if (ChildObjects is null or { Count: 0 } || level == 0)
                return childrenSet;

            foreach (var relevantObject in ChildObjects)
                childrenSet.UnionWith(relevantObject.GetDescendants(level - 1));

            return childrenSet;
        }


        public void UpdateRelevancy()
        {
            if (IsLocked) return;

            if (derivations.Count == 0)
            {
                if (ParentObjects is null or { Count: 0 }) return;

                double ratio = Generator?.Settings?.RelevancyRatio?.Value ?? 1.0;
                double sum = 0;
                int count = 0;
                foreach (var o in ParentObjects)
                {
                    if (!o.Disposed)
                    {
                        sum += o.Relevancy;
                        count++;
                    }
                }

                if (count > 0)
                    Relevancy = ratio * (sum / count);
                return;
            }

            double totalRelevancy = 0;
            foreach (var d in derivations)
            {
                double ratio = d.Generator?.Settings?.RelevancyRatio?.Value ?? 1.0;
                double sum = 0;
                int count = 0;
                foreach (var p in d.Parents)
                {
                    if (!p.Disposed)
                    {
                        sum += p.Relevancy;
                        count++;
                    }
                }

                if (count > 0)
                    totalRelevancy += ratio * (sum / count);
            }

            Relevancy = totalRelevancy;
        }

        public void UpdateTime()
        {
            if (ParentObjects is null or { Count: 0 }) return;

            var temporalPositioning = Generator?.TemporalPositioning ?? GeneratorTemporalPositioning.Average;
            if (temporalPositioning == GeneratorTemporalPositioning.Custom)
            {
                Time = CustomTime;
                return;
            }

            double sum = 0;
            double min = double.PositiveInfinity;
            double max = double.NegativeInfinity;

            foreach (var o in ParentObjects)
            {
                double t = o.Time;
                sum += t;
                if (t < min) min = t;
                if (t > max) max = t;
            }

            int count = ParentObjects.Count;
            double interval = count > 1 ? (max - min) / (count - 1) : 0;

            Time = temporalPositioning switch
            {
                GeneratorTemporalPositioning.After => max + interval,
                GeneratorTemporalPositioning.Before => min - interval,
                _ => sum / count
            };
        }

        public IRelevantObject GetLockedRelevantObject()
        {
            var locked = (IRelevantObject)MemberwiseClone();

            locked.Layer = null;
            locked.Generator = null;
            locked.ParentObjects = [];
            locked.ChildObjects = [];
            locked.Relevancy = 1;
            locked.Disposed = false;
            locked.IsLocked = true;

            return locked;
        }

        public virtual void Consume(IRelevantObject other)
        {
            if (IsLocked) return;

            if (other is RelevantObject ro)
            {
                if (ro.Derivations.Count > 0)
                {
                    foreach (var d in ro.Derivations)
                    {
                        if (!hasMatchingDerivation(d.Generator, d.Parents))
                            derivations.Add(new Derivation(d.Generator, [..d.Parents]));
                    }
                }
                else if (ro.ParentObjects.Count > 0)
                {
                    if (!hasMatchingDerivation(ro.Generator, ro.ParentObjects))
                        derivations.Add(new Derivation(ro.Generator, [..ro.ParentObjects]));
                }
            }

            if (!DoNotDispose || !ParentObjects.IsSupersetOf(other.ParentObjects))
            {
                ParentObjects.UnionWith(other.ParentObjects);
                ParentObjects.RemoveWhere(o => o.Disposed);
            }

            foreach (var parent in other.ParentObjects)
            {
                if (!parent.Disposed)
                    parent.ChildObjects?.Add(this);
            }

            ChildObjects.UnionWith(other.ChildObjects);
            other.ChildObjects.Clear();

            if (derivations.Count > 0 || (ParentObjects is not null && ParentObjects.Count > 0))
                UpdateRelevancy();
            else
                Relevancy += other.Relevancy;
        }

        private bool hasMatchingDerivation(RelevantObjectsGenerator? gen, HashSet<IRelevantObject> parents)
        {
            for (int i = 0; i < derivations.Count; i++)
            {
                if (derivations[i].Generator == gen && derivations[i].Parents.SetEquals(parents))
                    return true;
            }
            return false;
        }

        public abstract double DistanceTo(IRelevantObject relevantObject);
    }
}
