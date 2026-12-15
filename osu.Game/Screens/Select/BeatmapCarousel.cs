// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Pooling;
using osu.Framework.Localisation;
using osu.Framework.Threading;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.UserInterface;
using osu.Game.Online.API;
using osu.Game.Rulesets;
using osu.Game.Scoring;
using osu.Game.Screens.Select.Filter;
using Realms;

namespace osu.Game.Screens.Select
{
    [Cached]
    public partial class BeatmapCarousel : Carousel<BeatmapInfo>
    {
        public Action<BeatmapInfo>? RequestPresentBeatmap { private get; init; }

        /// <summary>
        /// From the provided beatmaps, select the most appropriate one for the user's skill.
        /// The second parameter indicates whether the selection should be applied immediately without debounce.
        /// </summary>
        public required Action<IEnumerable<GroupedBeatmap>, bool> RequestRecommendedSelection { private get; init; }

        /// <summary>
        /// Selection requested for the provided beatmap.
        /// The second parameter indicates whether the selection should be applied immediately without debounce.
        /// </summary>
        public required Action<GroupedBeatmap, bool> RequestSelection { private get; init; }

        private void requestSelection(GroupedBeatmap beatmap, bool instant = false) => RequestSelection?.Invoke(beatmap, instant);
        private void requestRecommendedSelection(IEnumerable<GroupedBeatmap> beatmaps, bool instant = false) => RequestRecommendedSelection?.Invoke(beatmaps, instant);

        public const float SPACING = 3f;

        private IBindableList<BeatmapSetInfo> detachedBeatmaps = null!;

        private readonly LoadingLayer loading;

        private readonly BeatmapCarouselFilterGrouping grouping;

        /// <summary>
        /// Total number of beatmap difficulties displayed with the filter.
        /// </summary>
        public int MatchedBeatmapsCount => Filters.Last().BeatmapItemsCount;

        protected override float GetSpacingBetweenPanels(CarouselItem top, CarouselItem bottom)
        {
            object? topModel = top.Model;
            object? bottomModel = bottom.Model;

            bool topIsGroup = topModel is GroupDefinition;
            bool bottomIsGroup = bottomModel is GroupDefinition;

            // Group panels do not overlap with any other panel but should overlap with themselves.
            if (topIsGroup ^ bottomIsGroup)
                return SPACING * 2;

            if (topIsGroup)
                return -SPACING;

            if (grouping.BeatmapSetsGroupedTogether)
            {
                // Give some space around the expanded beatmap set, at the top..
                if (bottom.IsExpanded && bottomModel is GroupedBeatmapSet)
                    return SPACING * 2;

                bool topIsBeatmap = topModel is GroupedBeatmap;

                // ..and the bottom.
                if (topIsBeatmap && bottomModel is GroupedBeatmapSet)
                    return SPACING * 2;

                // Beatmap difficulty panels do not overlap with themselves or any other panel.
                if (topIsBeatmap || bottomModel is GroupedBeatmap)
                    return SPACING;
            }
            else
            {
                if (CurrentSelection != null && (top == CurrentSelectionItem || bottom == CurrentSelectionItem))
                    return SPACING * 2;
            }

            return -SPACING;
        }

        public BeatmapCarousel()
        {
            DebounceDelay = 40;
            DistanceOffscreenToPreload = 240;

            // Account for the osu! logo being in the way.
            Scroll.ScrollbarPaddingBottom = 70;

            Filters = new ICarouselFilter[]
            {
                new BeatmapCarouselFilterMatching(() => Criteria!),
                new BeatmapCarouselFilterSorting(() => Criteria!),
                grouping = new BeatmapCarouselFilterGrouping
                {
                    GetCriteria = () => Criteria!,
                    GetCollections = GetAllCollections,
                    GetLocalUserTopRanks = GetBeatmapInfoGuidToTopRankMapping,
                    GetFavouriteBeatmapSets = GetFavouriteBeatmapSets,
                }
            };

            AddInternal(loading = new LoadingLayer());
        }

        [BackgroundDependencyLoader]
        private void load(BeatmapStore beatmapStore, AudioManager audio, OsuConfigManager config, CancellationToken? cancellationToken)
        {
            setupPools(config.Get<SortMode>(OsuSetting.SongSelectSortingMode), config.Get<GroupMode>(OsuSetting.SongSelectGroupMode));
            detachedBeatmaps = beatmapStore.GetBeatmapSets(cancellationToken);
            loadSamples(audio);

            config.BindWith(OsuSetting.RandomSelectAlgorithm, randomAlgorithm);
        }

        private IDisposable? collectionsSubscription;
        private readonly System.Threading.Lock collectionsCacheLock = new System.Threading.Lock();
        private List<BeatmapCollection>? cachedCollections;
        private bool collectionsCacheDirty = true;

        protected override void LoadComplete()
        {
            base.LoadComplete();
            collectionsSubscription = realm?.RegisterForNotifications(r => r.All<BeatmapCollection>(), (_, changeSet) =>
            {
                if (changeSet == null)
                    return;

                lock (collectionsCacheLock)
                    collectionsCacheDirty = true;
            });
            detachedBeatmaps.BindCollectionChanged(beatmapSetsChanged, true);
        }

        #region Beatmap source hookup

