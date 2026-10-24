// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Lists;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Beatmaps.Timing;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Skinning;
using osu.Game.Storyboards;
using osuTK;

namespace osu.Game.Screens.Edit
{
    public partial class EditorBeatmap : TransactionalCommitComponent, IBeatmap, IBeatSnapProvider
    {
        /// <summary>
        /// Will become <c>true</c> when a new update is queued, and <c>false</c> when all updates have been applied.
        /// </summary>
        /// <remarks>
        /// This is intended to be used to avoid performing operations (like playback of samples)
        /// while mutating hitobjects.
        /// </remarks>
        public IBindable<bool> UpdateInProgress => updateInProgress;

        private readonly BindableBool updateInProgress = new BindableBool();

        /// <summary>
        /// Invoked when a <see cref="HitObject"/> is added to this <see cref="EditorBeatmap"/>.
        /// </summary>
        public event Action<HitObject> HitObjectAdded;

        /// <summary>
        /// Invoked when a <see cref="HitObject"/> is removed from this <see cref="EditorBeatmap"/>.
        /// </summary>
        public event Action<HitObject> HitObjectRemoved;

        /// <summary>
        /// Invoked when a <see cref="HitObject"/> is updated.
        /// </summary>
        public event Action<HitObject> HitObjectUpdated;

        /// <summary>
        /// Invoked after any state changes occurred which triggered a beatmap reprocess via an <see cref="IBeatmapProcessor"/>.
        /// </summary>
        /// <remarks>
        /// Beatmap processing may change the order of hitobjects. This event gives external components a chance to handle any changes
        /// not covered by the <see cref="HitObjectAdded"/> / <see cref="HitObjectUpdated"/> / <see cref="HitObjectRemoved"/> events.
        /// </remarks>
        public event Action BeatmapReprocessed;

        /// <summary>
        /// All currently selected <see cref="HitObject"/>s.
        /// </summary>
        public readonly BindableList<HitObject> SelectedHitObjects = new BindableList<HitObject>();

        /// <summary>
        /// The current placement. Null if there's no active placement.
        /// </summary>
        public readonly Bindable<HitObject> PlacementObject = new Bindable<HitObject>();

        private readonly BeatmapInfo beatmapInfo;
        public readonly IBeatmap PlayableBeatmap;

        /// <summary>
        /// Whether at least one timing control point is present and providing timing information.
        /// </summary>
        public IBindable<bool> HasTiming => hasTiming;

        private readonly Bindable<bool> hasTiming = new Bindable<bool>();

        [CanBeNull]
        public readonly EditorBeatmapSkin BeatmapSkin;

        public readonly Storyboard Storyboard;

        [Resolved(CanBeNull = true)]
        private BindableBeatDivisor beatDivisor { get; set; }

        [Resolved(CanBeNull = true)]
        private EditorClock editorClock { get; set; }

        public BindableInt PreviewTime { get; }

        private readonly IBeatmapProcessor beatmapProcessor;

        private readonly Dictionary<HitObject, Bindable<double>> startTimeBindables = new Dictionary<HitObject, Bindable<double>>();

