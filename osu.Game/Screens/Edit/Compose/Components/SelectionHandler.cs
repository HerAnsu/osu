// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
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
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Rulesets.Edit;
using osu.Game.Screens.Edit.Compose.Components.Timeline;
using osuTK;
using osuTK.Input;

namespace osu.Game.Screens.Edit.Compose.Components
{
    /// <summary>
    /// A component which outlines items and handles movement of selections.
    /// </summary>
    public abstract partial class SelectionHandler<T> : CompositeDrawable, IKeyBindingHandler<PlatformAction>, IKeyBindingHandler<GlobalAction>, IHasContextMenu
    {
        /// <summary>
        /// How much padding around the selection area is added.
        /// </summary>
        public const float INFLATE_SIZE = 5;

        /// <summary>
        /// The currently selected blueprints.
        /// Should be used when operations are dealing directly with the visible blueprints.
        /// For more general selection operations, use <see cref="SelectedItems"/> instead.
        /// </summary>
        public IReadOnlyList<SelectionBlueprint<T>> SelectedBlueprints => selectedBlueprints;

        /// <summary>
        /// The currently selected items.
        /// </summary>
        public readonly BindableList<T> SelectedItems = new BindableList<T>();

        private readonly HashSet<T> selectedItemsSet = new HashSet<T>();
        private readonly List<SelectionBlueprint<T>> selectedBlueprints;
        private readonly HashSet<SelectionBlueprint<T>> selectedBlueprintsSet = new HashSet<SelectionBlueprint<T>>();

        /// <summary>
        /// Whether the specified item is currently selected in this handler in O(1) time.
        /// </summary>
        public bool IsSelected(T item) => selectedItemsSet.Contains(item);

        public SelectionBox SelectionBox { get; private set; } = null!;

        [Resolved(CanBeNull = true)]
        protected IEditorChangeHandler? ChangeHandler { get; private set; }

        public SelectionRotationHandler RotationHandler { get; private set; } = null!;

        public SelectionScaleHandler ScaleHandler { get; private set; } = null!;

        [Resolved(CanBeNull = true)]
        protected OsuContextMenuContainer? ContextMenuContainer { get; private set; }

