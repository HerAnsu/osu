// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Input.Events;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Cursor;
using osu.Game.Localisation;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osuTK;

namespace osu.Game.Users.Drawables
{
    public partial class ClickableAvatar : OsuClickableContainer, IHasCustomTooltip<APIUser?>
    {
        public ITooltip<APIUser?> GetCustomTooltip() => showCardOnHover ? new UserCardTooltip() : new NoCardTooltip();

        public APIUser? TooltipContent { get; private set; }

        private APIUser user = null!;

        public APIUser? User
        {
            get => user;
            set
            {
                var normalized = value ?? new GuestUser();
                if (sameAvatarUser(user, normalized))
                    return;

                user = normalized;
                TooltipContent = user;
                Action = user.Id != APIUser.SYSTEM_USER_ID ? openProfile : null;

                if (LoadState >= osu.Framework.Graphics.LoadState.Ready)
                    loadAvatar();
            }
        }

        private readonly bool showCardOnHover;
        private CancellationTokenSource? avatarLoadCancellation;

        [Resolved]
        private OsuGame? game { get; set; }

        /// <summary>
        /// A clickable avatar for the specified user, with UI sounds included.
        /// </summary>
        /// <param name="user">The user. A null value will get a placeholder avatar.</param>
        /// <param name="showCardOnHover">If set to true, the <see cref="UserGridPanel"/> will be shown for the tooltip</param>
        public ClickableAvatar(APIUser? user = null, bool showCardOnHover = false)
        {
            this.showCardOnHover = showCardOnHover;
            User = user;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            loadAvatar();
        }

        private void loadAvatar()
        {
            avatarLoadCancellation?.Cancel();
            avatarLoadCancellation?.Dispose();
            avatarLoadCancellation = new CancellationTokenSource();

            Clear();

            LoadComponentAsync(new DrawableAvatar(user), avatar =>
            {
                Child = avatar;
            }, cancellation: avatarLoadCancellation.Token);
        }

        private static bool sameAvatarUser(APIUser? a, APIUser b)
        {
            if (ReferenceEquals(a, b))
                return true;

            if (a == null)
                return false;

            return a.Id == b.Id
                   && string.Equals(a.AvatarUrl, b.AvatarUrl, StringComparison.Ordinal)
                   && string.Equals(a.Username, b.Username, StringComparison.Ordinal);
        }

        private void openProfile()
        {
            if (user.Id > 1 || !string.IsNullOrEmpty(user.Username))
                game?.ShowUser(user);
        }

        protected override void Dispose(bool isDisposing)
        {
            avatarLoadCancellation?.Cancel();
            avatarLoadCancellation?.Dispose();
            avatarLoadCancellation = null;
            base.Dispose(isDisposing);
        }

        protected override bool OnClick(ClickEvent e)
        {
            if (!Enabled.Value)
                return false;

            return base.OnClick(e);
        }

        public partial class NoCardTooltip : VisibilityContainer, ITooltip<APIUser?>
        {
            private readonly OsuTooltipContainer.OsuTooltip tooltip;

            public NoCardTooltip()
            {
                tooltip = new OsuTooltipContainer.OsuTooltip();
                tooltip.SetContent(ContextMenuStrings.ViewProfile);
                Child = tooltip;
            }

            protected override void PopIn() => tooltip.Show();
            protected override void PopOut() => tooltip.Hide();

            public void Move(Vector2 pos) => Position = pos;

            public void SetContent(APIUser? content)
            {
            }
        }
    }
}