        public EditorBeatmap(IBeatmap playableBeatmap, ISkin beatmapSkin = null, Storyboard storyboard = null, BeatmapInfo beatmapInfo = null)
        {
            PlayableBeatmap = playableBeatmap;
            PlayableBeatmap.ControlPointInfo = ConvertControlPoints(PlayableBeatmap.ControlPointInfo);

            this.beatmapInfo = beatmapInfo ?? playableBeatmap.BeatmapInfo;

            if (beatmapSkin is LegacyBeatmapSkin skin)
                BeatmapSkin = new EditorBeatmapSkin(this, skin);

            Storyboard = storyboard ?? new Storyboard();
            Storyboard.Beatmap = this;
            Storyboard.BeatmapInfo = this.beatmapInfo;

            beatmapProcessor = new EditorBeatmapProcessor(this, playableBeatmap.BeatmapInfo.Ruleset.CreateInstance());

            foreach (var obj in HitObjects)
                trackStartTime(obj);

            Breaks = new BindableList<BreakPeriod>(playableBeatmap.Breaks);
            Breaks.BindCollectionChanged((_, _) =>
            {
                BeginChange();
                try
                {
                    playableBeatmap.Breaks.Clear();
                    playableBeatmap.Breaks.AddRange(Breaks);
                }
                finally
                {
                    EndChange();
                }
            });

            Bookmarks = new BindableList<int>(toSortedDistinctArray(playableBeatmap.Bookmarks));
            Bookmarks.BindCollectionChanged((_, _) =>
            {
                BeginChange();
                try
                {
                    playableBeatmap.Bookmarks = toSortedDistinctArray(Bookmarks);
                }
                finally
                {
                    EndChange();
                }
            });

            SliderVelocityPresets = new BindableList<double>(toSortedDistinctArray(playableBeatmap.SliderVelocityPresets));
            SliderVelocityPresets.BindCollectionChanged((_, _) =>
            {
                BeginChange();
                try
                {
                    playableBeatmap.SliderVelocityPresets = toSortedDistinctArray(SliderVelocityPresets);
                }
                finally
                {
                    EndChange();
                }
            });

            PreviewTime = new BindableInt(BeatmapInfo.Metadata.PreviewTime);
            PreviewTime.BindValueChanged(s =>
            {
                BeginChange();
                try
                {
                    BeatmapInfo.Metadata.PreviewTime = s.NewValue;
                }
                finally
                {
                    EndChange();
                }
            });

            BeatmapVersion = PlayableBeatmap.BeatmapVersion;
        }

        /// <summary>
        /// Converts a <see cref="ControlPointInfo"/> such that the resultant <see cref="ControlPointInfo"/> is non-legacy.
        /// </summary>
        /// <param name="incoming">The <see cref="ControlPointInfo"/> to convert.</param>
        /// <returns>The non-legacy <see cref="ControlPointInfo"/>. <paramref name="incoming"/> is returned if already non-legacy.</returns>
        public static ControlPointInfo ConvertControlPoints(ControlPointInfo incoming)
        {
            // ensure we are not working with legacy control points.
            // if we leave the legacy points around they will be applied over any local changes on
            // ApplyDefaults calls. this should eventually be removed once the default logic is moved to the decoder/converter.
            if (!(incoming is LegacyControlPointInfo))
                return incoming;

            var newControlPoints = new ControlPointInfo();

            foreach (var controlPoint in incoming.AllControlPoints)
            {
                switch (controlPoint)
                {
                    case DifficultyControlPoint:
                    case SampleControlPoint:
                        // skip legacy types.
                        continue;

                    default:
                        newControlPoints.Add(controlPoint.Time, controlPoint);
                        break;
                }
            }

            return newControlPoints;
        }

        public BeatmapInfo BeatmapInfo
        {
            get => beatmapInfo;
            set => throw new InvalidOperationException($"Can't set {nameof(BeatmapInfo)} on {nameof(EditorBeatmap)}");
        }

        public BeatmapMetadata Metadata => beatmapInfo.Metadata;

        public BeatmapDifficulty Difficulty
        {
            get => PlayableBeatmap.Difficulty;
            set => PlayableBeatmap.Difficulty = value;
        }

        public ControlPointInfo ControlPointInfo
        {
            get => PlayableBeatmap.ControlPointInfo;
            set => PlayableBeatmap.ControlPointInfo = value;
        }

        public readonly BindableList<BreakPeriod> Breaks;

        SortedList<BreakPeriod> IBeatmap.Breaks
        {
            get => PlayableBeatmap.Breaks;
            set => PlayableBeatmap.Breaks = value;
        }

        public double TotalBreakTime => PlayableBeatmap.TotalBreakTime;

        public IReadOnlyList<HitObject> HitObjects => PlayableBeatmap.HitObjects;

        public IEnumerable<BeatmapStatistic> GetStatistics() => PlayableBeatmap.GetStatistics();

        public double GetMostCommonBeatLength() => PlayableBeatmap.GetMostCommonBeatLength();

        public double AudioLeadIn
        {
            get => PlayableBeatmap.AudioLeadIn;
            set => PlayableBeatmap.AudioLeadIn = value;
        }

        public float StackLeniency
        {
            get => PlayableBeatmap.StackLeniency;
            set => PlayableBeatmap.StackLeniency = value;
        }

