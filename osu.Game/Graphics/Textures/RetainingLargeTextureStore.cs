// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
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
        private readonly Dictionary<string, (Texture texture, LinkedListNode<string> node)> retainedTextures = new Dictionary<string, (Texture, LinkedListNode<string>)>();
        private readonly LinkedList<string> lruList = new LinkedList<string>();
        private readonly object lruLock = new object();

        public RetainingLargeTextureStore(IRenderer renderer, IResourceStore<TextureUpload>? store = null, int capacity = 128, TextureFilteringMode filteringMode = TextureFilteringMode.Linear, bool manualMipmaps = true)
            : base(renderer, store, filteringMode, manualMipmaps)
        {
            this.capacity = capacity;
        }

        public override Texture? Get(string name, WrapMode wrapModeS, WrapMode wrapModeT)
        {
            var texture = base.Get(name, wrapModeS, wrapModeT);

            if (texture != null && capacity > 0 && !string.IsNullOrEmpty(name))
                retain(name, wrapModeS, wrapModeT);

            return texture;
        }

        private void retain(string name, WrapMode wrapModeS, WrapMode wrapModeT)
        {
            string key = $"{name}:wrap-{(int)wrapModeS}-{(int)wrapModeT}";
            bool needsRetain;

            lock (lruLock)
            {
                if (retainedTextures.TryGetValue(key, out var existing))
                {
                    lruList.Remove(existing.node);
                    lruList.AddFirst(existing.node);
                    needsRetain = false;
                }
                else
                {
                    needsRetain = true;
                }
            }

            if (!needsRetain)
                return;

            // Acquire retention reference outside lruLock to prevent any possibility of lock inversion.
            var retentionRef = base.Get(name, wrapModeS, wrapModeT);
            if (retentionRef == null)
                return;

            Texture? toDispose = null;

            lock (lruLock)
            {
                if (retainedTextures.TryGetValue(key, out var existing))
                {
                    // Concurrent lookup already retained this texture.
                    lruList.Remove(existing.node);
                    lruList.AddFirst(existing.node);
                    toDispose = retentionRef;
                }
                else
                {
                    var node = lruList.AddFirst(key);
                    retainedTextures[key] = (retentionRef, node);

                    if (retainedTextures.Count > capacity)
                    {
                        var oldestKey = lruList.Last!.Value;
                        lruList.RemoveLast();
                        if (retainedTextures.Remove(oldestKey, out var evicted))
                            toDispose = evicted.texture;
                    }
                }
            }

            toDispose?.Dispose();
        }

        /// <summary>
        /// Evicts and disposes any retained reference for resources starting with <paramref name="name"/>.
        /// </summary>
        public void Invalidate(string name)
        {
            if (string.IsNullOrEmpty(name))
                return;

            List<Texture> toDispose = new List<Texture>();

            lock (lruLock)
            {
                var keysToRemove = retainedTextures.Keys.Where(k => k.StartsWith(name, StringComparison.Ordinal)).ToList();

                foreach (var key in keysToRemove)
                {
                    if (retainedTextures.Remove(key, out var item))
                    {
                        lruList.Remove(item.node);
                        toDispose.Add(item.texture);
                    }
                }
            }

            foreach (var tex in toDispose)
                tex.Dispose();
        }

        /// <summary>
        /// Clears all retained texture references.
        /// </summary>
        public void ClearRetained()
        {
            List<Texture> toDispose;

            lock (lruLock)
            {
                toDispose = retainedTextures.Values.Select(v => v.texture).ToList();
                retainedTextures.Clear();
                lruList.Clear();
            }

            foreach (var tex in toDispose)
                tex.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            ClearRetained();
        }
    }
}
