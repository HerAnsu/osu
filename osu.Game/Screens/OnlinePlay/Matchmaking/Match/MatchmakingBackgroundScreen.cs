// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Game.Graphics.Textures;
using osu.Game.Overlays;

namespace osu.Game.Screens.OnlinePlay.Matchmaking.Match
{
    public partial class MatchmakingBackgroundScreen : BackgroundScreen
    {
        private readonly OverlayColourProvider colourProvider;
        private Sprite? backgroundSprite;

        public MatchmakingBackgroundScreen(OverlayColourProvider colourProvider)
        {
            this.colourProvider = colourProvider;
        }

        [BackgroundDependencyLoader]
        private void load(LargeTextureStore textures)
        {
            InternalChild = backgroundSprite = new Sprite
            {
                RelativeSizeAxes = Axes.Both,
                Texture = textures.Get("Backgrounds/bg1"),
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                FillMode = FillMode.Fill,
                Colour = colourProvider.Dark2
            };
        }

        protected override void Dispose(bool isDisposing)
        {
            if (backgroundSprite != null)
            {
                var oldTexture = backgroundSprite.Texture;
                backgroundSprite.Texture = null;
                RetainingLargeTextureStore.DisposeIfRefCounted(oldTexture);
            }

            base.Dispose(isDisposing);
        }
    }
}
