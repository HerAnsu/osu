// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;

namespace osu.Game.Skinning
{
    public class MaxDimensionLimitedTextureLoaderStore : IResourceStore<TextureUpload>
    {
        public const int DEFAULT_MAX_DIMENSION = 8192;

        private readonly IResourceStore<TextureUpload>? textureStore;
        private readonly int maxDimension;

        public MaxDimensionLimitedTextureLoaderStore(IResourceStore<TextureUpload>? textureStore, int maxDimension = DEFAULT_MAX_DIMENSION)
        {
            this.textureStore = textureStore;
            this.maxDimension = maxDimension;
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

            return await Task.Run(() => limitTextureUploadSize(textureUpload), cancellationToken).ConfigureAwait(false);
        }

        private TextureUpload limitTextureUploadSize(TextureUpload textureUpload)
        {
            int width = textureUpload.Width;
            int height = textureUpload.Height;

            if (width <= 0 || height <= 0)
                return textureUpload;

            // Constrain oversized images down into a usable size, preserving original aspect ratio proportionally.
            if (height > maxDimension || width > maxDimension)
            {
                var image = Image.LoadPixelData(textureUpload.Data, width, height);

                // The original texture upload will no longer be returned or used.
                textureUpload.Dispose();

                float scale = Math.Min((float)maxDimension / width, (float)maxDimension / height);
                int targetWidth = Math.Max(1, (int)Math.Round(width * scale));
                int targetHeight = Math.Max(1, (int)Math.Round(height * scale));

                image.Mutate(i => i.Resize(targetWidth, targetHeight, KnownResamplers.Bicubic));

                return new TextureUpload(image);
            }

            return textureUpload;
        }

        public Stream? GetStream(string name) => textureStore?.GetStream(name);

        public IEnumerable<string> GetAvailableResources() => textureStore?.GetAvailableResources() ?? Array.Empty<string>();
    }
}