        public bool SpecialStyle
        {
            get => PlayableBeatmap.SpecialStyle;
            set => PlayableBeatmap.SpecialStyle = value;
        }

        public bool LetterboxInBreaks
        {
            get => PlayableBeatmap.LetterboxInBreaks;
            set => PlayableBeatmap.LetterboxInBreaks = value;
        }

        public bool WidescreenStoryboard
        {
            get => PlayableBeatmap.WidescreenStoryboard;
            set => PlayableBeatmap.WidescreenStoryboard = value;
        }

        public bool EpilepsyWarning
        {
            get => PlayableBeatmap.EpilepsyWarning;
            set => PlayableBeatmap.EpilepsyWarning = value;
        }

        public bool SamplesMatchPlaybackRate
        {
            get => PlayableBeatmap.SamplesMatchPlaybackRate;
            set => PlayableBeatmap.SamplesMatchPlaybackRate = value;
        }

        public double DistanceSpacing
        {
            get => PlayableBeatmap.DistanceSpacing;
            set => PlayableBeatmap.DistanceSpacing = value;
        }

        public int GridSize
        {
            get => PlayableBeatmap.GridSize;
            set => PlayableBeatmap.GridSize = value;
        }

        public PositionSnapGridType GridType
        {
            get => PlayableBeatmap.GridType;
            set => PlayableBeatmap.GridType = value;
        }

        public Vector2 GridOffset
        {
            get => PlayableBeatmap.GridOffset;
            set => PlayableBeatmap.GridOffset = value;
        }

        public float GridRotation
        {
            get => PlayableBeatmap.GridRotation;
            set => PlayableBeatmap.GridRotation = value;
        }

        public double TimelineZoom
        {
            get => PlayableBeatmap.TimelineZoom;
            set => PlayableBeatmap.TimelineZoom = value;
        }

        public CountdownType Countdown
        {
            get => PlayableBeatmap.Countdown;
            set => PlayableBeatmap.Countdown = value;
        }

        public int CountdownOffset
        {
            get => PlayableBeatmap.CountdownOffset;
            set => PlayableBeatmap.CountdownOffset = value;
        }

        public readonly BindableList<int> Bookmarks;

        int[] IBeatmap.Bookmarks
        {
            get => PlayableBeatmap.Bookmarks;
            set => PlayableBeatmap.Bookmarks = value;
        }

        public readonly BindableList<double> SliderVelocityPresets;

        double[] IBeatmap.SliderVelocityPresets
        {
            get => PlayableBeatmap.SliderVelocityPresets;
            set => PlayableBeatmap.SliderVelocityPresets = value;
        }

        public int BeatmapVersion { get; set; }

        public IBeatmap Clone() => (EditorBeatmap)MemberwiseClone();

        private IList mutableHitObjects => (IList)PlayableBeatmap.HitObjects;

        private readonly List<HitObject> batchPendingInserts = new List<HitObject>();

        private readonly List<HitObject> batchPendingDeletes = new List<HitObject>();

        private readonly HashSet<HitObject> batchPendingUpdates = new HashSet<HitObject>();

        private readonly List<HitObject> snapshotDeletes = new List<HitObject>();

        private readonly List<HitObject> snapshotInserts = new List<HitObject>();

        private readonly List<HitObject> snapshotUpdates = new List<HitObject>();

        /// <summary>
        /// Perform the provided action on every selected hitobject.
        /// Changes will be grouped as one history action.
        /// </summary>
        /// <remarks>
        /// Note that this incurs a full state save, and as such requires the entire beatmap to be encoded, etc.
        /// Very frequent use of this method (e.g. once a frame) is most discouraged.
        /// If there is need to do so, use local precondition checks to eliminate changes that are known to be no-ops.
        /// </remarks>
        /// <param name="action">The action to perform.</param>
        public void PerformOnSelection(Action<HitObject> action)
        {
            if (SelectedHitObjects.Count == 0)
                return;

            BeginChange();
            try
            {
                for (int i = 0; i < SelectedHitObjects.Count; i++)
                {
                    var h = SelectedHitObjects[i];
                    action(h);
                    Update(h);
                }
            }
            finally
            {
                EndChange();
            }
        }

