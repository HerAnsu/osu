// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace osu.Game.Skinning
{
    public class LegacyTextureLoaderStore : IResourceStore<TextureUpload>
    {
        private readonly IResourceStore<TextureUpload>? wrappedStore;

        public LegacyTextureLoaderStore(IResourceStore<TextureUpload>? wrappedStore)
        {
            this.wrappedStore = wrappedStore;
        }

        public TextureUpload Get(string name)
        {
            switch (name)
            {
                case @"button":
                    return spliceHorizontalSprites(name)!;
            }

            var textureUpload = wrappedStore?.Get(name);

            if (textureUpload == null)
                return null!;

            return shouldConvertToGrayscale(name)
                ? convertToGrayscale(textureUpload)
                : textureUpload;
        }

        public async Task<TextureUpload> GetAsync(string name, CancellationToken cancellationToken = new CancellationToken())
        {
            switch (name)
            {
                case @"button":
                    return (await Task.Run(() => spliceHorizontalSprites(name), cancellationToken).ConfigureAwait(false))!;
            }

            if (wrappedStore == null)
                return null!;

            var textureUpload = await wrappedStore.GetAsync(name, cancellationToken).ConfigureAwait(false);

            if (textureUpload == null)
                return null!;

            return shouldConvertToGrayscale(name)
                ? convertToGrayscale(textureUpload)
                : textureUpload;
        }

        // https://github.com/peppy/osu-stable-reference/blob/013c3010a9d495e3471a9c59518de17006f9ad89/osu!/Graphics/Textures/TextureManager.cs#L91-L96
        private static readonly string[] grayscale_sprites =
        {
            @"taiko-bar-right",
            @"taikobigcircle",
            @"taikohitcircle",
            @"taikohitcircleoverlay"
        };

        private static bool shouldConvertToGrayscale(string name)
        {
            ReadOnlySpan<char> span = name.AsSpan();
            if (span.EndsWith(@"@2x", StringComparison.OrdinalIgnoreCase))
                span = span[..^3];

            for (int i = 0; i < grayscale_sprites.Length; i++)
            {
                if (span.Equals(grayscale_sprites[i].AsSpan(), StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Splices <c>left</c>, <c>middle</c>, and <c>right</c> asset for the asset with a given <paramref name="name"/>
        /// into one sprite which can be used with <see cref="NineSliceSprite"/>.
        /// </summary>
        private TextureUpload? spliceHorizontalSprites(string name)
        {
            var left = wrappedStore?.Get($@"{name}-left@2x");
            var middle = wrappedStore?.Get($@"{name}-middle@2x");
            var right = wrappedStore?.Get($@"{name}-right@2x");

            if (left == null && middle == null && right == null)
            {
                left = wrappedStore?.Get($@"{name}-left");
                middle = wrappedStore?.Get($@"{name}-middle");
                right = wrappedStore?.Get($@"{name}-right");
            }

            try
            {
                if (left == null && middle == null && right == null)
                    return null;

                int totalWidth = (left?.Width ?? 0) + (middle?.Width ?? 0) + (right?.Width ?? 0);
                int maxHeight = Math.Max(Math.Max(left?.Height ?? 0, middle?.Height ?? 0), right?.Height ?? 0);

                if (totalWidth == 0 || maxHeight == 0)
                    return null;

                var spliced = new Image<Rgba32>(totalWidth, maxHeight);

                if (spliced.DangerousTryGetSinglePixelMemory(out var destMemory))
                {
                    var destSpan = destMemory.Span;
                    int xOffset = 0;

                    if (left != null)
                    {
                        blitUpload(left, destSpan, totalWidth, xOffset);
                        xOffset += left.Width;
                    }

                    if (middle != null)
                    {
                        blitUpload(middle, destSpan, totalWidth, xOffset);
                        xOffset += middle.Width;
                    }

                    if (right != null)
                        blitUpload(right, destSpan, totalWidth, xOffset);

                    return new TextureUpload(spliced);
                }

                if (left != null)
                {
                    using var leftPixels = Image.LoadPixelData(left.Data, left.Width, left.Height);
                    spliced.Mutate(t => t.DrawImage(leftPixels, new Point(), 1));
                }

                if (middle != null)
                {
                    using var middlePixels = Image.LoadPixelData(middle.Data, middle.Width, middle.Height);
                    spliced.Mutate(t => t.DrawImage(middlePixels, new Point(left?.Width ?? 0, 0), 1));
                }

                if (right != null)
                {
                    using var rightPixels = Image.LoadPixelData(right.Data, right.Width, right.Height);
                    spliced.Mutate(t => t.DrawImage(rightPixels, new Point((left?.Width ?? 0) + (middle?.Width ?? 0), 0), 1));
                }

                return new TextureUpload(spliced);
            }
            finally
            {
                left?.Dispose();
                middle?.Dispose();
                right?.Dispose();
            }
        }

        private static void blitUpload(TextureUpload src, Span<Rgba32> dst, int dstWidth, int dstX)
        {
            var srcData = src.Data;
            int srcWidth = src.Width;
            int srcHeight = src.Height;

            for (int y = 0; y < srcHeight; y++)
                srcData.Slice(y * srcWidth, srcWidth).CopyTo(dst.Slice(y * dstWidth + dstX, srcWidth));
        }

        private static TextureUpload convertToGrayscale(TextureUpload textureUpload)
        {
            try
            {
                int width = textureUpload.Width;
                int height = textureUpload.Height;
                var src = textureUpload.Data;

                var image = new Image<Rgba32>(width, height);

                if (image.DangerousTryGetSinglePixelMemory(out var destMemory))
                {
                    var dst = destMemory.Span;

                    // stable uses `0.299 * r + 0.587 * g + 0.114 * b`
                    // (https://github.com/peppy/osu-stable-reference/blob/013c3010a9d495e3471a9c59518de17006f9ad89/osu!/Graphics/Textures/pTexture.cs#L138-L153)
                    // which matches mode BT.601 (https://en.wikipedia.org/wiki/Grayscale#Luma_coding_in_video_systems)
                    for (int i = 0; i < src.Length; i++)
                    {
                        Rgba32 p = src[i];
                        byte luma = (byte)MathF.Round(0.299f * p.R + 0.587f * p.G + 0.114f * p.B);
                        dst[i] = new Rgba32(luma, luma, luma, p.A);
                    }

                    return new TextureUpload(image);
                }

                image.Dispose();
                var fallback = Image.LoadPixelData(src, width, height);
                fallback.Mutate(i => i.Grayscale(GrayscaleMode.Bt601));
                return new TextureUpload(fallback);
            }
            finally
            {
                textureUpload.Dispose();
            }
        }

        public Stream? GetStream(string name) => wrappedStore?.GetStream(name);

        public IEnumerable<string> GetAvailableResources() => wrappedStore?.GetAvailableResources() ?? Array.Empty<string>();

        public void Dispose()
        {
            wrappedStore?.Dispose();
        }
    }
}
