// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Development;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Textures;
using osu.Framework.Logging;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics.Backgrounds;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Textures;
using osu.Game.Screens.Play;
using osuTK;

namespace osu.Game.Screens.Backgrounds
{
    public partial class BackgroundScreenBeatmap : BackgroundScreen
    {
        /// <summary>
        /// The amount of blur to apply when full user blur is requested.
        /// </summary>
        public const float USER_BLUR_FACTOR = 25;

        protected Background Background => dimmable.CurrentBackground;

        private const double switch_decode_delay_ms = 60;

        private WorkingBeatmap beatmap;
        private WorkingBeatmap currentBeatmap;
        private WorkingBeatmap loadingBeatmap;
        private CancellationTokenSource cancellationSource;
        private ScheduledDelegate pendingLoadDelegate;
        private LargeTextureStore textures;

        /// <summary>
        /// Whether or not user-configured settings relating to brightness of elements should be ignored.
        /// </summary>
        /// <remarks>
        /// Beatmap background screens should not apply user settings by default.
        /// </remarks>
        public readonly Bindable<bool> IgnoreUserSettings = new Bindable<bool>(true);

        /// <summary>
        /// Whether or not the storyboard loaded should completely hide the background behind it.
        /// </summary>
        public readonly Bindable<bool> StoryboardReplacesBackground = new Bindable<bool>();

        /// <summary>
        /// The amount of blur to be applied in addition to user-specified blur.
        /// </summary>
        public readonly Bindable<float> BlurAmount = new BindableFloat();

        /// <summary>
        /// The amount of dim to be used when <see cref="IgnoreUserSettings"/> is <c>true</c>.
        /// </summary>
        public readonly Bindable<float> DimWhenUserSettingsIgnored = new Bindable<float>();

        internal readonly Bindable<bool> IsBreakTime = new Bindable<bool>();

        private readonly DimmableBackground dimmable;

        protected virtual DimmableBackground CreateFadeContainer() => new DimmableBackground { RelativeSizeAxes = Axes.Both };

        public BackgroundScreenBeatmap(WorkingBeatmap beatmap = null)
        {
            this.beatmap = beatmap;

            InternalChild = dimmable = CreateFadeContainer();

            dimmable.StoryboardReplacesBackground.BindTo(StoryboardReplacesBackground);
            dimmable.IgnoreUserSettings.BindTo(IgnoreUserSettings);
            dimmable.IsBreakTime.BindTo(IsBreakTime);
            dimmable.BlurAmount.BindTo(BlurAmount);
            dimmable.DimWhenUserSettingsIgnored.BindTo(DimWhenUserSettingsIgnored);
        }

        [BackgroundDependencyLoader]
        private void load(LargeTextureStore textures)
        {
            this.textures = textures;

            if (beatmap != null)
            {
                var initialTexture = beatmap.GetBackground() ?? textures.Get(@"Backgrounds/bg1");
                dimmable.CrossFade(initialTexture, duration: 500);
                currentBeatmap = beatmap;
            }
            else
            {
                dimmable.CrossFade(textures.Get(@"Backgrounds/bg1"), duration: 500);
            }
        }