        /// <summary>
        /// Adds a collection of <see cref="HitObject"/>s to this <see cref="EditorBeatmap"/>.
        /// </summary>
        /// <param name="hitObjects">The <see cref="HitObject"/>s to add.</param>
        public void AddRange(IEnumerable<HitObject> hitObjects)
        {
            BeginChange();
            try
            {
                foreach (var h in hitObjects)
                    Add(h);
            }
            finally
            {
                EndChange();
            }
        }

        /// <summary>
        /// Adds a <see cref="HitObject"/> to this <see cref="EditorBeatmap"/>.
        /// </summary>
        /// <param name="hitObject">The <see cref="HitObject"/> to add.</param>
        public void Add(HitObject hitObject)
        {
            // Preserve existing sorting order in the beatmap
            int insertionIndex = findInsertionIndex(PlayableBeatmap.HitObjects, hitObject.StartTime);
            Insert(insertionIndex + 1, hitObject);
        }

        /// <summary>
        /// Inserts a <see cref="HitObject"/> into this <see cref="EditorBeatmap"/>.
        /// </summary>
        /// <remarks>
        /// It is the invoker's responsibility to make sure that <see cref="HitObject"/> sorting order is maintained.
        /// </remarks>
        /// <param name="index">The index to insert the <see cref="HitObject"/> at.</param>
        /// <param name="hitObject">The <see cref="HitObject"/> to insert.</param>
        public void Insert(int index, HitObject hitObject)
        {
            trackStartTime(hitObject);

            mutableHitObjects.Insert(index, hitObject);

            BeginChange();
            try
            {
                batchPendingInserts.Add(hitObject);
            }
            finally
            {
                EndChange();
            }
        }

        /// <summary>
        /// Updates a <see cref="HitObject"/>, invoking <see cref="HitObject.ApplyDefaults"/> and re-processing the beatmap.
        /// </summary>
        /// <param name="hitObject">The <see cref="HitObject"/> to update.</param>
        public void Update([NotNull] HitObject hitObject)
        {
            // updates are debounced regardless of whether a batch is active.
            batchPendingUpdates.Add(hitObject);

            updateInProgress.Value = true;
        }

        /// <summary>
        /// Update all hit objects with potentially changed difficulty or control point data.
        /// </summary>
        public void UpdateAllHitObjects()
        {
            batchPendingUpdates.EnsureCapacity(batchPendingUpdates.Count + HitObjects.Count);

            foreach (var h in HitObjects)
                batchPendingUpdates.Add(h);

            updateInProgress.Value = true;
        }

        /// <summary>
        /// Removes a <see cref="HitObject"/> from this <see cref="EditorBeatmap"/>.
        /// </summary>
        /// <param name="hitObject">The <see cref="HitObject"/> to remove.</param>
        /// <returns>True if the <see cref="HitObject"/> has been removed, false otherwise.</returns>
        public bool Remove(HitObject hitObject)
        {
            int index = FindIndex(hitObject);

            if (index == -1)
                return false;

            RemoveAt(index);
            return true;
        }

        /// <summary>
        /// Removes a collection of <see cref="HitObject"/>s to this <see cref="EditorBeatmap"/>.
        /// </summary>
        /// <param name="hitObjects">The <see cref="HitObject"/>s to remove.</param>
        public void RemoveRange(IEnumerable<HitObject> hitObjects)
        {
            var objectsToRemove = ReferenceEquals(hitObjects, SelectedHitObjects)
                ? SelectedHitObjects.ToArray()
                : hitObjects as IReadOnlyList<HitObject> ?? hitObjects.ToArray();
            if (objectsToRemove.Count == 0)
                return;

            BeginChange();
            try
            {
                for (int i = 0; i < objectsToRemove.Count; i++)
                    Remove(objectsToRemove[i]);
            }
            finally
            {
                EndChange();
            }
        }

        /// <summary>
        /// Finds the index of a <see cref="HitObject"/> in this <see cref="EditorBeatmap"/>.
        /// </summary>
        /// <param name="hitObject">The <see cref="HitObject"/> to search for.</param>
        /// <returns>The index of <paramref name="hitObject"/>.</returns>
        public int FindIndex(HitObject hitObject) => mutableHitObjects.IndexOf(hitObject);

