// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure
{
    public class LayerCollection
    {
        public List<RelevantObjectLayer> ObjectLayers { get; } = [];

        public RelevantObjectsGeneratorCollection AllGenerators { get; }

        public double AcceptableDifference { get; set; }

        public int MaxObjects => 1000;

        public LayerCollection(RelevantObjectsGeneratorCollection generators, double acceptableDifference = 2.0)
        {
            AllGenerators = generators;
            AcceptableDifference = acceptableDifference;

            // Root layer (HitObjects)
            ObjectLayers.Add(new RelevantObjectLayer(this, null));
        }

        public void SetInceptionLevel(int inceptionLevel)
        {
            if (inceptionLevel < 1)
                throw new ArgumentException("Inception level cannot be less than 1.", nameof(inceptionLevel));

            if (ObjectLayers.Count < inceptionLevel)
                addLayers(inceptionLevel - ObjectLayers.Count);
            else if (ObjectLayers.Count > inceptionLevel)
                removeLayers(ObjectLayers.Count - inceptionLevel);
        }

        private void addLayers(int count)
        {
            for (int i = 0; i < count; i++)
            {
                var lastLayer = ObjectLayers[^1];
                var newLayer = new RelevantObjectLayer(this, AllGenerators) { PreviousLayer = lastLayer };
                lastLayer.NextLayer = newLayer;
                ObjectLayers.Add(newLayer);

                newLayer.GenerateNewObjects();
            }
        }

        private void removeLayers(int count)
        {
            for (int i = 0; i < count; i++)
            {
                var layerToRemove = ObjectLayers[^1];
                var lockedObjects = new List<IRelevantObject>();
                foreach (var list in layerToRemove.Objects.Values)
                {
                    for (int j = 0; j < list.Count; j++)
                    {
                        if (list[j].IsLocked)
                            lockedObjects.Add(list[j]);
                    }
                }

                if (lockedObjects.Count > 0 && ObjectLayers.Count > 1)
                {
                    var rootLayer = GetRootLayer();
                    for (int j = 0; j < lockedObjects.Count; j++)
                    {
                        var locked = lockedObjects[j];
                        layerToRemove.Remove(locked, false);
                        rootLayer.Add(locked, false);
                    }
                }

                layerToRemove.Clear(true);
                layerToRemove.PreviousLayer = null;
                layerToRemove.NextLayer = null;
                ObjectLayers.RemoveAt(ObjectLayers.Count - 1);
                if (ObjectLayers.Count > 0)
                    ObjectLayers[^1].NextLayer = null;
            }
        }

        public void Clear(bool clearLocked = false)
        {
            for (int i = 0; i < ObjectLayers.Count; i++)
                ObjectLayers[i].Clear(clearLocked);
        }

        public void ClearLockedObjects()
        {
            for (int i = 0; i < ObjectLayers.Count; i++)
                ObjectLayers[i].ClearLockedObjects();
        }

        public int GetLockedObjectsCount()
        {
            int count = 0;
            for (int i = 0; i < ObjectLayers.Count; i++)
            {
                foreach (var list in ObjectLayers[i].Objects.Values)
                {
                    for (int j = 0; j < list.Count; j++)
                    {
                        if (list[j].IsLocked)
                            count++;
                    }
                }
            }
            return count;
        }

        public IEnumerable<IRelevantObject> GetAllRelevantObjects()
        {
            for (int i = 0; i < ObjectLayers.Count; i++)
            {
                foreach (var list in ObjectLayers[i].Objects.Values)
                {
                    for (int j = 0; j < list.Count; j++)
                        yield return list[j];
                }
            }
        }

        public IEnumerable<IRelevantDrawable> GetAllRelevantDrawables()
        {
            for (int i = 0; i < ObjectLayers.Count; i++)
            {
                foreach (var list in ObjectLayers[i].Objects.Values)
                {
                    for (int j = 0; j < list.Count; j++)
                    {
                        if (list[j] is IRelevantDrawable drawable)
                            yield return drawable;
                    }
                }
            }
        }

        public RelevantObjectLayer GetRootLayer() => ObjectLayers[0];

        public IEnumerable<RelevantHitObject> GetRootRelevantHitObjects()
        {
            if (!GetRootLayer().Objects.TryGetValue(typeof(RelevantHitObject), out var list))
                yield break;

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is RelevantHitObject rho)
                    yield return rho;
            }
        }
    }
}
