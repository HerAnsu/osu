// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Audio.Track;
using osu.Framework.Graphics.Rendering.Dummy;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Textures;
using osu.Game.Skinning;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace osu.Game.Tests.NonVisual.Textures
{
    [TestFixture]
    public class RetainingLargeTextureStoreTest
    {
        [Test]
        public void TestTextureRetainedAfterConsumerDispose()
        {
            var mockSource = new MockTextureUploadStore();
            using var store = new RetainingLargeTextureStore(new DummyRenderer(), mockSource, capacity: 4);

            var tex1 = store.Get("test1");
            Assert.That(tex1, Is.Not.Null);
            Assert.That(mockSource.GetLookupCount("test1"), Is.EqualTo(1));

            // Consumer disposes their reference
            tex1.Dispose();

            // Store should still retain the underlying texture in VRAM cache
            var tex2 = store.Get("test1");
            Assert.That(tex2, Is.Not.Null);
            Assert.That(mockSource.GetLookupCount("test1"), Is.EqualTo(1), "Texture should have been retrieved from cache without querying underlying store");

            tex2.Dispose();
        }

        [Test]
        public void TestLruEvictionWhenCapacityExceeded()
        {
            var mockSource = new MockTextureUploadStore();
            using var store = new RetainingLargeTextureStore(new DummyRenderer(), mockSource, capacity: 2);

            // Load and release test1
            using (store.Get("test1")) { }
            Assert.That(mockSource.GetLookupCount("test1"), Is.EqualTo(1));

            // Load and release test2
            using (store.Get("test2")) { }
            Assert.That(mockSource.GetLookupCount("test2"), Is.EqualTo(1));

            // Load test3 -> exceeds capacity 2, test1 should be evicted from LRU
            using (store.Get("test3")) { }
            Assert.That(mockSource.GetLookupCount("test3"), Is.EqualTo(1));

            // test1 was evicted and had no active consumers, so it should reload from source
            using (store.Get("test1")) { }
            Assert.That(mockSource.GetLookupCount("test1"), Is.EqualTo(2), "test1 was evicted and should have re-queried the store");

            // test3 should still be in cache
            using (store.Get("test3")) { }
            Assert.That(mockSource.GetLookupCount("test3"), Is.EqualTo(1), "test3 should still be retained");
        }

        [Test]
        public void TestConsumerRetainsTextureEvenWhenEvictedFromStore()
        {
            var mockSource = new MockTextureUploadStore();
            using var store = new RetainingLargeTextureStore(new DummyRenderer(), mockSource, capacity: 1);

            // Consumer holds reference to test1
            var tex1 = store.Get("test1");
            Assert.That(tex1, Is.Not.Null);

            // Load test2 to evict test1 from store's retention queue
            using (store.Get("test2")) { }

            // tex1 should still be completely valid because consumer holds a ref count
            Assert.That(tex1.Available, Is.True);
            Assert.DoesNotThrow(() =>
            {
                var rect = tex1.GetTextureRect();
                Assert.That(rect.Width, Is.GreaterThan(0));
            });

            // Releasing consumer reference cleans it up safely
            tex1.Dispose();
        }

        [Test]
        public void TestInvalidatePurgesRetainedTexture()
        {
            var mockSource = new MockTextureUploadStore();
            using var store = new RetainingLargeTextureStore(new DummyRenderer(), mockSource, capacity: 4);

            using (store.Get("beatmaps/12345/bg.jpg")) { }
            Assert.That(mockSource.GetLookupCount("beatmaps/12345/bg.jpg"), Is.EqualTo(1));

            // Invalidate the path
            store.Invalidate("beatmaps/12345/bg.jpg");

            // Getting it again should reload from source
            using (store.Get("beatmaps/12345/bg.jpg")) { }
            Assert.That(mockSource.GetLookupCount("beatmaps/12345/bg.jpg"), Is.EqualTo(2), "Invalidated texture should reload from store");
        }

        [Test]
        public async Task TestConcurrentLookupsForSameTextureDoNotThrow()
        {
            var mockSource = new MockTextureUploadStore();
            using var store = new RetainingLargeTextureStore(new DummyRenderer(), mockSource, capacity: 4);

            const int task_count = 10;
            var tasks = new Task<Texture?>[task_count];

            for (int i = 0; i < task_count; i++)
            {
                tasks[i] = Task.Run<Texture?>(() => store.Get("concurrent_test"));
            }

            var results = await Task.WhenAll(tasks);

            foreach (var tex in results)
            {
                Assert.That(tex, Is.Not.Null);
                Assert.That(tex!.Available, Is.True);
                tex.Dispose();
            }

            Assert.That(mockSource.GetLookupCount("concurrent_test"), Is.EqualTo(1));
        }

        [Test]
        public async Task TestConcurrentGetRetainedAsyncDoNotThrow()
        {
            var mockSource = new MockTextureUploadStore();
            using var store = new RetainingLargeTextureStore(new DummyRenderer(), mockSource, capacity: 4);

            const int task_count = 10;
            var tasks = new Task<Texture?>[task_count];

            for (int i = 0; i < task_count; i++)
            {
                tasks[i] = store.GetRetainedAsync("concurrent_async_test");
            }

            var results = await Task.WhenAll(tasks);

            foreach (var texture in results)
            {
                Assert.That(texture, Is.Not.Null);
                Assert.That(texture!.Available, Is.True);
                texture.Dispose();
            }

            Assert.That(mockSource.GetLookupCount("concurrent_async_test"), Is.EqualTo(1));
        }

        [Test]
        public void TestTryGetRetainedOrCachedDoesNotTriggerStoreLookupOnMiss()
        {
            var mockSource = new MockTextureUploadStore();
            using var store = new RetainingLargeTextureStore(new DummyRenderer(), mockSource, capacity: 4);

            Assert.That(store.TryGetRetainedOrCached("missing_key", out var missing), Is.False);
            Assert.That(missing, Is.Null);
            Assert.That(mockSource.GetLookupCount("missing_key"), Is.EqualTo(0));

            using (store.Get("cached_key")) { }
            Assert.That(mockSource.GetLookupCount("cached_key"), Is.EqualTo(1));

            Assert.That(store.TryGetRetainedOrCached("cached_key", out var hit), Is.True);
            Assert.That(hit, Is.Not.Null);
            Assert.That(hit!.Available, Is.True);
            Assert.That(mockSource.GetLookupCount("cached_key"), Is.EqualTo(1));
            hit.Dispose();
        }

        [Test]
        public void TestByteBudgetEvictsOldestBeforeCapacityReached()
        {
            var mockSource = new MockTextureUploadStore();
            // Each 16x16 RGBA32 texture with mipmaps = 1024 + 341 = 1365 bytes.
            // Budget of 2800 bytes allows 2 retained textures even though capacity is 10.
            using var store = new RetainingLargeTextureStore(new DummyRenderer(), mockSource, capacity: 10, maxRetainedBytes: 2800);

            using (store.Get("tex1")) { }
            using (store.Get("tex2")) { }
            Assert.That(store.RetainedCount, Is.EqualTo(2));
            Assert.That(store.RetainedBytes, Is.LessThanOrEqualTo(2800));

            using (store.Get("tex3")) { }
            Assert.That(store.RetainedCount, Is.EqualTo(2));
            Assert.That(store.RetainedBytes, Is.LessThanOrEqualTo(2800));

            // tex1 was evicted by byte budget; tex2 and tex3 remain cached.
            Assert.That(store.TryGetRetainedOrCached("tex1", out _), Is.False);

            Assert.That(store.TryGetRetainedOrCached("tex2", out var t2), Is.True);
            t2?.Dispose();
            Assert.That(store.TryGetRetainedOrCached("tex3", out var t3), Is.True);
            t3?.Dispose();

            store.ClearRetained();
            Assert.That(store.RetainedBytes, Is.EqualTo(0));
            Assert.That(store.RetainedCount, Is.EqualTo(0));
        }

        [Test]
        public void TestDisposeIfRefCountedOnlyDisposesRefCountedTextures()
        {
            var renderer = new DummyRenderer();
            var mockSource = new MockTextureUploadStore();
            using var store = new RetainingLargeTextureStore(renderer, mockSource, capacity: 0);

            var refCounted = store.Get("ref_test");
            Assert.That(refCounted, Is.Not.Null);
            Assert.That(RetainingLargeTextureStore.IsRefCountedTexture(refCounted), Is.True, $"Unexpected runtime type: {refCounted!.GetType().FullName}");
            Assert.That(mockSource.GetLookupCount("ref_test"), Is.EqualTo(1));

            // While held, the cache still has it.
            Assert.That(store.TryGetRetainedOrCached("ref_test", out var secondRef), Is.True);
            RetainingLargeTextureStore.DisposeIfRefCounted(secondRef);

            // Disposing the last ref-counted wrapper releases it from LargeTextureStore immediately.
            RetainingLargeTextureStore.DisposeIfRefCounted(refCounted);
            Assert.That(store.TryGetRetainedOrCached("ref_test", out _), Is.False);

            using (store.Get("ref_test")) { }
            Assert.That(mockSource.GetLookupCount("ref_test"), Is.EqualTo(2));

            // Shared non-ref-counted textures (e.g. atlas / WhitePixel) must NOT be disposed.
            var whitePixel = renderer.WhitePixel;
            Assert.That(RetainingLargeTextureStore.IsRefCountedTexture(whitePixel), Is.False);
            RetainingLargeTextureStore.DisposeIfRefCounted(whitePixel);
            Assert.That(whitePixel.Available, Is.True);
        }

        [Test]
        public async Task TestWorkingBeatmapGetBackgroundAsyncDoesNotReturnSharedDisposedHandle()
        {
            var renderer = new DummyRenderer();
            var mockSource = new MockTextureUploadStore();
            using var store = new RetainingLargeTextureStore(renderer, mockSource, capacity: 0);

            var working = new RefCountWorkingBeatmap(store, "bg_shared");
            working.BeginAsyncLoad();

            // Consumer 1 gets an async handle, then cancels/disposes it.
            var firstHandle = await working.GetBackgroundAsync().ConfigureAwait(false);
            Assert.That(firstHandle, Is.Not.Null);
            RetainingLargeTextureStore.DisposeIfRefCounted(firstHandle);

            // Consumer 2 (or a second async fetch on the same WorkingBeatmap) must still get a valid live texture handle.
            var secondHandle = await working.GetBackgroundAsync().ConfigureAwait(false);
            Assert.That(secondHandle, Is.Not.Null);
            Assert.That(secondHandle.Available, Is.True);
            Assert.That(() => secondHandle.Width, Throws.Nothing);
            RetainingLargeTextureStore.DisposeIfRefCounted(secondHandle);
        }

        private class RefCountWorkingBeatmap : WorkingBeatmap
        {
            private readonly RetainingLargeTextureStore store;
            private readonly string key;

            public RefCountWorkingBeatmap(RetainingLargeTextureStore store, string key)
                : base(new BeatmapInfo { Metadata = new BeatmapMetadata { BackgroundFile = key } }, null)
            {
                this.store = store;
                this.key = key;
            }

            protected override IBeatmap GetBeatmap() => new Beatmap();
            public override Texture GetBackground() => store.Get(key)!;
            protected override Track GetBeatmapTrack() => new TrackVirtual(1000);
            protected internal override ISkin GetSkin() => null!;
            public override Stream GetStream(string storagePath) => null!;
        }

        private class MockTextureUploadStore : IResourceStore<TextureUpload>
        {
            private readonly Dictionary<string, int> lookupCounts = new Dictionary<string, int>();

            public int GetLookupCount(string name)
            {
                lock (lookupCounts)
                    return lookupCounts.GetValueOrDefault(name, 0);
            }

            public TextureUpload Get(string name)
            {
                lock (lookupCounts)
                    lookupCounts[name] = lookupCounts.GetValueOrDefault(name, 0) + 1;

                return new TextureUpload(new Image<Rgba32>(16, 16));
            }

            public Task<TextureUpload> GetAsync(string name, CancellationToken cancellationToken = default)
                => Task.FromResult(Get(name));

            public Stream GetStream(string name) => new MemoryStream();

            public IEnumerable<string> GetAvailableResources() => lookupCounts.Keys;

            public void Dispose() { }
        }
    }
}
