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

        internal ControlPointInfo? OwnerInfo;

        internal void NotifyItemChanged(ControlPoint controlPoint)
        {
            OwnerInfo?.NotifyGroupItemChanged(controlPoint);
            ItemChanged?.Invoke(controlPoint);
        }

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
                    if (controlPointsList != null && controlPointsList.Count > 0)
                        controlPointsBindable.AddRange(controlPointsList);
                    else if (singlePoint != null)
                        controlPointsBindable.Add(singlePoint);
                }

                return controlPointsBindable;
            }
        }

        internal int ControlPointCount => controlPointsList?.Count ?? (singlePoint != null ? 1 : 0);

        internal ControlPoint GetControlPointAt(int index)
        {
            if (controlPointsList != null)
                return controlPointsList[index];

            if (index == 0 && singlePoint != null)
                return singlePoint;

            throw new ArgumentOutOfRangeException(nameof(index));
        }

        private ControlPoint? singlePoint;
        private List<ControlPoint>? controlPointsList;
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

            if (controlPointsList != null)
            {
                for (int i = 0; i < controlPointsList.Count; i++)
                {
                    if (controlPointsList[i].GetType() == pointType)
                    {
                        existing = controlPointsList[i];
                        break;
                    }
                }
            }
            else if (singlePoint != null && singlePoint.GetType() == pointType)
            {
                existing = singlePoint;
            }

            if (existing != null)
                Remove(existing);

            point.AttachGroup(this);

            addToStorage(point);
            point.OwnerGroup = this;
            controlPointsBindable?.Add(point);
            OwnerInfo?.NotifyGroupItemAdded(point);
            ItemAdded?.Invoke(point);
        }

        internal void AddFast(ControlPoint point)
        {
            point.SetTimeDirect(Time);

            addToStorage(point);
            point.OwnerGroup = this;
            controlPointsBindable?.Add(point);
            OwnerInfo?.NotifyGroupItemAdded(point);
            ItemAdded?.Invoke(point);
        }

        private void addToStorage(ControlPoint point)
        {
            if (controlPointsList != null)
            {
                controlPointsList.Add(point);
                return;
            }

            if (singlePoint == null)
            {
                singlePoint = point;
                return;
            }

            controlPointsList = new List<ControlPoint>(2) { singlePoint, point };
            singlePoint = null;
        }

        public void Remove(ControlPoint point)
        {
            if (controlPointsList != null)
            {
                controlPointsList.Remove(point);
            }
            else if (singlePoint != null && (ReferenceEquals(singlePoint, point) || EqualityComparer<ControlPoint>.Default.Equals(singlePoint, point)))
            {
                singlePoint = null;
            }

            controlPointsBindable?.Remove(point);

            if (ReferenceEquals(point.OwnerGroup, this))
                point.OwnerGroup = null;

            OwnerInfo?.NotifyGroupItemRemoved(point);
            ItemRemoved?.Invoke(point);
        }

        public sealed override bool Equals(object? obj)
            => obj is ControlPointGroup otherGroup
               && Equals(otherGroup);

        public virtual bool Equals(ControlPointGroup? other)
        {
            if (other == null || Time != other.Time)
                return false;

            int count = ControlPointCount;
            if (count != other.ControlPointCount)
                return false;

            for (int i = 0; i < count; i++)
            {
                if (!EqualityComparer<ControlPoint>.Default.Equals(GetControlPointAt(i), other.GetControlPointAt(i)))
                    return false;
            }

            return true;
        }

        public override int GetHashCode()
        {
            HashCode hashCode = new HashCode();
            hashCode.Add(Time);
            int count = ControlPointCount;
            for (int i = 0; i < count; i++)
                hashCode.Add(GetControlPointAt(i));
            return hashCode.ToHashCode();
        }
    }
}
