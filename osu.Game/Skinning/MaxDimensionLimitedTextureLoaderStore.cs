// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Game.Beatmaps;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace osu.Game.Skinning
{
    public class MaxDimensionLimitedTextureLoaderStore : IResourceStore<TextureUpload>
    {
        private readonly IResourceStore<TextureUpload>? textureStore;

        public MaxDimensionLimitedTextureLoaderStore(IResourceStore<TextureUpload>? textureStore)
        {
            this.textureStore = textureStore;
        }

        public void Dispose()
        {
            textureStore?.Dispose();
        }

        public TextureUpload Get(string name)
        {
            var textureUpload = textureStore?.Get(name);

            // NRT not enabled on framework side classes (IResourceStore / TextureLoaderStore), welp.
            if (textureUpload == null)
                return null!;

            return limitTextureUploadSize(textureUpload);
        }

        public async Task<TextureUpload> GetAsync(string name, CancellationToken cancellationToken = new CancellationToken())
        {
            // NRT not enabled on framework side classes (IResourceStore / TextureLoaderStore), welp.
            if (textureStore == null)
                return null!;

            var textureUpload = await textureStore.GetAsync(name, cancellationToken).ConfigureAwait(false);

            if (textureUpload == null)
                return null!;

            cancellationToken.ThrowIfCancellationRequested();
            return limitTextureUploadSize(textureUpload);
        }

        private TextureUpload limitTextureUploadSize(TextureUpload textureUpload)
        {
            // So there's a thing where some users have taken it upon themselves to create skin elements of insane dimensions.
            // To the point where GPUs cannot load the textures (along with most image editor apps).
            // To work around this, let's look out for any stupid images and shrink them down into a usable size.
            const int max_supported_texture_size = 8192;

            int width = textureUpload.Width;
            int height = textureUpload.Height;

            if (height > max_supported_texture_size || width > max_supported_texture_size)
            {
                try
                {
                    int targetWidth = Math.Min(width, max_supported_texture_size);
                    int targetHeight = Math.Min(height, max_supported_texture_size);

                    var downscaled = new Image<Rgba32>(targetWidth, targetHeight);
                    if (downscaled.DangerousTryGetSinglePixelMemory(out var destMemory))
                    {
                        BeatmapPanelBackgroundTextureLoaderStore.DownsampleToSpan(textureUpload.Data, width, height, destMemory.Span, targetWidth, targetHeight);
                        return new TextureUpload(downscaled);
                    }

                    downscaled.Dispose();
                    var fallback = Image.LoadPixelData(textureUpload.Data, width, height);
                    fallback.Mutate(i => i.Resize(new Size(targetWidth, targetHeight)));
                    return new TextureUpload(fallback);
                }
                finally
                {
                    textureUpload.Dispose();
                }
            }

            return textureUpload;
        }

        public Stream? GetStream(string name) => textureStore?.GetStream(name);

        public IEnumerable<string> GetAvailableResources() => textureStore?.GetAvailableResources() ?? Array.Empty<string>();
    }
}