        /// <summary>
        /// Removes a <see cref="HitObject"/> at an index in this <see cref="EditorBeatmap"/>.
        /// </summary>
        /// <param name="index">The index of the <see cref="HitObject"/> to remove.</param>
        public void RemoveAt(int index)
        {
            HitObject hitObject = (HitObject)mutableHitObjects[index]!;

            mutableHitObjects.RemoveAt(index);

            if (startTimeBindables.Remove(hitObject, out var bindable))
                bindable.UnbindAll();

            BeginChange();
            try
            {
                if (batchPendingInserts.Remove(hitObject))
                {
                    batchPendingUpdates.Remove(hitObject);
                }
                else
                {
                    batchPendingDeletes.Add(hitObject);
                }
            }
            finally
            {
                EndChange();
            }
        }

        protected override void Update()
        {
            base.Update();

            if (batchPendingUpdates.Count > 0 || batchPendingInserts.Count > 0 || batchPendingDeletes.Count > 0)
                UpdateState();

            hasTiming.Value = editorClock != null && double.IsFinite(editorClock.CurrentTime) && ControlPointInfo.TimingPoints.Count > 0;
        }

        protected override void UpdateState()
        {
            if (batchPendingUpdates.Count == 0 && batchPendingDeletes.Count == 0 && batchPendingInserts.Count == 0)
                return;

            // if the user is doing edits to this beatmaps via this flow, we better bump the beatmap version
            // because the beatmap encoder can only output this specific beatmap version anyway,
            // so *not* bumping it could lead to results that look misleading at best.
            BeatmapVersion = LegacyBeatmapEncoder.FIRST_LAZER_VERSION;
            beatmapProcessor.PreProcess();

            foreach (var h in batchPendingDeletes) processHitObject(h);
            foreach (var h in batchPendingInserts) processHitObject(h);
            foreach (var h in batchPendingUpdates) processHitObject(h);

            beatmapProcessor.PostProcess();

            // Snapshot and clear the pending lists before invoking any callbacks, so changes triggered by callbacks are preserved for the next update.
            snapshotDeletes.Clear();
            snapshotDeletes.AddRange(batchPendingDeletes);
            batchPendingDeletes.Clear();

            snapshotInserts.Clear();
            snapshotInserts.AddRange(batchPendingInserts);
            batchPendingInserts.Clear();

            snapshotUpdates.Clear();
            snapshotUpdates.AddRange(batchPendingUpdates);
            batchPendingUpdates.Clear();

            BeatmapReprocessed?.Invoke();

            if (SelectedHitObjects.Count > 0)
            {
                for (int i = 0; i < snapshotDeletes.Count; i++)
                    SelectedHitObjects.Remove(snapshotDeletes[i]);
            }

            for (int i = 0; i < snapshotDeletes.Count; i++) HitObjectRemoved?.Invoke(snapshotDeletes[i]);
            for (int i = 0; i < snapshotInserts.Count; i++) HitObjectAdded?.Invoke(snapshotInserts[i]);
            for (int i = 0; i < snapshotUpdates.Count; i++) HitObjectUpdated?.Invoke(snapshotUpdates[i]);

            updateInProgress.Value = batchPendingUpdates.Count > 0 || batchPendingInserts.Count > 0 || batchPendingDeletes.Count > 0;
        }

        /// <summary>
        /// Clears all <see cref="HitObjects"/> from this <see cref="EditorBeatmap"/>.
        /// </summary>
        public void Clear()
        {
            if (mutableHitObjects.Count == 0)
                return;

            BeginChange();
            try
            {
                for (int i = mutableHitObjects.Count - 1; i >= 0; i--)
                    RemoveAt(i);
            }
            finally
            {
                EndChange();
            }
        }

        private void processHitObject(HitObject hitObject) => hitObject.ApplyDefaults(ControlPointInfo, PlayableBeatmap.Difficulty);

        private void trackStartTime(HitObject hitObject)
        {
            if (startTimeBindables.Remove(hitObject, out var existing))
                existing.UnbindAll();

            startTimeBindables[hitObject] = hitObject.StartTimeBindable.GetBoundCopy();
            startTimeBindables[hitObject].ValueChanged += e => onHitObjectStartTimeChanged(hitObject, e.OldValue);
        }