        private void beatmapSetsChanged(object? beatmaps, NotifyCollectionChangedEventArgs changed) => Schedule(() =>
        {
            // This callback is scheduled to ensure there's no added overhead during gameplay.
            // If this ever becomes an issue, it's important to note that the actual carousel filtering is already
            // implemented in a way it will only run when at song select.
            //
            // The overhead we are avoiding here is that of this method directly – things like Items.IndexOf calls
            // that can be slow for very large beatmap libraries. There are definitely ways to optimise this further.

            // TODO: moving management of BeatmapInfo tracking to BeatmapStore might be something we want to consider.
            // right now we are managing this locally which is a bit of added overhead.
            switch (changed.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    if (changed.NewItems == null || changed.NewItems.Count == 0)
                        return;

                    int estimatedCount = 0;
                    for (int i = 0; i < changed.NewItems.Count; i++)
                    {
                        if (changed.NewItems[i] is BeatmapSetInfo set)
                            estimatedCount += set.Beatmaps.Count;
                    }

                    var beatmapsToAdd = new List<BeatmapInfo>(estimatedCount);
                    for (int i = 0; i < changed.NewItems.Count; i++)
                    {
                        if (changed.NewItems[i] is BeatmapSetInfo set)
                        {
                            var bms = set.Beatmaps;
                            for (int j = 0; j < bms.Count; j++)
                                beatmapsToAdd.Add(bms[j]);
                        }
                    }

                    if (beatmapsToAdd.Count > 0)
                        Items.AddRange(beatmapsToAdd);
                    break;

                case NotifyCollectionChangedAction.Remove:
                    bool selectedSetDeleted = false;

                    if (changed.OldItems != null && changed.OldItems.Count > 0)
                    {
                        var deletedIds = new HashSet<Guid>();
                        var deletedSetIds = new HashSet<Guid>();
                        for (int sIdx = 0; sIdx < changed.OldItems.Count; sIdx++)
                        {
                            if (changed.OldItems[sIdx] is BeatmapSetInfo set)
                            {
                                deletedSetIds.Add(set.ID);
                                var bms = set.Beatmaps;
                                for (int bIdx = 0; bIdx < bms.Count; bIdx++)
                                    deletedIds.Add(bms[bIdx].ID);
                            }
                        }

                        if (deletedIds.Count > 0)
                        {
                            Items.RemoveAll(i => deletedIds.Contains(i.ID));

                            if (CurrentSelection is GroupedBeatmap currentGrouped && deletedIds.Contains(currentGrouped.Beatmap.ID))
                                selectedSetDeleted = true;
                        }

                        // After removing all items in this batch, we want to make an immediate reselection
                        // based on adjacency to the previous selection if it was deleted.
                        //
                        // This needs to be done immediately to avoid song select making a random selection.
                        // This needs to be done in this class because we need to know final display order.
                        // This needs to be done with attention to detail of which beatmaps have not been deleted.
                        if (selectedSetDeleted && CurrentSelectionIndex != null)
                        {
                            var items = GetCarouselItems()!;
                            if (items.Count == 0)
                                break;

                            bool success = false;

                            // Try selecting forwards first
                            for (int i = CurrentSelectionIndex.Value + 1; i < items.Count; i++)
                            {
                                if (attemptSelection(items[i]))
                                {
                                    success = true;
                                    break;
                                }
                            }

                            if (!success)
                            {
                                // Then try backwards (we might be at the end of available items).
                                for (int i = Math.Min(items.Count - 1, CurrentSelectionIndex.Value); i >= 0; i--)
                                {
                                    if (attemptSelection(items[i]))
                                        break;
                                }
                            }

                            bool attemptSelection(CarouselItem item)
                            {
                                if (CheckValidForSetSelection(item))
                                {
                                    if (item.Model is GroupedBeatmap groupedBeatmap)
                                    {
                                        // check the new selection wasn't deleted above (O(1) lookup instead of O(N) scan over tens of thousands of items)
                                        if (deletedIds.Contains(groupedBeatmap.Beatmap.ID))
                                            return false;

                                        requestSelection(groupedBeatmap, instant: false);
                                        return true;
                                    }

                                    if (item.Model is GroupedBeatmapSet groupedSet)
                                    {
                                        if (deletedSetIds.Contains(groupedSet.BeatmapSet.ID))
                                            return false;

                                        selectRecommendedDifficultyForBeatmapSet(groupedSet);
                                        return true;
                                    }
                                }

                                return false;
                            }
                        }
                    }

                    break;

                case NotifyCollectionChangedAction.Move:
                    // We can ignore move operations as we are applying our own sort in all cases.
                    break;

                case NotifyCollectionChangedAction.Replace:
                    var oldSet = (changed.OldItems != null && changed.OldItems.Count > 0) ? changed.OldItems[0] as BeatmapSetInfo : null;
                    var newSet = (changed.NewItems != null && changed.NewItems.Count > 0) ? changed.NewItems[0] as BeatmapSetInfo : null;

                    if (oldSet == null || newSet == null)
                        break;

                    var oldSetBeatmaps = oldSet.Beatmaps;
                    var newSetBeatmaps = new List<BeatmapInfo>(newSet.Beatmaps);

                    // Handling replace operations is a touch manual, as we need to locally diff the beatmaps of each version of the beatmap set.
                    // Matching is done based on online IDs, then difficulty names as these are the most stable thing between updates (which are usually triggered
                    // by users editing the beatmap or by difficulty/metadata recomputation).
                    //
                    // Single pass over `Items` collects all matching indices at once rather than calling `Items.IndexOf` (`O(N)`) per difficulty.
                    if (oldSetBeatmaps.Count > 0)
                    {
                        replaceOldIdToOrder.Clear();
                        replaceOriginalIndexByOrder.Clear();
                        replaceOperationsBuffer.Clear();
                        replaceRemovalIndices.Clear();

                        replaceOldIdToOrder.EnsureCapacity(oldSetBeatmaps.Count);
                        for (int oIdx = 0; oIdx < oldSetBeatmaps.Count; oIdx++)
                        {
                            replaceOldIdToOrder.TryAdd(oldSetBeatmaps[oIdx].ID, oIdx);
                            replaceOriginalIndexByOrder.Add(-1);
                        }

                        int remainingToFind = replaceOldIdToOrder.Count;
                        for (int i = 0; i < Items.Count && remainingToFind > 0; i++)
                        {
                            if (replaceOldIdToOrder.TryGetValue(Items[i].ID, out int order) && replaceOriginalIndexByOrder[order] < 0)
                            {
                                replaceOriginalIndexByOrder[order] = i;
                                remainingToFind--;
                            }
                        }

                        for (int oIdx = 0; oIdx < oldSetBeatmaps.Count; oIdx++)
                        {
                            var beatmap = oldSetBeatmaps[oIdx];
                            int previousIndex = replaceOriginalIndexByOrder[oIdx];
                            if (previousIndex < 0)
                                previousIndex = Items.IndexOf(beatmap);
                            Debug.Assert(previousIndex >= 0);

                            // we're intentionally being lenient with there being two difficulties with equal online ID or difficulty name.
                            // this can be the case when the user modifies the beatmap using the editor's "external edit" feature.
                            BeatmapInfo? matchingNewBeatmap = null;

                            for (int nIdx = 0; nIdx < newSetBeatmaps.Count; nIdx++)
                            {
                                var b = newSetBeatmaps[nIdx];
                                if (b.OnlineID > 0 && b.OnlineID == beatmap.OnlineID)
                                {
                                    matchingNewBeatmap = b;
                                    break;
                                }
                            }

                            if (matchingNewBeatmap == null)
                            {
                                for (int nIdx = 0; nIdx < newSetBeatmaps.Count; nIdx++)
                                {
                                    var b = newSetBeatmaps[nIdx];
                                    if (b.DifficultyName == beatmap.DifficultyName && b.Ruleset.Equals(beatmap.Ruleset))
                                    {
                                        matchingNewBeatmap = b;
                                        break;
                                    }
                                }
                            }

                            if (matchingNewBeatmap != null)
                            {
                                // TODO: should this exist in song select instead of here?
                                // we need to ensure the global beatmap is also updated alongside changes.
                                if (CurrentBeatmap != null && beatmap.Equals(CurrentBeatmap))
                                {
                                    var id = matchingNewBeatmap.ID;

                                    // The matching beatmap may have been deleted or invalidated in some way since this event was fired.
                                    // Let's make sure we have the most up-to-date realm state of the current beatmap.
                                    var refreshedNewBeatmap = realm.Run(r => r.FindWithRefresh<BeatmapInfo>(id)?.Detach());

                                    if (refreshedNewBeatmap != null)
                                    {
                                        matchingNewBeatmap = refreshedNewBeatmap;

                                        // we don't know in which group the matching new beatmap is, but that's fine - we can keep the previous one for now.
                                        // we are about to modify `Items`, which - if required - will trigger a re-filter,
                                        // which will pick a correct group - if one is present - via `HandleFilterCompleted()`.
                                        requestSelection(GroupedBeatmap.Create(CurrentGroupedBeatmap?.Group, matchingNewBeatmap), instant: false);
                                    }
                                }

                                replaceOperationsBuffer.Add((previousIndex, matchingNewBeatmap));
                                newSetBeatmaps.Remove(matchingNewBeatmap);
                            }
                            else
                            {
                                replaceRemovalIndices.Add(previousIndex);
                            }
                        }

                        for (int i = 0; i < replaceOperationsBuffer.Count; i++)
                        {
                            var (itemsIndex, replacement) = replaceOperationsBuffer[i];
                            Items[itemsIndex] = replacement;
                        }

                        if (replaceRemovalIndices.Count > 0)
                        {
                            // Remove from highest index to lowest so earlier indices stay valid.
                            if (replaceRemovalIndices.Count > 1)
                                replaceRemovalIndices.Sort(static (a, b) => b.CompareTo(a));

                            for (int i = 0; i < replaceRemovalIndices.Count; i++)
                                Items.RemoveAt(replaceRemovalIndices[i]);
                        }

                        replaceOldIdToOrder.Clear();
                        replaceOriginalIndexByOrder.Clear();
                        replaceOperationsBuffer.Clear();
                        replaceRemovalIndices.Clear();
                    }

                    // Add any items which weren't found in the previous pass (difficulty names didn't match).
                    if (newSetBeatmaps.Count > 0)
                        Items.AddRange(newSetBeatmaps);

                    break;

                case NotifyCollectionChangedAction.Reset:
                    Items.Clear();
                    break;
            }
        });

        private readonly Dictionary<Guid, int> replaceOldIdToOrder = new Dictionary<Guid, int>();
        private readonly List<int> replaceOriginalIndexByOrder = new List<int>();
        private readonly List<(int itemsIndex, BeatmapInfo replacement)> replaceOperationsBuffer = new List<(int, BeatmapInfo)>();
        private readonly List<int> replaceRemovalIndices = new List<int>();

        #endregion

        #region Selection handling

