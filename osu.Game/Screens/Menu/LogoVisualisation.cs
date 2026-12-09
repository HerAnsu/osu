// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Rendering.Vertices;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Textures;
using osu.Game.Beatmaps;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Menu
{
    /// <summary>
    /// A visualiser that reacts to music coming from beatmaps.
    /// </summary>
    public partial class LogoVisualisation : Drawable
    {
        /// <summary>
        /// The number of bars to jump each update iteration.
        /// </summary>
        private const int index_change = 5;

        /// <summary>
        /// The maximum length of each bar in the visualiser. Will be reduced when kiai is not activated.
        /// </summary>
        private const float bar_length = 600;

        /// <summary>
        /// The number of bars in one rotation of the visualiser.
        /// </summary>
        private const int bars_per_visualiser = 200;

        /// <summary>
        /// How many times we should stretch around the circumference (overlapping overselves).
        /// </summary>
        private const float visualiser_rounds = 5;

        /// <summary>
        /// How much should each bar go down each millisecond (based on a full bar).
        /// </summary>
        private const float decay_per_millisecond = 0.0024f;

        /// <summary>
        /// Number of milliseconds between each amplitude update.
        /// </summary>
        private const float time_between_updates = 50;

        /// <summary>
        /// The minimum amplitude to show a bar.
        /// </summary>
        private const float amplitude_dead_zone = 1f / bar_length;

        private static readonly float bar_width_factor = MathF.Sqrt(2 * (1 - MathF.Cos(float.DegreesToRadians(360f / bars_per_visualiser)))) / 2f;

        private static readonly (Vector2 UnitBarPosition, Vector2 DirectionCosSin)[] precomputed_bar_geometry;

        static LogoVisualisation()
        {
            const int rounds = (int)visualiser_rounds;
            const int total = rounds * bars_per_visualiser;
            precomputed_bar_geometry = new (Vector2, Vector2)[total];

            for (int i = 0; i < bars_per_visualiser; i++)
            {
                for (int j = 0; j < rounds; j++)
                {
                    float rotation = float.DegreesToRadians(i / (float)bars_per_visualiser * 360f + j * 360f / visualiser_rounds);
                    (float rotationSin, float rotationCos) = MathF.SinCos(rotation);

                    var unitBarPos = new Vector2(rotationCos * 0.5f + 0.5f, rotationSin * 0.5f + 0.5f);
                    var dirCosSin = new Vector2(rotationCos, rotationSin);

                    precomputed_bar_geometry[i * rounds + j] = (unitBarPos, dirCosSin);
                }
            }
        }

        private int indexOffset;
        private bool hasActiveAmplitudes;

        /// <summary>
        /// The relative movement of bars based on input amplification. Defaults to 1.
        /// </summary>
        public float Magnitude { get; set; } = 1;

        private readonly float[] frequencyAmplitudes = new float[256];

        private IShader shader = null!;
        private Texture texture = null!;

        public LogoVisualisation()
        {
            Blending = BlendingParameters.Additive;
        }

        private readonly List<IHasAmplitudes> amplitudeSources = new List<IHasAmplitudes>();

        public void AddAmplitudeSource(IHasAmplitudes amplitudeSource)
        {
            amplitudeSources.Add(amplitudeSource);
        }

        [BackgroundDependencyLoader]
        private void load(IRenderer renderer, ShaderManager shaders)
        {
            texture = renderer.WhitePixel;
            shader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, FragmentShaderDescriptor.TEXTURE);
        }

        private readonly float[] temporalAmplitudes = new float[ChannelAmplitudes.AMPLITUDES_SIZE];

        [Resolved]
        private IBeatSyncProvider beatSyncProvider { get; set; } = null!;

        private void updateAmplitudes()
        {
            Array.Clear(temporalAmplitudes);

            addAmplitudesFromSource(beatSyncProvider);

            for (int i = 0; i < amplitudeSources.Count; i++)
                addAmplitudesFromSource(amplitudeSources[i]);

            float kiaiMultiplier = beatSyncProvider.CheckIsKiaiTime() ? 1 : 0.5f;
            bool updatedAny = false;

            for (int i = 0; i < bars_per_visualiser; i++)
            {
                int srcIndex = i + indexOffset;
                if (srcIndex >= bars_per_visualiser)
                    srcIndex -= bars_per_visualiser;

                float targetAmplitude = temporalAmplitudes[srcIndex] * kiaiMultiplier;

                if (targetAmplitude > frequencyAmplitudes[i])
                {
                    frequencyAmplitudes[i] = targetAmplitude;
                    updatedAny = true;
                }
            }

            if (updatedAny)
            {
                hasActiveAmplitudes = true;
                Invalidate(Invalidation.DrawNode);
            }

            indexOffset = (indexOffset + index_change) % bars_per_visualiser;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            var delayed = Scheduler.AddDelayed(updateAmplitudes, time_between_updates, true);
            delayed.PerformRepeatCatchUpExecutions = false;
        }

        protected override void Update()
        {
            base.Update();

            if (!hasActiveAmplitudes)
                return;

            float decayFactor = (float)Time.Elapsed * decay_per_millisecond;
            if (decayFactor == 0)
                return;

            float decayMultiplier = 1f - decayFactor;
            float decayOffset = 0.03f * decayFactor;
            bool anyRemaining = false;

            for (int i = 0; i < bars_per_visualiser; i++)
            {
                float amp = frequencyAmplitudes[i];
                if (amp <= 0)
                    continue;

                // 3% of extra bar length to make it a little faster when bar is almost at its minimum
                amp = amp * decayMultiplier - decayOffset;
                if (amp > 0)
                {
                    frequencyAmplitudes[i] = amp;
                    anyRemaining = true;
                }
                else
                {
                    frequencyAmplitudes[i] = 0;
                }
            }

            hasActiveAmplitudes = anyRemaining;
            Invalidate(Invalidation.DrawNode);
        }

        protected override DrawNode CreateDrawNode() => new VisualisationDrawNode(this);

        private void addAmplitudesFromSource(IHasAmplitudes source)
        {
            ArgumentNullException.ThrowIfNull(source);

            var amplitudes = source.CurrentAmplitudes.FrequencyAmplitudes.Span;
            int length = Math.Min(amplitudes.Length, temporalAmplitudes.Length);

            for (int i = 0; i < length; i++)
                temporalAmplitudes[i] += amplitudes[i];
        }

        private class VisualisationDrawNode : DrawNode
        {
            protected new LogoVisualisation Source => (LogoVisualisation)base.Source;

            private IShader shader = null!;
            private Texture texture = null!;

            // Assuming the logo is a circle, we don't need a second dimension.
            private float size;

            private static readonly Color4 transparent_white = Color4.White.Opacity(0.2f);

            private readonly float[] audioData = new float[bars_per_visualiser];
            private bool hasVisibleBars;

            private IVertexBatch<TexturedVertex2D>? vertexBatch;

            public VisualisationDrawNode(LogoVisualisation source)
                : base(source)
            {
            }

            public override void ApplyState()
            {
                base.ApplyState();

                shader = Source.shader;
                texture = Source.texture;
                size = Source.DrawSize.X;

                if (!Source.hasActiveAmplitudes)
                {
                    hasVisibleBars = false;
                    return;
                }

                var srcSpan = Source.frequencyAmplitudes.AsSpan(0, bars_per_visualiser);
                srcSpan.CopyTo(audioData);

                bool visible = false;
                for (int i = 0; i < bars_per_visualiser; i++)
                {
                    if (audioData[i] >= amplitude_dead_zone)
                    {
                        visible = true;
                        break;
                    }
                }

                hasVisibleBars = visible;
            }

            protected override void Draw(IRenderer renderer)
            {
                base.Draw(renderer);

                if (size <= 0 || !hasVisibleBars)
                    return;

                const int rounds = (int)visualiser_rounds;
                vertexBatch ??= renderer.CreateQuadBatch<TexturedVertex2D>(bars_per_visualiser * rounds, 1);

                shader.Bind();

                Vector2 inflation = DrawInfo.MatrixInverse.ExtractScale().Xy;

                ColourInfo colourInfo = DrawColourInfo.Colour;
                colourInfo.ApplyChild(transparent_white);

                float barWidth = size * bar_width_factor;
                float halfBarWidth = barWidth * 0.5f;
                float inflationOverBarWidth = inflation.Y / barWidth;

                var matrix = DrawInfo.Matrix;
                Vector2 origin = Vector2Extensions.Transform(Vector2.Zero, matrix);
                Vector2 xAxis = Vector2Extensions.Transform(Vector2.UnitX, matrix) - origin;
                Vector2 yAxis = Vector2Extensions.Transform(Vector2.UnitY, matrix) - origin;
                Vector2 sizeXAxis = xAxis * size;
                Vector2 sizeYAxis = yAxis * size;

                var addAction = vertexBatch.AddAction;
                var geometry = precomputed_bar_geometry;

                for (int i = 0; i < bars_per_visualiser; i++)
                {
                    float amp = audioData[i];
                    if (amp < amplitude_dead_zone)
                        continue;

                    float barHeight = bar_length * amp;
                    // barSize by itself will make it smooth more in the X axis than in the Y axis, this reverts that.
                    var inflationPercentage = new Vector2(inflation.X / barHeight, inflationOverBarWidth);

                    int baseGeomIndex = i * rounds;

                    for (int j = 0; j < rounds; j++)
                    {
                        ref readonly var geom = ref geometry[baseGeomIndex + j];

                        Vector2 tPos = origin + sizeXAxis * geom.UnitBarPosition.X + sizeYAxis * geom.UnitBarPosition.Y;
                        Vector2 dir = geom.DirectionCosSin;
                        Vector2 tDir = xAxis * dir.X + yAxis * dir.Y;
                        Vector2 tPerp = xAxis * (-dir.Y) + yAxis * dir.X;

                        // The distance between the position and the sides of the bar.
                        Vector2 tBottomOffset = tPerp * halfBarWidth;
                        // The distance between the bottom side of the bar and the top side.
                        Vector2 tAmplitudeOffset = tDir * barHeight;

                        Vector2 p0 = tPos - tBottomOffset;
                        Vector2 p2 = tPos + tBottomOffset;

                        var rectangle = new Quad(p0, p0 + tAmplitudeOffset, p2, p2 + tAmplitudeOffset);

                        renderer.DrawQuad(
                            texture,
                            rectangle,
                            colourInfo,
                            null,
                            addAction,
                            inflationPercentage);
                    }
                }

                shader.Unbind();
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);

                vertexBatch?.Dispose();
            }
        }
    }
}
