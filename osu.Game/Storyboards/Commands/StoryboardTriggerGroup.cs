// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;

namespace osu.Game.Storyboards.Commands
{
    public class StoryboardTriggerGroup : StoryboardCommandGroup
    {
        public string TriggerName;
        public double TriggerStartTime;
        public double TriggerEndTime;
        public int GroupNumber;

        private IStoryboardCommand[]? sortedCommandsCache;
        private int cachedCommandCount = -1;

        public StoryboardTriggerGroup(string triggerName, double startTime, double endTime, int groupNumber)
        {
            TriggerName = triggerName;
            TriggerStartTime = startTime;
            TriggerEndTime = endTime;
            GroupNumber = groupNumber;
        }

        public bool ActiveAt(double time) => TriggerStartTime <= time && time <= TriggerEndTime;

        internal IStoryboardCommand[] GetSortedCommands()
        {
            int count = TotalCommandCount;
            if (count == 0)
                return Array.Empty<IStoryboardCommand>();

            if (sortedCommandsCache != null && cachedCommandCount == count)
                return sortedCommandsCache;

            var list = new List<(IStoryboardCommand Command, int Order)>(count);
            CopyAllCommandsTo(list);

            if (list.Count > 1)
            {
                list.Sort(static (a, b) =>
                {
                    int cmp = a.Command.StartTime.CompareTo(b.Command.StartTime);
                    return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
                });
            }

            var result = new IStoryboardCommand[list.Count];
            for (int i = 0; i < result.Length; i++)
                result[i] = list[i].Command;

            cachedCommandCount = count;
            return sortedCommandsCache = result;
        }

        public override string ToString()
            => $"{TriggerName} {TriggerStartTime} -> {TriggerEndTime} ({GroupNumber})";
    }
}
