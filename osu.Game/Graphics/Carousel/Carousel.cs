// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Caching;
using osu.Framework.Development;
using osu.Framework.Extensions.PolygonExtensions;
using osu.Framework.Extensions.TypeExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Pooling;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Layout;
using osu.Framework.Logging;
using osu.Framework.Utils;
using osu.Game.Input.Bindings;
using osu.Game.Online.Multiplayer;
using osuTK;
using osuTK.Input;

namespace osu.Game.Graphics.Carousel
{
    /// <summary>
    /// A highly efficient vertical list display that is used primarily for the song select screen,
    /// but flexible enough to be used for other use cases.
    /// </summary>
    public abstract partial class Carousel<T> : CompositeDrawable, IKeyBindingHandler<GlobalAction>
        where T : notnull
    {
        #region Properties and methods for external usage

        /// <summary>
        /// Called after a filter operation or change in items results in the visible carousel items changing.
        /// </summary>
        public Action<IEnumerable<CarouselItem>>? NewItemsPresented { private get; init; }

        /// <summary>
        /// Height of the area above the carousel that should be treated as visible due to transparency of elements in front of it.
        /// </summary>
        public float BleedTop { get; set; }

        /// <summary>
        /// Height of the area below the carousel that should be treated as visible due to transparency of elements in front of it.
        /// </summary>
        public float BleedBottom { get; set; }

        /// <summary>
        /// The number of pixels outside the carousel's vertical bounds to manifest drawables.
        /// This allows preloading content before it scrolls into view.
        /// </summary>
        public float DistanceOffscreenToPreload { get; set; }

        /// <summary>
        /// When a new request arrives to change filtering, the number of milliseconds to wait before performing the filter.
        /// Regardless of any external debouncing, this is a safety measure to avoid triggering too many threaded operations.
        /// </summary>
        public int DebounceDelay { get; set; }

        /// <summary>
        /// Whether an asynchronous filter / group operation is currently underway.
        /// </summary>
        public bool IsFiltering => !filterTask.IsCompleted;

        /// <summary>
        /// Whether absolute scrolling is currently triggered.
        /// </summary>
        public bool AbsoluteScrolling => Scroll.AbsoluteScrolling;

        /// <summary>
        /// Whether the carousel is currently scrolling at high velocity or in an animated scroll to a distant target.
        /// </summary>
        public bool IsScrollingFast { get; private set; }

        /// <summary>
        /// Whether the user is actively driving a fast scroll (absolute scroll or fast manual scroll/scrollbar drag),
        /// distinct from programmatic <see cref="ScrollToSelection"/> animations.
        /// </summary>
        public bool IsUserScrollingFast => AbsoluteScrolling || (Scroll.UserScrolling && IsScrollingFast);

        /// <summary>
        /// Request selection with a random navigation hint, allowing large distance scroll capping.
        /// </summary>
        public bool IsRandomNavigation { get; set; }

        /// <summary>
        /// Whether carousel selection or activation is currently being performed via keyboard traversal (arrows, paging, group jumping).
        /// </summary>
        public bool IsKeyboardTraversal { get; private set; }

        /// <summary>
        /// Whether a large keyboard traversal (e.g. PageUp/PageDown, Home/End) was initiated recently.
        /// </summary>
        public bool IsLargeKeyboardTraversal => Time.Current - lastLargeJumpTime < 200;

        private double lastScrollCurrent;
        private double smoothedScrollVelocity;
        private double lastFastScrollTime = -10000;
        private double lastLargeJumpTime = -10000;

        /// <summary>
        /// The number of times filter operations have been triggered.
        /// </summary>
        public int FilterCount { get; private set; }

        /// <summary>
        /// The number of displayable items currently being tracked (before filtering).
        /// </summary>
        public int ItemsTracked => Items.Count;

        /// <summary>
        /// The items currently in rotation for display.
        /// </summary>
        public int DisplayableItems => carouselItems?.Count ?? 0;

        /// <summary>
        /// The number of items currently actualised into drawables.
        /// </summary>
        public int VisibleItems => Scroll.Panels.Count;

        /// <summary>
        /// The currently selected model. Generally of type T.
        /// </summary>
        /// <remarks>
        /// A carousel may create panels for non-T types.
        /// To keep things simple, we therefore avoid generic constraints on the current selection.
        ///
        /// The selection is never reset due to not existing. It can be set to anything.
        /// If no matching carousel item exists, there will be no visually selected item while waiting for potential new item which matches.
        /// </remarks>
        protected object? CurrentSelection
        {
            get => currentSelection.Model;
            set
            {
                if (!CheckModelEquality(currentSelection.Model, value))
                {
                    HandleItemSelected(value);

                    if (currentSelection.Model != null)
                        HandleItemDeselected(currentSelection.Model);

                    currentSelection = new Selection(value);
                    currentKeyboardSelection = currentSelection;
                    selectionValid.Invalidate();
                }

                // Check keyboard selection equality separately.
                //
                // If current selection set to an already-selected value, we want to ensure
                // that keyboard selection (which basically represents the "visual" tracking of selection)
                // is still reset back to the newly set value.
                //
                // The main case this handles is when a set header is clicked and we want to make sure one of its
                // "children" are re-selected.
                if (!CheckModelEquality(currentKeyboardSelection.Model, value))
                {
                    currentKeyboardSelection = currentSelection;
                    selectionValid.Invalidate();
                }
            }
        }

        /// <summary>
        /// Activate the specified item.
        /// </summary>
        /// <param name="item"></param>
        public void Activate(CarouselItem item)
        {
            // Regardless of how the item handles activation, update keyboard selection to the activated panel.
            // In other words, when a panel is clicked, keyboard selection should default to matching the clicked
            // item.
            setKeyboardSelection(item.Model);

            (GetMaterialisedDrawableForItem(item) as ICarouselPanel)?.Activated();
            HandleItemActivated(item);

            selectionValid.Invalidate();
        }

        /// <summary>
        /// Scroll carousel to the selected item if available.
        /// </summary>
        /// <param name="immediate">
        /// Whether the scroll position should immediately be shifted to the target, delegating animation to visible panels.
        /// This should be true for operations like filtering - where panels are changing visibility state - to avoid large jumps in animation.
        /// </param>
        public void ScrollToSelection(bool immediate = false)
        {
            // if an immediate scroll is already requested, don't override it with a slower scroll
            if (scrollToSelection == PendingScrollOperation.Immediate)
                return;

            scrollToSelection = immediate ? PendingScrollOperation.Immediate : PendingScrollOperation.Standard;
        }

        /// <summary>
        /// Returns the vertical spacing between two given carousel items. Negative value can be used to create an overlapping effect.
        /// </summary>
        protected virtual float GetSpacingBetweenPanels(CarouselItem top, CarouselItem bottom) => 0f;

        #endregion

        #region Properties and methods concerning implementations

        /// <summary>
        /// A collection of filters which should be run each time a <see cref="FilterAsync"/> is executed.
        /// </summary>
        /// <remarks>
        /// Implementations should add all required filters as part of their initialisation.
        ///
        /// Importantly, each filter is sequentially run in the order provided.
        /// Each filter receives the output of the previous filter.
        ///
        /// A filter may add, mutate or remove items.
        /// </remarks>
        public IEnumerable<ICarouselFilter> Filters { get; init; } = Enumerable.Empty<ICarouselFilter>();

        /// <summary>
        /// All items which are to be considered for display in this carousel.
        /// Mutating this list will automatically queue a <see cref="FilterAsync"/>.
        /// </summary>
        /// <remarks>
        /// Note that an <see cref="ICarouselFilter"/> may add new items which are displayed but not tracked in this list.
        /// </remarks>
        protected readonly BindableList<T> Items = new BindableList<T>();

        /// <summary>
        /// Queue an asynchronous filter operation.
        /// </summary>
        /// <param name="clearExistingPanels">Whether all existing drawable panels should be reset post filter.</param>
        protected virtual Task<IEnumerable<CarouselItem>> FilterAsync(bool clearExistingPanels = false)
        {
            FilterCount++;

            if (clearExistingPanels)
                filterReusesPanels.Invalidate();

            filterAfterItemsChanged.Validate();

            filterTask = performFilter();
            filterTask.FireAndForget();
            return filterTask;
        }

        /// <summary>
        /// Called when <see cref="Items"/> changes in any way.
        /// </summary>
        /// <returns>Whether a re-filter is required.</returns>
        protected virtual bool HandleItemsChanged(NotifyCollectionChangedEventArgs args) => true;

        /// <summary>
        /// Fired after a filter operation completed.
        /// </summary>
        protected virtual void HandleFilterCompleted()
        {
        }

        /// <summary>
        /// Check whether two models are the same for display purposes.
        /// </summary>
        protected virtual bool CheckModelEquality(object? x, object? y) => ReferenceEquals(x, y);

        /// <summary>
        /// Create a drawable for the given carousel item so it can be displayed.
        /// </summary>
        /// <remarks>
        /// For efficiency, it is recommended the drawables are retrieved from a <see cref="DrawablePool{T}"/>.
        /// </remarks>
        /// <param name="item">The item which should be represented by the returned drawable.</param>
        /// <returns>The manifested drawable.</returns>
        protected abstract Drawable GetDrawableForDisplay(CarouselItem item);

        /// <summary>
        /// Given a <see cref="CarouselItem"/>, find a drawable representation if it is currently displayed in the carousel.
        /// </summary>
        /// <remarks>
        /// This will only return a drawable if it is "on-screen".
        /// </remarks>
        /// <param name="item">The item to find a related drawable representation.</param>
        /// <returns>The drawable representation if it exists.</returns>
        protected Drawable? GetMaterialisedDrawableForItem(CarouselItem item)
        {
            Drawable? match = null;
            var panels = Scroll.Panels;
            int count = panels.Count;

            for (int i = 0; i < count; i++)
            {
                var p = panels[i];
                if (((ICarouselPanel)p).Item == item)
                {
                    if (match != null)
                        throw new InvalidOperationException("Sequence contains more than one matching element");

                    match = p;
                }
            }

            return match;
        }

        /// <summary>
        /// When a user is traversing the carousel via group selection keys, assert whether the item provided is a valid target.
        /// </summary>
        /// <param name="item">The candidate item.</param>
        /// <returns>Whether the provided item is a valid group target. If <c>false</c>, more panels will be checked in the user's requested direction until a valid target is found.</returns>
        protected virtual bool CheckValidForGroupSelection(CarouselItem item) => false;

        /// <summary>
        /// When a user is traversing the carousel via set selection keys, assert whether the item provided is a valid target.
        /// </summary>
        /// <param name="item">The candidate item.</param>
        /// <returns>Whether the provided item is a valid set target. If <c>false</c>, more panels will be checked in the user's requested direction until a valid target is found.</returns>
        protected virtual bool CheckValidForSetSelection(CarouselItem item) => true;

        /// <summary>
        /// Keyboard selection usually does not automatically activate an item. There may be exceptions to this rule.
        /// Returning <c>true</c> here will make keyboard traversal act like set traversal for the target item.
        /// </summary>
        protected virtual bool ShouldActivateOnKeyboardSelection(CarouselItem item) => false;

        /// <summary>
        /// Called after an item becomes the <see cref="CurrentSelection"/>.
        /// Should be used to handle any set expansion, item visibility changes, etc.
        /// </summary>
        protected virtual void HandleItemSelected(object? model) { }

        /// <summary>
        /// Called when the <see cref="CurrentSelection"/> changes to a new selection.
        /// Should be used to handle any set expansion, item visibility changes, etc.
        /// </summary>
        protected virtual void HandleItemDeselected(object? model) { }

        /// <summary>
        /// Called when an item is activated via user input (keyboard traversal or a mouse click).
        /// </summary>
        /// <remarks>
        /// An activated item should decide to perform an action, such as:
        /// - Change its expanded state (and show / hide children items).
        /// - Set the item to the <see cref="CurrentSelection"/>.
        /// - Start gameplay on a beatmap difficulty if already selected.
        /// </remarks>
        /// <param name="item">The carousel item which was activated.</param>
        protected virtual void HandleItemActivated(CarouselItem item) { }

        #endregion

        #region Initialisation

        protected readonly ScrollContainer Scroll;

        protected Carousel()
        {
            InternalChild = Scroll = new ScrollContainer
            {
                Masking = false,
                RelativeSizeAxes = Axes.Both,
                OnPageUp = () => Scheduler.AddOnce(traverseFromKey, new TraversalOperation(TraversalType.Page, -1)),
                OnPageDown = () => Scheduler.AddOnce(traverseFromKey, new TraversalOperation(TraversalType.Page, 1)),
                OnListStart = () => Scheduler.AddOnce(traverseFromKey, new TraversalOperation(TraversalType.Edge, -1)),
                OnListEnd = () => Scheduler.AddOnce(traverseFromKey, new TraversalOperation(TraversalType.Edge, 1)),
            };

            Items.BindCollectionChanged((_, args) =>
            {
                syncBaselineItems(args);

                if (HandleItemsChanged(args))
                    filterAfterItemsChanged.Invalidate();
            });
        }

        private readonly List<CarouselItem> baselineItems = new List<CarouselItem>();

        private void syncBaselineItems(NotifyCollectionChangedEventArgs args)
        {
            switch (args.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    if (args.NewItems != null)
                    {
                        baselineItems.EnsureCapacity(baselineItems.Count + args.NewItems.Count);
                        bool appendAtEnd = args.NewStartingIndex == baselineItems.Count;

                        for (int i = 0; i < args.NewItems.Count; i++)
                        {
                            var model = args.NewItems[i];

                            if (model == null)
                                continue;

                            var item = new CarouselItem(model);

                            if (appendAtEnd)
                                baselineItems.Add(item);
                            else
                                baselineItems.Insert(args.NewStartingIndex + i, item);
                        }
                    }
                    break;

                case NotifyCollectionChangedAction.Remove:
                    if (args.OldItems != null)
                    {
                        for (int i = 0; i < args.OldItems.Count; i++)
                        {
                            if (args.OldStartingIndex >= 0 && args.OldStartingIndex < baselineItems.Count)
                                baselineItems.RemoveAt(args.OldStartingIndex);
                        }
                    }
                    break;

                case NotifyCollectionChangedAction.Replace:
                    if (args.NewItems != null)
                    {
                        for (int i = 0; i < args.NewItems.Count; i++)
                        {
                            var model = args.NewItems[i];
                            if (model != null)
                            {
                                int idx = args.NewStartingIndex + i;
                                if (idx >= 0 && idx < baselineItems.Count)
                                    baselineItems[idx] = new CarouselItem(model);
                            }
                        }
                    }
                    break;

                case NotifyCollectionChangedAction.Move:
                    if (args.OldStartingIndex >= 0 && args.NewStartingIndex >= 0 && args.OldStartingIndex < baselineItems.Count)
                    {
                        var item = baselineItems[args.OldStartingIndex];
                        baselineItems.RemoveAt(args.OldStartingIndex);
                        baselineItems.Insert(args.NewStartingIndex, item);
                    }
                    break;

                case NotifyCollectionChangedAction.Reset:
                default:
                    baselineItems.Clear();
                    baselineItems.Capacity = Math.Max(baselineItems.Capacity, Items.Count);
                    for (int i = 0; i < Items.Count; i++)
                        baselineItems.Add(new CarouselItem(Items[i]));
                    break;
            }
        }

        [BackgroundDependencyLoader]
        private void load(AudioManager audio)
        {
            loadSamples(audio);
        }

        #endregion

        #region Filtering and display preparation

        /// <summary>
        /// Retrieve a list of all <see cref="CarouselItem"/>s currently displayed.
        /// </summary>
        public IList<CarouselItem>? GetCarouselItems() => carouselItems;

        private List<CarouselItem>? carouselItems;

        private Task<IEnumerable<CarouselItem>> filterTask = Task.FromResult(Enumerable.Empty<CarouselItem>());
        private CancellationTokenSource cancellationSource = new CancellationTokenSource();

        /// <summary>
        /// For background re-filters, ensure we wait for the previous filter operation to complete before starting another.
        /// This avoids the carousel never updating its display in high churn scenarios.
        /// </summary>
        private readonly Cached filterAfterItemsChanged = new Cached();

        private readonly List<CarouselItem>[] filterInputBuffers = [new List<CarouselItem>(), new List<CarouselItem>()];
        private readonly int[] filterInputBufferInUse = new int[2];
        private int nextFilterInputBufferIndex;

        private async Task<IEnumerable<CarouselItem>> performFilter()
        {
            long startTimestamp = Stopwatch.GetTimestamp();
            var cts = new CancellationTokenSource();
            var cancellationToken = cts.Token;
            int opId = cts.GetHashCode();

            var previousCancellationSource = Interlocked.Exchange(ref cancellationSource, cts);
            await previousCancellationSource.CancelAsync().ConfigureAwait(true);

            if (DebounceDelay > 0 && (carouselItems != null || Items.Count == 0))
            {
                log($"Filter operation queued, waiting for {DebounceDelay} ms debounce");
                await Task.Delay(DebounceDelay, cancellationToken).ConfigureAwait(true);
            }

            // Copy must be performed on update thread for now (see ConfigureAwait above).
            // Reuses pre-created baseline CarouselItem models and double-buffered input lists to eliminate allocating tens of thousands of items on every search keystroke.
            Debug.Assert(ThreadSafety.IsUpdateThread);
            if (baselineItems.Count != Items.Count)
            {
                baselineItems.Clear();
                baselineItems.Capacity = Math.Max(baselineItems.Capacity, Items.Count);
                for (int i = 0; i < Items.Count; i++)
                    baselineItems.Add(new CarouselItem(Items[i]));
            }

            List<CarouselItem>? items = null;
            int acquiredBufferIndex = -1;

            for (int attempt = 0; attempt < filterInputBuffers.Length; attempt++)
            {
                int idx = (nextFilterInputBufferIndex + attempt) % filterInputBuffers.Length;
                var candidate = filterInputBuffers[idx];

                // Never overwrite a buffer currently displayed as carouselItems (e.g. when a carousel has no filters or an in-place filter).
                if (ReferenceEquals(candidate, carouselItems))
                    continue;

                if (Interlocked.CompareExchange(ref filterInputBufferInUse[idx], 1, 0) == 0)
                {
                    nextFilterInputBufferIndex = (idx + 1) % filterInputBuffers.Length;
                    acquiredBufferIndex = idx;
                    items = candidate;
                    break;
                }
            }

            if (items == null)
            {
                items = new List<CarouselItem>(baselineItems.Count);
            }
            else
            {
                items.Clear();
                items.EnsureCapacity(baselineItems.Count);
            }

            items.AddRange(CollectionsMarshal.AsSpan(baselineItems));

            try
            {
                await Task.Run(async () =>
                {
                    try
                    {
                        foreach (var filter in Filters)
                        {
                            cancellationToken.ThrowIfCancellationRequested();

                            log($"Performing {filter.GetType().ReadableName()}");
                            items = filter is ISynchronousCarouselFilter syncFilter
                                ? syncFilter.RunSync(items, cancellationToken)
                                : await filter.Run(items, cancellationToken).ConfigureAwait(false);
                        }

                        cancellationToken.ThrowIfCancellationRequested();

                        log("Updating Y positions");
                        updateYPositions(items, visibleHalfHeight);
                    }
                    catch (OperationCanceledException)
                    {
                        log("Cancelled due to newer request arriving");
                    }
                }, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                if (acquiredBufferIndex >= 0)
                    Volatile.Write(ref filterInputBufferInUse[acquiredBufferIndex], 0);
            }

            if (cancellationToken.IsCancellationRequested)
                return Array.Empty<CarouselItem>();

            Schedule(() =>
            {
                log("Items ready for display");
                carouselItems = items;
                displayedRange = null;

                if (!filterReusesPanels.IsValid)
                {
                    foreach (var panel in Scroll.Panels)
                        expirePanel(panel);

                    filterReusesPanels.Validate();
                }

                HandleFilterCompleted();

                refreshAfterSelection();
                if (!Scroll.UserScrolling)
                    ScrollToSelection(immediate: true);

                NewItemsPresented?.Invoke(carouselItems);
            });

            return items;

            void log(string text) => Logger.Log($"Carousel[op {opId}] {(long)Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds} ms: {text}");
        }

        private void updateYPositions(IEnumerable<CarouselItem> carouselItems, float offset)
        {
            CarouselItem? previousVisible = null;

            if (carouselItems is List<CarouselItem> list)
            {
                var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list);
                for (int i = 0; i < span.Length; i++)
                    updateItemYPosition(span[i], ref previousVisible, ref offset);
                return;
            }

            foreach (var item in carouselItems)
                updateItemYPosition(item, ref previousVisible, ref offset);
        }

        private void updateItemYPosition(CarouselItem item, ref CarouselItem? previousVisible, ref float offset)
        {
            float spacing = previousVisible == null || !item.IsVisible ? 0 : GetSpacingBetweenPanels(previousVisible, item);

            offset += spacing;
            item.CarouselYPosition = offset;

            // ensure there are no input gaps where clicking will fall through the carousel.
            // notably, only do this where there's positive spacing between panels (negative spacing means they overlap already and there is no gap to fill).
            if (spacing > 0)
            {
                item.CarouselInputLenienceAbove = spacing / 2;
                previousVisible?.CarouselInputLenienceBelow = item.CarouselInputLenienceAbove;
            }

            if (item.IsVisible)
            {
                offset += item.DrawHeight;
                previousVisible = item;
            }
        }

        #endregion

        #region Input handling

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            switch (e.Key)
            {
                // this is a special hard-coded case; we can't rely on OnPressed as GlobalActionContainer is
                // matching with exact modifier consideration (so Ctrl+Enter would be ignored).
                case Key.Enter:
                case Key.KeypadEnter:
                    return activateSelection();
            }

            return base.OnKeyDown(e);
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            switch (e.Action)
            {
                case GlobalAction.Select:
                    return activateSelection();

                // the selection traversal handlers below are scheduled to avoid an issue
                // wherein if the update frame rate is low, keeping one of the actions below pressed leads to selection moving back to the start / end.
                // the reason why that happens is that the code managing `current(Keyboard)?Selection` can lose track of the index of the selected item
                // if the selection is changed more than once during an update frame,
                // which can happen if repeat inputs are enqueued for processing at a rate faster than the update refresh rate.
                // `refreshAfterSelection()` is the method responsible for updating the index of the selected item here which runs once per frame.
                case GlobalAction.SelectPrevious:
                    Scheduler.AddOnce(traverseFromKey, new TraversalOperation(TraversalType.Keyboard, -1));
                    return true;

                case GlobalAction.SelectNext:
                    Scheduler.AddOnce(traverseFromKey, new TraversalOperation(TraversalType.Keyboard, 1));
                    return true;

                case GlobalAction.ActivatePreviousSet:
                    Scheduler.AddOnce(traverseFromKey, new TraversalOperation(TraversalType.Set, -1));
                    return true;

                case GlobalAction.ActivateNextSet:
                    Scheduler.AddOnce(traverseFromKey, new TraversalOperation(TraversalType.Set, 1));
                    return true;

                case GlobalAction.ExpandPreviousGroup:
                    Scheduler.AddOnce(traverseFromKey, new TraversalOperation(TraversalType.Group, -1));
                    return true;

                case GlobalAction.ExpandNextGroup:
                    Scheduler.AddOnce(traverseFromKey, new TraversalOperation(TraversalType.Group, 1));
                    return true;

                case GlobalAction.ToggleCurrentGroup:
                    if (carouselItems == null || carouselItems.Count == 0)
                        return true;

                    if (currentKeyboardSelection.CarouselItem == null || currentKeyboardSelection.Index == null)
                        return true;

                    IsKeyboardTraversal = true;
                    try
                    {
                        if (CheckValidForGroupSelection(currentKeyboardSelection.CarouselItem))
                        {
                            // If keyboard selection is a group, toggle group and then change keyboard selection to actual selection.
                            Activate(currentKeyboardSelection.CarouselItem);
                        }
                        else
                        {
                            // If current keyboard selection is not a group, toggle the closest group and move keyboard selection to that group.
                            for (int i = currentKeyboardSelection.Index.Value; i >= 0; i--)
                            {
                                var newItem = carouselItems[i];

                                if (CheckValidForGroupSelection(newItem))
                                {
                                    Activate(newItem);
                                    return true;
                                }
                            }
                        }
                    }
                    finally
                    {
                        IsKeyboardTraversal = false;
                    }

                    return true;
            }

            return false;
        }

