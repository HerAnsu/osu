// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Game.Beatmaps;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace osu.Game.Tests.NonVisual.Textures
{
    [TestFixture]
    public class BeatmapPanelBackgroundTextureLoaderStoreTest
    {
        [Test]
        public void TestDownscale1080pPreservesDimensionsAndColour()
        {
            var expected = new Rgba32(120, 200, 45, 255);
            using var store = new BeatmapPanelBackgroundTextureLoaderStore(new SolidColourTextureStore(1920, 1080, expected));
            using var upload = store.Get("bg_1080p");

            Assert.That(upload, Is.Not.Null);
            Assert.That(upload.Width, Is.EqualTo(1024));
            Assert.That(upload.Height, Is.EqualTo(160));
            assertAllPixelsEqual(upload.Data, expected);
        }

        [Test]
        public void TestDownscale4KPreservesDimensionsAndColour()
        {
            var expected = new Rgba32(33, 99, 210, 255);
            using var store = new BeatmapPanelBackgroundTextureLoaderStore(new SolidColourTextureStore(3840, 2160, expected));
            using var upload = store.Get("bg_4k");

            Assert.That(upload, Is.Not.Null);
            Assert.That(upload.Width, Is.EqualTo(1024));
            Assert.That(upload.Height, Is.EqualTo(160));
            assertAllPixelsEqual(upload.Data, expected);
        }

        [Test]
        public void TestCropOnlyWhenWithinMaxWidth()
        {
            var expected = new Rgba32(250, 80, 15, 255);
            using var store = new BeatmapPanelBackgroundTextureLoaderStore(new SolidColourTextureStore(800, 600, expected));
            using var upload = store.Get("bg_800x600");

            Assert.That(upload, Is.Not.Null);
            Assert.That(upload.Width, Is.EqualTo(800));
            Assert.That(upload.Height, Is.EqualTo(125));
            assertAllPixelsEqual(upload.Data, expected);
        }

        [Test]
        public void TestPassthroughWhenAlreadySmallAndWide()
        {
            var expected = new Rgba32(10, 20, 30, 255);
            using var store = new BeatmapPanelBackgroundTextureLoaderStore(new SolidColourTextureStore(1024, 160, expected));
            using var upload = store.Get("bg_exact");

            Assert.That(upload, Is.Not.Null);
            Assert.That(upload.Width, Is.EqualTo(1024));
            Assert.That(upload.Height, Is.EqualTo(160));
            assertAllPixelsEqual(upload.Data, expected);
        }

        private static void assertAllPixelsEqual(ReadOnlySpan<Rgba32> pixels, Rgba32 expected)
        {
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i] != expected)
                    Assert.Fail($"Pixel at index {i} was {pixels[i]}, expected {expected}.");
            }
        }

        private sealed class SolidColourTextureStore : IResourceStore<TextureUpload>
        {
            private readonly int width;
            private readonly int height;
            private readonly Rgba32 colour;

            public SolidColourTextureStore(int width, int height, Rgba32 colour)
            {
                this.width = width;
                this.height = height;
                this.colour = colour;
            }

            public TextureUpload Get(string name) => new TextureUpload(new Image<Rgba32>(width, height, colour));

            public Task<TextureUpload> GetAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult(Get(name));

            public Stream GetStream(string name) => Stream.Null;

            public IEnumerable<string> GetAvailableResources() => Array.Empty<string>();

            public void Dispose() { }
        }
    }
}
