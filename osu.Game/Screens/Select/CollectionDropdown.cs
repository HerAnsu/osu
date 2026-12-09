// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;
using osuTK;
using Realms;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// A dropdown to select the collection to be used to filter results.
    /// </summary>
    public partial class CollectionDropdown : ShearedDropdown<CollectionFilterMenuItem> // TODO: partial class under FilterControl?
    {
        /// <summary>
        /// Whether to show the "manage collections..." menu item in the dropdown.
        /// </summary>
        protected virtual bool ShowManageCollectionsItem => true;

        private readonly BindableList<CollectionFilterMenuItem> filters = new BindableList<CollectionFilterMenuItem>();
        private readonly Bindable<string> configCollectionFilter = new Bindable<string>();

        [Resolved]
        private ManageCollectionsDialog? manageCollectionsDialog { get; set; }

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        private IDisposable? realmSubscription;

        private readonly CollectionFilterMenuItem allBeatmapsItem = new AllBeatmapsCollectionFilterMenuItem();

        public CollectionDropdown()
            : base(CollectionsStrings.Collection)
        {
            ItemSource = filters;

            Current.Value = allBeatmapsItem;
            AlwaysShowSearchBar = true;
        }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager configManager)
        {
            configManager.BindWith(OsuSetting.SongSelectCollectionFilter, configCollectionFilter);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            realmSubscription = realm.RegisterForNotifications(r => r.All<BeatmapCollection>().OrderBy(c => c.Name), collectionsChanged);

            Current.BindValueChanged(selectionChanged);
        }

        private void collectionsChanged(IRealmCollection<BeatmapCollection> collections, ChangeSet? changes)
        {
            if (changes == null)
            {
                filters.Clear();
                filters.Add(allBeatmapsItem);
                for (int i = 0; i < collections.Count; i++)
                    filters.Add(new CollectionFilterMenuItem(collections[i].ToLive(realm)));
                if (ShowManageCollectionsItem)
                    filters.Add(new ManageCollectionsFilterMenuItem());

                CollectionFilterMenuItem? matched = null;
                if (Guid.TryParse(configCollectionFilter.Value, out var parsedGuid))
                {
                    for (int i = 0; i < filters.Count; i++)
                    {
                        if (filters[i].Collection?.ID == parsedGuid)
                        {
                            matched = filters[i];
                            break;
                        }
                    }
                }

                Current.Value = matched ?? allBeatmapsItem;
            }
            else
            {
                int[] deleted = changes.DeletedIndices;
                for (int idx = deleted.Length - 1; idx >= 0; idx--)
                    filters.RemoveAt(deleted[idx] + 1);

                int[] inserted = changes.InsertedIndices;
                for (int idx = 0; idx < inserted.Length; idx++)
                {
                    int i = inserted[idx];
                    filters.Insert(i + 1, new CollectionFilterMenuItem(collections[i].ToLive(realm)));
                }

                var selectedItem = SelectedItem?.Value;
                int[] modified = changes.NewModifiedIndices;

                for (int idx = 0; idx < modified.Length; idx++)
                {
                    int i = modified[idx];
                    var updatedItem = collections[i];

                    // This is responsible for updating the state of the +/- button and the collection's name.
                    // TODO: we can probably make the menu items update with changes to avoid this.
                    filters.RemoveAt(i + 1);
                    filters.Insert(i + 1, new CollectionFilterMenuItem(updatedItem.ToLive(realm)));

                    if (updatedItem.ID == selectedItem?.Collection?.ID)
                    {
                        Guid targetId = selectedItem.Collection.ID;
                        // This current update and schedule is required to work around dropdown headers not updating text even when the selected item
                        // changes. It's not great but honestly the whole dropdown menu structure isn't great. This needs to be fixed, but I'll issue
                        // a warning that it's going to be a frustrating journey.
                        Current.Value = allBeatmapsItem;
                        Schedule(() =>
                        {
                            // current may have changed before the scheduled call is run.
                            if (Current.Value != allBeatmapsItem)
                                return;

                            CollectionFilterMenuItem? found = null;
                            for (int j = 0; j < filters.Count; j++)
                            {
                                if (filters[j].Collection?.ID == targetId)
                                {
                                    found = filters[j];
                                    break;
                                }
                            }

                            Current.Value = found ?? filters[0];
                        });

                        break;
                    }
                }
            }
        }

        private void selectionChanged(ValueChangedEvent<CollectionFilterMenuItem> filter)
        {
            // May be null during .Clear().
            if (filter.NewValue.IsNull())
                return;

            switch (filter.NewValue)
            {
                case ManageCollectionsFilterMenuItem:
                    // Never select the manage collection filter - rollback to the previous filter.
                    // This is done after the above since it is important that bindable is unbound from OldValue, which is lost after forcing it back to the old value.
                    Current.Value = filter.OldValue;
                    manageCollectionsDialog?.Show();
                    break;

                case CollectionFilterMenuItem collectionMenuItem when collectionMenuItem.Collection != null:
                    configCollectionFilter.Value = collectionMenuItem.Collection.PerformRead(c => c.ID.ToString());
                    break;

                case AllBeatmapsCollectionFilterMenuItem:
                    configCollectionFilter.Value = string.Empty;
                    break;
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            realmSubscription?.Dispose();
        }

        protected override LocalisableString GenerateItemText(CollectionFilterMenuItem item) => item.CollectionName;

        protected sealed override DropdownMenu CreateMenu() => CreateCollectionMenu();

        protected virtual ShearedCollectionDropdownMenu CreateCollectionMenu() => new ShearedCollectionDropdownMenu();

        protected partial class ShearedCollectionDropdownMenu : ShearedDropdownMenu
        {
            private readonly Func<bool> isMenuOpenFunc;

            public ShearedCollectionDropdownMenu()
            {
                isMenuOpenFunc = () => State == MenuState.Open;
                MaxHeight = 200;
                StateChanged += state =>
                {
                    if (state == MenuState.Open)
                    {
                        for (int i = 0; i < ItemsContainer.Count; i++)
                        {
                            if (ItemsContainer[i] is DrawableCollectionMenuItem item)
                                item.UpdateCollectionStatusIfDirty();
                        }
                    }
                };
            }

            protected override DrawableDropdownMenuItem CreateDrawableDropdownMenuItem(MenuItem item) => new DrawableCollectionMenuItem(item, isMenuOpenFunc)
            {
                BackgroundColourHover = HoverColour,
                BackgroundColourSelected = SelectionColour
            };
        }

        protected partial class DrawableCollectionMenuItem : ShearedDropdownMenu.ShearedMenuItem
        {
            private IconButton addOrRemoveButton = null!;

            private bool beatmapInCollection;

            private readonly Live<BeatmapCollection>? collection;
            private readonly Func<bool>? isMenuOpen;
            private bool isDirty = true;

            [Resolved]
            private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

            public DrawableCollectionMenuItem(MenuItem item, Func<bool>? isMenuOpen = null)
                : base(item)
            {
                collection = ((DropdownMenuItem<CollectionFilterMenuItem>)item).Value.Collection;
                this.isMenuOpen = isMenuOpen;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                AddInternal(addOrRemoveButton = new NoFocusChangeIconButton
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    Shear = -OsuGame.SHEAR,
                    X = -OsuScrollContainer.SCROLL_BAR_WIDTH,
                    Scale = new Vector2(0.65f),
                    Action = addOrRemove,
                });
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                if (collection != null)
                {
                    beatmap.BindValueChanged(_ =>
                    {
                        isDirty = true;

                        if (isMenuOpen?.Invoke() == true || IsPresent)
                            UpdateCollectionStatusIfDirty();
                    }, true);
                }

                updateButtonVisibility();
            }

            public void UpdateCollectionStatusIfDirty()
            {
                if (!isDirty || collection == null)
                    return;

                isDirty = false;

                beatmapInCollection = collection.PerformRead(c => c.BeatmapMD5Hashes.Contains(beatmap.Value.BeatmapInfo.MD5Hash));

                addOrRemoveButton.Enabled.Value = !beatmap.IsDefault;
                addOrRemoveButton.Icon = beatmapInCollection ? FontAwesome.Solid.MinusSquare : FontAwesome.Solid.PlusSquare;
                addOrRemoveButton.TooltipText = beatmapInCollection ? CollectionsStrings.RemoveSelectedBeatmap : CollectionsStrings.AddSelectedBeatmap;

                updateButtonVisibility();
            }

            protected override bool OnHover(HoverEvent e)
            {
                UpdateCollectionStatusIfDirty();
                updateButtonVisibility();
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                updateButtonVisibility();
                base.OnHoverLost(e);
            }

            protected override void OnSelectChange()
            {
                base.OnSelectChange();
                updateButtonVisibility();
            }

            private void updateButtonVisibility()
            {
                if (collection == null)
                    addOrRemoveButton.Alpha = 0;
                else
                    addOrRemoveButton.Alpha = IsHovered || IsPreSelected || beatmapInCollection ? 1 : 0;
            }

            private void addOrRemove()
            {
                Debug.Assert(collection != null);

                Task.Run(() => collection.PerformWrite(c =>
                {
                    if (!c.BeatmapMD5Hashes.Remove(beatmap.Value.BeatmapInfo.MD5Hash))
                        c.BeatmapMD5Hashes.Add(beatmap.Value.BeatmapInfo.MD5Hash);
                })).ContinueWith(_ => Schedule(() =>
                {
                    isDirty = true;
                    UpdateCollectionStatusIfDirty();
                }));
            }

            protected override Drawable CreateContent() => (Content)base.CreateContent();

            private partial class NoFocusChangeIconButton : IconButton
            {
                public override bool ChangeFocusOnClick => false;
            }
        }
    }
}
