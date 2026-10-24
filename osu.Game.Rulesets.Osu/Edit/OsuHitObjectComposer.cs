// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Caching;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Graphics;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Edit.Tools;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Core;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Snap;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Overlay;
using osu.Game.Rulesets.Osu.Edit.MappingTools.UI;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Components.TernaryButtons;
using osu.Game.Screens.Edit.Compose.Components;
using osuTK;
using osuTK.Input;

namespace osu.Game.Rulesets.Osu.Edit
{
    [Cached]
    public partial class OsuHitObjectComposer : HitObjectComposer<OsuHitObject, OsuAction>
    {
        public OsuHitObjectComposer(Ruleset ruleset)
            : base(ruleset)
        {
            mappingToolsRegistry = MappingToolsRegistry.CreateDefault(geometryOverlay);
            toolContext = new ToolContext(() => EditorBeatmap, () => changeHandler, () => EditorClock, () => notifications);
        }

        public override Bindable<TernaryState> SelectionNewComboState { get; } = new Bindable<TernaryState>();

        protected override DrawableRuleset<OsuHitObject> CreateDrawableRuleset(Ruleset ruleset, IBeatmap beatmap, IReadOnlyList<Mod> mods)
            => new DrawableOsuEditorRuleset(ruleset, beatmap, mods);

        protected override IReadOnlyList<CompositionTool<OsuAction>> CompositionTools => new CompositionTool<OsuAction>[]
        {
            new HitCircleCompositionTool(),
            new SliderCompositionTool(),
            new SpinnerCompositionTool(),
            new GridFromPointsTool()
        };

        private readonly Bindable<TernaryState> rectangularGridSnapToggle = new Bindable<TernaryState>();

        protected override Drawable CreateHitObjectInspector() => new OsuHitObjectInspector(DistanceSnapProvider);

        protected override IEnumerable<Drawable> CreateTernaryButtons()
            => base.CreateTernaryButtons()
                   .Append(new DrawableTernaryButton<OsuAction>
                   {
                       Current = rectangularGridSnapToggle,
                       Description = "Grid Snap",
                       CreateIcon = () => new SpriteIcon { Icon = OsuIcon.EditorGridSnap },
                       Action = OsuAction.EditorToggleGridSnap,
                       Hotkey = HotkeyForAction(OsuAction.EditorToggleGridSnap)
                   })
                   .Concat(DistanceSnapProvider.CreateTernaryButtons());

        private BindableList<HitObject> selectedHitObjects;

        private Bindable<HitObject> placementObject;

        [Cached(typeof(IDistanceSnapProvider))]
        public readonly OsuDistanceSnapProvider DistanceSnapProvider = new OsuDistanceSnapProvider();

        [Cached]
        private readonly OsuSliderVelocityToolboxGroup sliderVelocityToolboxGroup = new OsuSliderVelocityToolboxGroup();

        [Cached]
        protected readonly OsuGridToolboxGroup OsuGridToolboxGroup = new OsuGridToolboxGroup();

        [Cached]
        protected readonly FreehandSliderToolboxGroup FreehandSliderToolboxGroup = new FreehandSliderToolboxGroup();

        [Cached]
        [Cached(typeof(ISnapProvider))]
        private readonly GeometryDashboardOverlay geometryOverlay = new GeometryDashboardOverlay();

        [Cached]
        private readonly MappingToolsRegistry mappingToolsRegistry;

        [Cached(typeof(IToolContext))]
        private readonly IToolContext toolContext;

        [Resolved(canBeNull: true)]
        private IEditorChangeHandler changeHandler { get; set; }

        [Resolved(canBeNull: true)]
        private INotificationOverlay notifications { get; set; }