        private void traverseFromKey(TraversalOperation traversal)
        {
            if (traversal.Type == TraversalType.Page || traversal.Type == TraversalType.Edge)
                lastLargeJumpTime = Time.Current;

            IsKeyboardTraversal = true;
            try
            {
                switch (traversal.Type)
                {
                    case TraversalType.Keyboard:
                        traverseKeyboardSelection(traversal.Direction);
                        break;

                    case TraversalType.Page:
                        traverseKeyboardPage(traversal.Direction);
                        break;

                    case TraversalType.Edge:
                        traverseKeyboardEdge(traversal.Direction);
                        break;

                    case TraversalType.Set:
                        traverseSetSelection(traversal.Direction);
                        break;

                    case TraversalType.Group:
                        traverseGroupSelection(traversal.Direction);
                        break;

                    default:
                        throw new ArgumentOutOfRangeException();
                }
            }
            finally
            {
                IsKeyboardTraversal = false;
            }
        }

        private enum TraversalType
        {
            Keyboard,
            Set,
            Page,
            Edge,
            Group
        }

        private readonly record struct TraversalOperation(TraversalType Type, int Direction);

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        private bool activateSelection()
        {
            if (currentKeyboardSelection.CarouselItem != null)
            {
                Activate(currentKeyboardSelection.CarouselItem);
                return true;
            }

            return false;
        }

