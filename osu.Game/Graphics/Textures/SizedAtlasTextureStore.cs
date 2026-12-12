// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Runtime.CompilerServices;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;

namespace osu.Game.Graphics.Textures
{
    /// <summary>
    /// A <see cref="TextureStore"/> that configures its internal <see cref="TextureAtlas"/> to use
    /// a larger backing texture size (clamped to the renderer's <see cref="IRenderer.MaxTextureSize"/>),
    /// reducing atlas overflows, batch breaks, and atlas-bypassing fallbacks on modern GPUs.
    /// </summary>
    public class SizedAtlasTextureStore : TextureStore
    {
        public SizedAtlasTextureStore(
            IRenderer renderer,
            IResourceStore<TextureUpload>? store = null,
            TextureFilteringMode filteringMode = TextureFilteringMode.Linear,
            bool manualMipmaps = false,
            float scaleAdjust = 2,
            int atlasSize = 2048)
            : base(renderer, store, useAtlas: false, filteringMode, manualMipmaps, scaleAdjust)
        {
            int clampedSize = Math.Min(atlasSize, Math.Max(1, renderer.MaxTextureSize));
            Atlas = new TextureAtlas(renderer, clampedSize, clampedSize, manualMipmaps, filteringMode);
        }
    }

    /// <summary>
    /// A <see cref="FontStore"/> backed by a larger <see cref="TextureAtlas"/>
    /// (clamped to the renderer's <see cref="IRenderer.MaxTextureSize"/>) to minimise
    /// font glyph atlas resets and upload queue backlogs.
    /// </summary>
    public class SizedAtlasFontStore : FontStore
    {
        public SizedAtlasFontStore(
            IRenderer renderer,
            IResourceStore<TextureUpload>? store = null,
            float scaleAdjust = 100,
            Storage? cacheStorage = null,
            TextureFilteringMode filteringMode = TextureFilteringMode.Linear,
            int atlasSize = 2048)
            : base(renderer, store, scaleAdjust)
        {
            if (cacheStorage != null)
                fontStoreCacheStorage(this) = cacheStorage;

            int clampedSize = Math.Min(atlasSize, Math.Max(1, renderer.MaxTextureSize));
            Atlas = new TextureAtlas(renderer, clampedSize, clampedSize, false, filteringMode);
        }

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "cacheStorage")]
        private static extern ref Storage? fontStoreCacheStorage(FontStore store);
    }
}
