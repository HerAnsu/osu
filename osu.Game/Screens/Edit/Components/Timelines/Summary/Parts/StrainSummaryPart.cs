// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Extensions;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Overlays;
using osuTK.Graphics;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Screens.Edit.Components.Timelines.Summary.Parts
{
    /// <summary>
    /// Displays a background difficulty strain waveform graph across the entire beatmap summary timeline.
    /// </summary>
    public partial class StrainSummaryPart : TimelinePart, IHasTooltip
    {
        private const int display_granularity = 2048;

        private readonly BarGraph graph;

        [Resolved]
        private EditorClock editorClock { get; set; } = null!;

        private OsuColour colours = null!;

        private float[]? currentStrainValues;
        private double trackDuration = 60000;

        /// <summary>
        /// The computed strain values for testing and external observation.
        /// </summary>
        public IReadOnlyList<float>? StrainValues => currentStrainValues;

        private CancellationTokenSource? calculationCts;
        private ScheduledDelegate? scheduledCalculation;

        public StrainSummaryPart()
        {
            AddInternal(graph = new BarGraph
            {
                RelativeSizeAxes = Axes.Both,
                Direction = BarDirection.BottomToTop,
                Blending = BlendingParameters.Additive,
                Alpha = 0.5f,
            });
        }

        [BackgroundDependencyLoader]
        private void load(OsuColour colours)
        {
            this.colours = colours;
            updateGraphColour();
        }

        private void updateGraphColour()
        {
            var starRating = EditorBeatmap?.BeatmapInfo?.StarRating ?? 0;
            var baseColour = starRating > 0 ? colours.ForStarDifficulty(starRating) : colours.Orange1;

            // Ensure color has radiant perceptual luminance so dark indigo/violet star ratings pop on dark background
            float maxChannel = Math.Max(baseColour.R, Math.Max(baseColour.G, baseColour.B));
            float boost = maxChannel < 0.75f ? 0.88f / Math.Max(0.15f, maxChannel) : 1.0f;

            Color4 vibrantColour = new Color4(
                Math.Clamp(baseColour.R * boost, 0f, 1f),
                Math.Clamp(baseColour.G * boost, 0f, 1f),
                Math.Clamp(baseColour.B * boost, 0f, 1f),
                1f
            );

            // Glowing vertical gradient: bright luminous body fading into background
            graph.Colour = ColourInfo.GradientVertical(
                vibrantColour.Opacity(0.50f),
                vibrantColour.Opacity(0.03f)
            );

            // Highlighted razor-sharp neon cap along the waveform crest
            graph.CapColour = vibrantColour.Opacity(0.95f);
        }

        protected override void LoadBeatmap(EditorBeatmap beatmap)
        {
            if (EditorBeatmap.IsNotNull())
            {
                EditorBeatmap.HitObjectUpdated -= onBeatmapChanged;
                EditorBeatmap.HitObjectAdded -= onBeatmapChanged;
                EditorBeatmap.HitObjectRemoved -= onBeatmapChanged;
            }

            base.LoadBeatmap(beatmap);

            if (EditorBeatmap.IsNotNull())
            {
                EditorBeatmap.HitObjectUpdated += onBeatmapChanged;
                EditorBeatmap.HitObjectAdded += onBeatmapChanged;
                EditorBeatmap.HitObjectRemoved += onBeatmapChanged;
            }

            requestCalculation();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            requestCalculation();
        }

        private void onBeatmapChanged(HitObject obj) => requestCalculation();

        private void requestCalculation()
        {
            scheduledCalculation?.Cancel();
            calculationCts?.Cancel();
            calculationCts?.Dispose();
            calculationCts = null;

            if (!IsLoaded)
                return;

            scheduledCalculation = Scheduler.AddDelayed(() =>
            {
                if (EditorBeatmap == null || EditorBeatmap.HitObjects.Count == 0)
                {
                    currentStrainValues = Array.Empty<float>();
                    graph.Values = Array.Empty<float>();
                    return;
                }

                calculationCts = new CancellationTokenSource();
                var token = calculationCts.Token;

                // Create an isolated snapshot of the beatmap on the Update thread
                // so that background thread difficulty calculation does not trigger UI mutation events.
                var cleanBeatmap = new Beatmap<HitObject>
                {
                    BeatmapInfo = EditorBeatmap.BeatmapInfo.Clone(),
                    ControlPointInfo = EditorBeatmap.ControlPointInfo.DeepClone(),
                    Difficulty = EditorBeatmap.Difficulty.Clone(),
                };

                for (int i = 0; i < EditorBeatmap.HitObjects.Count; i++)
                    cleanBeatmap.HitObjects.Add(EditorBeatmap.HitObjects[i].CloneWithoutEvents());

                double length = editorClock.TrackLength;
                if (!double.IsFinite(length) || length <= 0)
                    length = EditorBeatmap.PlayableBeatmap.GetLastObjectTime();
                if (length <= 0)
                    length = 60000;

                trackDuration = length;

                var ruleset = EditorBeatmap.BeatmapInfo.Ruleset.CreateInstance();

                Task.Run(() => computeStrain(cleanBeatmap, ruleset, length, token), token);
            }, 250);
        }

        private void computeStrain(IBeatmap cleanBeatmap, Ruleset ruleset, double length, CancellationToken token)
        {
            try
            {
                token.ThrowIfCancellationRequested();

                var workingBeatmap = new FlatWorkingBeatmap(cleanBeatmap);
                var calculator = ruleset.CreateDifficultyCalculator(workingBeatmap);

                double[] peaks = calculator.CalculateStrainPeaks(length, display_granularity, token);
                token.ThrowIfCancellationRequested();

                float[] displayValues = new float[peaks.Length];
                float maxStrain = 0;

                for (int i = 0; i < peaks.Length; i++)
                {
                    float val = (float)peaks[i];
                    if (val > maxStrain)
                        maxStrain = val;
                }

                if (maxStrain > 0)
                {
                    // 1. Gaussian envelope smoothing filter (radius = 4, sigma = 1.8) to eliminate noisy micro-teeth
                    // while faithfully preserving the macro rhythmic contours of bursts, drops, and density peaks.
                    float[] smoothed = new float[peaks.Length];
                    for (int i = 0; i < peaks.Length; i++)
                    {
                        float sum = 0;
                        float weightSum = 0;
                        for (int k = -4; k <= 4; k++)
                        {
                            int idx = Math.Clamp(i + k, 0, peaks.Length - 1);
                            float weight = MathF.Exp(-0.5f * (k * k) / (1.8f * 1.8f));
                            sum += (float)peaks[idx] * weight;
                            weightSum += weight;
                        }
                        smoothed[i] = sum / weightSum;
                    }

                    // 2. Power-law perceptual scaling (x^0.75) to gracefully balance the extreme dynamic range of osu! strains,
                    // allowing musical verses and buildups to remain distinct while enabling intense drops to soar across the timeline.
                    for (int i = 0; i < peaks.Length; i++)
                    {
                        float norm = smoothed[i] / maxStrain;
                        displayValues[i] = norm > 0 ? MathF.Pow(norm, 0.75f) * maxStrain : 0;
                    }
                }

                Scheduler.Add(() =>
                {
                    if (token.IsCancellationRequested) return;

                    updateGraphColour();
                    currentStrainValues = displayValues;
                    graph.MaxValue = Math.Max(1.0f, maxStrain * 1.06f);
                    graph.Values = displayValues;
                });
            }
            catch (OperationCanceledException)
            {
                // Expected when new edits arrive before previous calculation finishes.
            }
            catch (Exception ex)
            {
                osu.Framework.Logging.Logger.Error(ex, "Failed to compute strain in StrainSummaryPart");
            }
        }

        protected override bool OnHover(HoverEvent e)
        {
            graph.FadeTo(1.0f, 200, Easing.OutQuint);
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            graph.FadeTo(0.6f, 200, Easing.OutQuint);
            base.OnHoverLost(e);
        }

        public LocalisableString TooltipText
        {
            get
            {
                if (currentStrainValues == null || currentStrainValues.Length == 0 || trackDuration <= 0)
                    return string.Empty;

                var mouseState = GetContainingInputManager()?.CurrentState?.Mouse;
                if (mouseState == null)
                    return string.Empty;

                float localX = ToLocalSpace(mouseState.Position).X;
                float progress = Math.Clamp(localX / DrawWidth, 0f, 1f);

                double time = progress * trackDuration;
                int index = Math.Clamp((int)(progress * currentStrainValues.Length), 0, currentStrainValues.Length - 1);
                float strain = currentStrainValues[index];

                return $"{time.ToEditorFormattedString()} • Strain: {strain:F1}";
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            scheduledCalculation?.Cancel();
            calculationCts?.Cancel();
            calculationCts?.Dispose();

            if (EditorBeatmap.IsNotNull())
            {
                EditorBeatmap.HitObjectUpdated -= onBeatmapChanged;
                EditorBeatmap.HitObjectAdded -= onBeatmapChanged;
                EditorBeatmap.HitObjectRemoved -= onBeatmapChanged;
            }
        }
    }
}