        private void traverseKeyboardSelection(int direction)
        {
            if (carouselItems == null || carouselItems.Count == 0) return;

            int originalIndex;

            if (currentKeyboardSelection.Index != null)
                originalIndex = currentKeyboardSelection.Index.Value;
            else if (direction > 0)
                originalIndex = carouselItems.Count - 1;
            else
                originalIndex = 0;

            int newIndex = originalIndex;

            // Iterate over every item back to the current selection, finding the first valid item.
            // The fail condition is when we reach the selection after a cyclic loop over every item.
            do
            {
                newIndex = (newIndex + direction + carouselItems.Count) % carouselItems.Count;
                var newItem = carouselItems[newIndex];

                if (newItem.IsVisible)
                {
                    if (!CheckModelEquality(currentSelection.Model, newItem.Model) && ShouldActivateOnKeyboardSelection(newItem))
                        Activate(newItem);
                    else
                    {
                        playTraversalSound();
                        setKeyboardSelection(newItem.Model);
                    }

                    return;
                }
            } while (newIndex != originalIndex);
        }

        /// <summary>
        /// Performs a page-wise keyboard traversal in the carousel, moving the selection by approximately one "page" of items.
        /// </summary>
        /// <param name="direction">Positive for downwards, negative for upwards.</param>
        private void traverseKeyboardPage(int direction)
        {
            if (carouselItems == null || carouselItems.Count == 0)
                return;

            int startIndex = currentKeyboardSelection.Index ?? (direction > 0 ? carouselItems.Count - 1 : 0);

            // Compute the number of visible panels to treat as one page.
            // Reduced by 50% to account for the search bar covering the top items.
            int visiblePanelsCount = Math.Max(1, Scroll.Panels.Count / 2);
            int visibleCount = 0;
            int i = startIndex;

            while (i >= 0 && i < carouselItems.Count)
            {
                i += direction;

                if (i < 0 || i >= carouselItems.Count)
                    break;

                var item = carouselItems[i];

                if (!item.IsVisible)
                    continue;

                visibleCount++;

                if (visibleCount >= visiblePanelsCount)
                {
                    setKeyboardSelection(item.Model);
                    ScrollToSelection();
                    playTraversalSound();
                    return;
                }
            }

            // If we are at the beginning or end and there are not enough items left to scroll through a complete page, then we go to the last or first item.
            var fallback = direction > 0 ? getLastVisibleItem() : getFirstVisibleItem();

            if (fallback != null && !CheckModelEquality(fallback.Model, currentKeyboardSelection.Model))
            {
                setKeyboardSelection(fallback.Model);
                ScrollToSelection();
                playTraversalSound();
            }
        }

