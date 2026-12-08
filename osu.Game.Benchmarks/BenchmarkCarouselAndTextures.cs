// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using osu.Framework.Graphics.Rendering.Dummy;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Textures;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace osu.Game.Benchmarks
{
    public class BenchmarkCarouselAndTextures : BenchmarkTest
    {
        private BeatmapPanelBackgroundTextureLoaderStore panelLoader1080p = null!;
        private BeatmapPanelBackgroundTextureLoaderStore panelLoader4k = null!;
        private RetainingLargeTextureStore retainingStore = null!;
        private string[] textureKeys = null!;

        public override void SetUp()
        {
            panelLoader1080p = new BeatmapPanelBackgroundTextureLoaderStore(new FixedSizeTextureStore(1920, 1080));
            panelLoader4k = new BeatmapPanelBackgroundTextureLoaderStore(new FixedSizeTextureStore(3840, 2160));

            retainingStore = new RetainingLargeTextureStore(new DummyRenderer(), new FixedSizeTextureStore(64, 64), capacity: 256);

            textureKeys = new string[128];
            for (int i = 0; i < textureKeys.Length; i++)
            {
                textureKeys[i] = $"a/ab/hash_{i:d6}";
                using (retainingStore.Get(textureKeys[i])) { }
            }
        }

        [Benchmark]
        public long PanelBackgroundProcess1080p()
        {
            using var upload = panelLoader1080p.Get("bg_1080p");
            return (long)upload.Width * upload.Height * 4;
        }

        [Benchmark]
        public long PanelBackgroundProcess4K()
        {
            using var upload = panelLoader4k.Get("bg_4k");
            return (long)upload.Width * upload.Height * 4;
        }

        [Benchmark]
        public int RetainingStoreHotLookups512()
        {
            int hits = 0;

            for (int r = 0; r < 4; r++)
            {
                for (int i = 0; i < textureKeys.Length; i++)
                {
                    using var tex = retainingStore.Get(textureKeys[i]);
                    if (tex != null)
                        hits++;
                }
            }

            return hits;
        }

        [Benchmark]
        public int RetainingStoreTryGetCached512()
        {
            int hits = 0;

            for (int r = 0; r < 4; r++)
            {
                for (int i = 0; i < textureKeys.Length; i++)
                {
                    if (retainingStore.TryGetRetainedOrCached(textureKeys[i], out var tex) && tex != null)
                    {
                        hits++;
                        tex.Dispose();
                    }
                }
            }

            return hits;
        }

        [GlobalCleanup]
        public void Cleanup()
        {
            retainingStore.Dispose();
            panelLoader1080p.Dispose();
            panelLoader4k.Dispose();
        }

        private sealed class FixedSizeTextureStore : IResourceStore<TextureUpload>
        {
            private readonly int width;
            private readonly int height;

            public FixedSizeTextureStore(int width, int height)
            {
                this.width = width;
                this.height = height;
            }

            public TextureUpload Get(string name) => new TextureUpload(new Image<Rgba32>(width, height));

            public Task<TextureUpload> GetAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult(Get(name));

            public Stream GetStream(string name) => Stream.Null;

            public IEnumerable<string> GetAvailableResources() => Array.Empty<string>();

            public void Dispose() { }
        }
    }
}