        public WorkingBeatmap Beatmap
        {
            get => beatmap;
            set
            {
                if (beatmap == value && beatmap != null)
                    return;

                if (beatmap != null && value != null && currentBeatmap?.BeatmapInfo.BackgroundEquals(value.BeatmapInfo) == true)
                {
                    beatmap = value;
                    return;
                }

                beatmap = value;

                void triggerLoad()
                {
                    if (currentBeatmap?.BeatmapInfo.BackgroundEquals(beatmap?.BeatmapInfo) == true)
                    {
                        pendingLoadDelegate?.Cancel();
                        pendingLoadDelegate = null;
                        return;
                    }

                    if (loadingBeatmap?.BeatmapInfo.BackgroundEquals(beatmap?.BeatmapInfo) == true
                        && (cancellationSource?.IsCancellationRequested == false || pendingLoadDelegate?.State == ScheduledDelegate.RunState.Waiting))
                    {
                        return;
                    }

                    pendingLoadDelegate?.Cancel();
                    pendingLoadDelegate = null;
                    cancellationSource?.Cancel();
                    cancellationSource?.Dispose();
                    cancellationSource = null;

                    var targetBeatmap = beatmap;

                    // Instant VRAM fast-path: if the full-resolution background is already retained in GPU memory,
                    // cross-fade on the same frame with zero ThreadPool dispatch or CancellationTokenSource allocation.
                    if (targetBeatmap != null)
                    {
                        var cachedTexture = targetBeatmap.TryGetCachedBackground();
                        if (cachedTexture != null)
                        {
                            if (cachedTexture.Available)
                            {
                                loadingBeatmap = null;
                                currentBeatmap = targetBeatmap;
                                dimmable.CrossFade(cachedTexture);
                                return;
                            }

                            RetainingLargeTextureStore.DisposeIfRefCounted(cachedTexture);
                        }
                    }

                    void startAsyncLoad()
                    {
                        if (targetBeatmap != beatmap)
                            return;

                        cancellationSource = new CancellationTokenSource();
                        loadingBeatmap = targetBeatmap;
                        var token = cancellationSource.Token;

                        Task.Run(async () =>
                        {
                            Texture texture = null;

                            try
                            {
                                if (targetBeatmap != null)
                                    texture = await targetBeatmap.GetBackgroundAsync(token).ConfigureAwait(false);
                            }
                            catch (OperationCanceledException)
                            {
                                return;
                            }
                            catch (Exception e)
                            {
                                Logger.Error(e, "Failed to load beatmap background asynchronously.");
                            }

                            if (token.IsCancellationRequested)
                            {
                                RetainingLargeTextureStore.DisposeIfRefCounted(texture);
                                return;
                            }

                            if (texture is { Available: false })
                            {
                                RetainingLargeTextureStore.DisposeIfRefCounted(texture);
                                texture = null;
                            }

                            texture ??= textures?.Get(@"Backgrounds/bg1");

                            Schedule(() =>
                            {
                                if (token.IsCancellationRequested)
                                {
                                    RetainingLargeTextureStore.DisposeIfRefCounted(texture);
                                    return;
                                }

                                if (texture is { Available: false })
                                {
                                    RetainingLargeTextureStore.DisposeIfRefCounted(texture);
                                    texture = textures?.Get(@"Backgrounds/bg1");
                                }

                                loadingBeatmap = null;
                                currentBeatmap = targetBeatmap;

                                if (texture != null)
                                    dimmable.CrossFade(texture);
                            });
                        }, token);
                    }

                    // Coalesce cold full-resolution background decodes when rapidly switching beatmaps
                    // so intermediate 1080p/4K images do not flood ImageSharp and the GPU upload queue.
                    if (!DebugUtils.IsNUnitRunning && currentBeatmap != null && targetBeatmap != null)
                    {
                        loadingBeatmap = targetBeatmap;
                        pendingLoadDelegate = Scheduler.AddDelayed(startAsyncLoad, switch_decode_delay_ms);
                    }
                    else
                    {
                        startAsyncLoad();
                    }
                }

                if (!IsLoaded)
                    Schedule(triggerLoad);
                else if (ThreadSafety.IsUpdateThread)
                    triggerLoad();
                else
                    Schedule(triggerLoad);
            }
        }