        /// <summary>
        /// Select the first or last item in the carousel.
        /// </summary>
        /// <param name="direction">Positive for last item, negative for first item.</param>
        private void traverseKeyboardEdge(int direction)
        {
            if (carouselItems == null || carouselItems.Count == 0)
                return;

            var item = direction > 0 ? getLastVisibleItem() : getFirstVisibleItem();

            if (item != null && !CheckModelEquality(item.Model, currentKeyboardSelection.Model))
            {
                setKeyboardSelection(item.Model);
                ScrollToSelection();
                playTraversalSound();
            }
        }

        private CarouselItem? getFirstVisibleItem()
        {
            if (carouselItems == null) return null;

            for (int i = 0; i < carouselItems.Count; i++)
            {
                var item = carouselItems[i];
                if (item.IsVisible)
                    return item;
            }

            return null;
        }

        private CarouselItem? getLastVisibleItem()
        {
            if (carouselItems == null) return null;

            for (int i = carouselItems.Count - 1; i >= 0; i--)
            {
                var item = carouselItems[i];
                if (item.IsVisible)
                    return item;
            }

            return null;
        }

        /// <summary>
        /// Select the next valid group selection relative to a current selection.
        /// This is generally for keyboard based traversal.
        /// </summary>
        /// <param name="direction">Positive for downwards, negative for upwards.</param>
        /// <returns>Whether selection was possible.</returns>
        private void traverseGroupSelection(int direction) => traverseSelection(direction, CheckValidForGroupSelection);

