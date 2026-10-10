// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure
{
    public class RelevantObjectLayer
    {
        public RelevantObjectCollection Objects { get; set; }
        public RelevantObjectsGeneratorCollection? GeneratorCollection { get; set; }
        public LayerCollection ParentCollection { get; set; }
        public RelevantObjectLayer? PreviousLayer { get; set; }
        public RelevantObjectLayer? NextLayer { get; set; }

        public RelevantObjectLayer(LayerCollection parentCollection, RelevantObjectsGeneratorCollection? generatorCollection)
        {
            ParentCollection = parentCollection;
            GeneratorCollection = generatorCollection;
            Objects = new RelevantObjectCollection();
        }

        private bool isSortingTimes;

        public void SortTimes()
        {
            if (isSortingTimes) return;

            isSortingTimes = true;
            try
            {
                Objects.SortTimes();
            }
            finally
            {
                isSortingTimes = false;
            }
        }

        public void Add(IEnumerable<IRelevantObject> relevantObjects, bool propagate = true)
        {
            Add(relevantObjects, GetAllPreviousLayersCollection(), propagate);
        }

        public void Add(IEnumerable<IRelevantObject> relevantObjects, RelevantObjectCollection? previousCollection, bool propagate = true)
        {
            bool addedAny = false;
            foreach (var relevantObject in relevantObjects)
            {
                Add(relevantObject, previousCollection, false);
                addedAny = true;
            }

            if (propagate && addedAny)
                NextLayer?.GenerateNewObjects();
        }

        public void Add(IRelevantObject relevantObject, bool propagate = true)
        {
            Add(relevantObject, GetAllPreviousLayersCollection(), propagate);
        }

        public void Add(IRelevantObject relevantObject, RelevantObjectCollection? previousCollection, bool propagate = true)
        {
            if (relevantObject is null) return;

            if (!isValidObject(relevantObject))
            {
                relevantObject.Dispose();
                return;
            }

            if (Objects.GetCount() > ParentCollection.MaxObjects)
            {
                relevantObject.Dispose();
                return;
            }

            if (Objects.FindSimilar(relevantObject, ParentCollection.AcceptableDifference, out var similarObject) && similarObject is not null)
            {
                handleSimilarObject(relevantObject, similarObject, previousCollection);
                return;
            }

            if (previousCollection is not null && previousCollection.FindSimilar(relevantObject, ParentCollection.AcceptableDifference, out _))
            {
                relevantObject.Dispose();
                return;
            }

            relevantObject.DoNotDispose = true;
            Objects.SortedInsert(relevantObject);
            relevantObject.Layer = this;

            if (propagate && NextLayer is not null)
                NextLayer.GenerateNewObjects();
        }

        private void handleSimilarObject(IRelevantObject relevantObject, IRelevantObject similarObject, RelevantObjectCollection? previousCollection)
        {
            similarObject.Consume(relevantObject);
            relevantObject.Dispose();

            if (!similarObject.DoNotDispose && !similarObject.DefinitelyDispose &&
                previousCollection is not null && previousCollection.FindSimilar(similarObject, ParentCollection.AcceptableDifference, out _))
            {
                similarObject.DefinitelyDispose = true;
            }
            else
            {
                similarObject.DoNotDispose = true;
            }
        }

        public RelevantObjectCollection? GetAllPreviousLayersCollection()
        {
            if (PreviousLayer is null) return null;

            var collection = PreviousLayer.GetAllPreviousLayersCollection();
            return collection is null
                ? PreviousLayer.Objects
                : RelevantObjectCollection.Merge(collection, PreviousLayer.Objects);
        }

        public void GenerateNewObjects(bool forcePropagate = false)
        {
            if (GeneratorCollection is null) return;

            var activeGenerators = GeneratorCollection.GetActiveGeneratorsList();
            var allPreviousLayersCollection = GetAllPreviousLayersCollection();

            bool requiresDeep = false;
            for (int i = 0; i < activeGenerators.Count; i++)
            {
                var g = activeGenerators[i];
                if (g.Settings.IsDeep.Value || g.RequiresDeepSearch)
                {
                    requiresDeep = true;
                    break;
                }
            }

            var deepObjects = requiresDeep ? allPreviousLayersCollection : null;

            int initialCount = Objects.GetCount();
            int addedCount = 0;

            resetObjectsForRegeneration();

            for (int i = 0; i < activeGenerators.Count; i++)
            {
                var generator = activeGenerators[i];
                bool useDeep = generator.Settings.IsDeep.Value || generator.RequiresDeepSearch;
                var inputObjects = useDeep
                    ? deepObjects?.GetSubset(generator.Settings.PrimaryPredicateCollection, generator)
                    : PreviousLayer?.Objects?.GetSubset(generator.Settings.PrimaryPredicateCollection, generator);

                if (inputObjects is null) continue;

                executeGenerator(generator, inputObjects, allPreviousLayersCollection, ref addedCount, initialCount);

                if (initialCount + addedCount >= ParentCollection.MaxObjects)
                    break;
            }

            int toDisposeCount = disposeObsoleteObjects();

            if (Objects.GetCount() > ParentCollection.MaxObjects)
                return;

            if (addedCount > 0 || toDisposeCount > 0 || forcePropagate)
                NextLayer?.GenerateNewObjects(forcePropagate);
        }

        private void resetObjectsForRegeneration()
        {
            foreach (var list in Objects.Values)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].IsLocked)
                        continue;

                    list[i].DoNotDispose = false;
                    list[i].Relevancy = 0;
                    if (list[i] is RelevantObject ro)
                        ro.ResetDerivations();
                }
            }
        }

        private void executeGenerator(
            RelevantObjectsGenerator generator,
            RelevantObjectCollection inputObjects,
            RelevantObjectCollection? allPreviousLayersCollection,
            ref int addedCount,
            int initialCount)
        {
            var methodInfos = generator.GetGeneratorMethodInfos();
            int generatorAddedCount = 0;

            foreach (var methodInfo in methodInfos)
            {
                var dependencies = methodInfo.Dependencies;
                if (dependencies.Length > 0 && PreviousLayer is null)
                    continue;

                var parametersList = RelevantObjectPairGenerator.GetParametersList(
                    dependencies, inputObjects, generator.Settings.IsSequential.Value);

                foreach (object[] parameters in parametersList)
                {
                    object? result = methodInfo.Invoke(generator, parameters);
                    if (result is null)
                        continue;

                    var relevantParents = buildParentsSet(parameters);

                    if (result is IRelevantObject single)
                    {
                        linkGeneratedObject(single, relevantParents, generator);
                        Add(single, allPreviousLayersCollection, false);
                        addedCount++;
                        generatorAddedCount++;
                    }
                    else if (result is IRelevantObject[] array)
                    {
                        if (array.Length == 0) continue;

                        linkGeneratedObjects(array, relevantParents, generator);
                        for (int a = 0; a < array.Length; a++)
                            Add(array[a], allPreviousLayersCollection, false);
                        addedCount += array.Length;
                        generatorAddedCount += array.Length;
                    }
                    else
                    {
                        var newObjects = unpackGeneratorResult(result);
                        if (newObjects is null or { Length: 0 })
                            continue;

                        linkGeneratedObjects(newObjects, relevantParents, generator);
                        for (int a = 0; a < newObjects.Length; a++)
                            Add(newObjects[a], allPreviousLayersCollection, false);
                        addedCount += newObjects.Length;
                        generatorAddedCount += newObjects.Length;
                    }

                    if (initialCount + addedCount >= ParentCollection.MaxObjects)
                        return;
                }

                if (initialCount + addedCount >= ParentCollection.MaxObjects)
                    return;
            }
        }

        private static HashSet<IRelevantObject> buildParentsSet(object[] parameters)
        {
            var relevantParents = new HashSet<IRelevantObject>(parameters.Length);
            for (int p = 0; p < parameters.Length; p++)
            {
                if (parameters[p] is IRelevantObject ro)
                    relevantParents.Add(ro);
            }
            return relevantParents;
        }

        private static IRelevantObject[]? unpackGeneratorResult(object? result)
        {
            if (result is null) return null;
            if (result is IRelevantObject single) return [single];
            if (result is IRelevantObject[] array) return array;

            if (result is IReadOnlyList<IRelevantObject> readOnlyList)
            {
                var arr = new IRelevantObject[readOnlyList.Count];
                for (int i = 0; i < readOnlyList.Count; i++)
                    arr[i] = readOnlyList[i];
                return arr;
            }

            if (result is IEnumerable<IRelevantObject> enumerable)
            {
                var list = new List<IRelevantObject>();
                foreach (var item in enumerable)
                    list.Add(item);
                return list.ToArray();
            }

            return null;
        }

        private static bool areAllParentsSelected(HashSet<IRelevantObject> parents)
        {
            if (parents.Count == 0) return false;

            foreach (var p in parents)
            {
                if (!p.IsSelected)
                    return false;
            }

            return true;
        }

        private static void linkGeneratedObject(
            IRelevantObject newObj,
            HashSet<IRelevantObject> relevantParents,
            RelevantObjectsGenerator generator)
        {
            bool allParentsSelected = areAllParentsSelected(relevantParents);
            bool inheritable = generator.Settings.GeneratesInheritable.Value;

            foreach (var relevantParent in relevantParents)
                relevantParent.ChildObjects.Add(newObj);

            newObj.Generator = generator;
            newObj.ParentObjects = relevantParents;
            newObj.IsInheritable = inheritable;
            if (allParentsSelected && shouldPropagateSelection(generator))
                newObj.IsSelected = true;
        }

        private static void linkGeneratedObjects(
            IRelevantObject[] newObjects,
            HashSet<IRelevantObject> relevantParents,
            RelevantObjectsGenerator generator)
        {
            bool allParentsSelected = areAllParentsSelected(relevantParents);
            bool inheritable = generator.Settings.GeneratesInheritable.Value;

            foreach (var relevantParent in relevantParents)
                relevantParent.ChildObjects.UnionWith(newObjects);

            for (int o = 0; o < newObjects.Length; o++)
            {
                var newObj = newObjects[o];
                newObj.Generator = generator;
                newObj.ParentObjects = relevantParents;
                newObj.IsInheritable = inheritable;
                if (allParentsSelected && shouldPropagateSelection(generator))
                    newObj.IsSelected = true;
            }
        }

        private static bool shouldPropagateSelection(RelevantObjectsGenerator generator)
        {
            if (generator.GeneratorType == GeneratorType.Advanced)
                return false;

            if (generator is PerfectCircleBlanketGenerator or SliderPathGenerator)
                return false;

            return generator.GeneratorType == GeneratorType.Basic || generator is LineGenerator;
        }

        private int disposeObsoleteObjects()
        {
            var toDispose = new List<IRelevantObject>();

            foreach (var list in Objects.Values)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var obj = list[i];
                    if (!obj.IsLocked && (obj.DefinitelyDispose || (obj.Generator != null && !obj.DoNotDispose) || obj.Relevancy <= 0))
                        toDispose.Add(obj);
                }
            }

            int toDisposeCount = toDispose.Count;
            for (int i = 0; i < toDispose.Count; i++)
                toDispose[i].Dispose();

            return toDisposeCount;
        }

        public void Remove(IEnumerable<IRelevantObject> relevantObjects, bool propagate = true)
        {
            foreach (var relevantObject in relevantObjects)
                Remove(relevantObject, propagate);
        }

        public void Remove(IRelevantObject relevantObject, bool propagate = true)
        {
            Objects.RemoveRelevantObject(relevantObject);

            if (!propagate || relevantObject.ChildObjects is null)
                return;

            foreach (var child in relevantObject.ChildObjects)
                child.Layer?.Remove(child);
        }

        public void Clear(bool clearLocked = false)
        {
            var toDispose = new List<IRelevantObject>();
            var locked = clearLocked ? null : new List<IRelevantObject>();

            foreach (var list in Objects.Values)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var obj = list[i];
                    if (!clearLocked && obj.IsLocked)
                        locked!.Add(obj);
                    else
                        toDispose.Add(obj);
                }
            }

            Objects.Clear();

            for (int i = 0; i < toDispose.Count; i++)
                toDispose[i].Dispose();

            if (locked is not null)
            {
                for (int i = 0; i < locked.Count; i++)
                    Objects.SortedInsert(locked[i]);
            }
        }

        public void ClearLockedObjects()
        {
            var locked = new List<IRelevantObject>();
            foreach (var list in Objects.Values)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].IsLocked)
                        locked.Add(list[i]);
                }
            }

            for (int i = 0; i < locked.Count; i++)
                locked[i].Dispose();
        }

        private static bool isValidObject(IRelevantObject obj)
        {
            switch (obj)
            {
                case RelevantPoint pt:
                    return GeometryMathExtensions.IsFinite(pt.Child) &&
                           System.Math.Abs(pt.Child.X) <= 10000 && System.Math.Abs(pt.Child.Y) <= 10000;

                case RelevantLine line:
                    return GeometryMathExtensions.IsFinite(line.Child.PositionVector, line.Child.DirectionVector) &&
                           line.Child.DirectionVector.LengthSquared >= 1e-6f &&
                           System.Math.Abs(line.Child.PositionVector.X) <= 10000 && System.Math.Abs(line.Child.PositionVector.Y) <= 10000;

                case RelevantCircle circle:
                    return GeometryMathExtensions.IsFinite(circle.Child.Centre) &&
                           double.IsFinite(circle.Child.Radius) && circle.Child.Radius is > 0 and <= 10000 &&
                           System.Math.Abs(circle.Child.Centre.X) <= 10000 && System.Math.Abs(circle.Child.Centre.Y) <= 10000;

                case RelevantHitObject ho:
                    return GeometryMathExtensions.IsFinite(ho.Position);

                default:
                    return true;
            }
        }
    }
}