        protected GroupDefinition? ExpandedGroup { get; private set; }

        protected GroupedBeatmapSet? ExpandedBeatmapSet { get; private set; }

        protected override bool ShouldActivateOnKeyboardSelection(CarouselItem item) =>
            grouping.BeatmapSetsGroupedTogether && item.Model is GroupedBeatmap;

        /// <summary>
        /// The currently selected <see cref="GroupedBeatmap"/>.
        /// </summary>
        /// <remarks>
        /// The selection is never reset due to not existing. It can be set to anything.
        /// If no matching carousel item exists, there will be no visually selected item while waiting for potential new item which matches.
        /// </remarks>
        public GroupedBeatmap? CurrentGroupedBeatmap
        {
            get => CurrentSelection as GroupedBeatmap;
            set => CurrentSelection = value;
        }

        /// <summary>
        /// The currently selected <see cref="BeatmapInfo"/>.
        /// </summary>
        /// <remarks>
        /// This is a property mostly dedicated to external consumers who only care about showing some particular copy of a beatmap
        /// (there could be multiple panels for one beatmap due to grouping).
        /// Through this property, the carousel basically figures out what group to use internally.
        /// </remarks>
        public BeatmapInfo? CurrentBeatmap
        {
            get => CurrentGroupedBeatmap?.Beatmap;
            set
            {
                if (value == null)
                {
                    CurrentGroupedBeatmap = null;
                    return;
                }

                if (CurrentGroupedBeatmap != null && value.Equals(CurrentGroupedBeatmap.Beatmap))
                    return;

                // it is not universally guaranteed that the carousel items will be materialised at the time this is set.
                // therefore, in cases where it is known that they will not be, default to a null group.
                // even if grouping is active, this will be rectified to a correct group on the next invocation of `HandleFilterCompleted()`.
                if (IsLoaded && !IsFiltering)
                {
                    // O(1) fast path: check the current group (or ungrouped) in ItemMap before scanning all carousel items.
                    var currentGroup = CurrentGroupedBeatmap?.Group;
                    var candidateKey = GroupedBeatmap.Create(currentGroup, value);
                    if (grouping.ItemMap.TryGetValue(candidateKey, out var directMatch) && directMatch.item.Model is GroupedBeatmap matchedGb)
                    {
                        CurrentGroupedBeatmap = matchedGb;
                        return;
                    }

                    if (currentGroup != null)
                    {
                        var ungroupedKey = GroupedBeatmap.Create(null, value);
                        if (grouping.ItemMap.TryGetValue(ungroupedKey, out var ungroupedMatch) && ungroupedMatch.item.Model is GroupedBeatmap ungroupedGb)
                        {
                            CurrentGroupedBeatmap = ungroupedGb;
                            return;
                        }
                    }

                    var items = GetCarouselItems();
                    if (items != null)
                    {
                        if (items is List<CarouselItem> itemList)
                        {
                            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(itemList);
                            for (int i = 0; i < span.Length; i++)
                            {
                                if (span[i].Model is GroupedBeatmap gb && gb.Beatmap.Equals(value))
                                {
                                    CurrentGroupedBeatmap = gb;
                                    return;
                                }
                            }
                        }
                        else
                        {
                            for (int i = 0; i < items.Count; i++)
                            {
                                if (items[i].Model is GroupedBeatmap gb && gb.Beatmap.Equals(value))
                                {
                                    CurrentGroupedBeatmap = gb;
                                    return;
                                }
                            }
                        }
                    }
                }

                CurrentGroupedBeatmap = GroupedBeatmap.Create(null, value);
            }
        }

        protected override void HandleItemActivated(CarouselItem item)
        {
            try
            {
                switch (item.Model)
                {
                    case GroupDefinition group:
                        // Special case – collapsing an open group.
                        if (ExpandedGroup == group)
                        {
                            setExpansionStateOfGroup(ExpandedGroup, false);
                            ExpandedGroup = null;
                            return;
                        }

                        setExpandedGroup(group);

                        // If the active selection is within this group, it should get keyboard focus immediately.
                        if (CurrentSelectionItem?.IsVisible == true && CurrentSelection is GroupedBeatmap gb)
                            requestSelection(gb, instant: !IsKeyboardTraversal);

                        return;

                    case GroupedBeatmapSet groupedSet:
                        selectRecommendedDifficultyForBeatmapSet(groupedSet, instant: !IsKeyboardTraversal);
                        return;

                    case GroupedBeatmap groupedBeatmap:
                        if (CurrentSelection != null && CheckModelEquality(CurrentSelection, groupedBeatmap))
                        {
                            RequestPresentBeatmap?.Invoke(groupedBeatmap.Beatmap);
                            return;
                        }

                        requestSelection(groupedBeatmap, instant: !IsKeyboardTraversal);
                        return;
                }
            }
            finally
            {
                playActivationSound(item);
            }
        }

        protected override void HandleItemSelected(object? model)
        {
            base.HandleItemSelected(model);

            switch (model)
            {
                case GroupedBeatmapSet:
                case GroupDefinition:
                    throw new InvalidOperationException("Groups should never become selected");

                case GroupedBeatmap groupedBeatmap:
                    setExpandedGroup(groupedBeatmap.Group);

                    setExpandedSet(GroupedBeatmapSet.Create(groupedBeatmap.Group, groupedBeatmap.Beatmap.BeatmapSet!));
                    break;
            }
        }

