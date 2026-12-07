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
            clone.samplesWrapper = null;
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

        private BindableList<HitSampleInfo> samplesBindable;
        private List<HitSampleInfo> samplesBacking;
        private HitSampleInfo singleSample;
        private NotifyingSampleList samplesWrapper;

        public BindableList<HitSampleInfo> SamplesBindable
        {
            get
            {
                if (samplesBindable == null)
                {
                    samplesBindable = new BindableList<HitSampleInfo>();
                    if (samplesBacking != null && samplesBacking.Count > 0)
                        samplesBindable.AddRange(samplesBacking);
                    else if (singleSample != null)
                        samplesBindable.Add(singleSample);

                    samplesBacking = null;
                    singleSample = null;
                    samplesWrapper = null;

                    if (ObserveSampleChanges)
                        samplesBindable.CollectionChanged += (_, _) => OnSamplesChanged();
                }

                return samplesBindable;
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
                if (samplesBindable != null)
                    return samplesBindable;

                if (samplesBacking == null)
                {
                    if (singleSample != null)
                    {
                        samplesBacking = new List<HitSampleInfo>(1) { singleSample };
                        singleSample = null;
                    }
                    else
                    {
                        samplesBacking = new List<HitSampleInfo>();
                    }
                }

                if (ObserveSampleChanges)
                    return samplesWrapper ??= new NotifyingSampleList(samplesBacking, this);

                return samplesBacking;
            }
            set
            {
                if (samplesBindable != null)
                {
                    samplesBindable.Clear();
                    if (value != null && value.Count > 0)
                        samplesBindable.AddRange(value);
                    return;
                }

                if (value == null || value.Count == 0)
                {
                    bool hadSamples = false;

                    if (samplesBacking != null && samplesBacking.Count > 0)
                    {
                        samplesBacking.Clear();
                        hadSamples = true;
                    }
                    else if (singleSample != null)
                    {
                        singleSample = null;
                        hadSamples = true;
                    }

                    if (hadSamples && ObserveSampleChanges)
                        OnSamplesChanged();

                    return;
                }

                if (samplesBacking == null && value.Count == 1)
                {
                    singleSample = value[0];
                    if (ObserveSampleChanges)
                        OnSamplesChanged();
                    return;
                }

                singleSample = null;

                if (samplesBacking == null)
                {
                    samplesBacking = new List<HitSampleInfo>(value.Count);
                }
                else
                {
                    samplesBacking.Clear();
                    samplesBacking.EnsureCapacity(value.Count);
                }

                for (int i = 0; i < value.Count; i++)
                    samplesBacking.Add(value[i]);

                if (ObserveSampleChanges)
                    OnSamplesChanged();
            }
        }

        /// <summary>
        /// The number of samples currently attached to this <see cref="HitObject"/> without allocating a backing list.
        /// </summary>
        protected int SampleCount
        {
            get
            {
                if (samplesBindable != null)
                    return samplesBindable.Count;
                if (samplesBacking != null)
                    return samplesBacking.Count;
                return singleSample != null ? 1 : 0;
            }
        }

        /// <summary>
        /// Retrieves the sample at <paramref name="index"/> without allocating a backing list.
        /// </summary>
        protected HitSampleInfo GetSample(int index)
        {
            if (samplesBindable != null)
                return samplesBindable[index];
            if (samplesBacking != null)
                return samplesBacking[index];
            if (singleSample != null && index == 0)
                return singleSample;

            throw new ArgumentOutOfRangeException(nameof(index));
        }

        /// <summary>
        /// Assigns a single sample to <paramref name="target"/> without allocating a backing list when possible.
        /// </summary>
        protected static void SetSingleSample(HitObject target, HitSampleInfo sample)
        {
            if (target.samplesBindable != null)
            {
                target.samplesBindable.Clear();
                if (sample != null)
                    target.samplesBindable.Add(sample);
                return;
            }

            if (target.samplesBacking != null)
            {
                target.samplesBacking.Clear();
                if (sample != null)
                    target.samplesBacking.Add(sample);

                if (target.ObserveSampleChanges)
                    target.OnSamplesChanged();
                return;
            }

            target.singleSample = sample;
            if (target.ObserveSampleChanges)
                target.OnSamplesChanged();
        }

        /// <summary>
        /// Returns the current sample list without forcing allocation when empty, for read-only inspection.
        /// </summary>
        protected IReadOnlyList<HitSampleInfo> SamplesReadOnly
        {
            get
            {
                if (samplesBindable != null)
                    return samplesBindable;
                if (samplesBacking != null)
                    return samplesBacking;
                if (singleSample != null)
                    return new[] { singleSample };

                return Array.Empty<HitSampleInfo>();
            }
        }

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
                return [];

            var slidingSamples = new List<HitSampleInfo>(2);

            if (normalSample != null)
                slidingSamples.Add(normalSample.With("sliderslide"));

            if (whistleSample != null)
                slidingSamples.Add(whistleSample.With("sliderwhistle"));

            return slidingSamples;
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
            private readonly List<HitSampleInfo> inner;
            private readonly HitObject owner;

            public NotifyingSampleList(List<HitSampleInfo> inner, HitObject owner)
            {
                this.inner = inner;
                this.owner = owner;
            }

            public HitSampleInfo this[int index]
            {
                get => inner[index];
                set
                {
                    inner[index] = value;
                    owner.OnSamplesChanged();
                }
            }

            public int Count => inner.Count;
            public bool IsReadOnly => false;

            public void Add(HitSampleInfo item)
            {
                inner.Add(item);
                owner.OnSamplesChanged();
            }

            public void Clear()
            {
                if (inner.Count == 0)
                    return;

                inner.Clear();
                owner.OnSamplesChanged();
            }

            public bool Contains(HitSampleInfo item) => inner.Contains(item);
            public void CopyTo(HitSampleInfo[] array, int arrayIndex) => inner.CopyTo(array, arrayIndex);
            public IEnumerator<HitSampleInfo> GetEnumerator() => inner.GetEnumerator();
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => inner.GetEnumerator();
            public int IndexOf(HitSampleInfo item) => inner.IndexOf(item);

            public void Insert(int index, HitSampleInfo item)
            {
                inner.Insert(index, item);
                owner.OnSamplesChanged();
            }

            public bool Remove(HitSampleInfo item)
            {
                if (!inner.Remove(item))
                    return false;

                owner.OnSamplesChanged();
                return true;
            }

            public void RemoveAt(int index)
            {
                inner.RemoveAt(index);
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