        /// <summary>
        /// Select the next valid set selection relative to a current selection.
        /// This is generally for keyboard based traversal.
        /// </summary>
        /// <param name="direction">Positive for downwards, negative for upwards.</param>
        /// <returns>Whether selection was possible.</returns>
        private void traverseSetSelection(int direction)
        {
            // If the user has a different keyboard selection and requests
            // set selection, first transfer the keyboard selection to actual selection.
            //
            // It is assumed that selecting a set will immediately change selection to one of its children.
            if (currentKeyboardSelection.CarouselItem != null && currentSelection.CarouselItem != currentKeyboardSelection.CarouselItem)
            {
                Activate(currentKeyboardSelection.CarouselItem);
                return;
            }

            traverseSelection(direction, CheckValidForSetSelection);
        }

        private void traverseSelection(int direction, Func<CarouselItem, bool> predicate)
        {
            if (carouselItems == null || carouselItems.Count == 0) return;

            int originalIndex;
            int newIndex;

            if (currentKeyboardSelection.Index == null)
            {
                // If there's no current selection, start from either end of the full list.
                newIndex = originalIndex = direction > 0 ? carouselItems.Count - 1 : 0;
            }
            else
            {
                newIndex = originalIndex = currentKeyboardSelection.Index.Value;

                // As a second special case, if we're set selecting backwards and the current selection isn't a set,
                // make sure to go back to the set header this item belongs to, so that the block below doesn't find it and stop too early.
                if (direction < 0)
                {
                    while (newIndex > 0 && !predicate(carouselItems[newIndex]))
                        newIndex--;
                }
            }

            // Iterate over every item back to the current selection, finding the first valid item.
            // The fail condition is when we reach the selection after a cyclic loop over every item.
            do
            {
                newIndex = (newIndex + direction + carouselItems.Count) % carouselItems.Count;

                if (newIndex == originalIndex)
                    break;

                var newItem = carouselItems[newIndex];

                if (!newItem.IsExpanded && predicate(newItem))
                {
                    Activate(newItem);
                    return;
                }
            } while (true);
        }

        #endregion

        #region Scrolling

        /// <summary>
        /// Scrolling to selection relies on <see cref="currentKeyboardSelection"/> being fully populated.
        /// This flag ensures it runs after <see cref="refreshAfterSelection"/> validates this.
        /// </summary>
        private PendingScrollOperation scrollToSelection = PendingScrollOperation.None;

        private enum PendingScrollOperation
        {
            None,
            Standard,
            Immediate,
        }

        #endregion

        #region Audio

        private Sample? sampleKeyboardTraversal;

        private double audioFeedbackLastPlaybackTime;

        private void loadSamples(AudioManager audio)
        {
            sampleKeyboardTraversal = audio.Samples.Get(@"SongSelect/select-difficulty");
        }

        private void playTraversalSound()
        {
            if (Time.Current - audioFeedbackLastPlaybackTime >= OsuGameBase.SAMPLE_DEBOUNCE_TIME)
            {
                sampleKeyboardTraversal?.Play();
                audioFeedbackLastPlaybackTime = Time.Current;
            }
        }