        protected override bool HandleItemsChanged(NotifyCollectionChangedEventArgs args)
        {
            switch (args.Action)
            {
                case NotifyCollectionChangedAction.Add:
                case NotifyCollectionChangedAction.Remove:
                case NotifyCollectionChangedAction.Move:
                case NotifyCollectionChangedAction.Reset:
                    return true;

                case NotifyCollectionChangedAction.Replace:
                    if (args.OldItems == null || args.NewItems == null)
                        return true;

                    int replaceCount = Math.Min(args.OldItems.Count, args.NewItems.Count);
                    for (int i = 0; i < replaceCount; i++)
                    {
                        if (args.OldItems[i] is not BeatmapInfo oldBeatmap || args.NewItems[i] is not BeatmapInfo newBeatmap)
                            continue;

                        // Ignore changes which don't concern us.
                        //
                        // Here are some examples of things that can go wrong:
                        // - Background difficulty calculation runs and causes a realm update.
                        //   We use `BeatmapDifficultyCache` and don't want to know about these.
                        // - Background user tag population runs and causes a realm update.
                        //   We don't display user tags so want to ignore this.
                        bool equalForDisplayPurposes =
                            // covers import-as-update flows, such as updating the beatmap with the latest online versions, or external editing inside editor
                            oldBeatmap.ID == newBeatmap.ID &&
                            // covers metadata changes
                            oldBeatmap.Hash == newBeatmap.Hash &&
                            // sanity check
                            oldBeatmap.OnlineID == newBeatmap.OnlineID &&
                            // displayed on panel
                            oldBeatmap.Status == newBeatmap.Status &&
                            // displayed on panel
                            oldBeatmap.DifficultyName == newBeatmap.DifficultyName &&
                            // hidden changed, needs re-filter
                            oldBeatmap.Hidden == newBeatmap.Hidden &&
                            // might be used for grouping, returning from gameplay
                            oldBeatmap.LastPlayed == newBeatmap.LastPlayed;

                        if (equalForDisplayPurposes)
                            return false;
                    }

                    return true;

                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        protected override void FindCarouselItemsForSelection(ref Selection keyboardSelection, ref Selection selection, IList<CarouselItem> items)
        {
            bool sameModel = ReferenceEquals(keyboardSelection.Model, selection.Model);

            if (keyboardSelection.Model != null && grouping.ItemMap.TryGetValue(keyboardSelection.Model, out var keyboardSelectionItem))
            {
                keyboardSelection = keyboardSelection with { CarouselItem = keyboardSelectionItem.item, Index = keyboardSelectionItem.index };
                if (sameModel)
                {
                    selection = keyboardSelection;
                    return;
                }
            }

            if (selection.Model != null && grouping.ItemMap.TryGetValue(selection.Model, out var selectionItem))
                selection = selection with { CarouselItem = selectionItem.item, Index = selectionItem.index };
        }

        protected override void HandleFilterCompleted()
        {
            base.HandleFilterCompleted();

            attemptSelectSingleFilteredResult();

            if (CurrentSelection is GroupedBeatmap selection)
            {
                // Check whether the selection-group mapping is still valid post-filter.
                if (!grouping.ItemMap.ContainsKey(selection))
                {
                    // If the group no longer exists (or the item no longer exists in the previous group), grab an arbitrary other instance of the beatmap under the first group encountered.
                    GroupedBeatmap? newSelection = null;
                    var carouselItems = GetCarouselItems();
                    if (carouselItems != null)
                    {
                        if (carouselItems is List<CarouselItem> itemList)
                        {
                            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(itemList);
                            for (int i = 0; i < span.Length; i++)
                            {
                                if (span[i].Model is GroupedBeatmap gb && gb.Beatmap.ID == selection.Beatmap.ID)
                                {
                                    newSelection = gb;
                                    break;
                                }
                            }
                        }
                        else
                        {
                            for (int i = 0; i < carouselItems.Count; i++)
                            {
                                if (carouselItems[i].Model is GroupedBeatmap gb && gb.Beatmap.ID == selection.Beatmap.ID)
                                {
                                    newSelection = gb;
                                    break;
                                }
                            }
                        }
                    }

                    // Only change the selection if we actually got a positive hit.
                    // This is necessary so that selection isn't lost if the panel reappears later due to e.g. unapplying some filter criteria that made it disappear in the first place.
                    if (newSelection != null)
                        CurrentSelection = newSelection;
                }
            }

            // Transfer the previous flag states across to the new models.
            if (ExpandedBeatmapSet != null) setExpandedSet(ExpandedBeatmapSet, force: true);
            if (ExpandedGroup != null) setExpandedGroup(ExpandedGroup, force: true);

            var panels = Scroll.Panels;
            int panelCount = panels.Count;
            for (int i = 0; i < panelCount; i++)
            {
                var panel = panels[i];
                if (panel is PanelBeatmapSet setPanel && setPanel.Item != null)
                    updateVisibleBeatmaps((GroupedBeatmapSet)setPanel.Item.Model, setPanel);
            }
        }

        private void selectRecommendedDifficultyForBeatmapSet(GroupedBeatmapSet set, bool instant = false)
        {
            // Selecting a set isn't valid – let's re-select the first visible difficulty.
            if (grouping.SetItems.TryGetValue(set, out var items))
            {
                selectionBuffer.Clear();
                foreach (var item in items)
                {
                    if (item.Model is GroupedBeatmap gb)
                        selectionBuffer.Add(gb);
                }
                requestRecommendedSelection(selectionBuffer, instant);
            }
        }

        /// <summary>
        /// If we don't have a selection and there's a single beatmap set returned, select it for the user.
        /// </summary>
        private void attemptSelectSingleFilteredResult()
        {
            var items = GetCarouselItems();

            if (items == null || items.Count == 0) return;

            BeatmapSetInfo? beatmapSetInfo = null;

            if (items is List<CarouselItem> itemList)
            {
                var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(itemList);

                for (int i = 0; i < span.Length; i++)
                {
                    var item = span[i];

                    if (item.Model is GroupedBeatmap groupedBeatmap)
                    {
                        var beatmapInfo = groupedBeatmap.Beatmap;

                        if (beatmapSetInfo == null)
                        {
                            beatmapSetInfo = beatmapInfo.BeatmapSet!;
                            continue;
                        }

                        // Found a beatmap with a different beatmap set, abort.
                        if (!beatmapSetInfo.Equals(beatmapInfo.BeatmapSet))
                            return;
                    }
                }

                // do not request recommended selection if the user already had selected a difficulty within the single filtered beatmap set,
                // as it could change the difficulty that will be selected
                var currentGrouped = CurrentSelection as GroupedBeatmap;
                GroupedBeatmap? preexistingSelection = null;

                for (int i = 0; i < span.Length; i++)
                {
                    if (span[i].Model is GroupedBeatmap gb && gb.Equals(currentGrouped))
                    {
                        preexistingSelection = gb;
                        break;
                    }
                }

                if (preexistingSelection != null)
                {
                    // the selection might not have an item associated with it, if it was fully filtered away previously
                    // in this case, request to reselect it
                    if (CurrentSelectionItem == null)
                        requestSelection(preexistingSelection, instant: false);

                    return;
                }

                selectionBuffer.Clear();
                for (int i = 0; i < span.Length; i++)
                {
                    if (span[i].Model is GroupedBeatmap gb)
                        selectionBuffer.Add(gb);
                }
                requestRecommendedSelection(selectionBuffer, instant: false);
            }
            else
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];

                    if (item.Model is GroupedBeatmap groupedBeatmap)
                    {
                        var beatmapInfo = groupedBeatmap.Beatmap;

                        if (beatmapSetInfo == null)
                        {
                            beatmapSetInfo = beatmapInfo.BeatmapSet!;
                            continue;
                        }

                        // Found a beatmap with a different beatmap set, abort.
                        if (!beatmapSetInfo.Equals(beatmapInfo.BeatmapSet))
                            return;
                    }
                }

                var currentGrouped = CurrentSelection as GroupedBeatmap;
                GroupedBeatmap? preexistingSelection = null;

                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].Model is GroupedBeatmap gb && gb.Equals(currentGrouped))
                    {
                        preexistingSelection = gb;
                        break;
                    }
                }

                if (preexistingSelection != null)
                {
                    if (CurrentSelectionItem == null)
                        requestSelection(preexistingSelection, instant: false);

                    return;
                }

                selectionBuffer.Clear();
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].Model is GroupedBeatmap gb)
                        selectionBuffer.Add(gb);
                }
                requestRecommendedSelection(selectionBuffer, instant: false);
            }
        }

        protected override bool CheckValidForGroupSelection(CarouselItem item) => item.Model is GroupDefinition;

        protected override bool CheckValidForSetSelection(CarouselItem item)
        {
            switch (item.Model)
            {
                case GroupedBeatmapSet:
                    return true;

                case GroupedBeatmap:
                    return !grouping.BeatmapSetsGroupedTogether;

                case GroupDefinition:
                    return false;

                default:
                    throw new ArgumentException($"Unsupported model type {item.Model}");
            }
        }

        private void setExpandedGroup(GroupDefinition? group, bool force = false)
        {
            if (ExpandedGroup == group && !force)
                return;

            if (ExpandedGroup != null && ExpandedGroup != group)
                setExpansionStateOfGroup(ExpandedGroup, false);

            ExpandedGroup = group;

            if (ExpandedGroup != null)
                setExpansionStateOfGroup(ExpandedGroup, true);
        }

        private void setExpansionStateOfGroup(GroupDefinition group, bool expanded)
        {
            if (grouping.GroupItems.TryGetValue(group, out var items))
            {
                if (expanded)
                {
                    foreach (var i in items)
                    {
                        switch (i.Model)
                        {
                            case GroupDefinition:
                                i.IsExpanded = true;
                                break;

                            case GroupedBeatmapSet groupedSet:
                                // Case where there are set headers, header should be visible
                                // and items should use the set's expanded state.
                                i.IsVisible = true;
                                setExpansionStateOfSetItems(groupedSet, i.IsExpanded);
                                break;

                            default:
                                // Case where there are no set headers, all items should be visible.
                                if (!grouping.BeatmapSetsGroupedTogether)
                                    i.IsVisible = true;
                                break;
                        }
                    }
                }
                else
                {
                    foreach (var i in items)
                    {
                        switch (i.Model)
                        {
                            case GroupDefinition:
                                i.IsExpanded = false;
                                break;

                            default:
                                i.IsVisible = false;
                                break;
                        }
                    }
                }
            }
        }

        private void setExpandedSet(GroupedBeatmapSet set, bool force = false)
        {
            if (ExpandedBeatmapSet == set && !force)
                return;

            GroupedBeatmapSet? lastExpandedSet = ExpandedBeatmapSet;

            // It's important that we update the stored ExpandedBeatmapSet even when
            // sets are not grouped together.
            //
            // This is stored when selection is changed and used later to ensure correct
            // visual states are achieved (see call of this method in `HandleFilterCompleted`
            // for an important case).
            ExpandedBeatmapSet = set;

            if (!grouping.BeatmapSetsGroupedTogether)
                return;

            if (lastExpandedSet != null && lastExpandedSet != ExpandedBeatmapSet)
                setExpansionStateOfSetItems(lastExpandedSet, false);

            setExpansionStateOfSetItems(ExpandedBeatmapSet, true);
        }

        private void setExpansionStateOfSetItems(GroupedBeatmapSet? set, bool expanded)
        {
            if (set == null)
                return;

            bool canMakeVisible = grouping.GroupItems.Count == 0 || ExpandedGroup == set.Group;

            if (grouping.SetItems.TryGetValue(set, out var items))
            {
                foreach (var i in items)
                {
                    if (i.Model is GroupedBeatmapSet)
                        i.IsExpanded = expanded;
                    else
                        i.IsVisible = canMakeVisible && expanded;
                }
            }
        }

        protected override double? GetScrollTarget()
        {
            double? target = base.GetScrollTarget();

            // if the base implementation returned null, it means that the keyboard selection has been filtered out and is no longer visible
            // attempt a fallback to other possibly expanded panels (set first, then group)
            if (target == null)
            {
                CarouselItem? targetItem = null;

                if (ExpandedBeatmapSet != null && grouping.ItemMap.TryGetValue(ExpandedBeatmapSet, out var setItem))
                    targetItem = setItem.item;

                if (targetItem == null && ExpandedGroup != null && grouping.ItemMap.TryGetValue(ExpandedGroup, out var groupItem))
                    targetItem = groupItem.item;

                target = targetItem?.CarouselYPosition;
            }

            return target;
        }

        #endregion

        #region Audio

        private Sample? sampleChangeDifficulty;
        private Sample? sampleChangeSet;
        private Sample? sampleToggleGroup;

        private double audioFeedbackLastPlaybackTime;

        private void loadSamples(AudioManager audio)
        {
            sampleChangeDifficulty = audio.Samples.Get(@"SongSelect/select-difficulty");
            sampleChangeSet = audio.Samples.Get(@"SongSelect/select-expand");
            sampleToggleGroup = audio.Samples.Get(@"SongSelect/select-group");

            spinSample = audio.Samples.Get("SongSelect/random-spin");
            randomSelectSample = audio.Samples.Get(@"SongSelect/select-random");
        }

        private void playActivationSound(CarouselItem item)
        {
            if (Time.Current - audioFeedbackLastPlaybackTime >= OsuGameBase.SAMPLE_DEBOUNCE_TIME)
            {
                switch (item.Model)
                {
                    case GroupDefinition:
                        sampleToggleGroup?.Play();
                        break;

                    case GroupedBeatmapSet:
                        sampleChangeSet?.Play();
                        break;

                    case GroupedBeatmap:
                        sampleChangeDifficulty?.Play();
                        break;
                }

                audioFeedbackLastPlaybackTime = Time.Current;
            }
        }

        #endregion

        #region Animation

        /// <summary>
        /// Moves non-selected beatmaps to the right, hiding off-screen.
        /// </summary>
        public bool VisuallyFocusSelected { get; set; }

        private float selectionFocusOffset;

        protected override void Update()
        {
            base.Update();

            float target = VisuallyFocusSelected ? 300 : 0;

            if (selectionFocusOffset != target)
            {
                if (MathF.Abs(selectionFocusOffset - target) < 0.001f)
                    selectionFocusOffset = target;
                else
                    selectionFocusOffset = (float)Interpolation.DampContinuously(selectionFocusOffset, target, 100, Time.Elapsed);
            }
        }

        protected override float GetPanelXOffset(Drawable panel)
        {
            float baseOffset = base.GetPanelXOffset(panel);
            if (selectionFocusOffset == 0)
                return baseOffset;

            return baseOffset + (((ICarouselPanel)panel).Selected.Value ? 0 : selectionFocusOffset);
        }

        #endregion

        #region Filtering

        public FilterCriteria? Criteria { get; private set; }

        private ScheduledDelegate? loadingDebounce;

        private Action? showLoadingCallback;
        private Action? hideLoadingCallback;
        private Action<Task<IEnumerable<CarouselItem>>>? filterCompletedCallback;

        public void Filter(FilterCriteria criteria, bool showLoadingImmediately = false)
        {
            bool resetDisplay = grouping.BeatmapSetsGroupedTogether != BeatmapCarouselFilterGrouping.ShouldGroupBeatmapsTogether(criteria);

            Criteria = criteria;

            loadingDebounce ??= Scheduler.AddDelayed(showLoadingCallback ??= showLoading, showLoadingImmediately ? 0 : 250);

            FilterAsync(resetDisplay).ContinueWith(filterCompletedCallback ??= onFilterCompleted);
        }

        private void showLoading()
        {
            if (loading.State.Value == Visibility.Visible)
                return;

            Scroll.FadeColour(OsuColour.Gray(0.5f), 1000, Easing.OutQuint);
            loading.Show();
        }

        private void onFilterCompleted(Task<IEnumerable<CarouselItem>> _) => Schedule(hideLoadingCallback ??= hideLoading);

        private void hideLoading()
        {
            loadingDebounce?.Cancel();
            loadingDebounce = null;

            Scroll.FadeColour(OsuColour.Gray(1f), 500, Easing.OutQuint);
            loading.Hide();
        }

        protected override Task<IEnumerable<CarouselItem>> FilterAsync(bool clearExistingPanels = false)
        {
            if (Criteria == null)
                return Task.FromResult(Enumerable.Empty<CarouselItem>());

            return base.FilterAsync(clearExistingPanels);
        }

        #endregion

        #region Fetches for grouping support

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        /// <remarks>
        /// FOOTGUN WARNING: this being sorted on the realm side before detaching is IMPORTANT.
        /// realm supports sorting as an internal operation, and realm's implementation of string sorting does NOT match dotnet's
        /// with respect to treatment of punctuation characters like <c>-</c> or <c>_</c>, among others.
        /// All other places that show lists of collections also use the realm-side sorting implementation,
        /// because they use the sorting operation inside subscription queries for efficient drawable management,
        /// so this usage kind of has to follow suit.
        /// </remarks>
        internal IReadOnlyList<BeatmapCollection> GetCachedCollections() => GetAllCollections();

        protected virtual List<BeatmapCollection> GetAllCollections()
        {
            lock (collectionsCacheLock)
            {
                if (!collectionsCacheDirty && cachedCollections != null)
                    return cachedCollections;

                cachedCollections = realm.Run(r => r.All<BeatmapCollection>().OrderBy(c => c.Name).AsEnumerable().Detach());
                collectionsCacheDirty = false;
                return cachedCollections;
            }
        }

        private static readonly string ruleset_short_name_filter = $@"{nameof(ScoreInfo.Ruleset)}.{nameof(RulesetInfo.ShortName)} == $0";

        private readonly System.Threading.Lock topRankFetchLock = new System.Threading.Lock();
        private readonly Dictionary<Guid, (ScoreRank rank, long totalScore, long utcTicks)> reusableBestScores = new Dictionary<Guid, (ScoreRank, long, long)>();
        private readonly Dictionary<Guid, ScoreRank>[] topRankMapBuffers = [new Dictionary<Guid, ScoreRank>(), new Dictionary<Guid, ScoreRank>()];
        private int nextTopRankMapIndex;

        private readonly System.Threading.Lock favouriteSetsLock = new System.Threading.Lock();
        private readonly HashSet<int>[] favouriteBeatmapSetBuffers = [new HashSet<int>(), new HashSet<int>()];
        private int nextFavouriteSetsIndex;

        protected virtual Dictionary<Guid, ScoreRank> GetBeatmapInfoGuidToTopRankMapping(FilterCriteria criteria) => realm.Run(r =>
        {
            bool acquired = topRankFetchLock.TryEnter();
            Dictionary<Guid, (ScoreRank rank, long totalScore, long utcTicks)> bestScores;
            Dictionary<Guid, ScoreRank> topRankMapping;

            if (acquired)
            {
                bestScores = reusableBestScores;
                bestScores.Clear();
                int idx = nextTopRankMapIndex;
                nextTopRankMapIndex = (idx + 1) % topRankMapBuffers.Length;
                topRankMapping = topRankMapBuffers[idx];
                topRankMapping.Clear();
            }
            else
            {
                bestScores = new Dictionary<Guid, (ScoreRank, long, long)>();
                topRankMapping = new Dictionary<Guid, ScoreRank>();
            }

            try
            {
                var allLocalScores = r.GetAllLocalScoresForUser(criteria.LocalUserId)
                                      .Filter(ruleset_short_name_filter, criteria.Ruleset?.ShortName);

                foreach (var score in allLocalScores)
                {
                    Debug.Assert(score.BeatmapInfo != null);

                    Guid beatmapId = score.BeatmapInfo.ID;
                    long totalScore = score.TotalScore;
                    long utcTicks = score.Date.UtcTicks;

                    if (!bestScores.TryGetValue(beatmapId, out var existing)
                        || totalScore > existing.totalScore
                        || (totalScore == existing.totalScore && utcTicks < existing.utcTicks))
                    {
                        bestScores[beatmapId] = (score.Rank, totalScore, utcTicks);
                    }
                }

                topRankMapping.EnsureCapacity(bestScores.Count);
                foreach (var (id, entry) in bestScores)
                    topRankMapping[id] = entry.rank;

                return topRankMapping;
            }
            finally
            {
                if (acquired)
                {
                    bestScores.Clear();
                    topRankFetchLock.Exit();
                }
            }
        });

        /// <remarks>
        /// Note that copying to a <see cref="HashSet{T}"/> below has two purposes:
        /// one being performance of contain checks in filtering code,
        /// another being slightly better thread safety (as <see cref="ILocalUserState.FavouriteBeatmapSets"/> could be mutated during async filtering).
        /// </remarks>
        protected HashSet<int> GetFavouriteBeatmapSets()
        {
            var favourites = api.LocalUserState.FavouriteBeatmapSets;
            bool acquired = favouriteSetsLock.TryEnter();
            HashSet<int> result;

            if (acquired)
            {
                int idx = nextFavouriteSetsIndex;
                nextFavouriteSetsIndex = (idx + 1) % favouriteBeatmapSetBuffers.Length;
                result = favouriteBeatmapSetBuffers[idx];
                result.Clear();
                result.EnsureCapacity(favourites.Count);
            }
            else
            {
                result = new HashSet<int>(favourites.Count);
            }

            try
            {
                for (int i = 0; i < favourites.Count; i++)
                    result.Add(favourites[i]);

                return result;
            }
            finally
            {
                if (acquired)
                    favouriteSetsLock.Exit();
            }
        }

        #endregion

        #region Drawable pooling

        private DrawablePool<PanelBeatmap> beatmapPanelPool = null!;
        private DrawablePool<PanelBeatmapStandalone> standalonePanelPool = null!;
        private DrawablePool<PanelBeatmapSet> setPanelPool = null!;
        private DrawablePool<PanelGroup> groupPanelPool = null!;
        private DrawablePool<PanelGroupStarDifficulty> starsGroupPanelPool = null!;
        private DrawablePool<PanelGroupRankDisplay> ranksGroupPanelPool = null!;
        private DrawablePool<PanelGroupRankedStatus> statusGroupPanelPool = null!;

        private void setupPools(SortMode sortMode, GroupMode groupMode)
        {
            bool groupedSets = BeatmapCarouselFilterGrouping.ShouldGroupBeatmapsTogether(sortMode, groupMode);

            // Pre-warm only pools relevant to the active sort/group mode; inactive pools start minimal and expand on demand.
            beatmapPanelPool = new DrawablePool<PanelBeatmap>(groupedSets ? 24 : 1, 100);
            standalonePanelPool = new DrawablePool<PanelBeatmapStandalone>(groupedSets ? 1 : 32, 100);
            setPanelPool = new DrawablePool<PanelBeatmapSet>(groupedSets ? 48 : 1, 100);

            statusGroupPanelPool = new DrawablePool<PanelGroupRankedStatus>(groupMode == GroupMode.RankedStatus ? 8 : 1, 16);
            ranksGroupPanelPool = new DrawablePool<PanelGroupRankDisplay>(groupMode == GroupMode.RankAchieved ? 9 : 1, 16);
            starsGroupPanelPool = new DrawablePool<PanelGroupStarDifficulty>(groupMode == GroupMode.Difficulty ? 11 : 1, 24);
            groupPanelPool = new DrawablePool<PanelGroup>(
                groupMode is GroupMode.None or GroupMode.RankedStatus or GroupMode.RankAchieved or GroupMode.Difficulty ? 1 : 24, 100);

            AddInternal(statusGroupPanelPool);
            AddInternal(ranksGroupPanelPool);
            AddInternal(starsGroupPanelPool);
            AddInternal(groupPanelPool);
            AddInternal(beatmapPanelPool);
            AddInternal(standalonePanelPool);
            AddInternal(setPanelPool);
        }

        protected override bool CheckModelEquality(object? x, object? y)
        {
            // In the confines of the carousel logic, we assume that CurrentSelection (and all items) are using non-stale
            // BeatmapInfo reference, and that we can match based on beatmap / beatmapset (GU)IDs.
            //
            // If there's a case where updates don't come in as expected, diagnosis should start from BeatmapStore, ensuring
            // it is doing a Replace operation on the list. If it is, then check the local handling in beatmapSetsChanged
            // before changing matching requirements here.

            if (ReferenceEquals(x, y))
                return true;

            if (x == null || y == null)
                return false;

            switch (x)
            {
                case GroupedBeatmap groupedBeatmapX:
                    return y is GroupedBeatmap groupedBeatmapY && groupedBeatmapX.Equals(groupedBeatmapY);

                case GroupedBeatmapSet groupedSetX:
                    return y is GroupedBeatmapSet groupedSetY && groupedSetX.Equals(groupedSetY);

                case BeatmapInfo beatmapInfoX:
                    return y is BeatmapInfo beatmapInfoY && beatmapInfoX.Equals(beatmapInfoY);

                case StarDifficultyGroupDefinition starX:
                    return y is StarDifficultyGroupDefinition starY && starX.Equals(starY);

                case RankDisplayGroupDefinition rankX:
                    return y is RankDisplayGroupDefinition rankY && rankX.Equals(rankY);

                case RankedStatusGroupDefinition statusX:
                    return y is RankedStatusGroupDefinition statusY && statusX.Equals(statusY);

                case GroupDefinition groupX:
                    return y is GroupDefinition groupY && groupX.Equals(groupY);

                default:
                    return base.CheckModelEquality(x, y);
            }
        }

        protected override Drawable GetDrawableForDisplay(CarouselItem item)
        {
            switch (item.Model)
            {
                case RankedStatusGroupDefinition:
                    return statusGroupPanelPool.Get();

                case StarDifficultyGroupDefinition:
                    return starsGroupPanelPool.Get();

                case RankDisplayGroupDefinition:
                    return ranksGroupPanelPool.Get();

                case GroupDefinition:
                    return groupPanelPool.Get();

                case GroupedBeatmap:
                    if (!grouping.BeatmapSetsGroupedTogether)
                        return standalonePanelPool.Get();

                    return beatmapPanelPool.Get();

                case GroupedBeatmapSet groupedBeatmapSet:
                    var setPanel = setPanelPool.Get();
                    updateVisibleBeatmaps(groupedBeatmapSet, setPanel);
                    return setPanel;
            }

            throw new InvalidOperationException();
        }

        private static readonly HashSet<BeatmapInfo> empty_beatmap_set = new HashSet<BeatmapInfo>();

        private void updateVisibleBeatmaps(GroupedBeatmapSet groupedBeatmapSet, PanelBeatmapSet setPanel)
        {
            setPanel.VisibleBeatmaps.Value = grouping.GetVisibleBeatmaps(groupedBeatmapSet) ?? empty_beatmap_set;
        }

        protected override void Dispose(bool isDisposing)
        {
            collectionsSubscription?.Dispose();
            collectionsSubscription = null;
            base.Dispose(isDisposing);
        }

        #endregion

        #region Random selection handling

        private readonly Bindable<RandomSelectAlgorithm> randomAlgorithm = new Bindable<RandomSelectAlgorithm>();
        private readonly HashSet<BeatmapInfo> previouslyVisitedRandomBeatmaps = new HashSet<BeatmapInfo>();
        private readonly HashSet<BeatmapSetInfo> visitedSetsBuffer = new HashSet<BeatmapSetInfo>();
        private readonly List<GroupedBeatmapSet> notYetVisitedSetsBuffer = new List<GroupedBeatmapSet>();
        private readonly List<GroupedBeatmap> notYetVisitedBeatmapsBuffer = new List<GroupedBeatmap>();
        private readonly List<GroupedBeatmap> selectionBuffer = new List<GroupedBeatmap>();
        private readonly List<GroupedBeatmapSet> groupSetsBuffer = new List<GroupedBeatmapSet>();
        private readonly List<GroupedBeatmap> randomHistory = new List<GroupedBeatmap>();

        private Sample? spinSample;
        private Sample? randomSelectSample;

        public bool NextRandom()
        {
            var carouselItems = GetCarouselItems();

            if (carouselItems == null || carouselItems.Count == 0)
                return false;

            var selectionBefore = CurrentSelectionItem;
            var beatmapBefore = selectionBefore?.Model as GroupedBeatmap;

            bool success;

            if (beatmapBefore != null)
            {
                // keep track of visited beatmaps and sets for rewind
                randomHistory.Add(beatmapBefore);
                // keep track of visited beatmaps for "RandomPermutation" random tracking.
                // note that this is reset when we run out of beatmaps, while `randomHistory` is not.
                previouslyVisitedRandomBeatmaps.Add(beatmapBefore.Beatmap);
            }

            IsRandomNavigation = true;

            if (grouping.BeatmapSetsGroupedTogether)
                success = nextRandomSet();
            else
                success = nextRandomBeatmap();

            if (!success)
            {
                if (beatmapBefore != null)
                    randomHistory.RemoveAt(randomHistory.Count - 1);
                return false;
            }

            // CurrentSelectionItem won't be valid until UpdateAfterChildren.
            // We probably want to fix this at some point since a few places are working-around this quirk.
            ScheduleAfterChildren(() =>
            {
                if (selectionBefore != null && CurrentSelectionItem != null)
                    playSpinSample(visiblePanelCountBetweenItems(selectionBefore, CurrentSelectionItem));
            });

            return true;
        }

        private bool nextRandomBeatmap()
        {
            IReadOnlyList<GroupedBeatmap> visibleBeatmaps;

            if (ExpandedGroup != null && grouping.GroupItems.TryGetValue(ExpandedGroup, out var groupItems))
            {
                selectionBuffer.Clear();
                foreach (var item in groupItems)
                {
                    if (item.Model is GroupedBeatmap gb)
                        selectionBuffer.Add(gb);
                }
                visibleBeatmaps = selectionBuffer;
            }
            else
            {
                visibleBeatmaps = grouping.BeatmapList;
            }

            if (visibleBeatmaps.Count == 0)
                return false;

            GroupedBeatmap beatmap;

            switch (randomAlgorithm.Value)
            {
                case RandomSelectAlgorithm.RandomPermutation:
                {
                    if (previouslyVisitedRandomBeatmaps.Count == 0)
                    {
                        beatmap = visibleBeatmaps[RNG.Next(visibleBeatmaps.Count)];
                    }
                    else
                    {
                        GroupedBeatmap? candidate = null;
                        int total = visibleBeatmaps.Count;

                        if (previouslyVisitedRandomBeatmaps.Count < total)
                        {
                            for (int probe = 0; probe < 8; probe++)
                            {
                                var randomBeatmap = visibleBeatmaps[RNG.Next(total)];
                                if (!previouslyVisitedRandomBeatmaps.Contains(randomBeatmap.Beatmap))
                                {
                                    candidate = randomBeatmap;
                                    break;
                                }
                            }
                        }

                        if (candidate != null)
                        {
                            beatmap = candidate;
                        }
                        else
                        {
                            notYetVisitedBeatmapsBuffer.Clear();
                            for (int i = 0; i < total; i++)
                            {
                                var b = visibleBeatmaps[i];
                                if (!previouslyVisitedRandomBeatmaps.Contains(b.Beatmap))
                                    notYetVisitedBeatmapsBuffer.Add(b);
                            }

                            if (notYetVisitedBeatmapsBuffer.Count == 0)
                            {
                                for (int i = 0; i < total; i++)
                                    previouslyVisitedRandomBeatmaps.Remove(visibleBeatmaps[i].Beatmap);

                                if (CurrentSelection is GroupedBeatmap current && total > 1)
                                {
                                    for (int i = 0; i < total; i++)
                                    {
                                        var b = visibleBeatmaps[i];
                                        if (!b.Beatmap.Equals(current.Beatmap))
                                            notYetVisitedBeatmapsBuffer.Add(b);
                                    }
                                }
                                else
                                {
                                    notYetVisitedBeatmapsBuffer.AddRange(visibleBeatmaps);
                                }
                            }

                            if (notYetVisitedBeatmapsBuffer.Count == 0)
                                return false;

                            beatmap = notYetVisitedBeatmapsBuffer[RNG.Next(notYetVisitedBeatmapsBuffer.Count)];
                        }
                    }

                    previouslyVisitedRandomBeatmaps.Add(beatmap.Beatmap);
                    break;
                }

                case RandomSelectAlgorithm.Random:
                    beatmap = visibleBeatmaps[RNG.Next(visibleBeatmaps.Count)];
                    break;

                default:
                    throw new ArgumentOutOfRangeException();
            }

            requestSelection(beatmap, instant: false);
            return true;
        }

        private bool nextRandomSet()
        {
            IReadOnlyList<GroupedBeatmapSet> visibleGroupedSets;

            if (ExpandedGroup != null && grouping.GroupItems.TryGetValue(ExpandedGroup, out var groupItems))
            {
                groupSetsBuffer.Clear();
                foreach (var item in groupItems)
                {
                    if (item.Model is GroupedBeatmapSet gs)
                        groupSetsBuffer.Add(gs);
                }
                visibleGroupedSets = groupSetsBuffer;
            }
            else
            {
                visibleGroupedSets = grouping.SetList;
            }

            if (visibleGroupedSets.Count == 0)
                return false;

            GroupedBeatmapSet set;

            switch (randomAlgorithm.Value)
            {
                case RandomSelectAlgorithm.RandomPermutation:
                {
                    if (previouslyVisitedRandomBeatmaps.Count == 0)
                    {
                        set = visibleGroupedSets[RNG.Next(visibleGroupedSets.Count)];
                    }
                    else
                    {
                        visitedSetsBuffer.Clear();
                        foreach (var b in previouslyVisitedRandomBeatmaps)
                        {
                            if (b.BeatmapSet != null)
                                visitedSetsBuffer.Add(b.BeatmapSet);
                        }

                        GroupedBeatmapSet? candidate = null;
                        int total = visibleGroupedSets.Count;

                        if (visitedSetsBuffer.Count < total)
                        {
                            for (int probe = 0; probe < 8; probe++)
                            {
                                var randomSet = visibleGroupedSets[RNG.Next(total)];
                                if (!visitedSetsBuffer.Contains(randomSet.BeatmapSet))
                                {
                                    candidate = randomSet;
                                    break;
                                }
                            }
                        }

                        if (candidate != null)
                        {
                            set = candidate;
                        }
                        else
                        {
                            notYetVisitedSetsBuffer.Clear();
                            for (int i = 0; i < total; i++)
                            {
                                var s = visibleGroupedSets[i];
                                if (!visitedSetsBuffer.Contains(s.BeatmapSet))
                                    notYetVisitedSetsBuffer.Add(s);
                            }

                            if (notYetVisitedSetsBuffer.Count == 0)
                            {
                                for (int i = 0; i < total; i++)
                                {
                                    var bms = visibleGroupedSets[i].BeatmapSet.Beatmaps;
                                    for (int j = 0; j < bms.Count; j++)
                                        previouslyVisitedRandomBeatmaps.Remove(bms[j]);
                                }
                                if (CurrentSelection is GroupedBeatmap groupedBeatmap && total > 1)
                                {
                                    for (int i = 0; i < total; i++)
                                    {
                                        var s = visibleGroupedSets[i];
                                        if (!s.BeatmapSet.Equals(groupedBeatmap.Beatmap.BeatmapSet))
                                            notYetVisitedSetsBuffer.Add(s);
                                    }
                                }
                                else
                                {
                                    notYetVisitedSetsBuffer.AddRange(visibleGroupedSets);
                                }
                            }

                            if (notYetVisitedSetsBuffer.Count == 0)
                                return false;

                            set = notYetVisitedSetsBuffer[RNG.Next(notYetVisitedSetsBuffer.Count)];
                        }
                    }
                    break;
                }

                case RandomSelectAlgorithm.Random:
                    set = visibleGroupedSets[RNG.Next(visibleGroupedSets.Count)];
                    break;

                default:
                    throw new ArgumentOutOfRangeException();
            }

            selectRecommendedDifficultyForBeatmapSet(set);
            return true;
        }

        public bool PreviousRandom()
        {
            var carouselItems = GetCarouselItems();

            if (carouselItems == null || carouselItems.Count == 0)
                return false;

            while (randomHistory.Count > 0)
            {
                var previousBeatmap = randomHistory[^1];
                randomHistory.RemoveAt(randomHistory.Count - 1);

                CarouselItem? previousBeatmapItem = null;

                if (grouping.ItemMap.TryGetValue(previousBeatmap, out var mapping))
                {
                    previousBeatmapItem = mapping.item;
                }
                else
                {
                    bool matchedGroup = false;

                    for (int i = 0; i < carouselItems.Count; i++)
                    {
                        var item = carouselItems[i];
                        if (item.Model is GroupedBeatmap gb && gb.Beatmap.Equals(previousBeatmap.Beatmap))
                        {
                            bool matchesGroup = gb.Group == previousBeatmap.Group;
                            if (previousBeatmapItem == null || (!matchedGroup && matchesGroup))
                            {
                                previousBeatmapItem = item;
                                matchedGroup = matchesGroup;
                                if (matchedGroup)
                                    break;
                            }
                        }
                    }
                }

                if (previousBeatmapItem == null)
                    return false;

                if (CurrentSelection is GroupedBeatmap groupedBeatmap)
                {
                    if (randomAlgorithm.Value == RandomSelectAlgorithm.RandomPermutation)
                        previouslyVisitedRandomBeatmaps.Remove(groupedBeatmap.Beatmap);

                    if (CurrentSelectionItem == null)
                        playSpinSample(0);
                    else
                        playSpinSample(visiblePanelCountBetweenItems(previousBeatmapItem, CurrentSelectionItem));
                }

                IsRandomNavigation = true;
                requestSelection((GroupedBeatmap)previousBeatmapItem.Model, instant: false);
                return true;
            }

            return false;
        }

        private double visiblePanelCountBetweenItems(CarouselItem item1, CarouselItem item2) => Math.Ceiling(Math.Abs(item1.CarouselYPosition - item2.CarouselYPosition) / PanelBeatmapSet.HEIGHT);

        private void playSpinSample(double distance)
        {
            var chan = spinSample?.GetChannel();

            if (chan != null)
            {
                chan.Frequency.Value = 1f + Math.Clamp(distance / 200, 0, 1);
                chan.Play();
            }

            randomSelectSample?.Play();
        }

        #endregion
    }

    /// <summary>
    /// Defines a grouping header for a set of carousel items.
    /// </summary>
    public record GroupDefinition
    {
        /// <summary>
        /// The order of this group in the carousel, sorted using ascending order.
        /// </summary>
        public int Order { get; }

        /// <summary>
        /// The title of this group.
        /// </summary>
        public LocalisableString Title { get; }

        private readonly string uncasedTitle;

        internal string UncasedTitle => uncasedTitle;

        public GroupDefinition(int order, LocalisableString title)
        {
            Order = order;
            Title = title;
            uncasedTitle = title.ToLower().GetLocalised(LocalisationParameters.DEFAULT);
        }

        public virtual bool Equals(GroupDefinition? other) => ReferenceEquals(this, other) || (other != null && uncasedTitle == other.uncasedTitle);

        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(uncasedTitle);
    }

    /// <summary>
    /// Defines a grouping header for a set of carousel items grouped by star difficulty.
    /// </summary>
    public record StarDifficultyGroupDefinition(int Order, LocalisableString Title, StarDifficulty Difficulty) : GroupDefinition(Order, Title);

    /// <summary>
    /// Defines a grouping header for a set of carousel items grouped by achieved rank.
    /// </summary>
    public record RankDisplayGroupDefinition(ScoreRank Rank) : GroupDefinition(-(int)Rank, Rank.GetLocalisableDescription());

    /// <summary>
    /// Defines a grouping header for a set of carousel items grouped by ranked status.
    /// </summary>
    public record RankedStatusGroupDefinition(int Order, BeatmapOnlineStatus Status) : GroupDefinition(Order, Status.GetLocalisableDescription());

    /// <summary>
    /// Used to represent a portion of a <see cref="BeatmapSetInfo"/> under a <see cref="GroupDefinition"/>.
    /// The purpose of this model is to support splitting beatmap sets apart when the active grouping mode demands it.
    /// </summary>
    public record GroupedBeatmapSet([UsedImplicitly] GroupDefinition? Group, BeatmapSetInfo BeatmapSet)
    {
        private readonly int cachedHashCode = HashCode.Combine(Group, BeatmapSet);

        public static GroupedBeatmapSet Create(GroupDefinition? group, BeatmapSetInfo set)
        {
            if (group == null)
                return set.CachedUngroupedModel ??= new GroupedBeatmapSet(null, set);

            var cached = set.CachedGroupedModel;
            if (cached != null && (ReferenceEquals(cached.Group, group) || (cached.Group != null && cached.Group.Order == group.Order && cached.Group.Equals(group))))
                return cached;

            return set.CachedGroupedModel = new GroupedBeatmapSet(group, set);
        }

        public virtual bool Equals(GroupedBeatmapSet? other)
        {
            if (ReferenceEquals(this, other)) return true;
            if (other is null || cachedHashCode != other.cachedHashCode) return false;
            return EqualityComparer<GroupDefinition?>.Default.Equals(Group, other.Group) && BeatmapSet.Equals(other.BeatmapSet);
        }

        public override int GetHashCode() => cachedHashCode;
    }

    /// <summary>
    /// Used to represent a <see cref="Beatmap"/> under a <see cref="GroupDefinition"/>.
    /// The purpose of this model is to support showing multiple copies of a beatmap, which can occur if a beatmap appears in multiple groups
    /// (most prominently, collections group mode).
    /// </summary>
    public record GroupedBeatmap(GroupDefinition? Group, BeatmapInfo Beatmap)
    {
        private readonly int cachedHashCode = HashCode.Combine(Group, Beatmap);

        public static GroupedBeatmap Create(GroupDefinition? group, BeatmapInfo beatmap)
        {
            if (group == null)
                return beatmap.CachedUngroupedModel ??= new GroupedBeatmap(null, beatmap);

            var cached = beatmap.CachedGroupedModel;
            if (cached != null && (ReferenceEquals(cached.Group, group) || (cached.Group != null && cached.Group.Order == group.Order && cached.Group.Equals(group))))
                return cached;

            return beatmap.CachedGroupedModel = new GroupedBeatmap(group, beatmap);
        }

        public virtual bool Equals(GroupedBeatmap? other)
        {
            if (ReferenceEquals(this, other)) return true;
            if (other is null || cachedHashCode != other.cachedHashCode) return false;
            return EqualityComparer<GroupDefinition?>.Default.Equals(Group, other.Group) && Beatmap.Equals(other.Beatmap);
        }

        public override int GetHashCode() => cachedHashCode;
    }
}
