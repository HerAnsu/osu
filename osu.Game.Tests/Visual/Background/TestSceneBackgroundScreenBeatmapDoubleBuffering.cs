// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Audio.Track;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Rendering.Dummy;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Backgrounds;
using osu.Game.Graphics.Textures;
using osu.Game.Screens;
using osu.Game.Screens.Backgrounds;
using osu.Game.Skinning;
using osu.Game.Tests.Beatmaps;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace osu.Game.Tests.Visual.Background
{
    [TestFixture]
    public partial class TestSceneBackgroundScreenBeatmapDoubleBuffering : OsuTestScene
    {
        private BackgroundScreenStack stack = null!;
        private BackgroundScreenBeatmap screen = null!;

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("create stack and screen", () =>
            {
                Child = stack = new BackgroundScreenStack { RelativeSizeAxes = Axes.Both };
                stack.Push(screen = new BackgroundScreenBeatmap(CreateWorkingBeatmap(CreateBeatmap(Ruleset.Value))));
            });
            AddUntilStep("screen loaded", () => screen.IsLoaded);
        }

        [Test]
        public void TestDoubleBufferingReusesDrawablesWithoutAllocation()
        {
            List<Graphics.Backgrounds.Background> initialBuffers = null!;

            AddStep("capture initial background instances", () =>
            {
                initialBuffers = screen.ChildrenOfType<Graphics.Backgrounds.Background>().ToList();
                Assert.That(initialBuffers.Count, Is.EqualTo(2), "Exactly two persistent background buffers should exist.");
            });

            // Switch across several beatmaps
            AddStep("set beatmap 1", () => screen.Beatmap = CreateWorkingBeatmap(CreateBeatmap(Ruleset.Value)));
            AddUntilStep("still exactly 2 buffers", () => screen.ChildrenOfType<Graphics.Backgrounds.Background>().Count() == 2);

            AddStep("set beatmap 2", () => screen.Beatmap = CreateWorkingBeatmap(CreateBeatmap(Ruleset.Value)));
            AddUntilStep("still exactly 2 buffers", () => screen.ChildrenOfType<Graphics.Backgrounds.Background>().Count() == 2);

            AddStep("set beatmap 3", () => screen.Beatmap = CreateWorkingBeatmap(CreateBeatmap(Ruleset.Value)));
            AddUntilStep("still exactly 2 buffers", () => screen.ChildrenOfType<Graphics.Backgrounds.Background>().Count() == 2);

            AddAssert("background instances are strictly identical to initial buffers", () =>
            {
                var currentBuffers = screen.ChildrenOfType<Graphics.Backgrounds.Background>().ToList();
                return currentBuffers.Count == 2
                       && initialBuffers.Contains(currentBuffers[0])
                       && initialBuffers.Contains(currentBuffers[1]);
            });
        }

        [Test]
        public void TestDisposedRefCountedBackgroundDoesNotCrashOnCrossFade()
        {
            RetainingLargeTextureStore store = null!;

            AddStep("create small LRU store and cycle backgrounds rapidly", () =>
            {
                store = new RetainingLargeTextureStore(new DummyRenderer(), new SolidTextureUploadStore(), capacity: 1);

                // First get and dispose a ref-counted handle simulating LRU eviction + cancellation race.
                var doomed = new DisposedRefCountWorkingBeatmap(store, "bg_evicted");
                doomed.BeginAsyncLoad();
                screen.Beatmap = doomed;
                screen.Beatmap = new DisposedRefCountWorkingBeatmap(store, "bg_live_1");
                screen.Beatmap = new DisposedRefCountWorkingBeatmap(store, "bg_live_2");
                screen.Beatmap = new DisposedRefCountWorkingBeatmap(store, "bg_live_3");
            });

            AddUntilStep("all displayed sprites have valid textures", () =>
                screen.ChildrenOfType<Sprite>().All(s => s.Texture == null || s.Texture.Available));

            AddStep("dispose test store", () => store.Dispose());
        }

        private class DisposedRefCountWorkingBeatmap : WorkingBeatmap
        {
            private readonly RetainingLargeTextureStore store;
            private readonly string key;

            public DisposedRefCountWorkingBeatmap(RetainingLargeTextureStore store, string key)
                : base(new BeatmapInfo { Metadata = new BeatmapMetadata { BackgroundFile = key } }, null)
            {
                this.store = store;
                this.key = key;
            }

            protected override IBeatmap GetBeatmap() => new Beatmap();

            public override Texture GetBackground()
            {
                // Return an already-disposed ref-counted texture for bg_evicted to simulate the refcount-0 race.
                var tex = store.Get(key)!;
                if (key == "bg_evicted")
                {
                    store.ClearRetained();
                    RetainingLargeTextureStore.DisposeIfRefCounted(tex);
                }

                return tex;
            }

            protected override Track GetBeatmapTrack() => new TrackVirtual(1000);
            protected internal override ISkin GetSkin() => null!;
            public override Stream GetStream(string storagePath) => null!;
        }

        private class SolidTextureUploadStore : IResourceStore<TextureUpload>
        {
            public TextureUpload Get(string name) => new TextureUpload(new Image<Rgba32>(4, 4));
            public Task<TextureUpload> GetAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult(Get(name));
            public Stream GetStream(string name) => null!;
            public IEnumerable<string> GetAvailableResources() => Enumerable.Empty<string>();
            public void Dispose() { }
        }
    }
}