        #endregion

        #region Selection handling

        /// <summary>
        /// The currently selected <see cref="CarouselItem"/>, if any is selected.
        /// </summary>
        protected CarouselItem? CurrentSelectionItem => currentSelection.CarouselItem;

        /// <summary>
        /// The index in <see cref="GetCarouselItems"/> of the current selection, if available.
        /// </summary>
        protected int? CurrentSelectionIndex => currentSelection.Index;

        /// <summary>
        /// Becomes invalid when the current selection has changed and needs to be updated visually.
        /// </summary>
        private readonly Cached selectionValid = new Cached();

        private Selection currentKeyboardSelection = new Selection();
        private Selection currentSelection = new Selection();

        private void setKeyboardSelection(object? model)
        {
            currentKeyboardSelection = new Selection(model);
            selectionValid.Invalidate();
        }

        /// <summary>
        /// Call after a selection of items change to re-attach <see cref="CarouselItem"/>s to current <see cref="Selection"/>s.
        /// </summary>
        private void refreshAfterSelection()
        {
            float yPos = visibleHalfHeight;

            // Invalidate display range as panel positions and visible status may have changed.
            // Position transfer won't happen unless we invalidate this.
            displayedRange = null;

            Selection prevKeyboard = currentKeyboardSelection;

            // Importantly, we also reset the `Selection` to the most basic state.
            // Removing the index and carousel item here is important to ensure we are aware of if a selection has been filtered away.
            // If it hasn't been filtered, the full details will be re-populated just below in the loop.
            currentKeyboardSelection = new Selection(currentKeyboardSelection.Model);
            currentSelection = new Selection(currentSelection.Model);

            if (carouselItems == null)
                return;

            CarouselItem? lastVisible = null;
            int count = carouselItems.Count;

            // We are performing two important operations here:
            // - Update all Y positions. After a selection occurs, panels may have changed visibility state and therefore Y positions.
            // - Link selected models to CarouselItems. If a selection changed, this is where we find the relevant CarouselItems for further use.
            FindCarouselItemsForSelection(ref currentKeyboardSelection, ref currentSelection, carouselItems);

            if (carouselItems is List<CarouselItem> itemList)
            {
                var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(itemList);
                for (int i = 0; i < span.Length; i++)
                    updateItemYPosition(span[i], ref lastVisible, ref yPos);
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    var item = carouselItems[i];
                    updateItemYPosition(item, ref lastVisible, ref yPos);
                }
            }

            if (currentKeyboardSelection.CarouselItem is CarouselItem currentKeyboardSelectionItem)
                currentKeyboardSelection = currentKeyboardSelection with { YPosition = currentKeyboardSelectionItem.CarouselYPosition + currentKeyboardSelectionItem.DrawHeight / 2 };

            if (currentSelection.CarouselItem is CarouselItem currentSelectionItem)
                currentSelection = currentSelection with { YPosition = currentSelectionItem.CarouselYPosition + currentSelectionItem.DrawHeight / 2 };

            // Update the total height of all items (to make the scroll container scrollable through the full height even though
            // most items are not displayed / loaded).
            Scroll.SetLayoutHeight(yPos + visibleHalfHeight);