        [BackgroundDependencyLoader]
        private void load()
        {
            AddInternal(DistanceSnapProvider);
            DistanceSnapProvider.AttachToToolbox(RightToolbox);

            // Give a bit of breathing room around the playfield content.
            PlayfieldContentContainer.Padding = new MarginPadding(10);

            LayerBelowRuleset.Add(
                distanceSnapGridContainer = new Container
                {
                    RelativeSizeAxes = Axes.Both
                }
            );

            LayerBelowRuleset.Add(geometryOverlay);

            selectedHitObjects = EditorBeatmap.SelectedHitObjects.GetBoundCopy();
            selectedHitObjects.CollectionChanged += (_, _) => updateDistanceSnapGrid();

            placementObject = EditorBeatmap.PlacementObject.GetBoundCopy();
            placementObject.ValueChanged += _ => updateDistanceSnapGrid();
            DistanceSnapProvider.DistanceSnapToggle.ValueChanged += _ => updateDistanceSnapGrid();

            EditorBeatmap.HitObjectUpdated += onHitObjectUpdated;
            EditorBeatmap.HitObjectAdded += onHitObjectAddedOrRemoved;
            EditorBeatmap.HitObjectRemoved += onHitObjectAddedOrRemoved;

            // we may be entering the screen with a selection already active
            updateDistanceSnapGrid();

            OsuGridToolboxGroup.GridType.BindValueChanged(updatePositionSnapGrid, true);

            RightToolbox.AddRange(new Drawable[]
                {
                    new OsuContextMenuContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Child = sliderVelocityToolboxGroup,
                    },
                    OsuGridToolboxGroup,
                    new TransformToolboxGroup
                    {
                        RotationHandler = BlueprintContainer.SelectionHandler.RotationHandler,
                        ScaleHandler = (OsuSelectionScaleHandler)BlueprintContainer.SelectionHandler.ScaleHandler,
                        GridToolbox = OsuGridToolboxGroup,
                    },
                    new GenerateToolboxGroup(),
                    FreehandSliderToolboxGroup,
                    new MappingToolsToolboxGroup(mappingToolsRegistry)
                }
            );
        }

        private void updatePositionSnapGrid(ValueChangedEvent<PositionSnapGridType> obj)
        {
            if (positionSnapGrid != null)
                LayerBelowRuleset.Remove(positionSnapGrid, true);

            switch (obj.NewValue)
            {
                case PositionSnapGridType.Square:
                    var rectangularPositionSnapGrid = new RectangularPositionSnapGrid();

                    rectangularPositionSnapGrid.Spacing.BindTo(OsuGridToolboxGroup.SpacingVector);
                    rectangularPositionSnapGrid.GridLineRotation.BindTo(OsuGridToolboxGroup.GridLinesRotation);

                    positionSnapGrid = rectangularPositionSnapGrid;
                    break;

                case PositionSnapGridType.Triangle:
                    var triangularPositionSnapGrid = new TriangularPositionSnapGrid();

                    triangularPositionSnapGrid.Spacing.BindTo(OsuGridToolboxGroup.GridLineSpacing);
                    triangularPositionSnapGrid.GridLineRotation.BindTo(OsuGridToolboxGroup.GridLinesRotation);

                    positionSnapGrid = triangularPositionSnapGrid;
                    break;

                case PositionSnapGridType.Circle:
                    var circularPositionSnapGrid = new CircularPositionSnapGrid();

                    circularPositionSnapGrid.Spacing.BindTo(OsuGridToolboxGroup.GridLineSpacing);

                    positionSnapGrid = circularPositionSnapGrid;
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(OsuGridToolboxGroup.GridType), OsuGridToolboxGroup.GridType, "Unsupported grid type.");
            }

            // Bind the start position to the toolbox sliders.
            positionSnapGrid.StartPosition.BindTo(OsuGridToolboxGroup.StartPosition);

