// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Development;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.PolygonExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Textures;
using osu.Game.Overlays;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Select
{
    public partial class PanelSetBackground : Container
    {
        /// <summary>
        /// Limits concurrent background image decodes across all carousel panels so stopping a scroll
        /// does not flood the ThreadPool with 15-20 simultaneous ImageSharp decodes.
        /// </summary>
        private static readonly SemaphoreSlim load_semaphore = new SemaphoreSlim(Math.Clamp(Environment.ProcessorCount / 2, 2, 4));

        /// <summary>
        /// Tracks active on-screen panel loads so off-screen preloads yield decode slots to visible panels.
        /// </summary>
        private static int active_visible_loads;

        /// <summary>
        /// Caps total concurrent panel decode tasks so settling a scroll cannot queue 100+ pending GPU uploads.
        /// </summary>
        private const int max_active_decode_tasks = 8;
        private static int active_decode_tasks;

        /// <summary>
        /// Spreads newly decoded texture applications across frames to keep GPU upload frametime smooth.
        /// </summary>
        private const int max_applies_per_frame = 2;
        private static double last_apply_frame_time = double.NaN;
        private static int applies_this_frame;

        /// <summary>
        /// Caps background decode dispatches per 16ms window so high-FPS update loops (300-1000 Hz)
        /// do not flood the renderer's texture upload queue.
        /// </summary>
        private const double dispatch_window_ms = 16;
        private const int max_dispatches_per_window = 3;
        private static double last_dispatch_window_time = double.NaN;
        private static int dispatches_this_window;

        [Resolved]
        private BeatmapCarousel? beatmapCarousel { get; set; }

        private Box? fallbackBox;
        private Sprite? sprite;

        private WorkingBeatmap? working;

        private CancellationTokenSource? loadCancellation;

        private bool hasNoBackground;

        public WorkingBeatmap? Beatmap
        {
            get => working;
            set
            {
                if (ReferenceEquals(working, value))
                    return;

                if (value == null)
                {
                    working = null;
                    hasNoBackground = false;
                    cancelActiveLoad();

                    if (sprite != null)
                    {
                        var oldTexture = sprite.Texture;
                        sprite.Texture = null;
                        sprite.Alpha = 0;
                        RetainingLargeTextureStore.DisposeIfRefCounted(oldTexture);
                    }

                    if (fallbackBox != null)
                        fallbackBox.Alpha = 1;

                    return;
                }

                // this guard papers over excessive refreshes of the background asset which occur if `working == value` type guards are used.
                // the root cause of why `working == value` type guards fail here is that `SongSelect` will invalidate working beatmaps very often
                // (via https://github.com/ppy/osu/blob/d3ae20dd882381e109c20ca00ee5237e4dd1750d/osu.Game/Screens/SelectV2/SongSelect.cs#L506-L507),
                // due to a variety of causes, ranging from "someone typed a letter in the search box" (which triggers a refilter -> presentation of new items -> `ensureGlobalBeatmapValid()`),
                // to "someone just went into the editor and replaced every single file in the set, including the background".
                // the following guard approximates the most appropriate debounce criterion, which is the contents of the actual asset that is supposed to be displayed in the background,
                // i.e. if the hash of the new background file matches the old, then we do not bother updating the working beatmap here.
                //
                // note that this is basically a reimplementation of the caching scheme in `WorkingBeatmapCache.getBackgroundFromStore()`,
                // which cannot be used directly by retrieving the texture and checking texture reference equality,
                // because missing the cache would incur a synchronous texture load on the update thread.
                if (working != null)
                {
                    if (ReferenceEquals(working.BeatmapSetInfo, value.BeatmapSetInfo) &&
                        string.Equals(working.Metadata?.BackgroundFile, value.Metadata?.BackgroundFile, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }

                    if (working.TryGetCachedBackgroundFileHash(out string? oldHash) &&
                        value.TryGetCachedBackgroundFileHash(out string? newHash) &&
                        oldHash == newHash)
                    {
                        return;
                    }
                }

                working = value;
                hasNoBackground = string.IsNullOrEmpty(value.Metadata?.BackgroundFile);
                cancelActiveLoad();

                if (sprite != null)
                {
                    var oldTexture = sprite.Texture;
                    sprite.Texture = null;
                    sprite.Alpha = 0;
                    RetainingLargeTextureStore.DisposeIfRefCounted(oldTexture);
                }

                if (fallbackBox != null)
                    fallbackBox.Alpha = 1;

                tryApplyCachedTexture();
            }
        }

        public PanelSetBackground()
        {
            RelativeSizeAxes = Axes.Both;
        }

        protected override void Update()
        {
            base.Update();

            if (sprite == null)
                return;

            if (fallbackBox != null && fallbackBox.Alpha > 0 && sprite.Texture != null && sprite.Alpha >= 1f)
                fallbackBox.Alpha = 0;

            if (sprite.Texture != null || working == null || hasNoBackground)
                return;

            bool isFastScrolling = beatmapCarousel?.IsScrollingFast == true;

            // Skip 1000 Hz lock-heavy cache polling when an async load is already in flight unless scrolling fast.
            if (loadCancellation != null && !isFastScrolling)
                return;

            // Always apply an already-cached VRAM texture immediately, even during fast scrolling.
            if (tryApplyCachedTexture())
                return;

            if (isFastScrolling)
            {
                // Only cancel queued off-screen loads while scrolling fast; let visible panels already decoding finish cleanly.
                if (loadCancellation != null && !isSpriteOnScreen())
                    cancelActiveLoad();

                return;
            }

            loadContentIfRequired();
        }

        [BackgroundDependencyLoader]
        private void load(OverlayColourProvider colourProvider)
        {
            InternalChildren = new Drawable[]
            {
                fallbackBox = new Box
                {
                    Depth = 1,
                    RelativeSizeAxes = Axes.Both,
                    Colour = ColourInfo.GradientHorizontal(colourProvider.Background3, colourProvider.Background4),
                },
                sprite = new Sprite
                {
                    Depth = 0,
                    RelativeSizeAxes = Axes.Both,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    FillMode = FillMode.Fill,
                    Alpha = 0,
                },
                new FillFlowContainer
                {
                    Depth = -1,
                    RelativeSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    // This makes the gradient not be perfectly horizontal, but diagonal at a ~40° angle
                    Shear = new Vector2(0.8f, 0),
                    Children = new[]
                    {
                        // The left half with no gradient applied
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Color4.Black.Opacity(0.5f),
                            Width = 0.4f,
                        },
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0.5f), Color4.Black.Opacity(0.3f)),
                            Width = 0.2f,
                        },
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0.3f), Color4.Black.Opacity(0.2f)),
                            // Slightly more than 1.0 in total to account for shear.
                            Width = 0.45f,
                        },
                    }
                },
            };

            tryApplyCachedTexture();
        }

        private bool isSpriteOnScreen() =>
            sprite != null && beatmapCarousel?.ScreenSpaceDrawQuad.Intersects(sprite.ScreenSpaceDrawQuad) != false;

        private bool tryApplyCachedTexture()
        {
            if (sprite == null || sprite.Texture != null || working == null || hasNoBackground)
                return false;

            var cached = working.TryGetCachedPanelBackground();
            if (cached == null)
                return false;

            cancelActiveLoad();
            applyTexture(cached, isCacheHit: true);
            return true;
        }

        private void applyTexture(Texture texture, bool isCacheHit)
        {
            if (sprite == null || !texture.Available)
            {
                RetainingLargeTextureStore.DisposeIfRefCounted(texture);
                return;
            }

            var oldTexture = sprite.Texture;
            sprite.Texture = texture;
            if (!ReferenceEquals(oldTexture, texture))
                RetainingLargeTextureStore.DisposeIfRefCounted(oldTexture);

            if (isSpriteOnScreen())
                sprite.FadeInFromZero(isCacheHit ? 100 : 220, Easing.OutQuint);
            else
            {
                sprite.Alpha = 1;
                if (fallbackBox != null)
                    fallbackBox.Alpha = 0;
            }
        }

        private void scheduleBudgetedApply(WorkingBeatmap target, CancellationToken token, Texture texture)
        {
            Schedule(() =>
            {
                if (token.IsCancellationRequested || target != working || sprite == null)
                {
                    RetainingLargeTextureStore.DisposeIfRefCounted(texture);
                    return;
                }

                double frameTime = Time.Current;
                if (frameTime != last_apply_frame_time)
                {
                    last_apply_frame_time = frameTime;
                    applies_this_frame = 0;
                }

                if (!DebugUtils.IsNUnitRunning && applies_this_frame >= max_applies_per_frame)
                {
                    scheduleBudgetedApply(target, token, texture);
                    return;
                }

                applies_this_frame++;
                applyTexture(texture, isCacheHit: false);
            });
        }

        private void loadContentIfRequired()
        {
            // A load is already in progress if the cancellation token is non-null, or already loaded.
            if (sprite == null || sprite.Texture != null || working == null || hasNoBackground)
                return;

            // Instant VRAM fast-path: bypasses fast-scroll suppression and ThreadPool completely.
            if (tryApplyCachedTexture())
                return;

            if (loadCancellation != null)
                return;

            if (beatmapCarousel?.IsScrollingFast == true)
                return;

            bool onScreen = isSpriteOnScreen();

            // Prioritise visible panels over off-screen preloads so visible covers always appear first,
            // and keep at least one decode slot reserved for visible panels.
            if (!onScreen && (Volatile.Read(ref active_visible_loads) > 0 || load_semaphore.CurrentCount <= 1))
                return;

            if (!DebugUtils.IsNUnitRunning)
            {
                int maxActive = onScreen ? max_active_decode_tasks + 4 : max_active_decode_tasks;
                if (Volatile.Read(ref active_decode_tasks) >= maxActive)
                    return;

                double frameTime = Time.Current;
                if (double.IsNaN(last_dispatch_window_time) || frameTime - last_dispatch_window_time >= dispatch_window_ms)
                {
                    last_dispatch_window_time = frameTime;
                    dispatches_this_window = 0;
                }

                if (dispatches_this_window >= max_dispatches_per_window || (!onScreen && dispatches_this_window > 0))
                    return;

                dispatches_this_window++;
            }

            var cts = loadCancellation = new CancellationTokenSource();
            var token = cts.Token;
            var target = working;

            if (onScreen)
                Interlocked.Increment(ref active_visible_loads);

            Interlocked.Increment(ref active_decode_tasks);

            Task.Run(async () =>
            {
                bool acquired = false;
                Texture? texture = null;

                try
                {
                    if (token.IsCancellationRequested)
                        return;

                    await load_semaphore.WaitAsync(token).ConfigureAwait(false);
                    acquired = true;

                    if (token.IsCancellationRequested)
                        return;

                    texture = target.GetPanelBackground();
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch
                {
                }
                finally
                {
                    if (acquired)
                        load_semaphore.Release();

                    if (onScreen)
                        Interlocked.Decrement(ref active_visible_loads);

                    Interlocked.Decrement(ref active_decode_tasks);
                }

                if (token.IsCancellationRequested)
                {
                    RetainingLargeTextureStore.DisposeIfRefCounted(texture);
                    return;
                }

                if (texture == null)
                {
                    Schedule(() =>
                    {
                        if (target == working)
                            hasNoBackground = true;
                    });
                    return;
                }

                scheduleBudgetedApply(target, token, texture);
            }, token);
        }

        private void cancelActiveLoad()
        {
            if (loadCancellation == null)
                return;

            try
            {
                loadCancellation.Cancel();
                loadCancellation.Dispose();
            }
            catch (ObjectDisposedException)
            {
            }

            loadCancellation = null;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            cancelActiveLoad();

            if (sprite != null)
            {
                var oldTexture = sprite.Texture;
                sprite.Texture = null;
                RetainingLargeTextureStore.DisposeIfRefCounted(oldTexture);
            }
        }

        public partial class PanelBeatmapBackground : Sprite
        {
            private readonly IWorkingBeatmap working;
            private readonly CancellationToken cancellationToken;

            public PanelBeatmapBackground(IWorkingBeatmap working, CancellationToken cancellationToken = default)
            {
                ArgumentNullException.ThrowIfNull(working);

                this.working = working;
                this.cancellationToken = cancellationToken;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                Texture = working.GetPanelBackground();
            }

            protected override void Dispose(bool isDisposing)
            {
                var oldTexture = Texture;
                Texture = null;
                RetainingLargeTextureStore.DisposeIfRefCounted(oldTexture);

                base.Dispose(isDisposing);
            }
        }
    }
}
