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
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace osu.Game.Beatmaps
{
    // Implementation of this class is based off of `MaxDimensionLimitedTextureLoaderStore`.
    // If issues are found it's worth checking to make sure similar issues exist there.
    public class BeatmapPanelBackgroundTextureLoaderStore : IResourceStore<TextureUpload>
    {
        // The aspect ratio of SetPanelBackground at its maximum size (very tall window).
        private const float minimum_display_ratio = 512 / 80f;

        // The maximum width for beatmap carousel panel textures. Panels are displayed at ~500-1000px width;
        // downscaling to 1024px preserves full retina fidelity while cutting VRAM usage and PCIe transfer by up to 93%.
        public const int MAX_PANEL_WIDTH = 1024;

        private readonly IResourceStore<TextureUpload>? textureStore;

        public BeatmapPanelBackgroundTextureLoaderStore(IResourceStore<TextureUpload>? textureStore)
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

            return await Task.Run(() => limitTextureUploadSize(textureUpload), cancellationToken).ConfigureAwait(false);
        }

        private TextureUpload limitTextureUploadSize(TextureUpload textureUpload)
        {
            int width = textureUpload.Width;
            int height = textureUpload.Height;

            if (width <= 0 || height <= 0)
                return textureUpload;

            // Assume that panel backgrounds are always displayed using `FillMode.Fill`.
            // Also assume that all backgrounds are wider than they are tall, so the
            // fill is always going to be based on width.
            //
            // We need to include enough height to make this work for all ratio panels are displayed at.
            int usableHeight = (int)Math.Ceiling(width / minimum_display_ratio);

            bool needsCrop = usableHeight < height;
            bool needsResize = width > MAX_PANEL_WIDTH;

            if (!needsCrop && !needsResize)
                return textureUpload;

            Image<Rgba32> image;

            if (needsCrop)
            {
                int cropY = (height - usableHeight) / 2;
                var croppedData = textureUpload.Data.Slice(cropY * width, usableHeight * width);
                image = Image.LoadPixelData<Rgba32>(croppedData, width, usableHeight);
            }
            else
            {
                image = Image.LoadPixelData<Rgba32>(textureUpload.Data, width, height);
                usableHeight = height;
            }

            // The original texture upload will no longer be returned or used.
            textureUpload.Dispose();

            if (needsResize)
            {
                int targetWidth = MAX_PANEL_WIDTH;
                int targetHeight = Math.Max(1, (int)Math.Round((double)usableHeight * MAX_PANEL_WIDTH / width));
                image.Mutate(i => i.Resize(targetWidth, targetHeight, KnownResamplers.Bicubic));
            }

            return new TextureUpload(image);
        }

        public Stream? GetStream(string name) => textureStore?.GetStream(name);

        public IEnumerable<string> GetAvailableResources() => textureStore?.GetAvailableResources() ?? Array.Empty<string>();
    }
}
