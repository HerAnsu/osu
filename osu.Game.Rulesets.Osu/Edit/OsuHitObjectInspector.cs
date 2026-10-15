// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Diagnostics;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Edit.Compose.Components;

namespace osu.Game.Rulesets.Osu.Edit
{
    public partial class OsuHitObjectInspector : HitObjectInspector
    {
        private readonly OsuDistanceSnapProvider snapProvider;

        public OsuHitObjectInspector(OsuDistanceSnapProvider snapProvider)
        {
            this.snapProvider = snapProvider;
        }

        protected override void AddInspectorValues(IReadOnlyList<HitObject> objects)
        {
            base.AddInspectorValues(objects);

            if (objects.Count > 0)
            {
                var firstInSelection = (OsuHitObject)objects[0];
                var lastInSelection = (OsuHitObject)objects[0];
                double minStartTime = double.IsFinite(firstInSelection.StartTime) ? firstInSelection.StartTime : double.PositiveInfinity;
                double maxEndTime = double.IsFinite(firstInSelection.GetEndTime()) ? firstInSelection.GetEndTime() : double.NegativeInfinity;

                for (int i = 1; i < objects.Count; i++)
                {
                    var ho = (OsuHitObject)objects[i];
                    if (double.IsFinite(ho.StartTime) && ho.StartTime < minStartTime)
                    {
                        minStartTime = ho.StartTime;
                        firstInSelection = ho;
                    }

                    double end = ho.GetEndTime();
                    if (double.IsFinite(end) && end > maxEndTime)
                    {
                        maxEndTime = end;
                        lastInSelection = ho;
                    }
                }

                Debug.Assert(firstInSelection != null && lastInSelection != null);

                var allObjects = EditorBeatmap.HitObjects;
                int total = allObjects.Count;
                OsuHitObject? precedingObject = null;
                OsuHitObject? nextObject = null;

                if (total > 0)
                {
                    // Binary search for earliest index matching firstInSelection.StartTime
                    int low = 0, high = total - 1, startIndex = total;
                    while (low <= high)
                    {
                        int mid = low + ((high - low) >> 1);
                        if (allObjects[mid].StartTime >= firstInSelection.StartTime)
                        {
                            startIndex = mid;
                            high = mid - 1;
                        }
                        else
                        {
                            low = mid + 1;
                        }
                    }

                    // Scan backward to find preceding object ending before selection starts
                    for (int i = System.Math.Min(startIndex - 1, total - 1); i >= 0; i--)
                    {
                        if (allObjects[i] is OsuHitObject candidate && candidate.GetEndTime() < firstInSelection.StartTime)
                        {
                            precedingObject = candidate;
                            break;
                        }
                    }

                    // Binary search for first object starting after selection ends
                    double targetTime = lastInSelection.GetEndTime();
                    low = 0;
                    high = total - 1;
                    int nextIndex = total;
                    while (low <= high)
                    {
                        int mid = low + ((high - low) >> 1);
                        if (allObjects[mid].StartTime > targetTime)
                        {
                            nextIndex = mid;
                            high = mid - 1;
                        }
                        else
                        {
                            low = mid + 1;
                        }
                    }

                    if (nextIndex < total && allObjects[nextIndex] is OsuHitObject nextCandidate)
                        nextObject = nextCandidate;
                }

                if (precedingObject != null && precedingObject is not Spinner)
                {
                    AddHeader("From previous");
                    float distance = (firstInSelection.StackedPosition - precedingObject.StackedEndPosition).Length;
                    string distStr = float.IsFinite(distance) ? $"{distance:#,0.##}px" : "0px";
                    AddValue($"{snapProvider.ReadCurrentDistanceSnap(precedingObject, firstInSelection):N2}x ({distStr})");
                }

                if (nextObject != null && nextObject is not Spinner)
                {
                    AddHeader("To next");
                    float distance = (nextObject.StackedPosition - lastInSelection.StackedEndPosition).Length;
                    string distStr = float.IsFinite(distance) ? $"{distance:#,0.##}px" : "0px";
                    AddValue($"{snapProvider.ReadCurrentDistanceSnap(lastInSelection, nextObject):N2}x ({distStr})");
                }
            }
        }
    }
}