        public override bool Equals(BackgroundScreen other)
        {
            if (!(other is BackgroundScreenBeatmap otherBeatmapBackground)) return false;

            return base.Equals(other) && beatmap == otherBeatmapBackground.Beatmap;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            pendingLoadDelegate?.Cancel();
            pendingLoadDelegate = null;

            try
            {
                cancellationSource?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            cancellationSource?.Dispose();
            cancellationSource = null;
        }

        public partial class DimmableBackground : UserDimContainer
        {
            /// <summary>
            /// The amount of blur to be applied to the background in addition to user-specified blur.
            /// </summary>
            /// <remarks>
            /// Used in contexts where there can potentially be both user and screen-specified blurring occuring at the same time, such as in <see cref="PlayerLoader"/>
            /// </remarks>
            public readonly Bindable<float> BlurAmount = new BindableFloat();

            public readonly Bindable<bool> StoryboardReplacesBackground = new Bindable<bool>();

            private readonly Background backgroundA;
            private readonly Background backgroundB;
            private Background currentBackground;

            public Background CurrentBackground => currentBackground ?? backgroundA;

            public Background Background
            {
                get => CurrentBackground;
                set
                {
                    if (value == null) return;

                    currentBackground?.FadeOut(250);
                    base.Add(currentBackground = value);
                    currentBackground.BlurTo(blurTarget, 0, Easing.OutQuint);
                    currentBackground.FadeInFromZero(500, Easing.OutQuint);
                }
            }

            public DimmableBackground()
            {
                base.Add(backgroundA = new Background { RelativeSizeAxes = Axes.Both, Alpha = 0 });
                base.Add(backgroundB = new Background { RelativeSizeAxes = Axes.Both, Alpha = 0 });
                currentBackground = backgroundA;
            }

            internal void CrossFade(Texture texture, double duration = 500)
            {
                if (texture == null || !texture.Available)
                {
                    RetainingLargeTextureStore.DisposeIfRefCounted(texture);
                    return;
                }

                var next = ReferenceEquals(currentBackground, backgroundA) ? backgroundB : backgroundA;
                var previous = currentBackground;

                if (ReferenceEquals(previous?.Sprite.Texture, texture))
                    return;

                var oldNextTexture = next.Sprite.Texture;
                next.Sprite.Texture = texture;
                if (!ReferenceEquals(oldNextTexture, texture))
                    RetainingLargeTextureStore.DisposeIfRefCounted(oldNextTexture);

                next.ForceRedraw();
                next.BlurTo(blurTarget, 0);

                if (previous != null)
                {
                    base.ChangeChildDepth(next, -1);
                    base.ChangeChildDepth(previous, 0);
                    previous.FadeOut(duration > 0 ? duration : 250, Easing.OutQuint)
                            .OnComplete(bg =>
                            {
                                if (ReferenceEquals(bg, currentBackground))
                                    return;

                                var fadedTexture = bg.Sprite.Texture;
                                bg.Sprite.Texture = null;
                                RetainingLargeTextureStore.DisposeIfRefCounted(fadedTexture);
                            });
                }

                if (duration > 0)
                    next.FadeInFromZero(duration, Easing.OutQuint);
                else
                    next.FadeIn();

                currentBackground = next;
            }

            protected override void Dispose(bool isDisposing)
            {
                if (backgroundA != null)
                {
                    var texA = backgroundA.Sprite.Texture;
                    backgroundA.Sprite.Texture = null;
                    RetainingLargeTextureStore.DisposeIfRefCounted(texA);
                }

                if (backgroundB != null)
                {
                    var texB = backgroundB.Sprite.Texture;
                    backgroundB.Sprite.Texture = null;
                    RetainingLargeTextureStore.DisposeIfRefCounted(texB);
                }

                base.Dispose(isDisposing);
            }

            private Bindable<double> userBlurLevel { get; set; }

            public override void Add(Drawable drawable)
            {
                ArgumentNullException.ThrowIfNull(drawable);

                if (drawable is Background)
                    throw new InvalidOperationException($"Use {nameof(Background)} to set a background.");

                base.Add(drawable);
            }

            /// <summary>
            /// As an optimisation, we add the two blur portions to be applied rather than actually applying two separate blurs.
            /// </summary>
            private Vector2 blurTarget => !IgnoreUserSettings.Value
                ? new Vector2(BlurAmount.Value + (float)(userBlurLevel?.Value ?? 0) * USER_BLUR_FACTOR)
                : new Vector2(BlurAmount.Value);

            [BackgroundDependencyLoader]
            private void load(OsuConfigManager config)
            {
                userBlurLevel = config.GetBindable<double>(OsuSetting.BlurLevel);
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                userBlurLevel.ValueChanged += _ => UpdateVisuals();
                BlurAmount.ValueChanged += _ => UpdateVisuals();
                StoryboardReplacesBackground.ValueChanged += _ => UpdateVisuals();
            }

            protected override float DimLevel
            {
                get
                {
                    if ((IgnoreUserSettings.Value || ShowStoryboard.Value) && StoryboardReplacesBackground.Value)
                        return 1;

                    return base.DimLevel;
                }
            }

            protected override void UpdateVisuals()
            {
                base.UpdateVisuals();

                backgroundA?.BlurTo(blurTarget, BACKGROUND_FADE_DURATION, Easing.OutQuint);
                backgroundB?.BlurTo(blurTarget, BACKGROUND_FADE_DURATION, Easing.OutQuint);
                if (currentBackground != backgroundA && currentBackground != backgroundB)
                    currentBackground?.BlurTo(blurTarget, BACKGROUND_FADE_DURATION, Easing.OutQuint);
            }
        }
    }
}
