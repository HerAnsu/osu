// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Timing;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Overlays;
using osu.Game.Screens.Edit.Components.Menus;

namespace osu.Game.Screens.Edit
{
    public partial class BookmarkController : Component, IKeyBindingHandler<GlobalAction>
    {
        /// <summary>
        /// Bookmarks menu item (with submenu containing options). Should be added to the <see cref="Editor"/>'s global menu.
        /// </summary>
        public EditorMenuItem Menu { get; private set; }

        [Resolved]
        private EditorClock clock { get; set; } = null!;

        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        [Resolved]
        private IDialogOverlay? dialogOverlay { get; set; }

        internal readonly BindableList<int> Bookmarks = new BindableList<int>();
        private BindableList<int> bookmarks => Bookmarks;

        private readonly EditorMenuItem removeBookmarkMenuItem;
        private readonly EditorMenuItem seekToPreviousBookmarkMenuItem;
        private readonly EditorMenuItem seekToNextBookmarkMenuItem;
        private readonly EditorMenuItem resetBookmarkMenuItem;

        public BookmarkController()
        {
            Menu = new EditorMenuItem(EditorStrings.Bookmarks)
            {
                Items = new MenuItem[]
                {
                    new EditorMenuItem(EditorStrings.AddBookmark, MenuItemType.Standard, addBookmarkAtCurrentTime)
                    {
                        Hotkey = new Hotkey(GlobalAction.EditorAddBookmark),
                    },
                    removeBookmarkMenuItem = new EditorMenuItem(EditorStrings.RemoveClosestBookmark, MenuItemType.Destructive, removeClosestBookmark)
                    {
                        Hotkey = new Hotkey(GlobalAction.EditorRemoveClosestBookmark)
                    },
                    seekToPreviousBookmarkMenuItem = new EditorMenuItem(EditorStrings.SeekToPreviousBookmark, MenuItemType.Standard, () => seekBookmark(-1))
                    {
                        Hotkey = new Hotkey(GlobalAction.EditorSeekToPreviousBookmark)
                    },
                    seekToNextBookmarkMenuItem = new EditorMenuItem(EditorStrings.SeekToNextBookmark, MenuItemType.Standard, () => seekBookmark(1))
                    {
                        Hotkey = new Hotkey(GlobalAction.EditorSeekToNextBookmark)
                    },
                    resetBookmarkMenuItem = new EditorMenuItem(EditorStrings.ResetBookmarks, MenuItemType.Destructive, () => dialogOverlay?.Push(new BookmarkResetDialog(editorBeatmap)))
                }
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            bookmarks.BindTo(editorBeatmap.Bookmarks);
        }

        private bool? lastHasAnyBookmark;
        private bool? lastHasBookmarkCloseEnough;

        protected override void Update()
        {
            base.Update();

            bool hasAnyBookmark = bookmarks.Count > 0;
            bool hasBookmarkCloseEnoughForDeletion = hasAnyBookmark && HasBookmarkCloseEnough(clock.CurrentTimeAccurate);

            if (lastHasAnyBookmark != hasAnyBookmark)
            {
                lastHasAnyBookmark = hasAnyBookmark;
                seekToPreviousBookmarkMenuItem.Action.Disabled = !hasAnyBookmark;
                seekToNextBookmarkMenuItem.Action.Disabled = !hasAnyBookmark;
                resetBookmarkMenuItem.Action.Disabled = !hasAnyBookmark;
            }

            if (lastHasBookmarkCloseEnough != hasBookmarkCloseEnoughForDeletion)
            {
                lastHasBookmarkCloseEnough = hasBookmarkCloseEnoughForDeletion;
                removeBookmarkMenuItem.Action.Disabled = !hasBookmarkCloseEnoughForDeletion;
            }
        }

        private void addBookmarkAtCurrentTime()
        {
            if (!double.IsFinite(clock.CurrentTimeAccurate))
                return;

            int bookmark = Math.Max(0, (int)clock.CurrentTimeAccurate);
            int idx = bookmarks.BinarySearch(bookmark);
            if (idx < 0)
                bookmarks.Insert(~idx, bookmark);
        }

        private void removeClosestBookmark()
        {
            if (removeBookmarkMenuItem.Action.Disabled || bookmarks.Count == 0 || !double.IsFinite(clock.CurrentTimeAccurate))
                return;

            int closestBookmark = FindClosestBookmark(clock.CurrentTimeAccurate);
            bookmarks.Remove(closestBookmark);
        }

        private void seekBookmark(int direction)
        {
            if (bookmarks.Count == 0 || !double.IsFinite(clock.CurrentTimeAccurate))
                return;

            // In the case of a backwards seek while playing, it can be hard to jump before a bookmark.
            // Adding some lenience here makes it more user-friendly.
            double seekLenience = clock.IsRunning ? 1000 * ((IAdjustableClock)clock).Rate : 0;

            int? targetBookmark = direction < 1
                ? FindPreviousBookmark(clock.CurrentTimeAccurate - seekLenience)
                : FindNextBookmark(clock.CurrentTimeAccurate);

            if (targetBookmark != null)
                clock.SeekSmoothlyTo(targetBookmark.Value);
        }


        internal bool HasBookmarkCloseEnough(double currentTime, double threshold = 2000)
        {
            if (bookmarks.Count == 0 || !double.IsFinite(currentTime))
                return false;

            int target = (int)Math.Round(currentTime);
            int idx = bookmarks.BinarySearch(target);

            if (idx >= 0)
                return true;

            idx = ~idx;

            if (idx < bookmarks.Count && Math.Abs(bookmarks[idx] - currentTime) < threshold)
                return true;

            if (idx > 0 && Math.Abs(bookmarks[idx - 1] - currentTime) < threshold)
                return true;

            return false;
        }

        internal int FindClosestBookmark(double currentTime)
        {
            int target = (int)Math.Round(currentTime);
            int idx = bookmarks.BinarySearch(target);

            if (idx >= 0)
                return bookmarks[idx];

            idx = ~idx;

            if (idx == 0)
                return bookmarks[0];

            if (idx >= bookmarks.Count)
                return bookmarks[bookmarks.Count - 1];

            int prev = bookmarks[idx - 1];
            int next = bookmarks[idx];
            return Math.Abs(prev - currentTime) <= Math.Abs(next - currentTime) ? prev : next;
        }

        internal int? FindPreviousBookmark(double threshold)
        {
            int low = 0;
            int high = bookmarks.Count - 1;
            int found = -1;

            while (low <= high)
            {
                int mid = low + ((high - low) >> 1);

                if (bookmarks[mid] < threshold)
                {
                    found = mid;
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            return found >= 0 ? bookmarks[found] : null;
        }

        internal int? FindNextBookmark(double threshold)
        {
            int low = 0;
            int high = bookmarks.Count - 1;
            int found = -1;

            while (low <= high)
            {
                int mid = low + ((high - low) >> 1);

                if (bookmarks[mid] > threshold)
                {
                    found = mid;
                    high = mid - 1;
                }
                else
                {
                    low = mid + 1;
                }
            }

            return found >= 0 ? bookmarks[found] : null;
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            switch (e.Action)
            {
                case GlobalAction.EditorSeekToPreviousBookmark:
                    seekBookmark(-1);
                    return true;

                case GlobalAction.EditorSeekToNextBookmark:
                    seekBookmark(1);
                    return true;
            }

            if (e.Repeat)
                return false;

            switch (e.Action)
            {
                case GlobalAction.EditorAddBookmark:
                    addBookmarkAtCurrentTime();
                    return true;

                case GlobalAction.EditorRemoveClosestBookmark:
                    removeClosestBookmark();
                    return true;
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            bookmarks.UnbindAll();
        }
    }
}
