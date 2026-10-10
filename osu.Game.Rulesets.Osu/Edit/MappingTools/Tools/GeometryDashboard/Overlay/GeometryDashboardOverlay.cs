// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Platform;
using osu.Game.Graphics;
using osu.Game.Overlays;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Edit.Tools;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Snap;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Snap;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Edit;
using osuTK;
using osuTK.Input;
using Box2 = osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry.Box2;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Overlay
{
    public partial class GeometryDashboardOverlay : CompositeDrawable, ISnapProvider
    {
        private static readonly Box2 playfield_bounds = new(-128, -128, 640, 512);
        private static readonly Colour4 snap_indicator_colour = Colour4.FromHex("f59e0b");

        public BindableBool IsEnabled { get; } = new BindableBool(false);
        public BindableBool SnappingActive { get; } = new BindableBool(true);

        BindableBool ISnapProvider.SnappingEnabled => SnappingActive;
        BindableDouble ISnapProvider.SnapDistance => SnapProvider.SnapDistance;
        bool ISnapProvider.TrySnap(Vector2 gamefieldCoord, out Vector2 snappedCoord) => SnapProvider.TrySnap(gamefieldCoord, out snappedCoord);
        public BindableInt InceptionLevel { get; } = new BindableInt(3) { MinValue = 1, MaxValue = 5 };
        public Bindable<SelectedHitObjectMode> SelectionMode { get; } = new Bindable<SelectedHitObjectMode>(SelectedHitObjectMode.RecentOrSelected);
        public BindableInt RecentNotesCount { get; } = new BindableInt(3) { MinValue = 2, MaxValue = 6 };
        public BindableDouble GeometryLifespanMs { get; } = new BindableDouble(800.0) { MinValue = 200.0, MaxValue = 3000.0, Precision = 50.0 };
        public BindableInt StickySelectionCount { get; } = new BindableInt(0);
        public BindableBool IsGeometryFrozen { get; } = new BindableBool(false);
        public BindableInt LockedObjectsCount { get; } = new BindableInt(0);
        public BindableBool IsSelectionPinned { get; } = new BindableBool(false);
        public BindableInt PinnedSelectionCount { get; } = new BindableInt(0);
        public BindableBool SmartRetentionEnabled { get; } = new BindableBool(true);

        public BindableDouble AcceptableDifference { get; } = new BindableDouble(2.0) { MinValue = 0.5, MaxValue = 10.0 };
        public Bindable<string> CurrentPresetId { get; } = new Bindable<string>("builtin_default");

        public BindableDouble PointSizeMultiplier { get; } = new BindableDouble(1.0) { MinValue = 0.5, MaxValue = 2.5, Precision = 0.1 };
        public BindableDouble PointOpacity { get; } = new BindableDouble(0.9) { MinValue = 0.1, MaxValue = 1.0, Precision = 0.05 };
        public BindableDouble LineThicknessMultiplier { get; } = new BindableDouble(1.0) { MinValue = 0.5, MaxValue = 3.0, Precision = 0.1 };
        public BindableDouble LineOpacity { get; } = new BindableDouble(0.85) { MinValue = 0.1, MaxValue = 1.0, Precision = 0.05 };
        public BindableDouble CircleThicknessMultiplier { get; } = new BindableDouble(1.0) { MinValue = 0.5, MaxValue = 3.0, Precision = 0.1 };
        public BindableDouble CircleOpacity { get; } = new BindableDouble(0.85) { MinValue = 0.1, MaxValue = 1.0, Precision = 0.05 };
        public BindableBool ColorByLayer { get; } = new BindableBool(false);

        public RelevantObjectsGeneratorCollection Generators { get; }
        public LayerCollection LayerCollection { get; }
        public GeometrySnapProvider SnapProvider { get; }

        public BindableInt PointCount { get; } = new BindableInt();
        public BindableInt LineCount { get; } = new BindableInt();
        public BindableInt CircleCount { get; } = new BindableInt();

        [Resolved(canBeNull: true)]
        private Storage? storage { get; set; }

        [Resolved(canBeNull: true)]
        private EditorBeatmap? editorBeatmap { get; set; }

        [Resolved(canBeNull: true)]
        private EditorClock? editorClock { get; set; }

        [Resolved(canBeNull: true)]
        private Playfield? playfield { get; set; }

        [Resolved(canBeNull: true)]
        private HitObjectComposer? composer { get; set; }

        [Resolved(canBeNull: true)]
        private OverlayColourProvider? colourProvider { get; set; }

        [Resolved(canBeNull: true)]
        private OsuColour? colours { get; set; }

        private readonly Container linesContainer;
        private readonly Container circlesContainer;
        private readonly Container pointsContainer;
        private readonly Container snapIndicatorContainer;

        private CircularContainer? snapIndicator;

        private IBindableList<HitObject>? selectedHitObjects;
        private readonly List<OsuHitObject> stickySelectedHitObjects = [];
        private readonly List<OsuHitObject> pinnedHitObjects = [];
        private readonly List<OsuHitObject> retainedHitObjects = [];
        private readonly Dictionary<OsuHitObject, (Vector2 Position, double StartTime, int PathVersion)> trackedObjectStates = [];
        private CompositionTool? lastActiveTool;

        internal bool? MockIsPlacementToolForTesting { get; set; }

        private GeometryDashboardPresetManager? presetManager;
        public GeometryDashboardPresetManager PresetManager => presetManager ??= new GeometryDashboardPresetManager(storage);

        private bool isRestoring;
        private bool savePending;
        private double lastSaveRequestTime;

        private double lastClockTime = double.NaN;
        private double lastRebuildTime;
        private bool needsRebuild = true;
        private double lastSnapTime;
        private double currentFrameTime => Clock?.CurrentTime ?? editorClock?.CurrentTime ?? 0;

        public GeometryDashboardOverlay()
        {
            RelativeSizeAxes = Axes.Both;
            AlwaysPresent = true;
            Alpha = 0;

            Generators = GeometryDashboardGenerators.CreateDefaultGenerators();
            LayerCollection = new LayerCollection(Generators, AcceptableDifference.Value);
            LayerCollection.SetInceptionLevel(InceptionLevel.Value + 1);
            SnapProvider = new GeometrySnapProvider(LayerCollection);
            setupBindings();

            InternalChildren =
            [
                linesContainer = new Container { RelativeSizeAxes = Axes.Both },
                circlesContainer = new Container { RelativeSizeAxes = Axes.Both },
                pointsContainer = new Container { RelativeSizeAxes = Axes.Both },
                snapIndicatorContainer = new Container { RelativeSizeAxes = Axes.Both }
            ];
        }

        private void setupBindings()
        {
            SnapProvider.SnappingEnabled.BindTo(SnappingActive);
            SnapProvider.SnapDistance.BindValueChanged(_ => RequestSaveState());

            InceptionLevel.BindValueChanged(val =>
            {
                LayerCollection.SetInceptionLevel(val.NewValue + 1);
                ScheduleRebuild();
                RequestSaveState();
            });

            AcceptableDifference.BindValueChanged(val =>
            {
                LayerCollection.AcceptableDifference = val.NewValue;
                ScheduleRebuild();
                RequestSaveState();
            });

            bindOverlaySettings();

            foreach (var gen in Generators)
                bindGeneratorSettings(gen);
        }

        private void bindRebuildAndSave<T>(IBindable<T> bindable) =>
            bindable.BindValueChanged(_ => { ScheduleRebuild(); RequestSaveState(); });

        private void bindOverlaySettings()
        {
            bindRebuildAndSave(SelectionMode);
            bindRebuildAndSave(RecentNotesCount);
            bindRebuildAndSave(GeometryLifespanMs);
            bindRebuildAndSave(PointSizeMultiplier);
            bindRebuildAndSave(PointOpacity);
            bindRebuildAndSave(LineThicknessMultiplier);
            bindRebuildAndSave(LineOpacity);
            bindRebuildAndSave(CircleThicknessMultiplier);
            bindRebuildAndSave(CircleOpacity);
            bindRebuildAndSave(ColorByLayer);
            bindRebuildAndSave(SmartRetentionEnabled);

            IsEnabled.BindValueChanged(enabled =>
            {
                Alpha = enabled.NewValue ? 1 : 0;
                if (enabled.NewValue)
                {
                    ScheduleRebuild();
                }
                else
                {
                    linesContainer?.Clear();
                    circlesContainer?.Clear();
                    pointsContainer?.Clear();
                    if (snapIndicator is not null) snapIndicator.Alpha = 0;
                    LayerCollection?.Clear();
                    ClearStickySelection();
                    PointCount.Value = 0;
                    LineCount.Value = 0;
                    CircleCount.Value = 0;
                }
                RequestSaveState();
            });

            SnappingActive.BindValueChanged(_ => RequestSaveState());
            CurrentPresetId.BindValueChanged(_ => RequestSaveState());
            IsGeometryFrozen.BindValueChanged(_ => ScheduleRebuild());
            IsSelectionPinned.BindValueChanged(_ => ScheduleRebuild());
        }

        private void bindGeneratorSettings(RelevantObjectsGenerator gen)
        {
            bindRebuildAndSave(gen.Settings.IsActive);
            bindRebuildAndSave(gen.Settings.IsSequential);
            bindRebuildAndSave(gen.Settings.IsDeep);
            bindRebuildAndSave(gen.Settings.RelevancyRatio);
            bindRebuildAndSave(gen.Settings.GeneratesInheritable);
            bindRebuildAndSave(gen.Settings.PredicateNeedSelected);
            bindRebuildAndSave(gen.Settings.PredicateNeedLocked);
            bindRebuildAndSave(gen.Settings.PredicateNeedGeneratedByThis);
            bindRebuildAndSave(gen.Settings.PredicateNeedGeneratedNotByThis);

            if (gen.Settings is ScaleRotateGeneratorSettings sr)
            {
                bindRebuildAndSave(sr.Angle);
                bindRebuildAndSave(sr.Scalar);
            }
            else if (gen.Settings is SinglePointCircleGeneratorSettings spc)
            {
                bindRebuildAndSave(spc.Radius);
            }
            else if (gen.Settings is SliderPathGeneratorSettings spg)
            {
                bindRebuildAndSave(spg.PointDensity);
            }
        }

        public GeometryDashboardOverlaySettingsData GetOverlaySettingsData() => new GeometryDashboardOverlaySettingsData
        {
            IsEnabled = IsEnabled.Value,
            SnappingActive = SnappingActive.Value,
            InceptionLevel = InceptionLevel.Value,
            SelectionMode = SelectionMode.Value,
            RecentNotesCount = RecentNotesCount.Value,
            GeometryLifespanMs = GeometryLifespanMs.Value,
            AcceptableDifference = AcceptableDifference.Value,
            SnapDistance = SnapProvider.SnapDistance.Value,
            PointSizeMultiplier = PointSizeMultiplier.Value,
            PointOpacity = PointOpacity.Value,
            LineThicknessMultiplier = LineThicknessMultiplier.Value,
            LineOpacity = LineOpacity.Value,
            CircleThicknessMultiplier = CircleThicknessMultiplier.Value,
            CircleOpacity = CircleOpacity.Value,
            ColorByLayer = ColorByLayer.Value,
            SmartRetentionEnabled = SmartRetentionEnabled.Value
        };

        public void RequestSaveState()
        {
            if (isRestoring || !IsLoaded) return;
            savePending = true;
            lastSaveRequestTime = currentFrameTime;
        }

        public void SaveCurrentState()
        {
            if (isRestoring) return;
            savePending = false;
            try
            {
                PresetManager.SaveCurrentState(
                    Generators,
                    CurrentPresetId.Value,
                    GetOverlaySettingsData(),
                    GeometryDashboardStrings.ActiveLanguage.Value);
            }
            catch (Exception ex)
            {
                osu.Framework.Logging.Logger.Log($"[GeometryDashboard] Failed to save state: {ex.Message}");
            }
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            isRestoring = true;
            try
            {
                PresetManager.RestoreState(Generators, this);
            }
            catch (Exception ex)
            {
                osu.Framework.Logging.Logger.Log($"[GeometryDashboard] Failed to restore state: {ex.Message}");
            }
            finally
            {
                isRestoring = false;
            }

            Colour4 indicatorColour = colours != null ? (Colour4)colours.Yellow : snap_indicator_colour;

            snapIndicatorContainer.Add(snapIndicator = new CircularContainer
            {
                Size = new Vector2(16),
                Origin = Anchor.Centre,
                Masking = true,
                BorderThickness = 2.5f,
                BorderColour = indicatorColour,
                Alpha = 0,
                Child = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = indicatorColour.Opacity(0.3f)
                }
            });

            subscribeBeatmapEvents();
        }

        internal void SetEditorContext(EditorBeatmap beatmap, EditorClock clock, HitObjectComposer? testComposer = null, Playfield? testPlayfield = null)
        {
            unsubscribeBeatmapEvents();

            editorBeatmap = beatmap;
            editorClock = clock;
            composer = testComposer;
            if (testPlayfield is not null)
                playfield = testPlayfield;

            subscribeBeatmapEvents();

            ScheduleRebuild();
        }

        private void subscribeBeatmapEvents()
        {
            if (editorBeatmap is null) return;

            selectedHitObjects = editorBeatmap.SelectedHitObjects.GetBoundCopy();
            selectedHitObjects.BindCollectionChanged((_, _) => onSelectionChanged(), true);
            editorBeatmap.HitObjectUpdated += onHitObjectUpdated;
            editorBeatmap.HitObjectAdded += onHitObjectAdded;
            editorBeatmap.HitObjectRemoved += onHitObjectRemoved;
            editorBeatmap.BeatmapReprocessed += onBeatmapReprocessed;
            editorBeatmap.TransactionEnded += onTransactionEnded;
            editorBeatmap.SaveStateTriggered += onTransactionEnded;
        }

        private void unsubscribeBeatmapEvents()
        {
            selectedHitObjects?.UnbindAll();
            if (editorBeatmap is null) return;

            editorBeatmap.HitObjectUpdated -= onHitObjectUpdated;
            editorBeatmap.HitObjectAdded -= onHitObjectAdded;
            editorBeatmap.HitObjectRemoved -= onHitObjectRemoved;
            editorBeatmap.BeatmapReprocessed -= onBeatmapReprocessed;
            editorBeatmap.TransactionEnded -= onTransactionEnded;
            editorBeatmap.SaveStateTriggered -= onTransactionEnded;
        }

        public void ClearStickySelection()
        {
            stickySelectedHitObjects.Clear();
            StickySelectionCount.Value = 0;
            retainedHitObjects.Clear();
            ScheduleRebuild();
        }

        public void ToggleFreezeGeometry()
        {
            if (IsGeometryFrozen.Value)
                ClearFrozenGeometry();
            else
                FreezeCurrentGeometry();
        }

        public void FreezeCurrentGeometry()
        {
            var rootLayer = LayerCollection.GetRootLayer();
            var drawablesToLock = new List<IRelevantObject>();

            for (int l = 0; l < LayerCollection.ObjectLayers.Count; l++)
            {
                foreach (var list in LayerCollection.ObjectLayers[l].Objects.Values)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var o = list[i];
                        if (o is IRelevantDrawable and not RelevantHitObject && !o.IsLocked)
                            drawablesToLock.Add(o);
                    }
                }
            }

            if (drawablesToLock.Count == 0)
                return;

            for (int i = 0; i < drawablesToLock.Count; i++)
            {
                var lockedObj = drawablesToLock[i].GetLockedRelevantObject();
                rootLayer.Add(lockedObj, false);
            }

            IsGeometryFrozen.Value = true;
            updateLockedCount();
            renderAllDrawables();
        }

        public void ClearFrozenGeometry()
        {
            LayerCollection.ClearLockedObjects();
            IsGeometryFrozen.Value = false;
            updateLockedCount();
            ScheduleRebuild();
        }

        private void updateLockedCount()
        {
            int count = LayerCollection.GetLockedObjectsCount();
            LockedObjectsCount.Value = count;
            if (count == 0 && IsGeometryFrozen.Value)
                IsGeometryFrozen.Value = false;
        }

        public bool IsSelectionPinnedFor(IEnumerable<HitObject>? hitObjects)
        {
            if (hitObjects is null || pinnedHitObjects.Count == 0) return false;

            if (hitObjects is IReadOnlyList<HitObject> list)
            {
                bool anyOsu = false;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] is OsuHitObject osuHo)
                    {
                        anyOsu = true;
                        if (!pinnedHitObjects.Contains(osuHo))
                            return false;
                    }
                }
                return anyOsu;
            }

            bool anyOsuEnumerable = false;
            foreach (var ho in hitObjects)
            {
                if (ho is OsuHitObject osuHo)
                {
                    anyOsuEnumerable = true;
                    if (!pinnedHitObjects.Contains(osuHo))
                        return false;
                }
            }

            return anyOsuEnumerable;
        }

        public void TogglePinSelection()
        {
            var liveSelected = getOsuHitObjects(editorBeatmap?.SelectedHitObjects);
            if (liveSelected.Count == 0 && stickySelectedHitObjects.Count > 0)
                liveSelected = [..stickySelectedHitObjects];

            if (liveSelected.Count > 0)
            {
                bool allPinned = true;
                for (int i = 0; i < liveSelected.Count; i++)
                {
                    if (!pinnedHitObjects.Contains(liveSelected[i]))
                    {
                        allPinned = false;
                        break;
                    }
                }

                if (allPinned)
                {
                    for (int i = 0; i < liveSelected.Count; i++)
                        pinnedHitObjects.Remove(liveSelected[i]);
                }
                else
                {
                    for (int i = 0; i < liveSelected.Count; i++)
                    {
                        var ho = liveSelected[i];
                        if (!pinnedHitObjects.Contains(ho))
                            pinnedHitObjects.Add(ho);
                    }
                }

                IsSelectionPinned.Value = pinnedHitObjects.Count > 0;
                PinnedSelectionCount.Value = pinnedHitObjects.Count;
                ScheduleRebuild();
                return;
            }

            if (IsSelectionPinned.Value)
                UnpinSelection();
        }

        public void PinSelection()
        {
            var liveSelected = getOsuHitObjects(editorBeatmap?.SelectedHitObjects);
            if (liveSelected.Count == 0 && stickySelectedHitObjects.Count > 0)
                liveSelected = [..stickySelectedHitObjects];

            if (liveSelected.Count > 0)
            {
                for (int i = 0; i < liveSelected.Count; i++)
                {
                    var ho = liveSelected[i];
                    if (!pinnedHitObjects.Contains(ho))
                        pinnedHitObjects.Add(ho);
                }

                IsSelectionPinned.Value = pinnedHitObjects.Count > 0;
                PinnedSelectionCount.Value = pinnedHitObjects.Count;
                ScheduleRebuild();
            }
        }

        public void UnpinSelection()
        {
            pinnedHitObjects.Clear();
            IsSelectionPinned.Value = false;
            PinnedSelectionCount.Value = 0;
            ScheduleRebuild();
        }

        private bool isSelectionToolActive()
        {
            if (MockIsPlacementToolForTesting.HasValue)
                return !MockIsPlacementToolForTesting.Value;

            var currentTool = composer?.BlueprintContainer?.CurrentTool;
            return currentTool is null or SelectTool;
        }

        private void onSelectionChanged()
        {
            if (editorBeatmap is null) return;

            var liveSelected = getOsuHitObjects(editorBeatmap.SelectedHitObjects);

            if (liveSelected.Count >= 2)
            {
                retainedHitObjects.Clear();
                retainedHitObjects.AddRange(liveSelected);
            }

            if (liveSelected.Count > 0)
            {
                stickySelectedHitObjects.Clear();
                stickySelectedHitObjects.AddRange(liveSelected);
                StickySelectionCount.Value = stickySelectedHitObjects.Count;
            }
            else if (isSelectionToolActive())
            {
                stickySelectedHitObjects.Clear();
                StickySelectionCount.Value = 0;
            }

            ScheduleRebuild();
        }

        private void onHitObjectUpdated(HitObject _) => ScheduleRebuild();
        private void onHitObjectAdded(HitObject _) => ScheduleRebuild();

        private void onHitObjectRemoved(HitObject ho)
        {
            if (ho is OsuHitObject osuHo)
            {
                if (stickySelectedHitObjects.Remove(osuHo))
                    StickySelectionCount.Value = stickySelectedHitObjects.Count;

                if (pinnedHitObjects.Remove(osuHo))
                {
                    PinnedSelectionCount.Value = pinnedHitObjects.Count;
                    if (pinnedHitObjects.Count == 0)
                        IsSelectionPinned.Value = false;
                }

                retainedHitObjects.Remove(osuHo);
            }

            ScheduleRebuild();
        }

        private void onBeatmapReprocessed()
        {
            if (editorBeatmap is not null)
            {
                var hitObjectSet = new HashSet<HitObject>(editorBeatmap.HitObjects);
                stickySelectedHitObjects.RemoveAll(h => !hitObjectSet.Contains(h));
                StickySelectionCount.Value = stickySelectedHitObjects.Count;

                pinnedHitObjects.RemoveAll(h => !hitObjectSet.Contains(h));
                PinnedSelectionCount.Value = pinnedHitObjects.Count;
                if (pinnedHitObjects.Count == 0)
                    IsSelectionPinned.Value = false;

                retainedHitObjects.RemoveAll(h => !hitObjectSet.Contains(h));
            }

            ScheduleRebuild();
        }

        private void onTransactionEnded() => ScheduleRebuild();

        public void ScheduleRebuild() => needsRebuild = true;

        protected override void Update()
        {
            base.Update();

            if (savePending && currentFrameTime - lastSaveRequestTime >= 400)
                SaveCurrentState();

            if (!IsEnabled.Value || editorBeatmap is null || editorClock is null)
            {
                Alpha = 0;
                return;
            }

            Alpha = 1;

            checkToolTransition();

            double currentTime = editorClock!.CurrentTime;

            if (snapIndicator is { Alpha: > 0 } && currentFrameTime - lastSnapTime > 150)
                snapIndicator.Alpha = 0;

            bool clockMoved = System.Math.Abs(currentTime - lastClockTime) > 1.0;
            bool objectsMoved = checkTrackedObjectsMoved();

            // When song is playing at full speed, throttle recalculation to avoid frame drops
            if (editorClock.IsRunning && currentFrameTime - lastRebuildTime < 80)
                return;

            if (needsRebuild || clockMoved || objectsMoved)
            {
                lastClockTime = currentTime;
                lastRebuildTime = currentFrameTime;
                needsRebuild = false;

                recalculateGeometricObjects();
            }
        }

        private void checkToolTransition()
        {
            var currentTool = composer?.BlueprintContainer?.CurrentTool;
            if (currentTool == lastActiveTool) return;

            var prevTool = lastActiveTool;
            lastActiveTool = currentTool;

            if (currentTool is SelectTool && prevTool is not SelectTool and not null)
            {
                if (editorBeatmap?.SelectedHitObjects.Count == 0 && stickySelectedHitObjects.Count > 0)
                    ClearStickySelection();
            }
        }

        private bool checkTrackedObjectsMoved()
        {
            foreach (var (ho, state) in trackedObjectStates)
            {
                int version = ho is Slider s ? s.Path.Version.Value : 0;
                if (state.Position != ho.Position ||
                    state.StartTime != ho.StartTime ||
                    state.PathVersion != version)
                {
                    return true;
                }
            }

            if (editorBeatmap!.SelectedHitObjects.Count > 0)
            {
                for (int i = 0; i < editorBeatmap.SelectedHitObjects.Count; i++)
                {
                    if (editorBeatmap.SelectedHitObjects[i] is OsuHitObject osuHo && !trackedObjectStates.ContainsKey(osuHo))
                        return true;
                }
            }

            return false;
        }

        protected override void Dispose(bool isDisposing)
        {
            if (savePending)
            {
                SaveCurrentState();
            }

            base.Dispose(isDisposing);

            stickySelectedHitObjects.Clear();
            trackedObjectStates.Clear();
            StickySelectionCount.Value = 0;
            LayerCollection?.Clear();

            unsubscribeBeatmapEvents();
        }

        private void recalculateGeometricObjects()
        {
            if (!IsEnabled.Value || editorBeatmap is null)
            {
                trackedObjectStates.Clear();
                renderAllDrawables();
                return;
            }

            var (hitObjects, effectiveSelected) = GetRelevantEditorHitObjects();

            trackHitObjectStates(hitObjects, effectiveSelected);
            syncRootHitObjects(hitObjects, effectiveSelected);

            if (LayerCollection.ObjectLayers.Count > 1)
            {
                LayerCollection.ObjectLayers[1].GenerateNewObjects(true);
            }

            updateLockedCount();
            renderAllDrawables();
        }

        private void trackHitObjectStates(List<OsuHitObject> hitObjects, List<OsuHitObject> effectiveSelected)
        {
            trackedObjectStates.Clear();

            void track(IEnumerable<OsuHitObject> objects)
            {
                foreach (var ho in objects)
                {
                    int version = ho is Slider s ? s.Path.Version.Value : 0;
                    trackedObjectStates[ho] = (ho.Position, ho.StartTime, version);
                }
            }

            track(hitObjects);
            track(effectiveSelected);
        }

        private void syncRootHitObjects(List<OsuHitObject> hitObjects, List<OsuHitObject> effectiveSelected)
        {
            var rootLayer = LayerCollection.GetRootLayer();
            var selectedSet = new HashSet<OsuHitObject>(effectiveSelected);
            bool useAllAsSelected = (effectiveSelected.Count == 0 &&
                SelectionMode.Value is SelectedHitObjectMode.RecentOrSelected or SelectedHitObjectMode.RecentNotes or SelectedHitObjectMode.AlwaysAllVisible);

            var hitObjectSet = new HashSet<OsuHitObject>(hitObjects);
            var retainedExisting = new HashSet<OsuHitObject>();

            if (rootLayer.Objects.TryGetValue(typeof(RelevantHitObject), out var list))
            {
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    if (list[i] is not RelevantHitObject existing) continue;

                    if (!hitObjectSet.Contains(existing.HitObject))
                    {
                        existing.Dispose();
                    }
                    else
                    {
                        existing.IsSelected = selectedSet.Contains(existing.HitObject) || useAllAsSelected;
                        retainedExisting.Add(existing.HitObject);
                    }
                }
            }

            for (int i = 0; i < hitObjects.Count; i++)
            {
                var ho = hitObjects[i];
                if (!retainedExisting.Contains(ho))
                {
                    rootLayer.Add(new RelevantHitObject(ho)
                    {
                        IsSelected = selectedSet.Contains(ho) || useAllAsSelected
                    }, false);
                }
            }
        }

        internal (List<OsuHitObject> Objects, List<OsuHitObject> EffectiveSelected) GetRelevantEditorHitObjects()
        {
            if (editorBeatmap is null)
                return ([], []);

            var allHitObjects = getOsuHitObjects(editorBeatmap.HitObjects);
            var liveSelected = getOsuHitObjects(editorBeatmap.SelectedHitObjects);
            var hitObjectSet = new HashSet<OsuHitObject>(allHitObjects);

            syncPinnedAndStickySelections(liveSelected, hitObjectSet);

            var effectiveSelected = resolveEffectiveSelected(liveSelected, hitObjectSet);
            double curTime = editorClock?.CurrentTime ?? 0;

            var (baseObjects, activeSelected) = filterHitObjectsBySelectionMode(allHitObjects, effectiveSelected, curTime);
            return (baseObjects, activeSelected);
        }

        private void syncPinnedAndStickySelections(List<OsuHitObject> liveSelected, HashSet<OsuHitObject> hitObjectSet)
        {
            if (editorBeatmap is null) return;

            if (IsSelectionPinned.Value && pinnedHitObjects.Count > 0)
            {
                pinnedHitObjects.RemoveAll(h => !hitObjectSet.Contains(h));
                if (pinnedHitObjects.Count == 0)
                {
                    IsSelectionPinned.Value = false;
                    PinnedSelectionCount.Value = 0;
                }
            }

            if (liveSelected.Count > 0)
            {
                stickySelectedHitObjects.Clear();
                stickySelectedHitObjects.AddRange(liveSelected);
                StickySelectionCount.Value = stickySelectedHitObjects.Count;
            }
            else
            {
                stickySelectedHitObjects.RemoveAll(h => !hitObjectSet.Contains(h));
                StickySelectionCount.Value = stickySelectedHitObjects.Count;
            }
        }

        private List<OsuHitObject> resolveEffectiveSelected(List<OsuHitObject> liveSelected, HashSet<OsuHitObject> hitObjectSet)
        {
            if (editorBeatmap is null) return [];

            // 1. PINNED SELECTION: Pinned objects are the persistent base, combined with any active selection
            if (IsSelectionPinned.Value && pinnedHitObjects.Count > 0)
                return combineSelections(pinnedHitObjects, liveSelected);

            // 2. SMART RETENTION: If exactly 1 note is selected (e.g. user clicked note 4 to drag it),
            // and we had a previous multi-note selection (>= 2 notes), retain the previous group so geometry stays!
            if (SmartRetentionEnabled.Value && liveSelected.Count == 1 && retainedHitObjects.Count >= 2)
            {
                retainedHitObjects.RemoveAll(h => !hitObjectSet.Contains(h));
                return retainedHitObjects.Count >= 2
                    ? combineSelections(retainedHitObjects, liveSelected)
                    : liveSelected;
            }

            if (liveSelected.Count > 0)
                return liveSelected;

            if (!isSelectionToolActive() && stickySelectedHitObjects.Count > 0)
                return stickySelectedHitObjects;

            retainedHitObjects.Clear();
            return [];
        }

        private (List<OsuHitObject> BaseObjects, List<OsuHitObject> ActiveSelected) filterHitObjectsBySelectionMode(
            List<OsuHitObject> allHitObjects, List<OsuHitObject> effectiveSelected, double curTime)
        {
            List<OsuHitObject> baseObjects;
            List<OsuHitObject> activeSelected;

            switch (SelectionMode.Value)
            {
                case SelectedHitObjectMode.RecentOrSelected:
                    if (effectiveSelected.Count > 0 && isWithinSelectionTimeWindow(effectiveSelected, curTime))
                    {
                        baseObjects = [..effectiveSelected];
                        activeSelected = effectiveSelected;
                    }
                    else
                    {
                        baseObjects = GetRecentHitObjects(allHitObjects, curTime, RecentNotesCount.Value, System.Math.Max(GeometryLifespanMs.Value * 2.5, 2000.0));
                        activeSelected = filterContained(effectiveSelected, baseObjects);
                    }
                    break;

                case SelectedHitObjectMode.RecentNotes:
                    baseObjects = GetRecentHitObjects(allHitObjects, curTime, RecentNotesCount.Value, System.Math.Max(GeometryLifespanMs.Value * 2.5, 2000.0));
                    activeSelected = filterContained(effectiveSelected, baseObjects);
                    break;

                case SelectedHitObjectMode.VisibleOrSelected:
                    if (effectiveSelected.Count > 0 && isWithinSelectionTimeWindow(effectiveSelected, curTime))
                    {
                        baseObjects = [..effectiveSelected];
                        activeSelected = effectiveSelected;
                    }
                    else
                    {
                        baseObjects = getVisibleHitObjects(allHitObjects, curTime, GeometryLifespanMs.Value);
                        activeSelected = filterContained(effectiveSelected, baseObjects);
                    }
                    break;

                case SelectedHitObjectMode.OnlySelected:
                    baseObjects = [..effectiveSelected];
                    activeSelected = effectiveSelected;
                    break;

                case SelectedHitObjectMode.AlwaysAllVisible:
                default:
                    baseObjects = getVisibleHitObjects(allHitObjects, curTime, GeometryLifespanMs.Value);
                    activeSelected = filterContained(effectiveSelected, baseObjects);
                    break;
            }

            return (baseObjects, activeSelected);
        }

        private bool isWithinSelectionTimeWindow(List<OsuHitObject> objects, double curTime)
        {
            if (objects.Count == 0 || editorBeatmap is null) return false;

            double minTime = double.PositiveInfinity;
            double maxTime = double.NegativeInfinity;
            for (int i = 0; i < objects.Count; i++)
            {
                var h = objects[i];
                if (h.StartTime < minTime) minTime = h.StartTime;
                double endTime = h.GetEndTime();
                if (endTime > maxTime) maxTime = endTime;
            }

            double beatLength = editorBeatmap.ControlPointInfo?.TimingPointAt(curTime)?.BeatLength ?? 500.0;
            double windowBefore = System.Math.Max(1500.0, beatLength * 4);
            double windowAfter = System.Math.Max(GeometryLifespanMs.Value, beatLength * 2);

            return curTime >= minTime - windowBefore && curTime <= maxTime + windowAfter;
        }

        private static List<OsuHitObject> getOsuHitObjects(IEnumerable<HitObject>? source)
        {
            var result = new List<OsuHitObject>();
            if (source is null)
                return result;

            if (source is IReadOnlyList<HitObject> readOnlyList)
            {
                for (int i = 0; i < readOnlyList.Count; i++)
                {
                    if (readOnlyList[i] is OsuHitObject osuHo)
                        result.Add(osuHo);
                }
                return result;
            }

            foreach (var ho in source)
            {
                if (ho is OsuHitObject osuHo)
                    result.Add(osuHo);
            }

            return result;
        }

        private static List<OsuHitObject> filterContained(List<OsuHitObject> source, List<OsuHitObject> target)
        {
            if (source.Count == 0 || target.Count == 0)
                return [];

            var targetSet = new HashSet<OsuHitObject>(target);
            var result = new List<OsuHitObject>();
            for (int i = 0; i < source.Count; i++)
            {
                var item = source[i];
                if (targetSet.Contains(item))
                    result.Add(item);
            }
            return result;
        }

        private static List<OsuHitObject> combineSelections(List<OsuHitObject> primary, List<OsuHitObject> additional)
            => GeometryHitObjectCollector.CombineSelections(primary, additional);

        internal static List<OsuHitObject> GetRecentHitObjects(List<OsuHitObject> allHitObjects, double currentTime, int count, double maxLifespanMs = 2000.0)
            => GeometryHitObjectCollector.GetRecentHitObjects(allHitObjects, currentTime, count, maxLifespanMs);

        private static List<OsuHitObject> getVisibleHitObjects(List<OsuHitObject> allHitObjects, double currentTime, double maxLifespanMs = 800.0)
            => GeometryHitObjectCollector.GetVisibleHitObjects(allHitObjects, currentTime, maxLifespanMs);


        private void renderAllDrawables()
        {
            linesContainer.Clear();
            circlesContainer.Clear();
            pointsContainer.Clear();

            if (!IsEnabled.Value)
            {
                PointCount.Value = 0;
                LineCount.Value = 0;
                CircleCount.Value = 0;
                return;
            }

            int points = 0;
            int lines = 0;
            int circles = 0;

            double curTime = editorClock?.CurrentTime ?? 0;
            double lifespan = GeometryLifespanMs.Value;

            try
            {
                for (int layerIndex = 0; layerIndex < LayerCollection.ObjectLayers.Count; layerIndex++)
                {
                    var layer = LayerCollection.ObjectLayers[layerIndex];
                    var layerColour = GeometryVisualStyler.GetLayerColour(layerIndex);

                    foreach (var objList in layer.Objects.Values)
                    {
                        foreach (var obj in objList)
                        {
                            if (obj.Disposed) continue;
                            if (layerIndex == 0 && !obj.IsLocked) continue;

                            float? alpha = computeDrawableAlpha(obj, layerIndex, curTime, lifespan);
                            if (!alpha.HasValue) continue;

                            switch (obj)
                            {
                                case RelevantLine line:
                                    if (renderLine(line, alpha.Value, layerColour))
                                        lines++;
                                    break;

                                case RelevantCircle circle:
                                    if (renderCircle(circle, alpha.Value, layerColour))
                                        circles++;
                                    break;

                                case RelevantPoint pt:
                                    if (renderPoint(pt, alpha.Value, layerColour))
                                        points++;
                                    break;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                osu.Framework.Logging.Logger.Log($"[GeometryDashboard] Render error: {ex.Message}", level: osu.Framework.Logging.LogLevel.Important);
            }

            PointCount.Value = points;
            LineCount.Value = lines;
            CircleCount.Value = circles;
        }

        private static float? computeDrawableAlpha(IRelevantObject obj, int layerIndex, double curTime, double lifespan)
        {
            float baseAlpha = (float)System.Math.Clamp(obj.Relevancy * 0.85, 0.2, 0.95);
            float timeFade = 1.0f;

            if (obj.IsLocked)
            {
                baseAlpha = 1.0f;
                timeFade = 1.0f;
            }
            else if (!obj.IsSelected && lifespan > 0)
            {
                double age = System.Math.Abs(curTime - obj.Time);
                if (age > lifespan)
                    return null; // Fully expired past lifespan, skip rendering

                timeFade = (float)System.Math.Clamp(1.0 - (age / lifespan), 0.15, 1.0);
            }

            float layerMultiplier = layerIndex switch
            {
                1 => 1.0f,
                2 => 0.85f,
                3 => 0.6f,
                _ => 0.4f
            };

            return baseAlpha * timeFade * layerMultiplier;
        }

        private bool renderLine(RelevantLine line, float alpha, Colour4 layerColour)
        {
            if (!GeometryMathExtensions.IsFinite(line.Child.PositionVector, line.Child.DirectionVector) ||
                line.Child.DirectionVector.LengthSquared < 1e-6)
            {
                return false;
            }

            if (!tryGetBoundingSegment(line.Child, out var p1, out var p2))
                return false;

            float length = Vector2.Distance(p1, p2);
            float angle = MathHelper.RadiansToDegrees((float)System.Math.Atan2(p2.Y - p1.Y, p2.X - p1.X));

            if (!GeometryMathExtensions.IsFinite(p1, p2) ||
                !float.IsFinite(length) || !float.IsFinite(angle) || length < 0.1f)
            {
                return false;
            }

            var (lineColour, lineThickness) = GeometryVisualStyler.GetLineStyle(line, layerColour, (float)LineThicknessMultiplier.Value, ColorByLayer.Value);

            linesContainer.Add(new Box
            {
                Origin = Anchor.CentreLeft,
                Position = p1,
                Width = length,
                Height = lineThickness,
                Rotation = angle,
                Colour = lineColour.Opacity(alpha * (float)LineOpacity.Value)
            });
            return true;
        }

        private static bool tryGetBoundingSegment(Line2 line, out Vector2 p1, out Vector2 p2)
            => Line2.TryGetBoundingSegment(playfield_bounds, line, out p1, out p2);

        private bool renderCircle(RelevantCircle circle, float alpha, Colour4 layerColour)
        {
            if (!GeometryMathExtensions.IsFinite(circle.Child.Centre))
                return false;

            float radius = (float)circle.Child.Radius;
            if (!float.IsFinite(radius) || radius < 1 || radius > 4000)
                return false;

            var (circleColour, circleThickness) = GeometryVisualStyler.GetCircleStyle(circle, layerColour, (float)CircleThicknessMultiplier.Value, ColorByLayer.Value);

            circlesContainer.Add(new CircularContainer
            {
                Origin = Anchor.Centre,
                Position = circle.Child.Centre,
                Size = new Vector2(radius * 2),
                CornerRadius = radius,
                Masking = true,
                BorderThickness = circleThickness,
                BorderColour = circleColour.Opacity(alpha * (float)CircleOpacity.Value),
                Child = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Alpha = 0,
                    AlwaysPresent = true
                }
            });
            return true;
        }

        private bool renderPoint(RelevantPoint pt, float alpha, Colour4 layerColour)
        {
            if (!GeometryMathExtensions.IsFinite(pt.Child))
                return false;

            pointsContainer.Add(CreatePointDrawable(pt, alpha * (float)PointOpacity.Value, layerColour, (float)PointSizeMultiplier.Value, ColorByLayer.Value));
            return true;
        }

        internal static Drawable CreatePointDrawable(RelevantPoint pt, float alpha, Colour4 fallbackColour, float sizeMultiplier = 1.0f, bool colorByLayer = false)
            => GeometryVisualStyler.CreatePointDrawable(pt, alpha, fallbackColour, sizeMultiplier, colorByLayer);

        internal static (Colour4 Colour, float Thickness) GetLineStyle(RelevantLine line, Colour4 fallbackColour, float thicknessMultiplier = 1.0f, bool colorByLayer = false)
            => GeometryVisualStyler.GetLineStyle(line, fallbackColour, thicknessMultiplier, colorByLayer);

        internal static (Colour4 Colour, float Thickness) GetCircleStyle(RelevantCircle circle, Colour4 fallbackColour, float thicknessMultiplier = 1.0f, bool colorByLayer = false)
            => GeometryVisualStyler.GetCircleStyle(circle, fallbackColour, thicknessMultiplier, colorByLayer);

        internal static bool DependsOnAny(IRelevantObject? obj, HashSet<OsuHitObject>? targetHitObjects)
            => GeometryHitObjectCollector.DependsOnAny(obj, targetHitObjects);


        public SnapResult? TrySnap(Vector2 screenSpacePosition, double? fallbackTime = null)
        {
            if (!IsEnabled.Value || !SnappingActive.Value || playfield is null)
            {
                if (snapIndicator is not null) snapIndicator.Alpha = 0;
                return null;
            }

            Vector2 gamefieldCoord = playfield.ScreenSpaceToGamefield(screenSpacePosition);
            double curTime = fallbackTime
                ?? (editorBeatmap?.SelectedHitObjects.Count > 0 ? (double?)editorBeatmap.SelectedHitObjects[0].StartTime : null)
                ?? editorClock?.CurrentTime
                ?? 0;

            var filter = createSnapExclusionFilter(fallbackTime);

            if (SnapProvider.TrySnap(gamefieldCoord, out var snappedCoord, out var snappedDrawable, curTime, GeometryLifespanMs.Value, filter))
            {
                if (float.IsFinite(snappedCoord.X) && float.IsFinite(snappedCoord.Y))
                {
                    lastSnapTime = currentFrameTime;
                    if (snapIndicator is not null)
                    {
                        snapIndicator.Position = snappedCoord;
                        snapIndicator.Alpha = 1;
                    }

                    Vector2 snappedScreenSpace = playfield.GamefieldToScreenSpace(snappedCoord);
                    return new SnapResult(snappedScreenSpace, fallbackTime, playfield);
                }
            }

            if (snapIndicator is not null) snapIndicator.Alpha = 0;
            return null;
        }

        private Func<IRelevantDrawable, bool>? createSnapExclusionFilter(double? fallbackTime)
        {
            if (fallbackTime is not null || editorBeatmap?.SelectedHitObjects.Count is not (> 0))
                return null;

            var selectedSet = new HashSet<OsuHitObject>(editorBeatmap.SelectedHitObjects.Count);
            for (int i = 0; i < editorBeatmap.SelectedHitObjects.Count; i++)
            {
                if (editorBeatmap.SelectedHitObjects[i] is OsuHitObject osuHo)
                    selectedSet.Add(osuHo);
            }

            return d => !DependsOnAny(d, selectedSet);
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (e.Repeat)
                return false;

            if (HandleKeyDown(e))
                return true;

            return base.OnKeyDown(e);
        }

        public bool HandleKeyDown(KeyDownEvent e)
        {
            if (!IsEnabled.Value || e.Repeat)
                return false;

            if (GetContainingInputManager()?.FocusedDrawable is osu.Framework.Graphics.UserInterface.TextBox)
                return false;

            // Shift + N (Mapping Tools standard) or L / Alt + L (Lock/Freeze geometry)
            if ((e.ShiftPressed && e.Key == Key.N) || (!e.ControlPressed && !e.ShiftPressed && e.Key == Key.L))
            {
                ToggleFreezeGeometry();
                return true;
            }

            // P or Alt + P (Pin / Unpin selection)
            if (!e.ControlPressed && !e.ShiftPressed && e.Key == Key.P)
            {
                TogglePinSelection();
                return true;
            }

            return false;
        }
    }
}
