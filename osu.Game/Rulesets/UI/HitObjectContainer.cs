// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ListExtensions;
using osu.Framework.Extensions.TypeExtensions;
using osu.Framework.Graphics;
using osu.Framework.Lists;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Objects.Pooling;

namespace osu.Game.Rulesets.UI
{
    public partial class HitObjectContainer : PooledDrawableWithLifetimeContainer<HitObjectLifetimeEntry, DrawableHitObject>, IHitObjectContainer
    {
        public IEnumerable<DrawableHitObject> Objects => nonPooledDrawableMap.Count == 0
            ? AliveObjects
            : InternalChildren.Cast<DrawableHitObject>().OrderBy(h => h.HitObject.StartTime);

        public SlimReadOnlyListWrapper<DrawableHitObject> AliveObjects => aliveObjects.AsSlimReadOnly();

        IEnumerable<DrawableHitObject> IHitObjectContainer.AliveObjects => AliveObjects;

        /// <summary>
        /// Invoked when a <see cref="DrawableHitObject"/> is judged.
        /// </summary>
        public event Action<DrawableHitObject, JudgementResult> NewResult;

        /// <summary>
        /// Invoked when a <see cref="HitObject"/> becomes used by a <see cref="DrawableHitObject"/>.
        /// </summary>
        /// <remarks>
        /// If this <see cref="HitObjectContainer"/> uses pooled objects, this represents the time when the <see cref="HitObject"/>s become alive.
        /// </remarks>
        internal event Action<HitObject> HitObjectUsageBegan;

        /// <summary>
        /// Invoked when a <see cref="HitObject"/> becomes unused by a <see cref="DrawableHitObject"/>.
        /// </summary>
        /// <remarks>
        /// If this <see cref="HitObjectContainer"/> uses pooled objects, this represents the time when the <see cref="HitObject"/>s become dead.
        /// </remarks>
        internal event Action<HitObject> HitObjectUsageFinished;

        private readonly List<DrawableHitObject> aliveObjects = new List<DrawableHitObject>();

        private readonly Action<ValueChangedEvent<double>> startTimeChangedDelegate;
        private readonly Action<DrawableHitObject, JudgementResult> onNewResultDelegate;
        private readonly Comparison<DrawableHitObject> hitObjectComparison;
        private readonly IComparer<DrawableHitObject> hitObjectComparer;

        private readonly Dictionary<HitObjectLifetimeEntry, DrawableHitObject> nonPooledDrawableMap = new Dictionary<HitObjectLifetimeEntry, DrawableHitObject>();

        [Resolved(CanBeNull = true)]
        private IPooledHitObjectProvider pooledObjectProvider { get; set; }

        public HitObjectContainer()
        {
            RelativeSizeAxes = Axes.Both;
            startTimeChangedDelegate = onStartTimeChanged;
            onNewResultDelegate = onNewResult;
            hitObjectComparison = compareHitObjects;
            hitObjectComparer = Comparer<DrawableHitObject>.Create(hitObjectComparison);
        }

        protected override void LoadAsyncComplete()
        {
            base.LoadAsyncComplete();

            // Application of hitobjects during load() may have changed their start times, so ensure the correct sorting order.
            if (aliveObjects.Count > 1)
                aliveObjects.Sort(hitObjectComparison);

            SortInternal();
        }

        #region Pooling support

        public override bool Remove(HitObjectLifetimeEntry entry)
        {
            if (!base.Remove(entry)) return false;

            // This logic is not in `Remove(DrawableHitObject)` because a non-pooled drawable may be removed by specifying its entry.
            if (nonPooledDrawableMap.Remove(entry, out var drawable))
                removeDrawable(drawable);

            return true;
        }

        protected sealed override DrawableHitObject GetDrawable(HitObjectLifetimeEntry entry)
        {
            if (nonPooledDrawableMap.Count > 0 && nonPooledDrawableMap.TryGetValue(entry, out var drawable))
                return drawable;

            return pooledObjectProvider?.GetPooledDrawableRepresentation(entry.HitObject, null) ??
                   throw new InvalidOperationException($"A drawable representation could not be retrieved for hitobject type: {entry.HitObject.GetType().ReadableName()}.");
        }