        private void onHitObjectStartTimeChanged(HitObject hitObject, double oldStartTime)
        {
            var hitObjects = PlayableBeatmap.HitObjects;
            int count = hitObjects.Count;

            if (count <= 1)
            {
                Update(hitObject);
                return;
            }

            int currentIndex = findCurrentHitObjectIndex(hitObjects, hitObject, oldStartTime);

            if (currentIndex != -1)
            {
                double newStartTime = hitObject.StartTime;
                bool orderPreserved = (currentIndex == 0 || hitObjects[currentIndex - 1].StartTime <= newStartTime)
                                   && (currentIndex == count - 1 || newStartTime <= hitObjects[currentIndex + 1].StartTime);

                if (orderPreserved)
                {
                    Update(hitObject);
                    return;
                }

                mutableHitObjects.RemoveAt(currentIndex);
            }
            else
            {
                int fallbackIndex = mutableHitObjects.IndexOf(hitObject);
                if (fallbackIndex != -1)
                    mutableHitObjects.RemoveAt(fallbackIndex);
            }

            int insertionIndex = findInsertionIndex(PlayableBeatmap.HitObjects, hitObject.StartTime);
            mutableHitObjects.Insert(insertionIndex + 1, hitObject);

            Update(hitObject);
        }

        private int findCurrentHitObjectIndex(IReadOnlyList<HitObject> list, HitObject hitObject, double oldStartTime)
        {
            int count = list.Count;
            if (count == 0)
                return -1;

            if (!double.IsFinite(oldStartTime))
                return mutableHitObjects.IndexOf(hitObject);

            int low = 0;
            int high = count - 1;
            int candidateIndex = -1;

            while (low <= high)
            {
                int mid = low + ((high - low) >> 1);
                double midTime = list[mid].StartTime;

                if (Precision.AlmostEquals(midTime, oldStartTime, 1e-4))
                {
                    candidateIndex = mid;
                    break;
                }

                if (midTime < oldStartTime)
                    low = mid + 1;
                else
                    high = mid - 1;
            }

            if (candidateIndex != -1)
            {
                if (ReferenceEquals(list[candidateIndex], hitObject))
                    return candidateIndex;

                for (int i = candidateIndex - 1; i >= 0 && Math.Abs(list[i].StartTime - oldStartTime) <= 1.0; i--)
                {
                    if (ReferenceEquals(list[i], hitObject))
                        return i;
                }

                for (int i = candidateIndex + 1; i < count && Math.Abs(list[i].StartTime - oldStartTime) <= 1.0; i++)
                {
                    if (ReferenceEquals(list[i], hitObject))
                        return i;
                }
            }

            return mutableHitObjects.IndexOf(hitObject);
        }