            // If a keyboard selection is currently made, we want to keep the view stable around the selection.
            // That means that we should offset the immediate scroll position by any change in Y position for the selection.
            if (prevKeyboard.YPosition != null && currentKeyboardSelection.YPosition != null && currentKeyboardSelection.YPosition != prevKeyboard.YPosition)
                Scroll.OffsetScrollPosition((float)(currentKeyboardSelection.YPosition!.Value - prevKeyboard.YPosition.Value));
        }

        protected virtual void FindCarouselItemsForSelection(ref Selection keyboardSelection, ref Selection selection, IList<CarouselItem> items)
        {
            bool sameModel = keyboardSelection.Model != null && CheckModelEquality(keyboardSelection.Model, selection.Model!);

            if (items is List<CarouselItem> list)
            {
                var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list);
                for (int i = 0; i < span.Length; i++)
                {
                    var item = span[i];

                    if (sameModel)
                    {
                        if (CheckModelEquality(item.Model, keyboardSelection.Model!))
                        {
                            keyboardSelection = new Selection(keyboardSelection.Model, item, null, i);
                            selection = new Selection(selection.Model, item, null, i);
                        }
                    }
                    else
                    {
                        if (CheckModelEquality(item.Model, keyboardSelection.Model!))
                            keyboardSelection = new Selection(keyboardSelection.Model, item, null, i);

                        if (CheckModelEquality(item.Model, selection.Model!))
                            selection = new Selection(selection.Model, item, null, i);
                    }
                }
            }
            else
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];

                    if (sameModel)
                    {
                        if (CheckModelEquality(item.Model, keyboardSelection.Model!))
                        {
                            keyboardSelection = new Selection(keyboardSelection.Model, item, null, i);
                            selection = new Selection(selection.Model, item, null, i);
                        }
                    }
                    else
                    {
                        if (CheckModelEquality(item.Model, keyboardSelection.Model!))
                            keyboardSelection = new Selection(keyboardSelection.Model, item, null, i);

                        if (CheckModelEquality(item.Model, selection.Model!))
                            selection = new Selection(selection.Model, item, null, i);
                    }
                }
            }
        }

        #endregion

        #region Display handling

        private DisplayRange? displayedRange;

        private readonly List<CarouselItem> toDisplayBuffer = new List<CarouselItem>();
        private readonly HashSet<CarouselItem> newlyAddedItemsBuffer = new HashSet<CarouselItem>();
        private readonly List<ICarouselPanel> orderedPanelsBuffer = new List<ICarouselPanel>();

        private readonly CarouselItem carouselBoundsItem = new CarouselItem(new object());

        /// <summary>
        /// The position of the lower visible bound with respect to the current scroll position.
        /// </summary>
        private float visibleBottomBound;

        /// <summary>
        /// The position of the upper visible bound with respect to the current scroll position.
        /// </summary>
        private float visibleUpperBound;

        /// <summary>
        /// Half the height of the visible content.
        /// </summary>
        private float visibleHalfHeight;

        /// <summary>
        /// Whether existing panels can be re-used in the next filter.
        /// </summary>
        private readonly Cached filterReusesPanels = new Cached();

        protected override void Update()
        {
            base.Update();

            if (carouselItems == null)
                return;

            visibleBottomBound = (float)(Scroll.Current + DrawHeight + BleedBottom);
            visibleUpperBound = (float)(Scroll.Current - BleedTop);
            visibleHalfHeight = (DrawHeight + BleedBottom + BleedTop) / 2;

            double scrollDelta = Math.Abs(Scroll.Current - lastScrollCurrent);
            double instantVelocity = Time.Elapsed > 0 ? (scrollDelta / Time.Elapsed) * 1000 : 0;
            lastScrollCurrent = Scroll.Current;

            // Smooth velocity so single-frame timing jitter doesn't flicker fast-scroll state.
            smoothedScrollVelocity = Time.Elapsed > 0
                ? Interpolation.DampContinuously(smoothedScrollVelocity, instantVelocity, 35, Time.Elapsed)
                : instantVelocity;

            // Only engage fast-scroll suppression during genuinely rapid motion (absolute scroll, >~20 panels/s, or large jumps).
            // Normal wheel notches and short ScrollToSelection() animations stay smooth without cancelling panel loads.
            bool currentlyFast = AbsoluteScrolling
                                 || smoothedScrollVelocity > 1600
                                 || Math.Abs(Scroll.Current - Scroll.Target) > 650;
            if (currentlyFast)
                lastFastScrollTime = Time.Current;

            IsScrollingFast = currentlyFast || (Time.Current - lastFastScrollTime < 40);

            if (!selectionValid.IsValid)
            {
                refreshAfterSelection();

                // Always scroll to selection in this case (regardless of `UserScrolling` state), centering the selection.
                ScrollToSelection();

                selectionValid.Validate();
            }

            var range = getDisplayRange();

            if (range != displayedRange)
            {
                displayedRange = range;
                updateDisplayedRange(range);
            }

            var currentSelectionItem = currentSelection.CarouselItem;
            var currentKeyboardSelectionItem = currentKeyboardSelection.CarouselItem;
            double selectedYPos = currentSelectionItem?.CarouselYPosition ?? 0;
            float drawHeight = DrawHeight;
            float invDrawHeight = drawHeight > 0 ? 1f / drawHeight : 0f;
            double elapsed = Time.Elapsed;

            var panels = Scroll.Panels;
            int panelCount = panels.Count;

            for (int i = 0; i < panelCount; i++)
            {
                var panel = panels[i];
                var c = (ICarouselPanel)panel;

                // panel in the process of expiring, ignore it.
                if (c.Item == null)
                    continue;

                float normalisedDepth = (float)(Math.Abs(selectedYPos - c.Item.CarouselYPosition) * invDrawHeight);
                float targetDepth = c.Item.DepthLayer + normalisedDepth;
                if (panel.Depth != targetDepth)
                    Scroll.Panels.ChangeChildDepth(panel, targetDepth);

                if (c.DrawYPosition != c.Item.CarouselYPosition)
                {
                    if (Math.Abs(c.DrawYPosition - c.Item.CarouselYPosition) < 0.001)
                        c.DrawYPosition = c.Item.CarouselYPosition;
                    else
                        c.DrawYPosition = Interpolation.DampContinuously(c.DrawYPosition, c.Item.CarouselYPosition, 50, elapsed);
                }

                float targetX = GetPanelXOffset(panel);
                if (panel.X != targetX)
                    panel.X = targetX;

                bool isSelected = c.Item == currentSelectionItem;
                if (c.Selected.Value != isSelected)
                    c.Selected.Value = isSelected;

                bool isKeyboardSelected = c.Item == currentKeyboardSelectionItem;
                if (c.KeyboardSelected.Value != isKeyboardSelected)
                    c.KeyboardSelected.Value = isKeyboardSelected;

                bool isExpanded = c.Item.IsExpanded;
                if (c.Expanded.Value != isExpanded)
                    c.Expanded.Value = isExpanded;
            }

            if (!filterAfterItemsChanged.IsValid && !IsFiltering)
                FilterAsync();
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();

            if (scrollToSelection != PendingScrollOperation.None)
            {
                if (GetScrollTarget() is double scrollTarget)
                {
                    double targetPos = scrollTarget - visibleHalfHeight + BleedTop;

                    if (IsRandomNavigation)
                    {
                        IsRandomNavigation = false;

                        double distance = targetPos - Scroll.Current;
                        const double max_spin_distance = 15 * CarouselItem.DEFAULT_HEIGHT * 1.6f;

                        if (Math.Abs(distance) > max_spin_distance)
                        {
                            double startPos = Math.Clamp(targetPos - Math.Sign(distance) * max_spin_distance, 0, Scroll.ScrollableExtent);
                            Scroll.ScrollTo(startPos, animated: false);
                        }
                    }

                    Scroll.ScrollTo(targetPos, animated: scrollToSelection == PendingScrollOperation.Standard);
                }

                scrollToSelection = PendingScrollOperation.None;
            }
        }

        /// <summary>
        /// Returns the Y position to scroll to in order to show the most relevant carousel item(s).
        /// </summary>
        protected virtual double? GetScrollTarget() => currentKeyboardSelection.YPosition;

        protected virtual float GetPanelXOffset(Drawable panel)
        {
            float panelCentreY = panel.Y + panel.DrawHeight * 0.5f;
            float invHalfHeight = visibleHalfHeight > 0 ? 1f / visibleHalfHeight : 0f;
            float dist = Math.Abs(1f - (panelCentreY + BleedTop) * invHalfHeight);

            return offsetX(dist, visibleHalfHeight);
        }

        /// <summary>
        /// Computes the x-offset of currently visible items. Makes the carousel appear round.
        /// </summary>
        /// <param name="dist">
        /// Vertical distance from the center of the carousel container
        /// ranging from -1 to 1.
        /// </param>
        /// <param name="halfHeight">Half the height of the carousel container.</param>
        private static float offsetX(float dist, float halfHeight)
        {
            // The radius of the circle the carousel moves on.
            const float circle_radius = 3;
            float discriminant = MathF.Max(0, circle_radius * circle_radius - dist * dist);
            return (circle_radius - MathF.Sqrt(discriminant)) * halfHeight;
        }

        private DisplayRange getDisplayRange()
        {
            Debug.Assert(carouselItems != null);

            if (carouselItems.Count == 0)
                return DisplayRange.EMPTY;

            // Find index range of all items that should be on-screen
            carouselBoundsItem.CarouselYPosition = visibleUpperBound - DistanceOffscreenToPreload;
            int firstIndex = carouselItems.BinarySearch(carouselBoundsItem);
            if (firstIndex < 0) firstIndex = ~firstIndex;

            carouselBoundsItem.CarouselYPosition = visibleBottomBound + DistanceOffscreenToPreload;
            int lastIndex = carouselItems.BinarySearch(carouselBoundsItem);
            if (lastIndex < 0) lastIndex = ~lastIndex;

            firstIndex = Math.Max(0, firstIndex - 1);
            lastIndex = Math.Max(0, lastIndex - 1);

            return new DisplayRange(firstIndex, lastIndex);
        }

        private void updateDisplayedRange(DisplayRange range)
        {
            Debug.Assert(carouselItems != null);

            toDisplayBuffer.Clear();

            if (range != DisplayRange.EMPTY)
            {
                int count = range.Last - range.First + 1;
                var itemsSpan = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(carouselItems);
                for (int i = 0; i < count; i++)
                {
                    var item = itemsSpan[range.First + i];
                    if (item.IsVisible)
                        toDisplayBuffer.Add(item);
                }
            }

            // Iterate over all panels which are already displayed and figure which need to be displayed / removed.
            var panels = Scroll.Panels;
            int panelCount = panels.Count;

            for (int panelIndex = 0; panelIndex < panelCount; panelIndex++)
            {
                var panel = panels[panelIndex];
                var carouselPanel = (ICarouselPanel)panel;

                if (carouselPanel.Item == null)
                {
                    // Item is null when a panel is already fading away from existence; should be ignored for tracking purposes.
                    continue;
                }

                int existingIndex = -1;
                object? panelModel = carouselPanel.Item.Model;
                var displaySpan = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(toDisplayBuffer);
                for (int i = 0; i < displaySpan.Length; i++)
                {
                    object? candidateModel = displaySpan[i].Model;
                    if (ReferenceEquals(candidateModel, panelModel) || CheckModelEquality(candidateModel, panelModel))
                    {
                        existingIndex = i;
                        break;
                    }
                }

                if (existingIndex >= 0)
                {
                    carouselPanel.Item = toDisplayBuffer[existingIndex];
                    int lastIdx = toDisplayBuffer.Count - 1;
                    if (existingIndex != lastIdx)
                        toDisplayBuffer[existingIndex] = toDisplayBuffer[lastIdx];
                    toDisplayBuffer.RemoveAt(lastIdx);
                    continue;
                }

                // If the new display range doesn't contain the panel, it's no longer required for display.
                expirePanel(panel);
            }

            // Add any new items which need to be displayed and haven't yet.
            newlyAddedItemsBuffer.Clear();
            for (int i = 0; i < toDisplayBuffer.Count; i++)
            {
                var item = toDisplayBuffer[i];
                var drawable = GetDrawableForDisplay(item);

                if (drawable is not ICarouselPanel carouselPanel)
                    throw new InvalidOperationException($"Carousel panel drawables must implement {typeof(ICarouselPanel)}");

                carouselPanel.Item = item;
                carouselPanel.DrawYPosition = item.CarouselYPosition;
                newlyAddedItemsBuffer.Add(item);

                Scroll.Add(drawable);
            }

            if (newlyAddedItemsBuffer.Count > 0)
            {
                // To make transitions of items appearing in the flow look good, do a pass and make sure newly added items spawn from
                // just beneath the *current interpolated position* of the previous panel.
                orderedPanelsBuffer.Clear();
                double scrollTop = Scroll.Current - Scroll.ScrollContentOffset;
                double scrollBottom = scrollTop + Scroll.DrawHeight;

                for (int i = 0; i < panels.Count; i++)
                {
                    if (panels[i] is ICarouselPanel cp && cp.Item != null)
                    {
                        double panelTop = cp.DrawYPosition;
                        double panelBottom = panelTop + cp.Item.DrawHeight;

                        if (panelBottom >= scrollTop && panelTop <= scrollBottom)
                            orderedPanelsBuffer.Add(cp);
                    }
                }

                if (orderedPanelsBuffer.Count > 0)
                {
                    CollectionsMarshal.AsSpan(orderedPanelsBuffer).Sort(default(CarouselPanelYPositionComparer));

                    for (int i = 0; i < orderedPanelsBuffer.Count; i++)
                    {
                        var panel = orderedPanelsBuffer[i];

                        if (newlyAddedItemsBuffer.Contains(panel.Item!))
                        {
                            // Don't apply to the last because animating the tail of the list looks bad.
                            // It's usually off-screen anyway.
                            if (i > 0 && i < orderedPanelsBuffer.Count - 1)
                                panel.DrawYPosition = orderedPanelsBuffer[i - 1].DrawYPosition;
                        }
                    }
                }
            }
        }

        private void expirePanel(Drawable panel)
        {
            var carouselPanel = (ICarouselPanel)panel;

            // expired panels should have a depth behind all other panels to make the transition not look weird.
            Scroll.Panels.ChangeChildDepth(panel, panel.Depth + 1024);

            panel.FadeOut(150, Easing.OutQuint);
            panel.MoveToX(panel.X + 100, 200, Easing.Out);

            panel.Expire();

            carouselPanel.Item = null;
            carouselPanel.Selected.Value = false;
            carouselPanel.KeyboardSelected.Value = false;
            carouselPanel.Expanded.Value = false;
        }

        protected override bool OnInvalidate(Invalidation invalidation, InvalidationSource source)
        {
            // handles the vertical size of the carousel changing (ie. on window resize when aspect ratio has changed).
            if (invalidation.HasFlag(Invalidation.DrawSize))
                selectionValid.Invalidate();

            return base.OnInvalidate(invalidation, source);
        }

        #endregion

        #region Internal helper classes

        /// <summary>
        /// Bookkeeping for a current selection.
        /// </summary>
        /// <param name="Model">The selected model. If <c>null</c>, there's no selection.</param>
        /// <param name="CarouselItem">A related carousel item representation for the model. May be null if selection is not present as an item, or if <see cref="Carousel{T}.refreshAfterSelection"/> has not been run yet.</param>
        /// <param name="YPosition">The Y position of the selection as of the last run of <see cref="Carousel{T}.refreshAfterSelection"/>. May be null if selection is not present as an item, or if <see cref="Carousel{T}.refreshAfterSelection"/> has not been run yet.</param>
        /// <param name="Index">The index of the selection as of the last run of <see cref="Carousel{T}.refreshAfterSelection"/>. May be null if selection is not present as an item, or if <see cref="Carousel{T}.refreshAfterSelection"/> has not been run yet.</param>
        protected readonly record struct Selection(object? Model = null, CarouselItem? CarouselItem = null, double? YPosition = null, int? Index = null);

        private readonly record struct DisplayRange(int First, int Last)
        {
            public static readonly DisplayRange EMPTY = new DisplayRange(-1, -1);
        }

        private readonly struct CarouselPanelYPositionComparer : IComparer<ICarouselPanel>
        {
            public int Compare(ICarouselPanel? a, ICarouselPanel? b) => a!.Item!.CarouselYPosition.CompareTo(b!.Item!.CarouselYPosition);
        }

        #endregion
    }
}
