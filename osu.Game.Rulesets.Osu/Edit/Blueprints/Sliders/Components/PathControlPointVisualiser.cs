// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using Humanizer;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Utils;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Edit;
using osuTK;
using osuTK.Input;

namespace osu.Game.Rulesets.Osu.Edit.Blueprints.Sliders.Components
{
    public partial class PathControlPointVisualiser<T> : CompositeDrawable, IKeyBindingHandler<PlatformAction>, IHasContextMenu
        where T : OsuHitObject, IHasPath, IHasSliderVelocity
    {
        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => true; // allow context menu to appear outside the playfield.

        internal readonly Container<PathControlPointPiece<T>> Pieces;

        private readonly IBindableList<PathControlPoint> controlPoints = new BindableList<PathControlPoint>();
        private readonly List<PathControlPoint> pointsInCurrentSegment = new List<PathControlPoint>();
        private readonly T hitObject;
        private readonly bool allowSelection;

        private InputManager inputManager;

        public Action<List<PathControlPoint>> RemoveControlPointsRequested;
        public Action<List<PathControlPoint>> SplitControlPointsRequested;

        [Resolved(CanBeNull = true)]
        private EditorBeatmap editorBeatmap { get; set; }

        [Resolved(CanBeNull = true)]
        [CanBeNull]
        private OsuHitObjectComposer positionSnapProvider { get; set; }

        [Resolved(CanBeNull = true)]
        private IDistanceSnapProvider distanceSnapProvider { get; set; }

        private Bindable<bool> limitedDistanceSnap { get; set; } = null!;

        public PathControlPointVisualiser(T hitObject, bool allowSelection)
        {
            this.hitObject = hitObject;
            this.allowSelection = allowSelection;

            RelativeSizeAxes = Axes.Both;

            InternalChildren = new Drawable[]
            {
                new PathControlPointConnection<T>(hitObject),
                Pieces = new Container<PathControlPointPiece<T>> { RelativeSizeAxes = Axes.Both }
            };
        }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            limitedDistanceSnap = config.GetBindable<bool>(OsuSetting.EditorLimitedDistanceSnap);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            inputManager = GetContainingInputManager();

            controlPoints.CollectionChanged += onControlPointsChanged;
            controlPoints.BindTo(hitObject.Path.ControlPoints);
        }

        // Generally all the control points are within the visible area all the time.
        public override bool UpdateSubTreeMasking() => true;

        /// <summary>
        /// Handles correction of invalid path types.
        /// </summary>
        public void EnsureValidPathTypes()
        {
            pointsInCurrentSegment.Clear();

            int count = controlPoints.Count;
            for (int i = 0; i < count; i++)
            {
                var controlPoint = controlPoints[i];
                if (controlPoint.Type != null)
                {
                    pointsInCurrentSegment.Add(controlPoint);
                    ensureValidPathType(pointsInCurrentSegment);
                    pointsInCurrentSegment.Clear();
                }

                pointsInCurrentSegment.Add(controlPoint);
            }

            ensureValidPathType(pointsInCurrentSegment);
            pointsInCurrentSegment.Clear();
        }

        private void ensureValidPathType(IReadOnlyList<PathControlPoint> segment)
        {
            if (segment.Count == 0)
                return;

            PathControlPoint first = segment[0];

            if (first.Type != PathType.PERFECT_CURVE)
                return;

            if (segment.Count > 3)
                first.Type = PathType.BEZIER;

            if (segment.Count != 3)
                return;

            Span<Vector2> points = stackalloc Vector2[3];
            points[0] = segment[0].Position;
            points[1] = segment[1].Position;
            points[2] = segment[2].Position;
            RectangleF boundingBox = PathApproximator.CircularArcBoundingBox(points);
            if (!float.IsFinite(boundingBox.Width) || !float.IsFinite(boundingBox.Height) || boundingBox.Width >= 640 || boundingBox.Height >= 480)
                first.Type = PathType.BEZIER;
        }

        /// <summary>
        /// Selects the <see cref="PathControlPointPiece{T}"/> corresponding to the given <paramref name="pathControlPoint"/>,
        /// and deselects all other <see cref="PathControlPointPiece{T}"/>s.
        /// </summary>
        public void SetSelectionTo(PathControlPoint pathControlPoint)
        {
            int pieceCount = Pieces.Count;
            for (int i = 0; i < pieceCount; i++)
            {
                var p = Pieces[i];
                p.IsSelected.Value = p.ControlPoint == pathControlPoint;
            }
        }

