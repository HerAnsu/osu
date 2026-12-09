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

        // Cap panel background width to 1024px (~1.5-2x oversampled for ~500-700px wide panels),
        // cutting VRAM and GPU upload size by 3.5x on 1080p and 14x on 4K backgrounds.
        private const int max_panel_width = 1024;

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

            cancellationToken.ThrowIfCancellationRequested();
            return limitTextureUploadSize(textureUpload);
        }

        private TextureUpload limitTextureUploadSize(TextureUpload textureUpload)
        {
            int width = textureUpload.Width;
            int height = textureUpload.Height;

            // Assume that panel backgrounds are always displayed using `FillMode.Fill`.
            // Also assume that all backgrounds are wider than they are tall, so the
            // fill is always going to be based on width.
            //
            // We need to include enough height to make this work for all ratio panels are displayed at.
            int usableHeight = Math.Min(height, (int)Math.Ceiling(width / minimum_display_ratio));
            bool needsVerticalCrop = usableHeight < height;
            bool needsDownscale = width > max_panel_width;

            if (!needsVerticalCrop && !needsDownscale)
                return textureUpload;

            try
            {
                int cropY = needsVerticalCrop ? (height - usableHeight) / 2 : 0;
                var croppedData = textureUpload.Data.Slice(cropY * width, usableHeight * width);

                if (!needsDownscale)
                {
                    var croppedImage = new Image<Rgba32>(width, usableHeight);
                    if (croppedImage.DangerousTryGetSinglePixelMemory(out var cropDest))
                    {
                        croppedData.CopyTo(cropDest.Span);
                        return new TextureUpload(croppedImage);
                    }

                    croppedImage.Dispose();
                    return new TextureUpload(Image.LoadPixelData(croppedData, width, usableHeight));
                }

                int targetHeight = Math.Max(1, (int)Math.Round(usableHeight * ((double)max_panel_width / width)));
                var downscaledImage = new Image<Rgba32>(max_panel_width, targetHeight);

                if (downscaledImage.DangerousTryGetSinglePixelMemory(out var destMemory))
                {
                    DownsampleToSpan(croppedData, width, usableHeight, destMemory.Span, max_panel_width, targetHeight);
                    return new TextureUpload(downscaledImage);
                }

                // Fallback if ImageSharp allocated discontiguous rows.
                downscaledImage.Dispose();
                var fallbackImage = Image.LoadPixelData(croppedData, width, usableHeight);
                fallbackImage.Mutate(ctx => ctx.Resize(max_panel_width, targetHeight, KnownResamplers.Triangle));
                return new TextureUpload(fallbackImage);
            }
            finally
            {
                textureUpload.Dispose();
            }
        }

        internal static void DownsampleToSpan(ReadOnlySpan<Rgba32> src, int srcWidth, int srcHeight, Span<Rgba32> dst, int dstWidth, int dstHeight)
        {
            // Fixed-point 16.8 pixel center mapping: maps dst pixel center (x + 0.5) to src coordinate.
            long scaleX = ((long)srcWidth << 8) / dstWidth;
            long scaleY = ((long)srcHeight << 8) / dstHeight;
            int maxSrcX = srcWidth - 1;
            int maxSrcY = srcHeight - 1;

            // For >2x downscales (e.g. 4K -> 1024px), use 2x2 area taps covering [0.25, 0.75] of each destination footprint
            // to suppress aliasing cleanly while avoiding an intermediate full-resolution image copy.
            if (srcWidth > dstWidth * 2)
            {
                long offsetX0 = scaleX >> 2;
                long offsetX1 = (scaleX * 3) >> 2;
                long offsetY0 = scaleY >> 2;
                long offsetY1 = (scaleY * 3) >> 2;

                for (int dy = 0; dy < dstHeight; dy++)
                {
                    long baseY = dy * scaleY;
                    int sy0 = Math.Clamp((int)((baseY + offsetY0) >> 8), 0, maxSrcY);
                    int sy1 = Math.Clamp((int)((baseY + offsetY1) >> 8), 0, maxSrcY);
                    var srcRow0 = src.Slice(sy0 * srcWidth, srcWidth);
                    var srcRow1 = src.Slice(sy1 * srcWidth, srcWidth);
                    var dstRow = dst.Slice(dy * dstWidth, dstWidth);

                    long baseX = 0;

                    for (int dx = 0; dx < dstWidth; dx++)
                    {
                        int sx0 = Math.Clamp((int)((baseX + offsetX0) >> 8), 0, maxSrcX);
                        int sx1 = Math.Clamp((int)((baseX + offsetX1) >> 8), 0, maxSrcX);
                        baseX += scaleX;

                        Rgba32 p00 = srcRow0[sx0];
                        Rgba32 p10 = srcRow0[sx1];
                        Rgba32 p01 = srcRow1[sx0];
                        Rgba32 p11 = srcRow1[sx1];

                        dstRow[dx] = new Rgba32(
                            (byte)((p00.R + p10.R + p01.R + p11.R + 2) >> 2),
                            (byte)((p00.G + p10.G + p01.G + p11.G + 2) >> 2),
                            (byte)((p00.B + p10.B + p01.B + p11.B + 2) >> 2),
                            (byte)((p00.A + p10.A + p01.A + p11.A + 2) >> 2));
                    }
                }

                return;
            }

            // For <=2x downscales (e.g. 1080p -> 1024px), exact bilinear interpolation on the source span.
            long halfScaleX = (scaleX >> 1) - 128;
            long halfScaleY = (scaleY >> 1) - 128;

            for (int dy = 0; dy < dstHeight; dy++)
            {
                long fy = dy * scaleY + halfScaleY;
                if (fy < 0)
                    fy = 0;

                int sy0 = (int)(fy >> 8);
                if (sy0 >= maxSrcY)
                    sy0 = maxSrcY;

                int sy1 = sy0 < maxSrcY ? sy0 + 1 : maxSrcY;
                int wy = sy0 < maxSrcY ? (int)(fy & 255) : 0;
                int invWy = 256 - wy;

                var srcRow0 = src.Slice(sy0 * srcWidth, srcWidth);
                var srcRow1 = src.Slice(sy1 * srcWidth, srcWidth);
                var dstRow = dst.Slice(dy * dstWidth, dstWidth);

                long fx = halfScaleX;

                for (int dx = 0; dx < dstWidth; dx++)
                {
                    long clampedFx = fx < 0 ? 0 : fx;
                    fx += scaleX;

                    int sx0 = (int)(clampedFx >> 8);
                    if (sx0 >= maxSrcX)
                        sx0 = maxSrcX;

                    int sx1 = sx0 < maxSrcX ? sx0 + 1 : maxSrcX;
                    int wx = sx0 < maxSrcX ? (int)(clampedFx & 255) : 0;
                    int invWx = 256 - wx;

                    int w00 = invWx * invWy;
                    int w10 = wx * invWy;
                    int w01 = invWx * wy;
                    int w11 = wx * wy;

                    Rgba32 p00 = srcRow0[sx0];
                    Rgba32 p10 = srcRow0[sx1];
                    Rgba32 p01 = srcRow1[sx0];
                    Rgba32 p11 = srcRow1[sx1];

                    dstRow[dx] = new Rgba32(
                        (byte)((p00.R * w00 + p10.R * w10 + p01.R * w01 + p11.R * w11 + 32768) >> 16),
                        (byte)((p00.G * w00 + p10.G * w10 + p01.G * w01 + p11.G * w11 + 32768) >> 16),
                        (byte)((p00.B * w00 + p10.B * w10 + p01.B * w01 + p11.B * w11 + 32768) >> 16),
                        (byte)((p00.A * w00 + p10.A * w10 + p01.A * w01 + p11.A * w11 + 32768) >> 16));
                }
            }
        }

        public Stream? GetStream(string name) => textureStore?.GetStream(name);

        public IEnumerable<string> GetAvailableResources() => textureStore?.GetAvailableResources() ?? Array.Empty<string>();
    }
}
