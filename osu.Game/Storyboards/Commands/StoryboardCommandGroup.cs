// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using osu.Framework.Graphics;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Storyboards.Commands
{
    public class StoryboardCommandGroup
    {
        // Each channel slot stores either:
        // - null (no commands)
        // - StoryboardCommand<T> directly (single command — avoids List<T> + backing array allocation)
        // - List<StoryboardCommand<T>> (2+ commands, lazily sorted on read if added out of order)
        private object? x;

        public IReadOnlyList<StoryboardCommand<float>> X => getSorted<float>(x, 0);

        private object? y;

        public IReadOnlyList<StoryboardCommand<float>> Y => getSorted<float>(y, 1);

        private object? scale;

        public IReadOnlyList<StoryboardCommand<float>> Scale => getSorted<float>(scale, 2);

        private object? vectorScale;

        public IReadOnlyList<StoryboardCommand<Vector2>> VectorScale => getSorted<Vector2>(vectorScale, 3);

        private object? rotation;

        public IReadOnlyList<StoryboardCommand<float>> Rotation => getSorted<float>(rotation, 4);

        private object? colour;

        public IReadOnlyList<StoryboardCommand<Color4>> Colour => getSorted<Color4>(colour, 5);

        private object? alpha;

        public IReadOnlyList<StoryboardCommand<float>> Alpha => getSorted<float>(alpha, 6);

        private object? blendingParameters;

        public IReadOnlyList<StoryboardCommand<BlendingParameters>> BlendingParameters => getSorted<BlendingParameters>(blendingParameters, 7);

        private object? flipH;

        public IReadOnlyList<StoryboardCommand<bool>> FlipH => getSorted<bool>(flipH, 8);

        private object? flipV;

        public IReadOnlyList<StoryboardCommand<bool>> FlipV => getSorted<bool>(flipV, 9);

        private ushort populatedMask;
        private ushort dirtySortMask;

        /// <summary>
        /// Returns the earliest start time of the commands added to this group.
        /// </summary>
        [JsonIgnore]
        public double StartTime { get; private set; } = double.MaxValue;

        /// <summary>
        /// Returns the latest end time of the commands added to this group.
        /// </summary>
        [JsonIgnore]
        public double EndTime { get; private set; } = double.MinValue;

        [JsonIgnore]
        public double Duration => EndTime - StartTime;

        [JsonIgnore]
        public bool HasCommands { get; private set; }

        [JsonIgnore]
        internal int TotalCommandCount
        {
            get
            {
                if (!HasCommands)
                    return 0;

                int count = 0;
                if (x != null) count += getCount<float>(x);
                if (y != null) count += getCount<float>(y);
                if (scale != null) count += getCount<float>(scale);
                if (vectorScale != null) count += getCount<Vector2>(vectorScale);
                if (rotation != null) count += getCount<float>(rotation);
                if (colour != null) count += getCount<Color4>(colour);
                if (alpha != null) count += getCount<float>(alpha);
                if (blendingParameters != null) count += getCount<BlendingParameters>(blendingParameters);
                if (flipH != null) count += getCount<bool>(flipH);
                if (flipV != null) count += getCount<bool>(flipV);
                return count;
            }
        }

        private static int getCount<T>(object slot)
            => slot is List<StoryboardCommand<T>> list ? list.Count : 1;

        public IEnumerable<IStoryboardCommand> AllCommands
        {
            get
            {
                if (!HasCommands)
                    yield break;

                if (x != null) foreach (var c in getSorted<float>(x, 0)) yield return c;
                if (y != null) foreach (var c in getSorted<float>(y, 1)) yield return c;
                if (scale != null) foreach (var c in getSorted<float>(scale, 2)) yield return c;
                if (vectorScale != null) foreach (var c in getSorted<Vector2>(vectorScale, 3)) yield return c;
                if (rotation != null) foreach (var c in getSorted<float>(rotation, 4)) yield return c;
                if (colour != null) foreach (var c in getSorted<Color4>(colour, 5)) yield return c;
                if (alpha != null) foreach (var c in getSorted<float>(alpha, 6)) yield return c;
                if (blendingParameters != null) foreach (var c in getSorted<BlendingParameters>(blendingParameters, 7)) yield return c;
                if (flipH != null) foreach (var c in getSorted<bool>(flipH, 8)) yield return c;
                if (flipV != null) foreach (var c in getSorted<bool>(flipV, 9)) yield return c;
            }
        }

        internal IReadOnlyList<IStoryboardCommand>? TryGetSingleChannel()
        {
            if (populatedMask == 0 || (populatedMask & (populatedMask - 1)) != 0)
                return null;

            return populatedMask switch
            {
                1 << 0 => getSorted<float>(x, 0),
                1 << 1 => getSorted<float>(y, 1),
                1 << 2 => getSorted<float>(scale, 2),
                1 << 3 => getSorted<Vector2>(vectorScale, 3),
                1 << 4 => getSorted<float>(rotation, 4),
                1 << 5 => getSorted<Color4>(colour, 5),
                1 << 6 => getSorted<float>(alpha, 6),
                1 << 7 => getSorted<BlendingParameters>(blendingParameters, 7),
                1 << 8 => getSorted<bool>(flipH, 8),
                1 << 9 => getSorted<bool>(flipV, 9),
                _ => null
            };
        }

        internal void CopyAllCommandsTo(List<(IStoryboardCommand Command, int Order)> destination)
        {
            if (!HasCommands)
                return;

            if (x != null) appendSlot<float>(destination, x, 0);
            if (y != null) appendSlot<float>(destination, y, 1);
            if (scale != null) appendSlot<float>(destination, scale, 2);
            if (vectorScale != null) appendSlot<Vector2>(destination, vectorScale, 3);
            if (rotation != null) appendSlot<float>(destination, rotation, 4);
            if (colour != null) appendSlot<Color4>(destination, colour, 5);
            if (alpha != null) appendSlot<float>(destination, alpha, 6);
            if (blendingParameters != null) appendSlot<BlendingParameters>(destination, blendingParameters, 7);
            if (flipH != null) appendSlot<bool>(destination, flipH, 8);
            if (flipV != null) appendSlot<bool>(destination, flipV, 9);
        }

        private void appendSlot<T>(List<(IStoryboardCommand Command, int Order)> destination, object slot, int bit)
        {
            if (slot is StoryboardCommand<T> single)
            {
                destination.Add((single, destination.Count));
                return;
            }

            var list = (List<StoryboardCommand<T>>)slot;
            int mask = 1 << bit;

            if ((dirtySortMask & mask) != 0)
            {
                list.Sort();
                dirtySortMask &= (ushort)~mask;
            }

            for (int i = 0; i < list.Count; i++)
                destination.Add((list[i], destination.Count));
        }

        private IReadOnlyList<StoryboardCommand<T>> getSorted<T>(object? slot, int bit)
        {
            if (slot == null)
                return Array.Empty<StoryboardCommand<T>>();

            if (slot is StoryboardCommand<T> single)
                return single;

            var list = (List<StoryboardCommand<T>>)slot;
            int mask = 1 << bit;

            if ((dirtySortMask & mask) != 0)
            {
                list.Sort();
                dirtySortMask &= (ushort)~mask;
            }

            return list;
        }

        internal virtual StoryboardCommand<T> PrepareCommand<T>(StoryboardCommand<T> command) => command;

        private bool usesCustomAddCommand
        {
            get
            {
                var type = GetType();
                return type != typeof(StoryboardCommandGroup)
                       && type != typeof(StoryboardLoopingGroup)
                       && type != typeof(StoryboardTriggerGroup);
            }
        }

        private void addToSlot<T>(ref object? slot, StoryboardCommand<T> command)
        {
            if (usesCustomAddCommand)
            {
                List<StoryboardCommand<T>> list;

                if (slot == null)
                {
                    slot = list = new List<StoryboardCommand<T>>(2);
                }
                else if (slot is StoryboardCommand<T> existing)
                {
                    slot = list = new List<StoryboardCommand<T>>(2) { existing };
                }
                else
                {
                    list = (List<StoryboardCommand<T>>)slot;
                }

                AddCommand(list, command);
                return;
            }

            command = PrepareCommand(command);
            int propertyBit = command.PropertyBit;

            if (slot == null)
            {
                slot = command;
            }
            else if (slot is StoryboardCommand<T> existing)
            {
                var list = new List<StoryboardCommand<T>>(2) { existing, command };
                if (propertyBit >= 0 && command.CompareTo(existing) < 0)
                    dirtySortMask |= (ushort)(1 << propertyBit);
                slot = list;
            }
            else
            {
                var list = (List<StoryboardCommand<T>>)slot;
                if (list.Count > 0 && propertyBit >= 0 && command.CompareTo(list[^1]) < 0)
                    dirtySortMask |= (ushort)(1 << propertyBit);
                list.Add(command);
            }

            updateBounds(command, propertyBit);
        }

        private void updateBounds<T>(StoryboardCommand<T> command, int propertyBit)
        {
            if (propertyBit >= 0)
                populatedMask |= (ushort)(1 << propertyBit);

            HasCommands = true;

            if (command.StartTime < StartTime)
                StartTime = command.StartTime;

            if (command.EndTime > EndTime)
                EndTime = command.EndTime;
        }

        public void AddX(Easing easing, double startTime, double endTime, float startValue, float endValue)
            => addToSlot(ref x, new StoryboardXCommand(easing, startTime, endTime, startValue, endValue));

        public void AddY(Easing easing, double startTime, double endTime, float startValue, float endValue)
            => addToSlot(ref y, new StoryboardYCommand(easing, startTime, endTime, startValue, endValue));

        public void AddScale(Easing easing, double startTime, double endTime, float startValue, float endValue)
            => addToSlot(ref scale, new StoryboardScaleCommand(easing, startTime, endTime, startValue, endValue));

        public void AddVectorScale(Easing easing, double startTime, double endTime, Vector2 startValue, Vector2 endValue)
            => addToSlot(ref vectorScale, new StoryboardVectorScaleCommand(easing, startTime, endTime, startValue, endValue));

        public void AddRotation(Easing easing, double startTime, double endTime, float startValue, float endValue)
            => addToSlot(ref rotation, new StoryboardRotationCommand(easing, startTime, endTime, startValue, endValue));

        public void AddColour(Easing easing, double startTime, double endTime, Color4 startValue, Color4 endValue)
            => addToSlot(ref colour, new StoryboardColourCommand(easing, startTime, endTime, startValue, endValue));

        public void AddAlpha(Easing easing, double startTime, double endTime, float startValue, float endValue)
            => addToSlot(ref alpha, new StoryboardAlphaCommand(easing, startTime, endTime, startValue, endValue));

        public void AddBlendingParameters(Easing easing, double startTime, double endTime, BlendingParameters startValue, BlendingParameters endValue)
            => addToSlot(ref blendingParameters, new StoryboardBlendingParametersCommand(easing, startTime, endTime, startValue, endValue));

        public void AddFlipH(Easing easing, double startTime, double endTime, bool startValue, bool endValue)
            => addToSlot(ref flipH, new StoryboardFlipHCommand(easing, startTime, endTime, startValue, endValue));

        public void AddFlipV(Easing easing, double startTime, double endTime, bool startValue, bool endValue)
            => addToSlot(ref flipV, new StoryboardFlipVCommand(easing, startTime, endTime, startValue, endValue));

        /// <summary>
        /// Adds the given storyboard <paramref name="command"/> to the target <paramref name="list"/>.
        /// Can be overriden to apply custom effects to the given command before adding it to the list (e.g. looping or time offsets).
        /// </summary>
        /// <typeparam name="T">The value type of the target property affected by this storyboard command.</typeparam>
        protected virtual void AddCommand<T>(ICollection<StoryboardCommand<T>> list, StoryboardCommand<T> command)
        {
            int propertyBit = command.PropertyBit;

            if (list is List<StoryboardCommand<T>> concreteList)
            {
                if (concreteList.Count > 0 && propertyBit >= 0 && command.CompareTo(concreteList[^1]) < 0)
                    dirtySortMask |= (ushort)(1 << propertyBit);

                concreteList.Add(command);
            }
            else
            {
                list.Add(command);
            }

            updateBounds(command, propertyBit);
        }
    }
}
