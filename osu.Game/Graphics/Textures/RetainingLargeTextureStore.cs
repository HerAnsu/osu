// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;

namespace osu.Game.Graphics.Textures
{
    /// <summary>
    /// A <see cref="LargeTextureStore"/> that retains an LRU cache of recently retrieved
    /// <see cref="TextureWithRefCount"/> references.
    /// This prevents immediate native GPU texture destruction when carousel panels or background
    /// sprites scroll off-screen, eliminating redundant disk I/O, image decoding, and GPU uploads
    /// during scrolling.
    /// </summary>
    public class RetainingLargeTextureStore : LargeTextureStore
    {
        private readonly int capacity;
        private readonly long maxRetainedBytes;
        private readonly bool usesMipmaps;
        private long retainedBytes;
        private readonly Dictionary<string, (Texture texture, LinkedListNode<string> node, long bytes)> retainedTextures = new Dictionary<string, (Texture, LinkedListNode<string>, long)>();
        // Fast zero-allocation cache mapping raw resource name -> default WrapMode.None full key.
        private readonly Dictionary<string, string> defaultKeyCache = new Dictionary<string, string>();
        private readonly LinkedList<string> lruList = new LinkedList<string>();
        private readonly object lruLock = new object();

        // In-flight lookup deduplication to prevent concurrent base.Get calls for the same key.
        // This prevents osu.Framework's internal TextureStore.get from calling Task.WaitSafely() on ThreadPool threads.
        private readonly Dictionary<string, TaskCompletionSource<Texture?>> inFlightLookups = new Dictionary<string, TaskCompletionSource<Texture?>>();
        private readonly object inFlightLock = new object();

        internal long RetainedBytes
        {
            get
            {
                lock (lruLock)
                    return retainedBytes;
            }
        }

        internal int RetainedCount
        {
            get
            {
                lock (lruLock)
                    return retainedTextures.Count;
            }
        }

        private static readonly Type? ref_counted_texture_type =
            typeof(LargeTextureStore).Assembly.GetType("osu.Framework.Graphics.Textures.TextureWithRefCount")
            ?? typeof(LargeTextureStore).GetNestedType("TextureWithRefCount", BindingFlags.Public | BindingFlags.NonPublic);

        internal static bool IsRefCountedTexture(Texture? texture)
            => texture != null && ref_counted_texture_type != null && ReferenceEquals(texture.GetType(), ref_counted_texture_type);

        /// <summary>
        /// Safely disposes a <see cref="Texture"/> if and only if it is a per-caller ref-counted wrapper
        /// from a <see cref="LargeTextureStore"/>, avoiding accidental disposal of shared atlas textures.
        /// </summary>
        internal static void DisposeIfRefCounted(Texture? texture)
        {
            if (IsRefCountedTexture(texture))
                texture!.Dispose();
        }

        public RetainingLargeTextureStore(IRenderer renderer, IResourceStore<TextureUpload>? store = null, int capacity = 128, TextureFilteringMode filteringMode = TextureFilteringMode.Linear, bool manualMipmaps = true, long maxRetainedBytes = long.MaxValue)
            : base(renderer, store, filteringMode, manualMipmaps)
        {
            this.capacity = capacity;
            this.maxRetainedBytes = maxRetainedBytes;
            usesMipmaps = manualMipmaps;
        }

        private long estimateTextureBytes(Texture texture)
        {
            long baseBytes = (long)Math.Max(1, texture.Width) * Math.Max(1, texture.Height) * 4;
            return usesMipmaps ? baseBytes + (baseBytes / 3) : baseBytes;
        }

        private string getOrBuildKeyLocked(string name, WrapMode wrapModeS, WrapMode wrapModeT)
        {
            if (wrapModeS == WrapMode.None && wrapModeT == WrapMode.None)
            {
                if (defaultKeyCache.TryGetValue(name, out string? existingKey))
                    return existingKey;

                string created = string.Concat(name, ":wrap-0-0");
                if (defaultKeyCache.Count < Math.Max(capacity * 4, 256))
                    defaultKeyCache[name] = created;
                return created;
            }

            return $"{name}:wrap-{(int)wrapModeS}-{(int)wrapModeT}";
        }

