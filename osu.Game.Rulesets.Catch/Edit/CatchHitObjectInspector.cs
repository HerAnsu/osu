// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.Catch.Objects;
using osu.Game.Rulesets.Objects;
using osu.Game.Screens.Edit.Compose.Components;

namespace osu.Game.Rulesets.Catch.Edit
{
    public partial class CatchHitObjectInspector(CatchDistanceSnapProvider snapProvider) : HitObjectInspector
    {
        protected override void AddInspectorValues(IReadOnlyList<HitObject> objects)
        {
            base.AddInspectorValues(objects);

            if (objects.Count > 0)
            {
                HitObject firstSelectedHitObject = objects[0];
                HitObject lastSelectedHitObject = objects[0];
                double minStart = double.IsFinite(firstSelectedHitObject.StartTime) ? firstSelectedHitObject.StartTime : double.PositiveInfinity;
                double maxEnd = double.IsFinite(firstSelectedHitObject.GetEndTime()) ? firstSelectedHitObject.GetEndTime() : double.NegativeInfinity;

                for (int i = 1; i < objects.Count; i++)
                {
                    var ho = objects[i];
                    if (double.IsFinite(ho.StartTime) && ho.StartTime < minStart)
                    {
                        minStart = ho.StartTime;
                        firstSelectedHitObject = ho;
                    }

                    double end = ho.GetEndTime();
                    if (double.IsFinite(end) && end > maxEnd)
                    {
                        maxEnd = end;
                        lastSelectedHitObject = ho;
                    }
                }

                var allObjects = EditorBeatmap.HitObjects;
                int total = allObjects.Count;
                HitObject? precedingObject = null;
                HitObject? nextObject = null;

                if (total > 0)
                {
                    // Binary search for earliest index matching firstSelectedHitObject.StartTime
                    int low = 0, high = total - 1, startIndex = total;
                    while (low <= high)
                    {
                        int mid = low + ((high - low) >> 1);
                        if (allObjects[mid].StartTime >= firstSelectedHitObject.StartTime)
                        {
                            startIndex = mid;
                            high = mid - 1;
                        }
                        else
                        {
                            low = mid + 1;
                        }
                    }

                    for (int i = System.Math.Min(startIndex - 1, total - 1); i >= 0; i--)
                    {
                        var candidate = allObjects[i];
                        if (candidate.GetEndTime() < firstSelectedHitObject.StartTime)
                        {
                            precedingObject = candidate;
                            break;
                        }
                    }

                    double targetTime = lastSelectedHitObject.GetEndTime();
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

                    if (nextIndex < total)
                        nextObject = allObjects[nextIndex];
                }

                if (precedingObject != null && precedingObject is not BananaShower)
                {
                    double previousSnap = snapProvider.ReadCurrentDistanceSnap(precedingObject, firstSelectedHitObject);
                    AddHeader("From previous");
                    AddValue($"{previousSnap:#,0.##}x");
                }

                if (nextObject != null && nextObject is not BananaShower)
                {
                    double nextSnap = snapProvider.ReadCurrentDistanceSnap(lastSelectedHitObject, nextObject);
                    AddHeader("To next");
                    AddValue($"{nextSnap:#,0.##}x");
                }
            }
        }
    }
}