        /// <summary>
        /// Delete all visually selected <see cref="PathControlPoint"/>s.
        /// </summary>
        /// <returns>Whether any change actually took place.</returns>
        public bool DeleteSelected()
        {
            var toRemove = new List<PathControlPoint>();
            for (int i = 0; i < Pieces.Count; i++)
            {
                var p = Pieces[i];
                if (p.IsSelected.Value)
                    toRemove.Add(p.ControlPoint);
            }

            if (!Delete(toRemove))
                return false;

            // Since pieces are re-used, they will not point to the deleted control points while remaining selected
            for (int i = 0; i < Pieces.Count; i++)
                Pieces[i].IsSelected.Value = false;

            return true;
        }

        /// <summary>
        /// Delete the specified <see cref="PathControlPoint"/>s.
        /// </summary>
        /// <returns>Whether any change actually took place.</returns>
        public bool Delete(List<PathControlPoint> toRemove)
        {
            // Ensure that there are any points to be deleted
            if (toRemove.Count == 0)
                return false;

            changeHandler?.BeginChange();
            try
            {
                RemoveControlPointsRequested?.Invoke(toRemove);
            }
            finally
            {
                changeHandler?.EndChange();
            }
            return true;
        }

        private bool splitSelected()
        {
            var controlPointsToSplitAt = new List<PathControlPoint>();
            for (int i = 0; i < Pieces.Count; i++)
            {
                var p = Pieces[i];
                if (p.IsSelected.Value && isSplittable(p))
                    controlPointsToSplitAt.Add(p.ControlPoint);
            }

            // Ensure that there are any points to be split
            if (controlPointsToSplitAt.Count == 0)
                return false;

            changeHandler?.BeginChange();
            try
            {
                SplitControlPointsRequested?.Invoke(controlPointsToSplitAt);
            }
            finally
            {
                changeHandler?.EndChange();
            }

            // Since pieces are re-used, they will not point to the deleted control points while remaining selected
            for (int i = 0; i < Pieces.Count; i++)
                Pieces[i].IsSelected.Value = false;

            return true;
        }

        private bool isSplittable(PathControlPointPiece<T> p)
        {
            if (!p.ControlPoint.Type.HasValue || controlPoints.Count == 0)
                return false;

            // A hit object can only be split on control points which connect two different path segments.
            return p.ControlPoint != controlPoints[0] && p.ControlPoint != controlPoints[controlPoints.Count - 1];
        }

        private void onControlPointsChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    Debug.Assert(e.NewItems != null);

                    for (int i = 0; i < e.NewItems.Count; i++)
                    {
                        var point = (PathControlPoint)e.NewItems[i];

                        Pieces.Add(new PathControlPointPiece<T>(hitObject, point).With(d =>
                        {
                            if (allowSelection)
                                d.RequestSelection = selectionRequested;

                            d.ControlPoint.Changed += controlPointChanged;
                            d.DragStarted = DragStarted;
                            d.DragInProgress = DragInProgress;
                            d.DragEnded = DragEnded;
                        }));
                    }

                    break;

                case NotifyCollectionChangedAction.Remove:
                    Debug.Assert(e.OldItems != null);

                    for (int i = 0; i < e.OldItems.Count; i++)
                    {
                        var point = (PathControlPoint)e.OldItems[i];
                        point.Changed -= controlPointChanged;

                        for (int j = Pieces.Count - 1; j >= 0; j--)
                        {
                            var piece = Pieces[j];
                            if (piece.ControlPoint == point)
                                piece.RemoveAndDisposeImmediately();
                        }
                    }

                    break;

                case NotifyCollectionChangedAction.Reset:
                    for (int j = Pieces.Count - 1; j >= 0; j--)
                    {
                        var piece = Pieces[j];
                        piece.ControlPoint.Changed -= controlPointChanged;
                        piece.RemoveAndDisposeImmediately();
                    }