        protected SelectionHandler()
        {
            selectedBlueprints = new List<SelectionBlueprint<T>>();

            RelativeSizeAxes = Axes.Both;
            AlwaysPresent = true;

            SelectedItems.CollectionChanged += onSelectedItemsCollectionChanged;
        }

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));
            dependencies.CacheAs(RotationHandler = CreateRotationHandler());
            dependencies.CacheAs(ScaleHandler = CreateScaleHandler());
            return dependencies;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            AddRangeInternal(new Drawable[]
            {
                RotationHandler,
                ScaleHandler,
                SelectionBox = CreateSelectionBox(),
            });

            SelectedItems.BindCollectionChanged((_, _) => Scheduler.AddOnce(updateVisibility), true);
        }

        private void onSelectedItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    if (e.NewItems != null)
                    {
                        for (int i = 0; i < e.NewItems.Count; i++)
                            selectedItemsSet.Add((T)e.NewItems[i]!);
                    }
                    break;

                case NotifyCollectionChangedAction.Remove:
                    if (e.OldItems != null)
                    {
                        for (int i = 0; i < e.OldItems.Count; i++)
                            selectedItemsSet.Remove((T)e.OldItems[i]!);
                    }
                    break;

                case NotifyCollectionChangedAction.Reset:
                    selectedItemsSet.Clear();
                    for (int i = 0; i < SelectedItems.Count; i++)
                        selectedItemsSet.Add(SelectedItems[i]);
                    break;

                case NotifyCollectionChangedAction.Replace:
                    if (e.OldItems != null)
                    {
                        for (int i = 0; i < e.OldItems.Count; i++)
                            selectedItemsSet.Remove((T)e.OldItems[i]!);
                    }
                    if (e.NewItems != null)
                    {
                        for (int i = 0; i < e.NewItems.Count; i++)
                            selectedItemsSet.Add((T)e.NewItems[i]!);
                    }
                    break;
            }
        }

        public SelectionBox CreateSelectionBox()
            => new SelectionBox
            {
                OperationStarted = OnOperationBegan,
                OperationEnded = OnOperationEnded,

                OnFlip = HandleFlip,
                OnReverse = HandleReverse,
            };

        private bool operationInProgress;

        /// <summary>
        /// Fired when a drag operation ends from the selection box.
        /// </summary>
        protected virtual void OnOperationBegan()
        {
            if (!operationInProgress)
            {
                operationInProgress = true;
                ChangeHandler?.BeginChange();
            }
        }

        /// <summary>
        /// Fired when a drag operation begins from the selection box.
        /// </summary>
        protected virtual void OnOperationEnded()
        {
            if (operationInProgress)
            {
                operationInProgress = false;
                ChangeHandler?.EndChange();
            }
        }

        #region User Input Handling

        /// <remarks>
        /// Positional input must be received outside the container's bounds,
        /// in order to handle blueprints which are partially offscreen.
        /// </remarks>
        /// <seealso cref="ComposeBlueprintContainer.ReceivePositionalInputAt"/>
        /// <seealso cref="TimelineBlueprintContainer.ReceivePositionalInputAt"/>
        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => true;

        /// <summary>
        /// Handles the selected items being moved.
        /// </summary>
        /// <remarks>
        /// Just returning true is enough to allow default movement to take place.
        /// Custom implementation is only required if other attributes are to be considered, like changing columns.
        /// </remarks>
        /// <param name="moveEvent">The move event.</param>
        /// <returns>
        /// Whether any items could be moved.
        /// </returns>
        public virtual bool HandleMovement(MoveSelectionEvent<T> moveEvent) => false;

        /// <summary>
        /// Handles the selected items being rotated.
        /// </summary>
        /// <param name="angle">The delta angle to apply to the selection.</param>
        /// <returns>Whether any items could be rotated.</returns>
        public virtual bool HandleRotation(float angle) => false;

        /// <summary>
        /// Creates the handler to use for rotation operations.
        /// </summary>
        public virtual SelectionRotationHandler CreateRotationHandler() => new SelectionRotationHandler();

        /// <summary>
        /// Creates the handler to use for scale operations.
        /// </summary>
        public virtual SelectionScaleHandler CreateScaleHandler() => new SelectionScaleHandler();

        /// <summary>
        /// Handles the selected items being flipped.
        /// </summary>
        /// <param name="direction">The direction to flip.</param>
        /// <param name="flipOverOrigin">Whether the flip operation should be global to the playfield's origin or local to the selected pattern.</param>
        /// <returns>Whether any items could be flipped.</returns>
        public virtual bool HandleFlip(Direction direction, bool flipOverOrigin) => false;

        /// <summary>
        /// Handles the selected items being reversed pattern-wise.
        /// </summary>
        /// <returns>Whether any items could be reversed.</returns>
        public virtual bool HandleReverse() => false;

        public virtual bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (e.Repeat)
                return false;

            bool handled;

            switch (e.Action)
            {
                case GlobalAction.EditorFlipHorizontally:
                    ChangeHandler?.BeginChange();
                    try
                    {
                        handled = HandleFlip(Direction.Horizontal, true);
                    }
                    finally
                    {
                        ChangeHandler?.EndChange();
                    }

                    return handled;

                case GlobalAction.EditorFlipVertically:
                    ChangeHandler?.BeginChange();
                    try
                    {
                        handled = HandleFlip(Direction.Vertical, true);
                    }
                    finally
                    {
                        ChangeHandler?.EndChange();
                    }

                    return handled;

                case GlobalAction.EditorReverseSelection:
                    if (!SelectionBox.CanReverse)
                        return false;

                    ChangeHandler?.BeginChange();
                    try
                    {
                        handled = HandleReverse();
                    }
                    finally
                    {
                        ChangeHandler?.EndChange();
                    }

                    return handled;

                case GlobalAction.EditorRotateClockwise:
                    if (RotationHandler?.CanRotateAroundSelectionOrigin.Value != true)
                        return false;

                    RotationHandler.Rotate(90);
                    return true;

                case GlobalAction.EditorRotateCounterClockwise:
                    if (RotationHandler?.CanRotateAroundSelectionOrigin.Value != true)
                        return false;

                    RotationHandler.Rotate(-90);
                    return true;
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        public bool OnPressed(KeyBindingPressEvent<PlatformAction> e)
        {
            switch (e.Action)
            {
                case PlatformAction.Delete:
                    DeleteSelected();
                    return true;
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<PlatformAction> e)
        {
        }

        #endregion

        #region Selection Handling

        /// <summary>
        /// Deselect all selected items.
        /// </summary>
        protected void DeselectAll()
        {
            selectedBlueprints.Clear();
            selectedBlueprintsSet.Clear();
            SelectedItems.Clear();
            ContextMenuContainer?.CloseMenu();
        }

        /// <summary>
        /// Handle a blueprint becoming selected.
        /// </summary>
        /// <param name="blueprint">The blueprint.</param>
        internal virtual void HandleSelected(SelectionBlueprint<T> blueprint)
        {
            // there are potentially multiple SelectionHandlers active, but we only want to add items to the selected list once.
            if (!SelectedItems.Contains(blueprint.Item))
                SelectedItems.Add(blueprint.Item);

            if (selectedBlueprintsSet.Add(blueprint))
                selectedBlueprints.Add(blueprint);

            ContextMenuContainer?.CloseMenu();
        }

        /// <summary>
        /// Handle a blueprint becoming deselected.
        /// </summary>
        /// <param name="blueprint">The blueprint.</param>
        internal virtual void HandleDeselected(SelectionBlueprint<T> blueprint)
        {
            SelectedItems.Remove(blueprint.Item);
            if (selectedBlueprintsSet.Remove(blueprint))
                selectedBlueprints.Remove(blueprint);
        }

        protected virtual bool ShouldQuickDelete(MouseButtonEvent e) => e.Button == MouseButton.Middle || (e.ShiftPressed && e.Button == MouseButton.Right);

        /// <summary>
        /// Handle a blueprint requesting selection.
        /// </summary>
        /// <param name="blueprint">The blueprint.</param>
        /// <param name="e">The mouse event responsible for selection.</param>
        /// <returns>Whether an action was performed.</returns>
        internal virtual bool MouseDownSelectionRequested(SelectionBlueprint<T> blueprint, MouseButtonEvent e)
        {
            if (ShouldQuickDelete(e))
            {
                handleQuickDeletion(blueprint);
                return true;
            }

            // while holding control, we only want to add to selection, not replace an existing selection.
            if (e.ControlPressed && e.Button == MouseButton.Left && !blueprint.IsSelected)
            {
                blueprint.ToggleSelection();
                return true;
            }

            return ensureSelected(blueprint);
        }

        /// <summary>
        /// Handle a blueprint requesting selection.
        /// </summary>
        /// <param name="blueprint">The blueprint.</param>
        /// <param name="e">The mouse event responsible for deselection.</param>
        /// <returns>Whether a deselection was performed.</returns>
        internal bool MouseUpSelectionRequested(SelectionBlueprint<T> blueprint, MouseButtonEvent e)
        {
            if (blueprint.IsSelected)
            {
                blueprint.ToggleSelection();
                return true;
            }

            return false;
        }

        private void handleQuickDeletion(SelectionBlueprint<T> blueprint)
        {
            if (blueprint.HandleQuickDeletion())
                return;

            if (!blueprint.IsSelected)
                DeleteItems(new[] { blueprint.Item });
            else
                DeleteSelected();
        }

        /// <summary>
        /// Given a selection target and a function of truth, retrieve the correct ternary state for display.
        /// </summary>
        public static TernaryState GetStateFromSelection<TObject>(IReadOnlyList<TObject> selection, Func<TObject, bool> func)
        {
            int count = selection.Count;
            if (count == 0)
                return TernaryState.False;

            bool hasAny = false;
            bool hasAll = true;

            for (int i = 0; i < count; i++)
            {
                if (func(selection[i]))
                    hasAny = true;
                else
                    hasAll = false;

                if (hasAny && !hasAll)
                    return TernaryState.Indeterminate;
            }

            if (!hasAny)
                return TernaryState.False;

            return hasAll ? TernaryState.True : TernaryState.False;
        }

        /// <summary>
        /// Given a selection target and a function of truth, retrieve the correct ternary state for display.
        /// </summary>
        public static TernaryState GetStateFromSelection<TObject>(IEnumerable<TObject> selection, Func<TObject, bool> func)
        {
            if (selection is IReadOnlyList<TObject> list)
                return GetStateFromSelection(list, func);

            bool hasAny = false;
            bool hasAll = true;

            foreach (var item in selection)
            {
                if (func(item))
                    hasAny = true;
                else
                    hasAll = false;

                if (hasAny && !hasAll)
                    return TernaryState.Indeterminate;
            }

            if (!hasAny)
                return TernaryState.False;

            return hasAll ? TernaryState.True : TernaryState.False;
        }

        /// <summary>
        /// Called whenever the deletion of items has been requested.
        /// </summary>
        /// <param name="items">The items to be deleted.</param>
        protected abstract void DeleteItems(IEnumerable<T> items);

        /// <summary>
        /// Ensure the blueprint is in a selected state.
        /// </summary>
        /// <param name="blueprint">The blueprint to select.</param>
        /// <returns>Whether selection state was changed.</returns>
        private bool ensureSelected(SelectionBlueprint<T> blueprint)
        {
            if (blueprint.IsSelected)
                return false;

            DeselectAll();
            blueprint.Select();
            return true;
        }

        protected void DeleteSelected()
        {
            DeleteItems(SelectedItems.ToArray());
            DeselectAll();
        }

        #endregion

        #region Outline Display

        /// <summary>
        /// Updates whether this <see cref="SelectionHandler{T}"/> is visible.
        /// </summary>
        private void updateVisibility()
        {
            int count = SelectedItems.Count;

            SelectionBox.Text = count > 0 ? count.ToString() : string.Empty;
            SelectionBox.FadeTo(count > 0 ? 1 : 0);

            OnSelectionChanged();
        }

        /// <summary>
        /// Triggered whenever the set of selected items changes.
        /// Should update the selection box's state to match supported operations.
        /// </summary>
        protected virtual void OnSelectionChanged()
        {
        }

        protected override void Update()
        {
            base.Update();

            int count = selectedBlueprints.Count;
            if (count == 0)
                return;

            RectangleF selectionRect;

            // Fast path: for non-rotated coordinate spaces (standard editor composer),
            // calculate the axis-aligned bounding box in screen space once across all blueprints,
            // and transform only the resulting bounds to local space. This avoids thousands of matrix transformations per frame.
            if (DrawInfo.MatrixInverse.M12 == 0 && DrawInfo.MatrixInverse.M21 == 0)
            {
                float minX = float.PositiveInfinity;
                float minY = float.PositiveInfinity;
                float maxX = float.NegativeInfinity;
                float maxY = float.NegativeInfinity;
                bool hasValid = false;

                for (int i = 0; i < count; i++)
                {
                    var aabb = selectedBlueprints[i].SelectionQuad.AABBFloat;
                    if (!float.IsFinite(aabb.Left) || !float.IsFinite(aabb.Top) || !float.IsFinite(aabb.Right) || !float.IsFinite(aabb.Bottom))
                        continue;

                    hasValid = true;
                    if (aabb.Left < minX) minX = aabb.Left;
                    if (aabb.Top < minY) minY = aabb.Top;
                    if (aabb.Right > maxX) maxX = aabb.Right;
                    if (aabb.Bottom > maxY) maxY = aabb.Bottom;
                }

                if (!hasValid)
                    return;

                selectionRect = ToLocalSpace(new Quad(minX, minY, maxX - minX, maxY - minY)).AABBFloat;
            }
            else
            {
                RectangleF? totalRect = null;

                for (int i = 0; i < count; i++)
                {
                    var quad = selectedBlueprints[i].SelectionQuad;
                    var localAabb = ToLocalSpace(quad).AABBFloat;
                    if (!float.IsFinite(localAabb.Left) || !float.IsFinite(localAabb.Top) || !float.IsFinite(localAabb.Right) || !float.IsFinite(localAabb.Bottom))
                        continue;

                    totalRect = totalRect.HasValue ? RectangleF.Union(totalRect.Value, localAabb) : localAabb;
                }

                if (!totalRect.HasValue)
                    return;

                selectionRect = totalRect.Value;
            }

            selectionRect = selectionRect.Inflate(INFLATE_SIZE);

            if (!float.IsFinite(selectionRect.X) || !float.IsFinite(selectionRect.Y) || !float.IsFinite(selectionRect.Width) || !float.IsFinite(selectionRect.Height))
                return;

            SelectionBox.Position = selectionRect.Location;
            SelectionBox.Size = selectionRect.Size;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (operationInProgress)
            {
                operationInProgress = false;
                ChangeHandler?.EndChange();
            }

            SelectedItems.CollectionChanged -= onSelectedItemsCollectionChanged;
            SelectedItems.UnbindAll();
        }

        #endregion

        #region Context Menu

        public MenuItem[] ContextMenuItems
        {
            get
            {
                bool anyHovered = false;
                for (int i = 0; i < selectedBlueprints.Count; i++)
                {
                    if (selectedBlueprints[i].IsHovered)
                    {
                        anyHovered = true;
                        break;
                    }
                }

                if (!anyHovered)
                    return Array.Empty<MenuItem>();

                var items = new List<MenuItem>();

                items.AddRange(GetContextMenuItemsForSelection(SelectedBlueprints));

                if (SelectedBlueprints.Count == 1)
                    items.AddRange(SelectedBlueprints[0].ContextMenuItems);

                items.Add(new OsuMenuItem(CommonStrings.ButtonsDelete, MenuItemType.Destructive, DeleteSelected)
                {
                    Hotkey = new Hotkey { PlatformAction = PlatformAction.Delete, KeyCombinations = [new KeyCombination(InputKey.Shift, InputKey.MouseRight), new KeyCombination(InputKey.MouseMiddle)] }
                });

                return items.ToArray();
            }
        }

        /// <summary>
        /// Provide context menu items relevant to current selection. Calling base is not required.
        /// </summary>
        /// <param name="selection">The current selection.</param>
        /// <returns>The relevant menu items.</returns>
        protected virtual IEnumerable<MenuItem> GetContextMenuItemsForSelection(IEnumerable<SelectionBlueprint<T>> selection)
            => Enumerable.Empty<MenuItem>();

        #endregion
    }
}
