// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using JetBrains.Annotations;
using Newtonsoft.Json;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ListExtensions;
using osu.Framework.Extensions.TypeExtensions;
using osu.Framework.Lists;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.Objects
{
    /// <summary>
    /// A HitObject describes an object in a Beatmap.
    /// <para>
    /// HitObjects may contain more properties for which you should be checking through the IHas* types.
    /// </para>
    /// </summary>
    public class HitObject
    {
        /// <summary>
        /// A small adjustment to the start time of control points to account for rounding/precision errors.
        /// </summary>
        private const double control_point_leniency = 1;

        /// <summary>
        /// Invoked after <see cref="ApplyDefaults"/> has completed on this <see cref="HitObject"/>.
        /// </summary>
        // TODO: This has no implicit unbind flow. Currently, if a Playfield manages HitObjects it will leave a bound event on this and cause the
        // playfield to remain in memory.
        public event Action<HitObject> DefaultsApplied;

        private double startTime;
        private BindableDouble startTimeBindable;
        private bool trackNestedStartTime;

        public Bindable<double> StartTimeBindable
        {
            get
            {
                if (startTimeBindable == null)
                {
                    startTimeBindable = new BindableDouble(startTime);
                    startTimeBindable.ValueChanged += onStartTimeBindableChanged;
                }

                return startTimeBindable;
            }
        }

        /// <summary>
        /// Creates a clean shallow clone of this hit object without any bound UI event subscribers.
        /// </summary>
        public virtual HitObject CloneWithoutEvents()
        {
            var clone = (HitObject)MemberwiseClone();
            clone.DefaultsApplied = null;
            clone.startTime = StartTime;
            clone.startTimeBindable = null;
            clone.trackNestedStartTime = false;
            clone.nestedHitObjects = null;
            if (clone.samplesStorage is NotifyingSampleList notifying)
                clone.samplesStorage = notifying.Inner;
            return clone;
        }

        /// <summary>
        /// The time at which the HitObject starts.
        /// </summary>
        public virtual double StartTime
        {
            get => startTimeBindable != null ? startTimeBindable.Value : startTime;
            set
            {
                if (startTimeBindable != null)
                {
                    startTimeBindable.Value = value;
                }
                else if (startTime != value)
                {
                    double oldValue = startTime;
                    startTime = value;
                    onStartTimeUpdated(oldValue, value);
                }
            }
        }

        private void onStartTimeBindableChanged(ValueChangedEvent<double> time)
        {
            startTime = time.NewValue;
            onStartTimeUpdated(time.OldValue, time.NewValue);
        }

        private void onStartTimeUpdated(double oldValue, double newValue)
        {
            if (trackNestedStartTime && nestedHitObjects != null && nestedHitObjects.Count > 0)
            {
                double offset = newValue - oldValue;
                for (int i = 0; i < nestedHitObjects.Count; i++)
                    nestedHitObjects[i].StartTime += offset;
            }

            OnStartTimeChanged(oldValue, newValue);
        }

        protected virtual void OnStartTimeChanged(double oldValue, double newValue)
        {
        }

        /// <summary>
        /// Whether mutations to <see cref="Samples"/> should invoke <see cref="OnSamplesChanged"/>.
        /// </summary>
        protected virtual bool ObserveSampleChanges => false;

        /// <summary>
        /// Invoked when <see cref="Samples"/> changes on subclasses that opt in via <see cref="ObserveSampleChanges"/>.
        /// </summary>
        protected virtual void OnSamplesChanged()
        {
        }

        /// <summary>
        /// Whether this <see cref="HitObject"/> directly propagates combo properties to its nested objects
        /// without requiring per-nested <see cref="Bindable{T}"/> bindings during <see cref="ApplyDefaults"/>.
        /// </summary>
        protected virtual bool PropagateComboToNestedDirectly => false;

        // Polymorphic single-field storage for samples:
        // null | HitSampleInfo (single) | List<HitSampleInfo> | NotifyingSampleList | BindableList<HitSampleInfo>
        private object samplesStorage;

        public BindableList<HitSampleInfo> SamplesBindable
        {
            get
            {
                if (samplesStorage is BindableList<HitSampleInfo> bindable)
                    return bindable;

                var list = new BindableList<HitSampleInfo>();

                switch (samplesStorage)
                {
                    case HitSampleInfo single:
                        list.Add(single);
                        break;

                    case List<HitSampleInfo> backing when backing.Count > 0:
                        list.AddRange(backing);
                        break;

                    case NotifyingSampleList notifying when notifying.Inner.Count > 0:
                        list.AddRange(notifying.Inner);
                        break;
                }

                if (ObserveSampleChanges)
                    list.CollectionChanged += (_, _) => OnSamplesChanged();

                samplesStorage = list;
                return list;
            }
        }

        /// <summary>
        /// The samples to be played when this hit object is hit.
        /// <para>
        /// In the case of <see cref="IHasRepeats"/> types, this is the sample of the curve body
        /// and can be treated as the default samples for the hit object.
        /// </para>
        /// </summary>
        public IList<HitSampleInfo> Samples
        {
            get
            {
                switch (samplesStorage)
                {
                    case BindableList<HitSampleInfo> bindable:
                        return bindable;

                    case NotifyingSampleList notifying:
                        return notifying;

                    case List<HitSampleInfo> backing:
                        if (ObserveSampleChanges)
                        {
                            var wrapped = new NotifyingSampleList(backing, this);
                            samplesStorage = wrapped;
                            return wrapped;
                        }

                        return backing;

                    case HitSampleInfo single:
                    {
                        var backing = new List<HitSampleInfo>(1) { single };
                        if (ObserveSampleChanges)
                        {
                            var wrapped = new NotifyingSampleList(backing, this);
                            samplesStorage = wrapped;
                            return wrapped;
                        }

                        samplesStorage = backing;
                        return backing;
                    }

                    default:
                    {
                        var backing = new List<HitSampleInfo>();
                        if (ObserveSampleChanges)
                        {
                            var wrapped = new NotifyingSampleList(backing, this);
                            samplesStorage = wrapped;
                            return wrapped;
                        }

                        samplesStorage = backing;
                        return backing;
                    }
                }
            }
            set
            {
                if (samplesStorage is BindableList<HitSampleInfo> bindable)
                {
                    bindable.Clear();
                    if (value != null && value.Count > 0)
                        bindable.AddRange(value);
                    return;
                }

                List<HitSampleInfo> existingList = samplesStorage as List<HitSampleInfo> ?? (samplesStorage as NotifyingSampleList)?.Inner;

                if (value == null || value.Count == 0)
                {
                    bool hadSamples = false;

                    if (existingList != null)
                    {
                        if (existingList.Count > 0)
                        {
                            existingList.Clear();
                            hadSamples = true;
                        }
                    }
                    else if (samplesStorage is HitSampleInfo)
                    {
                        samplesStorage = null;
                        hadSamples = true;
                    }

                    if (hadSamples && ObserveSampleChanges)
                        OnSamplesChanged();

                    return;
                }

                if (existingList == null && value.Count == 1)
                {
                    samplesStorage = value[0];
                    if (ObserveSampleChanges)
                        OnSamplesChanged();
                    return;
                }

                if (existingList == null)
                {
                    existingList = new List<HitSampleInfo>(value.Count);
                    samplesStorage = existingList;
                }
                else
                {
                    existingList.Clear();
                    existingList.EnsureCapacity(value.Count);
                }

                for (int i = 0; i < value.Count; i++)
                    existingList.Add(value[i]);

                if (ObserveSampleChanges)
                    OnSamplesChanged();
            }
        }

        /// <summary>
        /// The number of samples currently attached to this <see cref="HitObject"/> without allocating a backing list.
        /// </summary>
        protected internal int SampleCount => samplesStorage switch
        {
            null => 0,
            HitSampleInfo => 1,
            List<HitSampleInfo> list => list.Count,
            NotifyingSampleList notifying => notifying.Inner.Count,
            BindableList<HitSampleInfo> bindable => bindable.Count,
            _ => 0
        };

        /// <summary>
        /// Retrieves the sample at <paramref name="index"/> without allocating a backing list.
        /// </summary>
        protected internal HitSampleInfo GetSample(int index) => samplesStorage switch
        {
            HitSampleInfo single when index == 0 => single,
            List<HitSampleInfo> list => list[index],
            NotifyingSampleList notifying => notifying.Inner[index],
            BindableList<HitSampleInfo> bindable => bindable[index],
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };

        /// <summary>
        /// Assigns a single sample to <paramref name="target"/> without allocating a backing list when possible.
        /// </summary>
        protected static void SetSingleSample(HitObject target, HitSampleInfo sample)
        {
            if (target.samplesStorage is BindableList<HitSampleInfo> bindable)
            {
                bindable.Clear();
                if (sample != null)
                    bindable.Add(sample);
                return;
            }

            List<HitSampleInfo> existingList = target.samplesStorage as List<HitSampleInfo> ?? (target.samplesStorage as NotifyingSampleList)?.Inner;
            if (existingList != null)
            {
                existingList.Clear();
                if (sample != null)
                    existingList.Add(sample);

                if (target.ObserveSampleChanges)
                    target.OnSamplesChanged();
                return;
            }

            target.samplesStorage = sample;
            if (target.ObserveSampleChanges)
                target.OnSamplesChanged();
        }

        internal bool HasSamples => SampleCount > 0;

        internal void SetSingleSampleInternal(HitSampleInfo sample) => SetSingleSample(this, sample);

        internal void SetSamplesDirect(List<HitSampleInfo> samples)
        {
            if (samplesStorage is BindableList<HitSampleInfo> bindable)
            {
                bindable.Clear();
                if (samples != null && samples.Count > 0)
                    bindable.AddRange(samples);
                return;
            }

            samplesStorage = samples;
            if (ObserveSampleChanges)
                OnSamplesChanged();
        }

        internal void ApplySamplePoint(SampleControlPoint sampleControlPoint)
        {
            switch (samplesStorage)
            {
                case HitSampleInfo single:
                    samplesStorage = sampleControlPoint.ApplyTo(single);
                    if (ObserveSampleChanges)
                        OnSamplesChanged();
                    return;

                case List<HitSampleInfo> list:
                {
                    var span = CollectionsMarshal.AsSpan(list);
                    for (int i = 0; i < span.Length; i++)
                        span[i] = sampleControlPoint.ApplyTo(span[i]);

                    if (ObserveSampleChanges && span.Length > 0)
                        OnSamplesChanged();
                    return;
                }

                case NotifyingSampleList notifying:
                {
                    var span = CollectionsMarshal.AsSpan(notifying.Inner);
                    for (int i = 0; i < span.Length; i++)
                        span[i] = sampleControlPoint.ApplyTo(span[i]);

                    if (ObserveSampleChanges && span.Length > 0)
                        OnSamplesChanged();
                    return;
                }

                case BindableList<HitSampleInfo> bindable:
                    for (int i = 0; i < bindable.Count; i++)
                        bindable[i] = sampleControlPoint.ApplyTo(bindable[i]);
                    return;
            }
        }

        /// <summary>
        /// Copies samples from <paramref name="source"/> without forcing allocation of a backing list on either object when possible.
        /// </summary>
        public void CopySamplesFrom(HitObject source)
        {
            switch (source.samplesStorage)
            {
                case null:
                    Samples = null;
                    return;

                case HitSampleInfo single:
                    SetSingleSample(this, single);
                    return;

                case List<HitSampleInfo> list:
                    Samples = list;
                    return;

                case NotifyingSampleList notifying:
                    Samples = notifying.Inner;
                    return;

                case BindableList<HitSampleInfo> bindable:
                    Samples = bindable;
                    return;
            }
        }

        /// <summary>
        /// Returns the current sample list without forcing allocation when empty, for read-only inspection.
        /// </summary>
        protected IReadOnlyList<HitSampleInfo> SamplesReadOnly => samplesStorage switch
        {
            BindableList<HitSampleInfo> bindable => bindable,
            List<HitSampleInfo> list => list,
            NotifyingSampleList notifying => notifying.Inner,
            HitSampleInfo single => new[] { single },
            _ => Array.Empty<HitSampleInfo>()
        };

        /// <summary>
        /// Any samples which may be used by this hit object that are non-standard.
        /// This is used only to preload these samples ahead of time.
        /// </summary>
        public virtual IList<HitSampleInfo> AuxiliarySamples => ImmutableList<HitSampleInfo>.Empty;

        /// <summary>
        /// Whether this <see cref="HitObject"/> is in Kiai time.
        /// </summary>
        [JsonIgnore]
        public bool Kiai { get; internal set; }

        private HitWindows hitWindows;
        private double pendingHitWindowsDifficulty;
        private bool hasPendingHitWindowsDifficulty;

        /// <summary>
        /// The hit windows for this <see cref="HitObject"/>.
        /// </summary>
        [JsonIgnore]
        public HitWindows HitWindows
        {
            get
            {
                if (hitWindows == null && hasPendingHitWindowsDifficulty)
                {
                    hitWindows = CreateHitWindows();
                    hitWindows?.SetDifficulty(pendingHitWindowsDifficulty);
                    hasPendingHitWindowsDifficulty = false;
                }

                return hitWindows;
            }
            set
            {
                hitWindows = value;
                hasPendingHitWindowsDifficulty = false;
            }
        }

        /// <summary>
        /// Attempts to retrieve the hit window for <paramref name="result"/> without allocating a <see cref="HitWindows"/> instance when possible.
        /// Returns <c>false</c> if this object uses <see cref="HitWindows.Empty"/> or has no hit windows.
        /// </summary>
        public bool TryGetHitWindow(HitResult result, out double window)
        {
            if (hitWindows != null)
            {
                if (hitWindows == HitWindows.Empty)
                {
                    window = 0;
                    return false;
                }

                window = hitWindows.WindowFor(result);
                return true;
            }

            if (hasPendingHitWindowsDifficulty)
                return TryComputeDefaultHitWindow(result, pendingHitWindowsDifficulty, out window);

            window = 0;
            return false;
        }

        /// <summary>
        /// Computes the default hit window for <paramref name="result"/> at <paramref name="difficulty"/> without instantiating <see cref="HitWindows"/>.
        /// Subclasses may override this to avoid per-object <see cref="HitWindows"/> allocations during difficulty calculation.
        /// </summary>
        protected virtual bool TryComputeDefaultHitWindow(HitResult result, double difficulty, out double window)
        {
            var hw = HitWindows;
            if (hw == null || hw == HitWindows.Empty)
            {
                window = 0;
                return false;
            }

            window = hw.WindowFor(result);
            return true;
        }

        private static readonly List<HitObject> empty_nested_list = new List<HitObject>();

        private List<HitObject> nestedHitObjects;

        [JsonIgnore]
        public SlimReadOnlyListWrapper<HitObject> NestedHitObjects => (nestedHitObjects ?? empty_nested_list).AsSlimReadOnly();

        /// <summary>
        /// Applies default values to this HitObject.
        /// </summary>
        /// <param name="controlPointInfo">The control points.</param>
        /// <param name="difficulty">The difficulty settings to use.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public void ApplyDefaults(ControlPointInfo controlPointInfo, IBeatmapDifficultyInfo difficulty, CancellationToken cancellationToken = default)
        {
            if (cancellationToken.CanBeCanceled)
                cancellationToken.ThrowIfCancellationRequested();

            ApplyDefaultsToSelf(controlPointInfo, difficulty);

            nestedHitObjects?.Clear();

            CreateNestedHitObjects(cancellationToken);

            if (nestedHitObjects != null && nestedHitObjects.Count > 0)
            {
                int nestedCount = nestedHitObjects.Count;

                if (this is IHasComboInformation hasCombo)
                {
                    bool canCancel = cancellationToken.CanBeCanceled;

                    if (PropagateComboToNestedDirectly)
                    {
                        int comboIndex = hasCombo.ComboIndex;
                        int comboIndexWithOffsets = hasCombo.ComboIndexWithOffsets;
                        int indexInCurrentCombo = hasCombo.IndexInCurrentCombo;

                        for (int i = 0; i < nestedCount; i++)
                        {
                            if (canCancel)
                                cancellationToken.ThrowIfCancellationRequested();

                            if (nestedHitObjects[i] is IHasComboInformation n)
                            {
                                n.ComboIndex = comboIndex;
                                n.ComboIndexWithOffsets = comboIndexWithOffsets;
                                n.IndexInCurrentCombo = indexInCurrentCombo;
                            }
                        }
                    }
                    else
                    {
                        var comboIndexBindable = hasCombo.ComboIndexBindable;
                        var comboIndexWithOffsetsBindable = hasCombo.ComboIndexWithOffsetsBindable;
                        var indexInCurrentComboBindable = hasCombo.IndexInCurrentComboBindable;

                        for (int i = 0; i < nestedCount; i++)
                        {
                            if (canCancel)
                                cancellationToken.ThrowIfCancellationRequested();

                            if (nestedHitObjects[i] is IHasComboInformation n)
                            {
                                n.ComboIndexBindable.BindTo(comboIndexBindable);
                                n.ComboIndexWithOffsetsBindable.BindTo(comboIndexWithOffsetsBindable);
                                n.IndexInCurrentComboBindable.BindTo(indexInCurrentComboBindable);
                            }
                        }
                    }
                }

                if (nestedCount > 1 && !isSorted(nestedHitObjects))
                    nestedHitObjects.Sort(start_time_comparison);

                for (int i = 0; i < nestedCount; i++)
                    nestedHitObjects[i].ApplyDefaults(controlPointInfo, difficulty, cancellationToken);

                trackNestedStartTime = true;
            }
            else
            {
                trackNestedStartTime = false;
            }

            DefaultsApplied?.Invoke(this);
        }

        private static bool isSorted(List<HitObject> list)
        {
            for (int i = 1; i < list.Count; i++)
            {
                if (list[i - 1].StartTime > list[i].StartTime)
                    return false;
            }

            return true;
        }

        protected virtual void ApplyDefaultsToSelf(ControlPointInfo controlPointInfo, IBeatmapDifficultyInfo difficulty)
        {
            Kiai = controlPointInfo.EffectPointAt(StartTime + control_point_leniency).KiaiMode;

            if (hitWindows != null)
            {
                hitWindows.SetDifficulty(difficulty.OverallDifficulty);
            }
            else
            {
                pendingHitWindowsDifficulty = difficulty.OverallDifficulty;
                hasPendingHitWindowsDifficulty = true;
            }
        }

        protected virtual void CreateNestedHitObjects(CancellationToken cancellationToken)
        {
        }

        protected void AddNested(HitObject hitObject) => (nestedHitObjects ??= new List<HitObject>()).Add(hitObject);

        protected void EnsureNestedCapacity(int capacity)
        {
            if (capacity <= 0)
                return;

            if (nestedHitObjects == null)
                nestedHitObjects = new List<HitObject>(capacity);
            else
                nestedHitObjects.EnsureCapacity(capacity);
        }

        /// <summary>
        /// The <see cref="Judgement"/> that represents the scoring information for this <see cref="HitObject"/>.
        /// </summary>
        [JsonIgnore]
        public Judgement Judgement => judgement ??= CreateJudgement();

        private Judgement judgement;

        /// <summary>
        /// Should be overridden to create a <see cref="Judgement"/> that represents the scoring information for this <see cref="HitObject"/>.
        /// </summary>
        /// <remarks>
        /// For read access, use <see cref="Judgement"/> to avoid unnecessary allocations.
        /// </remarks>
        [NotNull]
        public virtual Judgement CreateJudgement() => new Judgement();

        /// <summary>
        /// Creates the <see cref="HitWindows"/> for this <see cref="HitObject"/>.
        /// This can be null to indicate that the <see cref="HitObject"/> has no <see cref="HitWindows"/> and timing errors should not be displayed to the user.
        /// <para>
        /// This will only be invoked if <see cref="HitWindows"/> hasn't been set externally (e.g. from a <see cref="BeatmapConverter{T}"/>.
        /// </para>
        /// </summary>
        [NotNull]
        protected virtual HitWindows CreateHitWindows() => new DefaultHitWindows();

        /// <summary>
        /// The maximum offset from the end time of <see cref="HitObject"/> at which this <see cref="HitObject"/> can be judged.
        /// <para>
        /// Defaults to the miss window.
        /// </para>
        /// </summary>
        public virtual double MaximumJudgementOffset => TryGetHitWindow(HitResult.Miss, out double window) ? window : 0;

        private static readonly Comparison<HitObject> start_time_comparison = (h1, h2) => h1.StartTime.CompareTo(h2.StartTime);

        public IList<HitSampleInfo> CreateSlidingSamples()
        {
            HitSampleInfo normalSample = null;
            HitSampleInfo whistleSample = null;
            int count = SampleCount;

            for (int i = 0; i < count; i++)
            {
                var s = GetSample(i);
                if (normalSample == null && s.Name == HitSampleInfo.HIT_NORMAL)
                    normalSample = s;
                else if (whistleSample == null && s.Name == HitSampleInfo.HIT_WHISTLE)
                    whistleSample = s;

                if (normalSample != null && whistleSample != null)
                    break;
            }

            if (normalSample == null && whistleSample == null)
                return Array.Empty<HitSampleInfo>();

            if (normalSample != null && whistleSample != null)
                return new[] { normalSample.With("sliderslide"), whistleSample.With("sliderwhistle") };

            return normalSample != null
                ? new[] { normalSample.With("sliderslide") }
                : new[] { whistleSample!.With("sliderwhistle") };
        }

        /// <summary>
        /// Create a <see cref="HitSampleInfo"/> based on the sample settings of the first <see cref="HitSampleInfo.HIT_NORMAL"/> sample in <see cref="Samples"/>.
        /// If no sample is available, sane default settings will be used instead.
        /// </summary>
        /// <remarks>
        /// In the case an existing sample exists, all settings apart from the sample name will be inherited. This includes volume, bank and suffix.
        /// </remarks>
        /// <param name="sampleName">The name of the sample.</param>
        /// <returns>A populated <see cref="HitSampleInfo"/>.</returns>
        public HitSampleInfo CreateHitSampleInfo(string sampleName = HitSampleInfo.HIT_NORMAL)
        {
            int count = SampleCount;

            // As per stable, all non-normal "addition" samples should use the same bank.
            if (sampleName != HitSampleInfo.HIT_NORMAL)
            {
                for (int i = 0; i < count; i++)
                {
                    var s = GetSample(i);
                    if (s.Name != HitSampleInfo.HIT_NORMAL)
                        return s.With(newName: sampleName);
                }
            }

            // Fall back to using the normal sample bank otherwise.
            for (int i = 0; i < count; i++)
            {
                var s = GetSample(i);
                if (s.Name == HitSampleInfo.HIT_NORMAL)
                    return s.With(newName: sampleName, newEditorAutoBank: true);
            }

            return new HitSampleInfo(sampleName);
        }

        public override string ToString() => $"{GetType().ReadableName()} @ {StartTime}";

        private sealed class NotifyingSampleList : IList<HitSampleInfo>
        {
            internal readonly List<HitSampleInfo> Inner;
            private readonly HitObject owner;

            public NotifyingSampleList(List<HitSampleInfo> inner, HitObject owner)
            {
                Inner = inner;
                this.owner = owner;
            }

            public HitSampleInfo this[int index]
            {
                get => Inner[index];
                set
                {
                    Inner[index] = value;
                    owner.OnSamplesChanged();
                }
            }

            public int Count => Inner.Count;
            public bool IsReadOnly => false;

            public void Add(HitSampleInfo item)
            {
                Inner.Add(item);
                owner.OnSamplesChanged();
            }

            public void Clear()
            {
                if (Inner.Count == 0)
                    return;

                Inner.Clear();
                owner.OnSamplesChanged();
            }

            public bool Contains(HitSampleInfo item) => Inner.Contains(item);
            public void CopyTo(HitSampleInfo[] array, int arrayIndex) => Inner.CopyTo(array, arrayIndex);
            public IEnumerator<HitSampleInfo> GetEnumerator() => Inner.GetEnumerator();
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => Inner.GetEnumerator();
            public int IndexOf(HitSampleInfo item) => Inner.IndexOf(item);

            public void Insert(int index, HitSampleInfo item)
            {
                Inner.Insert(index, item);
                owner.OnSamplesChanged();
            }

            public bool Remove(HitSampleInfo item)
            {
                if (!Inner.Remove(item))
                    return false;

                owner.OnSamplesChanged();
                return true;
            }

            public void RemoveAt(int index)
            {
                Inner.RemoveAt(index);
                owner.OnSamplesChanged();
            }
        }
    }

    public static class HitObjectExtensions
    {
        /// <summary>
        /// Returns the end time of this object.
        /// </summary>
        /// <remarks>
        /// This returns the <see cref="IHasDuration.EndTime"/> where available, falling back to <see cref="HitObject.StartTime"/> otherwise.
        /// </remarks>
        /// <param name="hitObject">The object.</param>
        /// <returns>The end time of this object.</returns>
        public static double GetEndTime(this HitObject hitObject) => (hitObject as IHasDuration)?.EndTime ?? hitObject.StartTime;
    }
}