            positionSnapGrid.RelativeSizeAxes = Axes.Both;
            LayerBelowRuleset.Add(positionSnapGrid);
        }

        protected override ComposeBlueprintContainer CreateBlueprintContainer()
            => new OsuBlueprintContainer(this);

        public override string ConvertSelectionToString()
        {
            if (selectedHitObjects.Count == 0)
                return string.Empty;

            var sb = new StringBuilder();
            for (int i = 0; i < selectedHitObjects.Count; i++)
            {
                if (selectedHitObjects[i] is OsuHitObject osuHitObject)
                {
                    if (sb.Length > 0)
                        sb.Append(',');
                    sb.Append(osuHitObject.IndexInCurrentCombo + 1);
                }
            }
            return sb.ToString();
        }

        // 1,2,3,4 ...
        private static readonly Regex selection_regex = new Regex(@"^\d+(,\d+)*$", RegexOptions.Compiled);

        public override void SelectFromTimestamp(double timestamp, string objectDescription)
        {
            if (!selection_regex.IsMatch(objectDescription))
                return;

            EditorBeatmap.SelectedHitObjects.Clear();

            var allObjects = EditorBeatmap.HitObjects;
            int total = allObjects.Count;
            if (total == 0)
                return;

            int low = 0, high = total - 1, startIndex = total;
            double minTime = timestamp - 1;
            while (low <= high)
            {
                int mid = low + ((high - low) >> 1);
                if (allObjects[mid].StartTime >= minTime)
                {
                    startIndex = mid;
                    high = mid - 1;
                }
                else
                {
                    low = mid + 1;
                }
            }

            var remainingHitObjects = new List<OsuHitObject>(total - startIndex);
            for (int i = startIndex; i < total; i++)
            {
                if (allObjects[i] is OsuHitObject osuObj)
                    remainingHitObjects.Add(osuObj);
            }

            string[] splitDescription = objectDescription.Split(',');

            for (int i = 0; i < splitDescription.Length; i++)
            {
                if (!int.TryParse(splitDescription[i], out int combo) || combo < 1)
                    continue;

                OsuHitObject current = null;

                for (int j = 0; j < remainingHitObjects.Count; j++)
                {
                    if (remainingHitObjects[j].IndexInCurrentCombo + 1 == combo)
                    {
                        current = remainingHitObjects[j];
                        break;
                    }
                }

                if (current == null)
                    continue;

                EditorBeatmap.SelectedHitObjects.Add(current);

                if (i < splitDescription.Length - 1)
                {
                    double currentStart = current.StartTime;
                    for (int j = remainingHitObjects.Count - 1; j >= 0; j--)
                    {
                        var ho = remainingHitObjects[j];
                        if (ho == current || ho.StartTime < currentStart)
                            remainingHitObjects.RemoveAt(j);
                    }
                }
            }
        }

        private DistanceSnapGrid distanceSnapGrid;
        private Container distanceSnapGridContainer;

        private readonly Cached distanceSnapGridCache = new Cached();
        private CompositionTool lastTool;
        private bool lastCursorInPlacementArea;
        private OsuHitObject currentGridSource;
        private OsuHitObject currentGridTarget;

        private PositionSnapGrid positionSnapGrid;

        protected override void Update()
        {
            base.Update();

            var currentTool = BlueprintContainer.CurrentTool;

            if (currentTool != lastTool)
            {
                lastTool = currentTool;
                updateDistanceSnapGrid();
                return;
            }

            if (currentTool is not SelectTool)
            {
                bool cursorInArea = CursorInPlacementArea;

                if (cursorInArea != lastCursorInPlacementArea)
                {
                    lastCursorInPlacementArea = cursorInArea;
                    updateDistanceSnapGrid();
                    return;
                }

                if (cursorInArea && DistanceSnapProvider.DistanceSnapToggle.Value == TernaryState.True)
                {
                    double currentTime = EditorClock.CurrentTimeAccurate;
                    var (source, target) = getPlacementGridParameters(currentTime);

                    if (source != currentGridSource || target != currentGridTarget)
                        updateDistanceSnapGrid();
                }
            }
        }

        [CanBeNull]
        public SnapResult TrySnapToNearbyObjects(Vector2 screenSpacePosition, double? fallbackTime = null)
        {
            if (!float.IsFinite(screenSpacePosition.X) || !float.IsFinite(screenSpacePosition.Y))
                return null;

            if (geometryOverlay?.TrySnap(screenSpacePosition, fallbackTime) is SnapResult geometrySnap)
            {
                if (DistanceSnapProvider.DistanceSnapToggle.Value == TernaryState.True && distanceSnapGrid != null)
                {
                    (Vector2 geoSnappedPosition, double geoSnappedTime) = distanceSnapGrid.GetSnappedPosition(distanceSnapGrid.ToLocalSpace(geometrySnap.ScreenSpacePosition));
                    if (Precision.AlmostEquals(distanceSnapGrid.ToScreenSpace(geoSnappedPosition), geometrySnap.ScreenSpacePosition, 1) && double.IsFinite(geoSnappedTime))
                        geometrySnap.Time = geoSnappedTime;
                }

                if (geometrySnap.Time is double gt && !double.IsFinite(gt))
                    geometrySnap.Time = null;

                return geometrySnap;
            }

            if (!snapToVisibleBlueprints(screenSpacePosition, out var snapResult))
                return null;

            if (DistanceSnapProvider.DistanceSnapToggle.Value != TernaryState.True || distanceSnapGrid == null)
                return snapResult;

            // In the case of snapping to nearby objects, a time value is not provided.
            // This matches the stable editor (which also uses current time), but with the introduction of time-snapping distance snap
            // this could result in unexpected behaviour when distance snapping is turned on and a user attempts to place an object that is
            // BOTH on a valid distance snap ring, and also at the same position as a previous object.
            //
            // We want to ensure that in this particular case, the time-snapping component of distance snap is still applied.
            // The easiest way to ensure this is to attempt application of distance snap after a nearby object is found, and copy over
            // the time value if the proposed positions are roughly the same.
            (Vector2 distanceSnappedPosition, double distanceSnappedTime) = distanceSnapGrid.GetSnappedPosition(distanceSnapGrid.ToLocalSpace(snapResult.ScreenSpacePosition));
            snapResult.Time = Precision.AlmostEquals(distanceSnapGrid.ToScreenSpace(distanceSnappedPosition), snapResult.ScreenSpacePosition, 1) && double.IsFinite(distanceSnappedTime)
                ? distanceSnappedTime
                : fallbackTime;

            if (snapResult.Time is double t && !double.IsFinite(t))
                snapResult.Time = null;

            return snapResult;
        }

        [CanBeNull]
        public SnapResult TrySnapToDistanceGrid(Vector2 screenSpacePosition, double? fixedTime = null)
        {
            if (DistanceSnapProvider.DistanceSnapToggle.Value != TernaryState.True || distanceSnapGrid?.IsLoaded != true)
                return null;

            if (!float.IsFinite(screenSpacePosition.X) || !float.IsFinite(screenSpacePosition.Y))
                return null;

            var playfield = PlayfieldAtScreenSpacePosition(screenSpacePosition);
            (Vector2 pos, double time) = distanceSnapGrid.GetSnappedPosition(distanceSnapGrid.ToLocalSpace(screenSpacePosition), fixedTime);

            if (!float.IsFinite(pos.X) || !float.IsFinite(pos.Y) || pos.X < 0 || pos.X > OsuPlayfield.BASE_SIZE.X || pos.Y < 0 || pos.Y > OsuPlayfield.BASE_SIZE.Y)
                return null;

            return new SnapResult(distanceSnapGrid.ToScreenSpace(pos), time, playfield);
        }

        [CanBeNull]
        public SnapResult TrySnapToPositionGrid(Vector2 screenSpacePosition, double? fallbackTime = null)
        {
            if (rectangularGridSnapToggle.Value != TernaryState.True || positionSnapGrid == null)
                return null;

            if (!float.IsFinite(screenSpacePosition.X) || !float.IsFinite(screenSpacePosition.Y))
                return null;

            Vector2 pos = positionSnapGrid.GetSnappedPosition(positionSnapGrid.ToLocalSpace(screenSpacePosition));

            if (!float.IsFinite(pos.X) || !float.IsFinite(pos.Y))
                return null;

            // A grid which doesn't perfectly fit the playfield can produce a position that is outside of the playfield.
            // We need to clamp the position to the playfield bounds to ensure that the snapped position is always in bounds.
            pos = Vector2.Clamp(pos, Vector2.Zero, OsuPlayfield.BASE_SIZE);

            var playfield = PlayfieldAtScreenSpacePosition(screenSpacePosition);
            return new SnapResult(positionSnapGrid.ToScreenSpace(pos), fallbackTime, playfield);
        }

        private readonly List<Vector2> snapPointsBuffer = new List<Vector2>();

        private bool snapToVisibleBlueprints(Vector2 screenSpacePosition, out SnapResult snapResult)
        {
            snapResult = null;

            if (!float.IsFinite(screenSpacePosition.X) || !float.IsFinite(screenSpacePosition.Y))
                return false;

            // check other on-screen objects for snapping/stacking
            var blueprints = BlueprintContainer.SelectionBlueprints.AliveChildren;
            if (blueprints.Count == 0)
                return false;

            var playfield = PlayfieldAtScreenSpacePosition(screenSpacePosition);
            if (playfield == null)
                return false;

            float snapRadius =
                playfield.GamefieldToScreenSpace(new Vector2(OsuHitObject.OBJECT_RADIUS / 4)).X -
                playfield.GamefieldToScreenSpace(Vector2.Zero).X;
            float snapRadiusSq = snapRadius * snapRadius;

            int blueprintCount = blueprints.Count;
            for (int j = 0; j < blueprintCount; j++)
            {
                var b = blueprints[j];
                if (b.IsSelected)
                    continue;

                snapPointsBuffer.Clear();
                b.GetSnapPoints(snapPointsBuffer);
                int count = snapPointsBuffer.Count;
                if (count == 0)
                    continue;

                Vector2 closestSnapPosition = Vector2.Zero;
                float closestDistSq = float.MaxValue;

                for (int i = 0; i < count; i++)
                {
                    Vector2 pos = snapPointsBuffer[i];
                    if (!float.IsFinite(pos.X) || !float.IsFinite(pos.Y))
                        continue;

                    float distSq = Vector2.DistanceSquared(pos, screenSpacePosition);
                    if (distSq < closestDistSq)
                    {
                        closestDistSq = distSq;
                        closestSnapPosition = pos;
                    }
                }

                if (closestDistSq < snapRadiusSq)
                {
                    // if the snap target is a stacked object, snap to its unstacked position rather than its stacked position.
                    // this is intended to make working with stacks easier (because thanks to this, you can drag an object to any
                    // of the items on the stack to add an object to it, rather than having to drag to the position of the *first* object on it at all times).
                    if (b.Item is OsuHitObject osuObject && osuObject.StackOffset != Vector2.Zero && float.IsFinite(osuObject.StackOffset.X) && float.IsFinite(osuObject.StackOffset.Y))
                        closestSnapPosition = b.ToScreenSpace(b.ToLocalSpace(closestSnapPosition) - osuObject.StackOffset);

                    // only return distance portion, since time is not really valid
                    snapResult = new SnapResult(closestSnapPosition, null, playfield);
                    return true;
                }
            }

            snapResult = null;
            return false;
        }

        private void updateDistanceSnapGrid()
        {
            distanceSnapGridContainer.Clear();
            distanceSnapGridCache.Invalidate();
            distanceSnapGrid = null;
            currentGridSource = null;
            currentGridTarget = null;

            if (DistanceSnapProvider.DistanceSnapToggle.Value != TernaryState.True)
                return;

            switch (BlueprintContainer.CurrentTool)
            {
                case SelectTool:
                    if (EditorBeatmap.SelectedHitObjects.Count == 0)
                        return;

                    distanceSnapGrid = createDistanceSnapGrid(EditorBeatmap.SelectedHitObjects);
                    break;

                default:
                    if (!CursorInPlacementArea)
                        return;

                    distanceSnapGrid = createDistanceSnapGrid(Array.Empty<HitObject>());
                    break;
            }

            if (distanceSnapGrid != null)
            {
                distanceSnapGridContainer.Add(distanceSnapGrid);
                distanceSnapGridCache.Validate();
            }
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            // Why is this logic here and not in `OsuSelectionHandler`?
            // Because we only want to handle this toggle after all other right-click handling completes.
            //
            // Consider that input is handled from the most nested child first:
            //
            // ComposeScreen
            //  |- OsuContextMenuContainer                 // right click for context
            //     |- TimelineBlueprintContainer
            //        |- TimelineSelectionHandler
            //     |- (Osu)HitObjectComposer               // right click for toggle new combo
            //        |- (Osu)EditorBlueprintContainer     // right click for select
            //           |- (Osu)EditorSelectionHandler    // right click for delete
            if (e.Button == MouseButton.Right)
            {
                var osuSelectionHandler = (OsuSelectionHandler)BlueprintContainer.SelectionHandler;

                if (osuSelectionHandler.SelectedItems.Count == 0)
                {
                    SelectionNewComboState!.Value = SelectionNewComboState.Value == TernaryState.False ? TernaryState.True : TernaryState.False;
                    return true;
                }
            }

            return base.OnMouseDown(e);
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (e.Repeat)
                return false;

            if (mappingToolsRegistry.HandleKeyDown(e, toolContext))
                return true;

            handleToggleViaKey(e);
            return base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyUpEvent e)
        {
            handleToggleViaKey(e);
            base.OnKeyUp(e);
        }

        private bool gridSnapMomentary;

        private void handleToggleViaKey(KeyboardEvent key)
        {
            bool shiftPressed = key.ShiftPressed;

            if (shiftPressed != gridSnapMomentary)
            {
                gridSnapMomentary = shiftPressed;
                rectangularGridSnapToggle.Value = rectangularGridSnapToggle.Value == TernaryState.False ? TernaryState.True : TernaryState.False;
            }

            DistanceSnapProvider.HandleToggleViaKey(key);
        }

        private (OsuHitObject source, OsuHitObject target) getPlacementGridParameters(double currentTime)
        {
            var hitObjects = EditorBeatmap.HitObjects;
            int count = hitObjects.Count;
            if (count == 0 || !double.IsFinite(currentTime))
                return (null, null);

            int sourceIndex = findLastHitObjectIndex(currentTime, inclusive: true);
            if (sourceIndex == -1)
                return (null, null);

            if (hitObjects[sourceIndex] is not OsuHitObject osuSource || osuSource is Spinner)
                return (null, null);

            double sourceEndTime = osuSource.GetEndTime();
            if (!double.IsFinite(sourceEndTime))
                return (null, null);

            OsuHitObject target = null;
            for (int i = sourceIndex + 1; i < count; i++)
            {
                if (hitObjects[i].StartTime >= sourceEndTime)
                {
                    target = hitObjects[i] as OsuHitObject;
                    break;
                }
            }

            return (osuSource, target);
        }

        private int findLastHitObjectIndex(double time, bool inclusive)
        {
            var hitObjects = EditorBeatmap.HitObjects;
            int count = hitObjects.Count;
            int low = 0;
            int high = count - 1;
            int result = -1;

            while (low <= high)
            {
                int mid = low + (high - low) / 2;
                bool match = inclusive ? hitObjects[mid].StartTime <= time : hitObjects[mid].StartTime < time;

                if (match)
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

        private DistanceSnapGrid createDistanceSnapGrid(IEnumerable<HitObject> selectedHitObjects)
        {
            if (BlueprintContainer.CurrentTool is SpinnerCompositionTool)
                return null;

            IReadOnlyList<HitObject> objects = selectedHitObjects as IReadOnlyList<HitObject> ?? selectedHitObjects.ToList();

            if (objects.Count == 0)
            {
                // use accurate time value to give more instantaneous feedback to the user.
                double currentTime = EditorClock.CurrentTimeAccurate;
                if (!double.IsFinite(currentTime))
                    return null;

                return createGrid(currentTime, inclusive: true, targetOffset: 1);
            }

            bool allSpinners = true;
            double minTime = double.PositiveInfinity;

            for (int i = 0; i < objects.Count; i++)
            {
                var h = objects[i];
                if (h is not Spinner)
                    allSpinners = false;

                if (h.StartTime < minTime)
                    minTime = h.StartTime;
            }

            if (allSpinners || !double.IsFinite(minTime))
                return null;

            return createGrid(minTime, inclusive: false, targetOffset: objects.Count + 1);
        }

        /// <summary>
        /// Creates a grid from the last <see cref="HitObject"/> matching the given timestamp to a target <see cref="HitObject"/>.
        /// </summary>
        private OsuDistanceSnapGrid createGrid(double time, bool inclusive, int targetOffset = 1)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetOffset);

            var hitObjects = EditorBeatmap.HitObjects;
            int count = hitObjects.Count;
            if (count == 0 || !double.IsFinite(time))
                return null;

            int positionSourceObjectIndex = findLastHitObjectIndex(time, inclusive);

            if (positionSourceObjectIndex == -1)
                return null;

            IHasSliderVelocity sliderVelocitySource = null;
            for (int i = positionSourceObjectIndex; i >= 0; i--)
            {
                if (hitObjects[i] is IHasSliderVelocity hasSliderVelocity)
                {
                    sliderVelocitySource = hasSliderVelocity;
                    break;
                }
            }

            HitObject sourceObject = hitObjects[positionSourceObjectIndex];
            double sourceEndTime = sourceObject.GetEndTime();
            if (!double.IsFinite(sourceEndTime))
                return null;

            int targetIndex = positionSourceObjectIndex + targetOffset;
            HitObject targetObject = null;

            while (targetIndex < count)
            {
                if (hitObjects[targetIndex].StartTime >= sourceEndTime)
                {
                    targetObject = hitObjects[targetIndex];
                    break;
                }

                targetIndex++;
            }

            if (sourceObject is not OsuHitObject osuSource || osuSource is Spinner)
                return null;

            currentGridSource = osuSource;
            currentGridTarget = targetObject as OsuHitObject;

            return new OsuDistanceSnapGrid(osuSource, currentGridTarget, sliderVelocitySource);
        }

        private void onHitObjectUpdated(HitObject hitObject)
        {
            if (hitObject == currentGridSource || hitObject == currentGridTarget)
                updateDistanceSnapGrid();
        }

        private void onHitObjectAddedOrRemoved(HitObject _) => updateDistanceSnapGrid();

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (EditorBeatmap != null)
            {
                EditorBeatmap.HitObjectUpdated -= onHitObjectUpdated;
                EditorBeatmap.HitObjectAdded -= onHitObjectAddedOrRemoved;
                EditorBeatmap.HitObjectRemoved -= onHitObjectAddedOrRemoved;
            }

            selectedHitObjects?.UnbindAll();
            placementObject?.UnbindAll();
            OsuGridToolboxGroup.GridType.UnbindAll();
            rectangularGridSnapToggle.UnbindAll();
        }
    }
}
