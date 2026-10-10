// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Objects;

using osu.Game.Rulesets.Osu.Edit.MappingTools.Util;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Overlay
{
    /// <summary>
    /// Helper service responsible for temporal filtering, visible object collection,
    /// and deduplicated selection combination of <see cref="OsuHitObject"/> instances
    /// for the Geometry Dashboard editor overlay.
    /// </summary>
    public static class GeometryHitObjectCollector
    {
        public static List<OsuHitObject> CombineSelections(List<OsuHitObject> primary, List<OsuHitObject> additional)
            => HitObjectTemporalUtils.CombineSelections(primary, additional);

        public static List<OsuHitObject> GetRecentHitObjects(List<OsuHitObject> allHitObjects, double currentTime, int count, double maxLifespanMs = 2000.0)
            => HitObjectTemporalUtils.GetRecentHitObjects(allHitObjects, currentTime, count, maxLifespanMs);

        public static List<OsuHitObject> GetVisibleHitObjects(List<OsuHitObject> allHitObjects, double currentTime, double maxLifespanMs = 800.0)
            => HitObjectTemporalUtils.GetVisibleHitObjects(allHitObjects, currentTime, maxLifespanMs);

        /// <summary>
        /// Determines whether a geometric object or any of its derivation parents
        /// originated from one of the specified target hit objects.
        /// Uses iterative depth-first traversal with cycle detection to prevent stack overflows.
        /// </summary>
        public static bool DependsOnAny(IRelevantObject? obj, HashSet<OsuHitObject>? targetHitObjects)
        {
            if (obj is null || targetHitObjects is null || targetHitObjects.Count == 0)
                return false;

            var visited = new HashSet<IRelevantObject>();
            var stack = new Stack<IRelevantObject>();
            stack.Push(obj);

            while (stack.Count > 0)
            {
                var current = stack.Pop();
                if (!visited.Add(current))
                    continue;

                if (current is RelevantHitObject rho)
                {
                    if (rho.HitObject is not null && targetHitObjects.Contains(rho.HitObject))
                        return true;
                }

                if (current.ParentObjects is { Count: > 0 })
                {
                    foreach (var parent in current.ParentObjects)
                    {
                        if (parent is not null && !visited.Contains(parent))
                            stack.Push(parent);
                    }
                }
            }

            return false;
        }
    }
}
