// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Bindables;

namespace osu.Game.Beatmaps.ControlPoints
{
    public class ControlPointGroup : IComparable<ControlPointGroup>, IEquatable<ControlPointGroup>
    {
        public event Action<ControlPoint>? ItemAdded;
        public event Action<ControlPoint>? ItemChanged;
        public event Action<ControlPoint>? ItemRemoved;

        private Action<ControlPoint>? raiseItemChangedDelegate;

        private void raiseItemChanged(ControlPoint controlPoint) => ItemChanged?.Invoke(controlPoint);

        /// <summary>
        /// The time at which the control point takes effect.
        /// </summary>
        public double Time { get; }

        public IBindableList<ControlPoint> ControlPoints
        {
            get
            {
                if (controlPointsBindable == null)
                {
                    controlPointsBindable = new BindableList<ControlPoint>();
                    if (controlPointsList.Count > 0)
                        controlPointsBindable.AddRange(controlPointsList);
                }

                return controlPointsBindable;
            }
        }

        internal List<ControlPoint> ControlPointsList => controlPointsList;

        private readonly List<ControlPoint> controlPointsList = new List<ControlPoint>(2);
        private BindableList<ControlPoint>? controlPointsBindable;

        public ControlPointGroup(double time)
        {
            Time = time;
        }

        public int CompareTo(ControlPointGroup? other) => Time.CompareTo(other?.Time);

        public void Add(ControlPoint point)
        {
            Type pointType = point.GetType();
            ControlPoint? existing = null;

            for (int i = 0; i < controlPointsList.Count; i++)
            {
                if (controlPointsList[i].GetType() == pointType)
                {
                    existing = controlPointsList[i];
                    break;
                }
            }

            if (existing != null)
                Remove(existing);

            point.AttachGroup(this);

            controlPointsList.Add(point);
            controlPointsBindable?.Add(point);
            ItemAdded?.Invoke(point);
            point.Changed += raiseItemChangedDelegate ??= raiseItemChanged;
        }

        internal void AddFast(ControlPoint point)
        {
            point.SetTimeDirect(Time);

            controlPointsList.Add(point);
            controlPointsBindable?.Add(point);
            ItemAdded?.Invoke(point);
            point.Changed += raiseItemChangedDelegate ??= raiseItemChanged;
        }

        public void Remove(ControlPoint point)
        {
            controlPointsList.Remove(point);
            controlPointsBindable?.Remove(point);
            ItemRemoved?.Invoke(point);

            if (raiseItemChangedDelegate != null)
                point.Changed -= raiseItemChangedDelegate;
        }

        public sealed override bool Equals(object? obj)
            => obj is ControlPointGroup otherGroup
               && Equals(otherGroup);

        public virtual bool Equals(ControlPointGroup? other)
        {
            if (other == null || Time != other.Time)
                return false;

            if (controlPointsList.Count != other.controlPointsList.Count)
                return false;

            for (int i = 0; i < controlPointsList.Count; i++)
            {
                if (!EqualityComparer<ControlPoint>.Default.Equals(controlPointsList[i], other.controlPointsList[i]))
                    return false;
            }

            return true;
        }

        public override int GetHashCode()
        {
            HashCode hashCode = new HashCode();
            hashCode.Add(Time);
            for (int i = 0; i < controlPointsList.Count; i++)
                hashCode.Add(controlPointsList[i]);
            return hashCode.ToHashCode();
        }
    }
}