        /// <summary>
        /// Attempts to retrieve an already-cached texture from the LRU or underlying store without performing I/O or blocking.
        /// </summary>
        public bool TryGetRetainedOrCached(string name, out Texture? texture, WrapMode wrapModeS = WrapMode.None, WrapMode wrapModeT = WrapMode.None)
        {
            if (string.IsNullOrEmpty(name))
            {
                texture = null;
                return false;
            }

            if (tryGetRetained(name, wrapModeS, wrapModeT, out string key, out texture))
                return true;

            if (TryGetCached(key, out texture))
            {
                if (capacity > 0)
                    retain(key);
                return true;
            }

            texture = null;
            return false;
        }

        private bool tryGetRetained(string name, WrapMode wrapModeS, WrapMode wrapModeT, out string key, out Texture? texture)
        {
            lock (lruLock)
            {
                key = getOrBuildKeyLocked(name, wrapModeS, wrapModeT);

                if (retainedTextures.TryGetValue(key, out var existing))
                {
                    if (existing.texture.Available)
                    {
                        lruList.Remove(existing.node);
                        lruList.AddFirst(existing.node);

                        if (TryGetCached(key, out var cached))
                        {
                            texture = cached;
                            return true;
                        }
                    }
                    else
                    {
                        retainedTextures.Remove(key);
                        lruList.Remove(existing.node);
                        retainedBytes -= existing.bytes;
                    }
                }
            }

            texture = null;
            return false;
        }

        public override Texture? Get(string name, WrapMode wrapModeS, WrapMode wrapModeT)
        {
            if (string.IsNullOrEmpty(name))
                return null;

            if (tryGetRetained(name, wrapModeS, wrapModeT, out string key, out var cached))
                return cached;

            if (TryGetCached(key, out cached))
            {
                if (capacity > 0)
                    retain(key);
                return cached;
            }

            TaskCompletionSource<Texture?>? tcs;
            Task<Texture?>? taskToWait = null;

            lock (inFlightLock)
            {
                if (tryGetRetained(name, wrapModeS, wrapModeT, out key, out cached) || TryGetCached(key, out cached))
                {
                    if (capacity > 0)
                        retain(key);
                    return cached;
                }

                if (inFlightLookups.TryGetValue(key, out tcs))
                {
                    taskToWait = tcs.Task;
                }
                else
                {
                    tcs = new TaskCompletionSource<Texture?>(TaskCreationOptions.RunContinuationsAsynchronously);
                    inFlightLookups[key] = tcs;
                }
            }

            if (taskToWait != null)
            {
                // Wait for the leader thread to complete loading the texture.
                // Standard Task wait avoids calling osu-framework's TaskExtensions.WaitSafely(),
                // preventing InvalidOperationException on ThreadPool threads.
                taskToWait.GetAwaiter().GetResult();

                if (TryGetCached(key, out var result))
                    return result;

                return null;
            }

            Texture? texture = null;
            try
            {
                texture = base.Get(name, wrapModeS, wrapModeT);

                if (texture != null && capacity > 0)
                    retain(key);

                return texture;
            }
            finally
            {
                lock (inFlightLock)
                {
                    inFlightLookups.Remove(key);
                }
                tcs.TrySetResult(texture);
            }
        }

        /// <summary>
        /// Retrieves a texture asynchronously from the store and retains an LRU cache reference to prevent immediate disposal.
        /// </summary>
        public async Task<Texture?> GetRetainedAsync(string name, WrapMode wrapModeS = WrapMode.None, WrapMode wrapModeT = WrapMode.None, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(name))
                return null;

            if (tryGetRetained(name, wrapModeS, wrapModeT, out string key, out var cached))
                return cached;

            if (TryGetCached(key, out cached))
            {
                if (capacity > 0)
                    retain(key);
                return cached;
            }

            TaskCompletionSource<Texture?>? tcs;
            Task<Texture?>? taskToWait = null;

            lock (inFlightLock)
            {
                if (tryGetRetained(name, wrapModeS, wrapModeT, out key, out cached) || TryGetCached(key, out cached))
                {
                    if (capacity > 0)
                        retain(key);
                    return cached;
                }

                if (inFlightLookups.TryGetValue(key, out tcs))
                {
                    taskToWait = tcs.Task;
                }
                else
                {
                    tcs = new TaskCompletionSource<Texture?>(TaskCreationOptions.RunContinuationsAsynchronously);
                    inFlightLookups[key] = tcs;
                }
            }

            if (taskToWait != null)
            {
                try
                {
                    await taskToWait.WaitAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return null;
                }

                if (TryGetCached(key, out var result))
                    return result;

                return null;
            }

            Texture? texture = null;
            try
            {
                texture = await Task.Run(() => base.Get(name, wrapModeS, wrapModeT), cancellationToken).ConfigureAwait(false);

                if (texture != null && capacity > 0)
                    retain(key);

                return texture;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            finally
            {
                lock (inFlightLock)
                {
                    inFlightLookups.Remove(key);
                }
                tcs.TrySetResult(texture);
            }
        }