                    break;
            }
        }

        private void controlPointChanged() => updateCurveMenuItems();

        protected override bool OnClick(ClickEvent e)
        {
            int pieceCount = Pieces.Count;
            for (int i = 0; i < pieceCount; i++)
            {
                if (Pieces[i].IsHovered)
                    return false;
            }

            for (int i = 0; i < pieceCount; i++)
                Pieces[i].IsSelected.Value = false;

            return false;
        }

        public bool OnPressed(KeyBindingPressEvent<PlatformAction> e)
        {
            switch (e.Action)
            {
                case PlatformAction.Delete:
                    return DeleteSelected();
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<PlatformAction> e)
        {
        }

        // ReSharper disable once StaticMemberInGenericType
        private static readonly PathType?[] path_types =
        [
            PathType.LINEAR,
            PathType.BEZIER,
            PathType.PERFECT_CURVE,
            PathType.BSpline(4),
            null,
        ];

        // ReSharper disable once StaticMemberInGenericType
        private static readonly PathType?[] non_null_path_types =
        [
            PathType.LINEAR,
            PathType.BEZIER,
            PathType.PERFECT_CURVE,
            PathType.BSpline(4),
        ];

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (e.Repeat)
                return false;

            switch (e.Key)
            {
                case Key.Tab:
                {
                    PathControlPointPiece<T> selectedPiece = null;

                    foreach (var p in Pieces)
                    {
                        if (p.IsSelected.Value)
                        {
                            if (selectedPiece != null)
                                return false;

                            selectedPiece = p;
                        }
                    }

                    if (selectedPiece == null)
                        return false;

                    PathControlPoint selectedPoint = selectedPiece.ControlPoint;

                    PathType?[] validTypes = selectedPoint == controlPoints[0] ? non_null_path_types : path_types;

                    int currentTypeIndex = Array.IndexOf(validTypes, selectedPoint.Type);

                    if (currentTypeIndex < 0 && e.ShiftPressed)
                        currentTypeIndex = 0;

                    changeHandler?.BeginChange();
                    try
                    {
                        int attempts = 0;

                        do
                        {
                            currentTypeIndex = (validTypes.Length + currentTypeIndex + (e.ShiftPressed ? -1 : 1)) % validTypes.Length;

                            updatePathTypeOfSelectedPieces(validTypes[currentTypeIndex]);
                        } while (selectedPoint.Type != validTypes[currentTypeIndex] && ++attempts < validTypes.Length);
                    }
                    finally
                    {
                        changeHandler?.EndChange();
                    }

                    return true;
                }

                case Key.Number1:
                case Key.Number2:
                case Key.Number3:
                case Key.Number4:
                case Key.Number5:
                {
                    if (!e.AltPressed)
                        return false;

                    // If no pieces are selected, we can't change the path type.
                    bool anySelected = false;
                    for (int i = 0; i < Pieces.Count; i++)
                    {
                        if (Pieces[i].IsSelected.Value)
                        {
                            anySelected = true;
                            break;
                        }
                    }

                    if (!anySelected)
                        return false;

                    PathType? type = path_types[e.Key - Key.Number1];

                    // The first control point can never be inherit type
                    if (type == null && controlPoints.Count > 0)
                    {
                        var firstCp = controlPoints[0];
                        bool firstCpSelected = false;
                        for (int i = 0; i < Pieces.Count; i++)
                        {
                            var p = Pieces[i];
                            if (p.ControlPoint == firstCp && p.IsSelected.Value)
                            {
                                firstCpSelected = true;
                                break;
                            }
                        }

                        if (firstCpSelected)
                            return false;
                    }

                    updatePathTypeOfSelectedPieces(type);
                    return true;
                }

                default:
                    return false;
            }
        }

        private void selectionRequested(PathControlPointPiece<T> piece, MouseButtonEvent e)
        {
            if (e.Button == MouseButton.Left && inputManager.CurrentState.Keyboard.ControlPressed)
                piece.IsSelected.Toggle();
            else
                SetSelectionTo(piece.ControlPoint);
        }

        /// <summary>
        /// Attempts to set all selected control point pieces to the given path type.
        /// If that fails, try to change the path such that it instead succeeds
        /// in a UX-friendly way.
        /// </summary>
        /// <param name="type">The path type we want to assign to the given control point piece.</param>
        private void updatePathTypeOfSelectedPieces(PathType? type)
        {
            changeHandler?.BeginChange();
            try
            {
                double originalDistance = hitObject.Path.Distance;

                for (int i = 0; i < Pieces.Count; i++)
                {
                    var p = Pieces[i];
                    if (!p.IsSelected.Value)
                        continue;
                    List<PathControlPoint> pointsInSegment = hitObject.Path.PointsInSegment(p.ControlPoint);
                    int indexInSegment = pointsInSegment.IndexOf(p.ControlPoint);

                    if (type?.Type == SplineType.PerfectCurve)
                    {
                        // Can't always create a circular arc out of 4 or more points,
                        // so we split the segment into one 3-point circular arc segment
                        // and one segment of the previous type.
                        int thirdPointIndex = indexInSegment + 2;

                        if (pointsInSegment.Count > thirdPointIndex + 1)
                            pointsInSegment[thirdPointIndex].Type = pointsInSegment[0].Type;
                    }

                    hitObject.Path.ExpectedDistance.Value = null;
                    p.ControlPoint.Type = type;
                }

                EnsureValidPathTypes();

                if (double.IsFinite(originalDistance) && hitObject.Path.Distance < originalDistance)
                    hitObject.SnapTo(distanceSnapProvider);
                else if (double.IsFinite(originalDistance))
                    hitObject.Path.ExpectedDistance.Value = originalDistance;

                editorBeatmap?.Update(hitObject);
                if (editorBeatmap != null)
                    Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, editorBeatmap);
            }
            finally
            {
                changeHandler?.EndChange();
            }
        }

        [Resolved(CanBeNull = true)]
        private IEditorChangeHandler changeHandler { get; set; }

        #region Drag handling

        private Vector2[] dragStartPositions;
        private PathType?[] dragPathTypes;
        private int draggedControlPointIndex = -1;
        private readonly HashSet<PathControlPoint> selectedControlPoints = new HashSet<PathControlPoint>();
        private readonly List<Vector2> oldControlPointsCache = new List<Vector2>();

        private List<MenuItem> curveTypeItems;

        public void DragStarted(PathControlPoint controlPoint)
        {
            var hitObjectControlPoints = hitObject.Path.ControlPoints;
            int cpCount = hitObjectControlPoints.Count;

            if (dragStartPositions == null || dragStartPositions.Length != cpCount)
                dragStartPositions = new Vector2[cpCount];
            if (dragPathTypes == null || dragPathTypes.Length != cpCount)
                dragPathTypes = new PathType?[cpCount];

            for (int i = 0; i < cpCount; i++)
            {
                var pt = hitObjectControlPoints[i];
                dragStartPositions[i] = pt.Position;
                dragPathTypes[i] = pt.Type;
            }

            draggedControlPointIndex = hitObjectControlPoints.IndexOf(controlPoint);

            selectedControlPoints.Clear();
            for (int i = 0; i < Pieces.Count; i++)
            {
                var piece = Pieces[i];
                if (piece.IsSelected.Value)
                    selectedControlPoints.Add(piece.ControlPoint);
            }

            if (draggedControlPointIndex < 0)
                return;

            changeHandler?.BeginChange();
        }

        public void DragInProgress(DragEvent e)
        {
            if (draggedControlPointIndex < 0 || dragStartPositions == null || draggedControlPointIndex >= dragStartPositions.Length || Parent == null)
                return;

            oldControlPointsCache.Clear();
            var hitObjectControlPoints = hitObject.Path.ControlPoints;
            for (int i = 0; i < hitObjectControlPoints.Count; i++)
                oldControlPointsCache.Add(hitObjectControlPoints[i].Position);

            Vector2 oldPosition = hitObject.Position;
            double oldStartTime = hitObject.StartTime;

            if (hitObjectControlPoints.Count > 0 && dragStartPositions.Length > 0 && selectedControlPoints.Contains(hitObjectControlPoints[0]))
            {
                // Special handling for selections containing head control point - the position of the hit object changes which means the snapped position and time have to be taken into account
                Vector2 newHeadPosition = Parent.ToScreenSpace(e.MousePosition + (dragStartPositions[0] - dragStartPositions[draggedControlPointIndex]));

                if (!float.IsFinite(newHeadPosition.X) || !float.IsFinite(newHeadPosition.Y))
                    return;

                var result = positionSnapProvider?.TrySnapToNearbyObjects(newHeadPosition, oldStartTime);
                result ??= positionSnapProvider?.TrySnapToDistanceGrid(newHeadPosition, limitedDistanceSnap.Value ? oldStartTime : null);
                if (positionSnapProvider?.TrySnapToPositionGrid(result?.ScreenSpacePosition ?? newHeadPosition, result?.Time ?? oldStartTime) is SnapResult gridSnapResult)
                    result = gridSnapResult;
                result ??= new SnapResult(newHeadPosition, oldStartTime);

                Vector2 movementDelta = Parent.ToLocalSpace(result.ScreenSpacePosition) - hitObject.Position;

                if (float.IsFinite(movementDelta.X) && float.IsFinite(movementDelta.Y))
                {
                    hitObject.Position += movementDelta;

                    if (result.Time is double snappedTime && double.IsFinite(snappedTime))
                        hitObject.StartTime = snappedTime;

                    for (int i = 1; i < hitObjectControlPoints.Count; i++)
                    {
                        PathControlPoint controlPoint = hitObjectControlPoints[i];
                        // Since control points are relative to the position of the hit object, all points that are _not_ selected
                        // need to be offset _back_ by the delta corresponding to the movement of the head point.
                        // All other selected control points (if any) will move together with the head point
                        // (and so they will not move at all, relative to each other).
                        if (!selectedControlPoints.Contains(controlPoint))
                            controlPoint.Position -= movementDelta;
                    }
                }
            }
            else
            {
                Vector2 newControlPointPosition = Parent.ToScreenSpace(e.MousePosition);

                if (!float.IsFinite(newControlPointPosition.X) || !float.IsFinite(newControlPointPosition.Y))
                    return;

                // Snapping inherited B-spline control points to nearby objects would be unintuitive, because snapping them does not equate to snapping the interpolated slider path.
                PathType? lastType = null;
                for (int i = draggedControlPointIndex - 1; i >= 0; i--)
                {
                    if (dragPathTypes[i] is not null)
                    {
                        lastType = dragPathTypes[i];
                        break;
                    }
                }

                bool shouldSnapToNearbyObjects = dragPathTypes[draggedControlPointIndex] is not null ||
                                                 lastType?.Type != SplineType.BSpline;

                SnapResult result = null;
                if (shouldSnapToNearbyObjects)
                    result = positionSnapProvider?.TrySnapToNearbyObjects(newControlPointPosition, oldStartTime);
                if (positionSnapProvider?.TrySnapToPositionGrid(result?.ScreenSpacePosition ?? newControlPointPosition, result?.Time ?? oldStartTime) is SnapResult gridSnapResult)
                    result = gridSnapResult;
                result ??= new SnapResult(newControlPointPosition, oldStartTime);

                Vector2 movementDelta = Parent.ToLocalSpace(result.ScreenSpacePosition) - dragStartPositions[draggedControlPointIndex] - hitObject.Position;

                if (float.IsFinite(movementDelta.X) && float.IsFinite(movementDelta.Y))
                {
                    int cpCount = Math.Min(controlPoints.Count, dragStartPositions.Length);

                    for (int i = 0; i < cpCount; ++i)
                    {
                        PathControlPoint controlPoint = controlPoints[i];
                        if (selectedControlPoints.Contains(controlPoint))
                            controlPoint.Position = dragStartPositions[i] + movementDelta;
                    }
                }
            }

            // Snap the path to the current beat divisor before checking length validity.
            hitObject.SnapTo(distanceSnapProvider);

            if (!hitObject.Path.HasValidLengthForPlacement)
                hitObject.Path.ExpectedDistance.Value = null;

            if (!hitObject.Path.HasValidLengthForPlacement)
            {
                int oldCpCount = Math.Min(hitObject.Path.ControlPoints.Count, oldControlPointsCache.Count);
                for (int i = 0; i < oldCpCount; i++)
                    hitObject.Path.ControlPoints[i].Position = oldControlPointsCache[i];

                hitObject.Position = oldPosition;
                hitObject.StartTime = oldStartTime;
                // Snap the path length again to undo the invalid length.
                hitObject.SnapTo(distanceSnapProvider);
                return;
            }

            // Maintain the path types in case they got defaulted to bezier at some point during the drag.
            int dragTypesCount = Math.Min(hitObject.Path.ControlPoints.Count, dragPathTypes.Length);
            for (int i = 0; i < dragTypesCount; i++)
                hitObject.Path.ControlPoints[i].Type = dragPathTypes[i];

            EnsureValidPathTypes();
        }

        public void DragEnded()
        {
            if (draggedControlPointIndex >= 0)
            {
                editorBeatmap?.Update(hitObject);
                if (editorBeatmap != null)
                    Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, editorBeatmap);

                changeHandler?.EndChange();
                draggedControlPointIndex = -1;
            }
        }

        #endregion

        public MenuItem[] ContextMenuItems
        {
            get
            {
                bool anyHovered = false;
                for (int i = 0; i < Pieces.Count; i++)
                {
                    if (Pieces[i].IsHovered)
                    {
                        anyHovered = true;
                        break;
                    }
                }

                if (!anyHovered)
                    return null;

                var selectedPieces = new List<PathControlPointPiece<T>>(Pieces.Count);
                for (int i = 0; i < Pieces.Count; i++)
                {
                    var p = Pieces[i];
                    if (p.IsSelected.Value)
                        selectedPieces.Add(p);
                }

                int count = selectedPieces.Count;

                if (count == 0)
                    return null;

                var splittablePieces = new List<PathControlPointPiece<T>>(count);
                bool hasHeadSelected = false;
                bool hasCatmullSelected = false;

                for (int i = 0; i < count; i++)
                {
                    var p = selectedPieces[i];
                    if (isSplittable(p))
                        splittablePieces.Add(p);

                    if (controlPoints.Count > 0 && p.ControlPoint == controlPoints[0])
                        hasHeadSelected = true;

                    if (p.ControlPoint.Type?.Type == SplineType.Catmull)
                        hasCatmullSelected = true;
                }

                int splittableCount = splittablePieces.Count;

                curveTypeItems = new List<MenuItem>();

                for (int i = 0; i < path_types.Length; ++i)
                {
                    PathType? type = path_types[i];

                    // special inherit case
                    if (type == null)
                    {
                        if (hasHeadSelected)
                            continue;

                        curveTypeItems.Add(new OsuMenuItemSpacer());
                    }

                    curveTypeItems.Add(createMenuItemForPathType(type, InputKey.Number1 + i));
                }

                if (hasCatmullSelected)
                {
                    curveTypeItems.Add(new OsuMenuItemSpacer());
                    curveTypeItems.Add(createMenuItemForPathType(PathType.CATMULL));
                }

                var menuItems = new List<MenuItem>
                {
                    new OsuMenuItem("Curve type")
                    {
                        Items = curveTypeItems
                    }
                };

                if (splittableCount > 0)
                {
                    menuItems.Add(new OsuMenuItem($"Split {"control point".ToQuantity(splittableCount, splittableCount > 1 ? ShowQuantityAs.Numeric : ShowQuantityAs.None)}",
                        MenuItemType.Destructive,
                        () => splitSelected()));
                }

                menuItems.Add(
                    new OsuMenuItem($"Delete {"control point".ToQuantity(count, count > 1 ? ShowQuantityAs.Numeric : ShowQuantityAs.None)}",
                        MenuItemType.Destructive,
                        () => DeleteSelected())
                );

                updateCurveMenuItems();

                return menuItems.ToArray();

                CurveTypeMenuItem createMenuItemForPathType(PathType? type, InputKey? key = null)
                {
                    Hotkey hotkey = default;

                    if (key != null)
                        hotkey = new Hotkey(new KeyCombination(InputKey.Alt, key.Value));

                    return new CurveTypeMenuItem(type, _ => updatePathTypeOfSelectedPieces(type)) { Hotkey = hotkey };
                }
            }
        }

        private void updateCurveMenuItems()
        {
            if (curveTypeItems == null)
                return;

            int totalSelected = 0;
            for (int i = 0; i < Pieces.Count; i++)
            {
                if (Pieces[i].IsSelected.Value)
                    totalSelected++;
            }

            for (int i = 0; i < curveTypeItems.Count; i++)
            {
                if (curveTypeItems[i] is not CurveTypeMenuItem item)
                    continue;

                int countOfState = 0;
                for (int j = 0; j < Pieces.Count; j++)
                {
                    var p = Pieces[j];
                    if (p.IsSelected.Value && p.ControlPoint.Type == item.PathType)
                        countOfState++;
                }

                if (countOfState == totalSelected && totalSelected > 0)
                    item.State.Value = TernaryState.True;
                else if (countOfState > 0)
                    item.State.Value = TernaryState.Indeterminate;
                else
                    item.State.Value = TernaryState.False;
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            controlPoints.CollectionChanged -= onControlPointsChanged;
            controlPoints.UnbindAll();
            limitedDistanceSnap?.UnbindAll();

            foreach (var p in Pieces)
                p.ControlPoint.Changed -= controlPointChanged;

            if (draggedControlPointIndex >= 0)
                DragEnded();

            RemoveControlPointsRequested = null;
            SplitControlPointsRequested = null;
        }

        private class CurveTypeMenuItem : TernaryStateRadioMenuItem
        {
            public readonly PathType? PathType;

            public CurveTypeMenuItem(PathType? pathType, Action<TernaryState> action)
                : base(pathType?.Description ?? "Inherit", MenuItemType.Standard, action)
            {
                PathType = pathType;
            }
        }
    }
}