        protected override void AddDrawable(HitObjectLifetimeEntry entry, DrawableHitObject drawable)
        {
            insertAliveObject(drawable);

            if (nonPooledDrawableMap.Count > 0 && nonPooledDrawableMap.ContainsKey(entry)) return;

            addDrawable(drawable);
            HitObjectUsageBegan?.Invoke(entry.HitObject);
        }

        protected override void RemoveDrawable(HitObjectLifetimeEntry entry, DrawableHitObject drawable)
        {
            drawable.OnKilled();
            if (nonPooledDrawableMap.Count > 0 && nonPooledDrawableMap.ContainsKey(entry))
            {
                aliveObjects.Remove(drawable);
                return;
            }

            removeDrawable(drawable);
            HitObjectUsageFinished?.Invoke(entry.HitObject);
        }

        private void addDrawable(DrawableHitObject drawable)
        {
            drawable.OnNewResult += onNewResultDelegate;

            bindStartTime(drawable);
            AddInternal(drawable);
        }

        private void removeDrawable(DrawableHitObject drawable)
        {
            drawable.OnNewResult -= onNewResultDelegate;

            unbindStartTime(drawable);

            aliveObjects.Remove(drawable);

            RemoveInternal(drawable, false);
        }

        #endregion

        #region Non-pooling support

        public virtual void Add(DrawableHitObject drawable)
        {
            if (drawable.Entry == null)
                throw new InvalidOperationException($"May not add a {nameof(DrawableHitObject)} without {nameof(HitObject)} associated");

            nonPooledDrawableMap.Add(drawable.Entry, drawable);
            addDrawable(drawable);
            Add(drawable.Entry);
        }

        public virtual bool Remove(DrawableHitObject drawable)
        {
            if (drawable.Entry == null)
                return false;

            return Remove(drawable.Entry);
        }

        public int IndexOf(DrawableHitObject hitObject) => IndexOfInternal(hitObject);

        #endregion

        private void onNewResult(DrawableHitObject d, JudgementResult r) => NewResult?.Invoke(d, r);

        #region Comparator + StartTime tracking

        private void insertAliveObject(DrawableHitObject drawable)
        {
            double startTime = drawable.HitObject.StartTime;

            // In typical gameplay, hit objects become alive in chronological order.
            // Fast-path: append if empty or start time is >= last element.
            if (aliveObjects.Count == 0 || startTime >= aliveObjects[^1].HitObject.StartTime)
            {
                aliveObjects.Add(drawable);
                return;
            }

            // Binary search for insertion index.
            int index = aliveObjects.BinarySearch(drawable, hitObjectComparer);
            if (index < 0)
                index = ~index;

            aliveObjects.Insert(index, drawable);
        }

        private void bindStartTime(DrawableHitObject hitObject)
        {
            hitObject.StartTimeBindable.ValueChanged -= startTimeChangedDelegate;
            hitObject.StartTimeBindable.ValueChanged += startTimeChangedDelegate;
        }

        private void unbindStartTime(DrawableHitObject hitObject)
        {
            hitObject.StartTimeBindable.ValueChanged -= startTimeChangedDelegate;
        }

        private void onStartTimeChanged(ValueChangedEvent<double> _)
        {
            if (aliveObjects.Count > 1)
                aliveObjects.Sort(hitObjectComparison);

            if (LoadState >= LoadState.Ready)
                SortInternal();
        }

        private int compareHitObjects(DrawableHitObject x, DrawableHitObject y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x == null) return -1;
            if (y == null) return 1;

            int i = x.HitObject.StartTime.CompareTo(y.HitObject.StartTime);
            return i != 0 ? i : CompareReverseChildID(y, x);
        }

        protected override int Compare(Drawable x, Drawable y)
        {
            if (!(x is DrawableHitObject xObj) || !(y is DrawableHitObject yObj))
                return base.Compare(x, y);

            // Put earlier hitobjects towards the end of the list, so they handle input first
            int i = yObj.HitObject.StartTime.CompareTo(xObj.HitObject.StartTime);
            return i == 0 ? CompareReverseChildID(x, y) : i;
        }

        #endregion

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            foreach (var child in InternalChildren)
            {
                if (child is DrawableHitObject drawable)
                    drawable.StartTimeBindable.ValueChanged -= startTimeChangedDelegate;
            }

            aliveObjects.Clear();
        }
    }
}