        private void retain(string key)
        {
            lock (lruLock)
            {
                if (retainedTextures.TryGetValue(key, out var existing))
                {
                    if (existing.texture.Available)
                    {
                        lruList.Remove(existing.node);
                        lruList.AddFirst(existing.node);
                        return;
                    }

                    retainedTextures.Remove(key);
                    lruList.Remove(existing.node);
                    retainedBytes -= existing.bytes;
                }
            }

            // Acquire retention reference using TryGetCached (increments ref count safely without re-entering TextureStore.get)
            if (!TryGetCached(key, out var retentionRef) || retentionRef == null)
                return;

            long entryBytes = estimateTextureBytes(retentionRef);
            Texture? singleToDispose = null;
            List<Texture>? multipleToDispose = null;

            lock (lruLock)
            {
                if (retainedTextures.TryGetValue(key, out var existing))
                {
                    if (existing.texture.Available)
                    {
                        lruList.Remove(existing.node);
                        lruList.AddFirst(existing.node);
                        singleToDispose = retentionRef;
                    }
                    else
                    {
                        retainedTextures.Remove(key);
                        lruList.Remove(existing.node);
                        retainedBytes -= existing.bytes;
                        var node = lruList.AddFirst(key);
                        retainedTextures[key] = (retentionRef, node, entryBytes);
                        retainedBytes += entryBytes;
                    }
                }
                else
                {
                    var node = lruList.AddFirst(key);
                    retainedTextures[key] = (retentionRef, node, entryBytes);
                    retainedBytes += entryBytes;

                    while (retainedTextures.Count > capacity || (retainedBytes > maxRetainedBytes && retainedTextures.Count > 1))
                    {
                        var oldestKey = lruList.Last!.Value;
                        lruList.RemoveLast();

                        if (retainedTextures.Remove(oldestKey, out var evicted))
                        {
                            retainedBytes -= evicted.bytes;

                            if (singleToDispose == null && multipleToDispose == null)
                            {
                                singleToDispose = evicted.texture;
                            }
                            else
                            {
                                if (multipleToDispose == null)
                                {
                                    multipleToDispose = new List<Texture>(4);
                                    if (singleToDispose != null)
                                    {
                                        multipleToDispose.Add(singleToDispose);
                                        singleToDispose = null;
                                    }
                                }

                                multipleToDispose.Add(evicted.texture);
                            }
                        }
                    }
                }
            }

            singleToDispose?.Dispose();

            if (multipleToDispose != null)
            {
                for (int i = 0; i < multipleToDispose.Count; i++)
                    multipleToDispose[i].Dispose();
            }
        }

        /// <summary>
        /// Evicts and disposes any retained reference for resources starting with <paramref name="name"/>.
        /// </summary>
        public void Invalidate(string name)
        {
            if (string.IsNullOrEmpty(name))
                return;

            List<Texture>? toDispose = null;

            lock (lruLock)
            {
                var node = lruList.First;

                while (node != null)
                {
                    var next = node.Next;
                    string key = node.Value;

                    if (key.StartsWith(name, StringComparison.Ordinal))
                    {
                        lruList.Remove(node);

                        if (retainedTextures.Remove(key, out var item))
                        {
                            retainedBytes -= item.bytes;
                            (toDispose ??= new List<Texture>(2)).Add(item.texture);
                        }
                    }

                    node = next;
                }
            }

            if (toDispose != null)
            {
                for (int i = 0; i < toDispose.Count; i++)
                    toDispose[i].Dispose();
            }
        }

        /// <summary>
        /// Clears all retained texture references.
        /// </summary>
        public void ClearRetained()
        {
            Texture[]? toDispose = null;

            lock (lruLock)
            {
                int count = retainedTextures.Count;
                if (count > 0)
                {
                    toDispose = new Texture[count];
                    int idx = 0;
                    foreach (var entry in retainedTextures.Values)
                        toDispose[idx++] = entry.texture;
                }

                retainedTextures.Clear();
                defaultKeyCache.Clear();
                lruList.Clear();
                retainedBytes = 0;
            }

            lock (inFlightLock)
            {
                inFlightLookups.Clear();
            }

            if (toDispose != null)
            {
                for (int i = 0; i < toDispose.Length; i++)
                    toDispose[i].Dispose();
            }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            ClearRetained();
        }
    }
}
