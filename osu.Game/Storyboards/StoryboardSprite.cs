// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Graphics;
using osu.Game.Storyboards.Commands;
using osu.Game.Storyboards.Drawables;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Storyboards
{
    public class StoryboardSprite : IStoryboardElementWithDuration
    {
        [ThreadStatic]
        private static List<(IStoryboardCommand Command, int Order)>? transform_scratch_buffer;

        [ThreadStatic]
        private static bool transform_scratch_in_use;

        public readonly List<StoryboardLoopingGroup> LoopingGroups = new List<StoryboardLoopingGroup>();
        public readonly List<StoryboardTriggerGroup> TriggerGroups = new List<StoryboardTriggerGroup>();

        public StoryboardElementSource Source { get; }
        public string Path { get; }
        public virtual bool IsDrawable => HasCommands;

        public Anchor Origin;
        public Vector2 InitialPosition;

        public readonly StoryboardCommandGroup Commands = new StoryboardCommandGroup();

        public virtual double StartTime
        {
            get
            {
                // Users that are crafting storyboards using raw osb scripting or external tools may create alpha events far before the actual display time
                // of sprites.
                //
                // To make sure lifetime optimisations work as efficiently as they can, let's locally find the first time a sprite becomes visible.
                StoryboardCommand<float>? firstAlpha = null;
                StoryboardCommand<float>? firstRealAlpha = null;

                var alphaList = Commands.Alpha;
                for (int i = 0; i < alphaList.Count; i++)
                {
                    var command = alphaList[i];
                    if (firstAlpha == null || command.StartTime < firstAlpha.StartTime)
                        firstAlpha = command;

                    if (command.StartValue > 0 || command.EndValue > 0)
                    {
                        if (firstRealAlpha == null || command.StartTime < firstRealAlpha.StartTime)
                            firstRealAlpha = command;
                        break;
                    }
                }

                for (int g = 0; g < LoopingGroups.Count; g++)
                {
                    var loopAlpha = LoopingGroups[g].Alpha;
                    for (int i = 0; i < loopAlpha.Count; i++)
                    {
                        var command = loopAlpha[i];
                        if (firstAlpha == null || command.StartTime < firstAlpha.StartTime)
                            firstAlpha = command;

                        if (command.StartValue > 0 || command.EndValue > 0)
                        {
                            if (firstRealAlpha == null || command.StartTime < firstRealAlpha.StartTime)
                                firstRealAlpha = command;
                            break;
                        }
                    }
                }

                // Special care is given to cases where there's one or more no-op transforms (ie transforming from alpha 0 to alpha 0).
                // - If a 0->0 transform exists, we still need to check it to ensure the absolute first start value is non-visible.
                // - After ascertaining this, we then check the first non-noop transform to get the true start lifetime.
                if (firstAlpha != null && firstAlpha.StartValue == 0 && firstRealAlpha != null)
                    return firstRealAlpha.StartTime;

                return EarliestTransformTime;
            }
        }

        public double EarliestTransformTime
        {
            get
            {
                // If we got to this point, either no alpha commands were present, or the earliest had a non-zero start value.
                // The sprite's StartTime will be determined by the earliest command, regardless of type.
                double earliestStartTime = Commands.StartTime;
                for (int i = 0; i < LoopingGroups.Count; i++)
                    earliestStartTime = Math.Min(earliestStartTime, LoopingGroups[i].StartTime);
                return earliestStartTime;
            }
        }

        public double EndTime
        {
            get
            {
                double latestEndTime = Commands.EndTime;

                for (int i = 0; i < LoopingGroups.Count; i++)
                    latestEndTime = Math.Max(latestEndTime, LoopingGroups[i].EndTime);

                return latestEndTime;
            }
        }

        public double EndTimeForDisplay
        {
            get
            {
                double latestEndTime = Commands.EndTime;

                for (int i = 0; i < LoopingGroups.Count; i++)
                {
                    var l = LoopingGroups[i];
                    latestEndTime = Math.Max(latestEndTime, l.StartTime + l.Duration * l.TotalIterations);
                }

                return latestEndTime;
            }
        }

        public bool HasCommands
        {
            get
            {
                if (Commands.HasCommands)
                    return true;

                for (int i = 0; i < LoopingGroups.Count; i++)
                {
                    if (LoopingGroups[i].HasCommands)
                        return true;
                }

                return false;
            }
        }

        public StoryboardSprite(StoryboardElementSource source, string path, Anchor origin, Vector2 initialPosition)
        {
            Source = source;
            Path = path;
            Origin = origin;
            InitialPosition = initialPosition;
        }

        public virtual Drawable CreateDrawable() => new DrawableStoryboardSprite(this);

        public StoryboardLoopingGroup AddLoopingGroup(double loopStartTime, int repeatCount)
        {
            var loop = new StoryboardLoopingGroup(loopStartTime, repeatCount);
            LoopingGroups.Add(loop);
            return loop;
        }

        public StoryboardTriggerGroup AddTriggerGroup(string triggerName, double startTime, double endTime, int groupNumber)
        {
            var trigger = new StoryboardTriggerGroup(triggerName, startTime, endTime, groupNumber);
            TriggerGroups.Add(trigger);
            return trigger;
        }

        public void ApplyTransforms<TDrawable>(TDrawable drawable, StoryboardTriggerController triggerController)
            where TDrawable : Drawable, IFlippable, IVectorScalable
        {
            // Fast path: single populated channel with no looping groups (already sorted chronologically).
            if (LoopingGroups.Count == 0 && Commands.TryGetSingleChannel() is { } singleChannel)
            {
                int count = singleChannel.Count;

                if (count > 0)
                {
                    singleChannel[0].ApplyInitialValue(drawable);

                    for (int i = 0; i < count; i++)
                    {
                        var command = singleChannel[i];
                        using (drawable.BeginAbsoluteSequence(command.StartTime))
                            command.ApplyTransforms(drawable);
                    }
                }
            }
            else if (HasCommands)
            {
                // For performance reasons, we need to apply the commands in chronological order.
                // Not doing so will cause many functions to be interleaved, resulting in O(n^2) complexity.
                bool useScratch = !transform_scratch_in_use;
                List<(IStoryboardCommand Command, int Order)> buffer;

                if (useScratch)
                {
                    transform_scratch_in_use = true;
                    buffer = transform_scratch_buffer ??= new List<(IStoryboardCommand Command, int Order)>(32);
                    buffer.Clear();
                }
                else
                {
                    buffer = new List<(IStoryboardCommand Command, int Order)>(32);
                }

                try
                {
                    Commands.CopyAllCommandsTo(buffer);

                    for (int i = 0; i < LoopingGroups.Count; i++)
                        LoopingGroups[i].CopyAllCommandsTo(buffer);

                    if (buffer.Count > 1)
                    {
                        buffer.Sort(static (a, b) =>
                        {
                            int cmp = a.Command.StartTime.CompareTo(b.Command.StartTime);
                            return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
                        });
                    }

                    int appliedPropertyMask = 0;
                    HashSet<string>? customAppliedProperties = null;

                    for (int i = 0; i < buffer.Count; i++)
                    {
                        var command = buffer[i].Command;
                        int propertyBit = command is StoryboardCommand<float> sf ? sf.PropertyBit
                            : command is StoryboardCommand<Vector2> sv ? sv.PropertyBit
                            : command is StoryboardCommand<Color4> sc ? sc.PropertyBit
                            : command is StoryboardCommand<bool> sb ? sb.PropertyBit
                            : command is StoryboardCommand<BlendingParameters> sbp ? sbp.PropertyBit
                            : -1;

                        bool isFirstForProperty;

                        if (propertyBit >= 0)
                        {
                            int bitMask = 1 << propertyBit;
                            isFirstForProperty = (appliedPropertyMask & bitMask) == 0;
                            appliedPropertyMask |= bitMask;
                        }
                        else
                        {
                            customAppliedProperties ??= new HashSet<string>();
                            isFirstForProperty = customAppliedProperties.Add(command.PropertyName);
                        }

                        if (isFirstForProperty)
                            command.ApplyInitialValue(drawable);

                        using (drawable.BeginAbsoluteSequence(command.StartTime))
                            command.ApplyTransforms(drawable);
                    }
                }
                finally
                {
                    if (useScratch)
                    {
                        buffer.Clear();
                        transform_scratch_in_use = false;
                    }
                }
            }

            for (int i = 0; i < TriggerGroups.Count; i++)
                triggerController.Bind(drawable, TriggerGroups[i]);
        }
    }
}