        private int findInsertionIndex(IReadOnlyList<HitObject> list, double startTime)
        {
            if (!double.IsFinite(startTime))
                startTime = 0;

            int low = 0;
            int high = list.Count - 1;
            int result = -1;

            while (low <= high)
            {
                int mid = low + ((high - low) >> 1);

                if (list[mid].StartTime <= startTime)
                {
                    result = mid;
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            return result;
        }

        public double SnapTime(double time, double? referenceTime)
        {
            if (!double.IsFinite(time))
                return 0;

            if (referenceTime.HasValue && !double.IsFinite(referenceTime.Value))
                referenceTime = null;

            double result = ControlPointInfo.GetClosestSnappedTime(time, Math.Max(1, BeatDivisor), referenceTime);
            return double.IsFinite(result) ? result : time;
        }

        /// <summary>
        /// Snaps every hit object's start time (and end time when applicable) to the current snap divisor.
        /// </summary>
        public void SnapAllHitObjectsToCurrentDivisor()
        {
            if (HitObjects.Count == 0)
                return;

            BeginChange();

            try
            {
                for (int i = 0; i < HitObjects.Count; i++)
                {
                    var hitObject = HitObjects[i];
                    double oldStart = hitObject.StartTime;
                    double oldEnd = hitObject.GetEndTime();

                    double newStart = SnapTime(oldStart, null);
                    double newEnd = Math.Max(newStart + GetBeatLengthAtTime(newStart), SnapTime(oldEnd, newStart));

                    if (!double.IsFinite(newStart) || !double.IsFinite(newEnd))
                        continue;

                    hitObject.StartTime = newStart;

                    switch (hitObject)
                    {
                        // Sliders and juice streams: end time comes from path length and velocity, so scale slider velocity to match the snapped duration.
                        case IHasPathWithRepeats and IHasSliderVelocity sv:
                        {
                            double oldDuration = oldEnd - oldStart;
                            double newDurationTarget = newEnd - newStart;

                            if (oldDuration > 0 && newDurationTarget > 0 && double.IsFinite(oldDuration) && double.IsFinite(newDurationTarget))
                            {
                                double targetMultiplier = sv.SliderVelocityMultiplier * (oldDuration / newDurationTarget);
                                if (double.IsFinite(targetMultiplier))
                                    sv.SliderVelocityMultiplier = Math.Clamp(targetMultiplier, sv.SliderVelocityMultiplierBindable.MinValue, sv.SliderVelocityMultiplierBindable.MaxValue);
                            }

                            break;
                        }

                        // Long notes with a real duration (spinners, hold notes, swells, etc.).
                        case IHasDuration hasDuration:
                            hasDuration.Duration = Math.Max(0, newEnd - newStart);
                            break;
                    }
                }

                UpdateAllHitObjects();
            }
            finally
            {
                EndChange();
            }
        }

        public double GetBeatLengthAtTime(double referenceTime)
        {
            if (!double.IsFinite(referenceTime))
                referenceTime = 0;

            int divisor = Math.Max(1, BeatDivisor);
            double beatLength = ControlPointInfo.TimingPointAt(referenceTime).BeatLength;
            return beatLength > 0 && double.IsFinite(beatLength) ? beatLength / divisor : 500.0 / divisor;
        }

        public int BeatDivisor => Math.Max(1, beatDivisor?.Value ?? 1);

        private static int[] toSortedDistinctArray(IEnumerable<int> input)
        {
            if (input == null)
                return Array.Empty<int>();

            int[] array = input as int[] ?? input.ToArray();
            if (array.Length <= 1)
                return array.Length == 0 ? Array.Empty<int>() : (int[])array.Clone();

            var result = (int[])array.Clone();
            Array.Sort(result);
            int uniqueCount = 1;
            for (int i = 1; i < result.Length; i++)
            {
                if (result[i] != result[uniqueCount - 1])
                    result[uniqueCount++] = result[i];
            }

            if (uniqueCount == result.Length)
                return result;

            Array.Resize(ref result, uniqueCount);
            return result;
        }

        private static double[] toSortedDistinctArray(IEnumerable<double> input)
        {
            if (input == null)
                return Array.Empty<double>();

            double[] array = input as double[] ?? input.ToArray();
            if (array.Length <= 1)
                return array.Length == 0 ? Array.Empty<double>() : (double[])array.Clone();

            var result = (double[])array.Clone();
            Array.Sort(result);
            int uniqueCount = 1;
            for (int i = 1; i < result.Length; i++)
            {
                if (result[i] != result[uniqueCount - 1])
                    result[uniqueCount++] = result[i];
            }

            if (uniqueCount == result.Length)
                return result;

            Array.Resize(ref result, uniqueCount);
            return result;
        }

        protected override void Dispose(bool isDisposing)
        {
            HitObjectAdded = null;
            HitObjectRemoved = null;
            HitObjectUpdated = null;
            BeatmapReprocessed = null;

            foreach (var bindable in startTimeBindables.Values)
                bindable.UnbindAll();
            startTimeBindables.Clear();

            Breaks?.UnbindAll();
            Bookmarks?.UnbindAll();
            SliderVelocityPresets?.UnbindAll();
            PreviewTime?.UnbindAll();
            SelectedHitObjects?.UnbindAll();
            PlacementObject?.UnbindAll();
            hasTiming?.UnbindAll();
            updateInProgress?.UnbindAll();

            BeatmapSkin?.Dispose();
            base.Dispose(isDisposing);
        }
    }
}
