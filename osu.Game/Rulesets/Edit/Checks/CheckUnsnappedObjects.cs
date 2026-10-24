// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Game.Rulesets.Edit.Checks.Components;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;

namespace osu.Game.Rulesets.Edit.Checks
{
    public class CheckUnsnappedObjects : ICheck
    {
        public const double UNSNAP_MS_THRESHOLD = 2;

        public CheckMetadata Metadata { get; } = new CheckMetadata(CheckCategory.Timing, "Unsnapped hitobjects");

        public IEnumerable<IssueTemplate> PossibleTemplates => new IssueTemplate[]
        {
            new IssueTemplateLargeUnsnap(this),
            new IssueTemplateSmallUnsnap(this)
        };

        public IEnumerable<Issue> Run(BeatmapVerifierContext context)
        {
            var controlPointInfo = context.CurrentDifficulty.Playable.ControlPointInfo;

            foreach (var hitobject in context.CurrentDifficulty.Playable.HitObjects)
            {
                double startSnappedTime = controlPointInfo.GetClosestSnappedTime(hitobject.StartTime);
                double startUnsnap = hitobject.StartTime - startSnappedTime;
                string startPostfix = hitobject is IHasDuration ? "start" : "";
                foreach (var issue in getUnsnapIssues(hitobject, startUnsnap, hitobject.StartTime, startPostfix))
                    yield return issue;

                // When sliders have repeats, fractional SV / length rounding errors on a single span (< 1 ms)
                // accumulate across repeats (e.g. 5 spans * 0.4 ms = 2.0 ms), which would falsely trigger
                // unsnap warnings for properly snapped sliders (see #36165).
                double? singleSpanError = null;

                if (hitobject is IHasRepeats hasRepeats)
                {
                    double spanDuration = hasRepeats.Duration / (hasRepeats.RepeatCount + 1);
                    double firstSpanEndTime = hitobject.StartTime + spanDuration;
                    double firstSpanSnappedTime = controlPointInfo.GetClosestSnappedTime(firstSpanEndTime);
                    double nominalSpanDuration = firstSpanSnappedTime - startSnappedTime;

                    if (nominalSpanDuration > 0)
                    {
                        double error = spanDuration - nominalSpanDuration;
                        if (Math.Abs(error) < 1.0)
                            singleSpanError = error;
                    }

                    for (int repeatIndex = 0; repeatIndex < hasRepeats.RepeatCount; ++repeatIndex)
                    {
                        double repeatTime = hitobject.StartTime + spanDuration * (repeatIndex + 1);
                        double repeatUnsnap = repeatTime - controlPointInfo.GetClosestSnappedTime(repeatTime);

                        int spanIndex = repeatIndex + 1;
                        if (singleSpanError != null && Math.Abs(startUnsnap) < 1.0)
                        {
                            double expectedAccumulatedUnsnap = startUnsnap + spanIndex * singleSpanError.Value;
                            if (Math.Abs(repeatUnsnap - expectedAccumulatedUnsnap) < 1.0)
                                continue;
                        }

                        foreach (var issue in getUnsnapIssues(hitobject, repeatUnsnap, repeatTime, "repeat"))
                            yield return issue;
                    }
                }

                if (hitobject is IHasDuration hasDuration)
                {
                    double endUnsnap = hasDuration.EndTime - controlPointInfo.GetClosestSnappedTime(hasDuration.EndTime);

                    bool isAccumulatedSVDrift = hitobject is IHasRepeats repeats
                        && singleSpanError != null
                        && Math.Abs(startUnsnap) < 1.0
                        && Math.Abs(endUnsnap - (startUnsnap + (repeats.RepeatCount + 1) * singleSpanError.Value)) < 1.0;

                    if (!isAccumulatedSVDrift)
                    {
                        foreach (var issue in getUnsnapIssues(hitobject, endUnsnap, hasDuration.EndTime, "end"))
                            yield return issue;
                    }
                }
            }
        }

        private IEnumerable<Issue> getUnsnapIssues(HitObject hitobject, double unsnap, double time, string postfix = "")
        {
            if (Math.Abs(unsnap) >= UNSNAP_MS_THRESHOLD)
                yield return new IssueTemplateLargeUnsnap(this).Create(hitobject, unsnap, time, postfix);
            else if (Math.Abs(unsnap) >= 1)
                yield return new IssueTemplateSmallUnsnap(this).Create(hitobject, unsnap, time, postfix);

            // We don't care about unsnaps < 1 ms, as all object ends have these due to the way SV works.
        }

        public abstract class IssueTemplateUnsnap : IssueTemplate
        {
            protected IssueTemplateUnsnap(ICheck check, IssueType type)
                : base(check, type, "{0} is unsnapped by {1:0.##} ms.")
            {
            }

            public Issue Create(HitObject hitobject, double unsnap, double time, string postfix = "")
            {
                string objectName = hitobject.GetType().Name;
                if (!string.IsNullOrEmpty(postfix))
                    objectName += " " + postfix;

                return new Issue(hitobject, this, objectName, unsnap) { Time = time };
            }
        }

        public class IssueTemplateLargeUnsnap : IssueTemplateUnsnap
        {
            public IssueTemplateLargeUnsnap(ICheck check)
                : base(check, IssueType.Problem)
            {
            }
        }

        public class IssueTemplateSmallUnsnap : IssueTemplateUnsnap
        {
            public IssueTemplateSmallUnsnap(ICheck check)
                : base(check, IssueType.Negligible)
            {
            }
        }
    }
}
