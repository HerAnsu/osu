// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Game.Beatmaps;
using osu.Game.Skinning;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace osu.Game.Tests.Beatmaps
{
    [TestFixture]
    public class BeatmapPanelBackgroundTextureLoaderStoreTest
    {
        private class TestResourceStore : IResourceStore<TextureUpload>
        {
            private readonly TextureUpload upload;

            public TestResourceStore(int width, int height)
            {
                var image = new Image<Rgba32>(width, height);
                upload = new TextureUpload(image);
            }

            public TextureUpload Get(string name) => upload;

            public System.Threading.Tasks.Task<TextureUpload> GetAsync(string name, System.Threading.CancellationToken cancellationToken = default)
                => System.Threading.Tasks.Task.FromResult(upload);

            public Stream GetStream(string name) => null!;

            public IEnumerable<string> GetAvailableResources() => System.Array.Empty<string>();

            public void Dispose()
            {
                upload.Dispose();
            }
        }

        [Test]
        public void TestPanelCropAndDownscale4K()
        {
            using var sourceStore = new TestResourceStore(3840, 2160);
            using var panelStore = new BeatmapPanelBackgroundTextureLoaderStore(sourceStore);

            var result = panelStore.Get("test");

            Assert.That(result, Is.Not.Null);
            Assert.That(result.Width, Is.EqualTo(1024));
            Assert.That(result.Height, Is.EqualTo(160));
        }

        [Test]
        public void TestPanelCropAndDownscale1080p()
        {
            using var sourceStore = new TestResourceStore(1920, 1080);
            using var panelStore = new BeatmapPanelBackgroundTextureLoaderStore(sourceStore);

            var result = panelStore.Get("test");

            Assert.That(result, Is.Not.Null);
            Assert.That(result.Width, Is.EqualTo(1024));
            Assert.That(result.Height, Is.EqualTo(160));
        }

        [Test]
        public void TestPanelSmallImageCropOnly()
        {
            using var sourceStore = new TestResourceStore(800, 600);
            using var panelStore = new BeatmapPanelBackgroundTextureLoaderStore(sourceStore);

            var result = panelStore.Get("test");

            Assert.That(result, Is.Not.Null);
            Assert.That(result.Width, Is.EqualTo(800));
            Assert.That(result.Height, Is.EqualTo(125));
        }

        [Test]
        public void TestMaxDimensionProportionalScaling()
        {
            using var sourceStore = new TestResourceStore(5000, 2500);
            using var limitedStore = new MaxDimensionLimitedTextureLoaderStore(sourceStore, 2560);

            var result = limitedStore.Get("test");

            Assert.That(result, Is.Not.Null);
            Assert.That(result.Width, Is.EqualTo(2560));
            Assert.That(result.Height, Is.EqualTo(1280));
        }

        [Test]
        public void TestMaxDimensionNoScalingWhenUnderLimit()
        {
            using var sourceStore = new TestResourceStore(1920, 1080);
            using var limitedStore = new MaxDimensionLimitedTextureLoaderStore(sourceStore, 2560);

            var result = limitedStore.Get("test");

            Assert.That(result, Is.Not.Null);
            Assert.That(result.Width, Is.EqualTo(1920));
            Assert.That(result.Height, Is.EqualTo(1080));
        }
    }
}
