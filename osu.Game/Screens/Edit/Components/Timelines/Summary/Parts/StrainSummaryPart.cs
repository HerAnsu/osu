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
using osu.Game.Rulesets.Objects;

namespace osu.Game.Screens.Edit.Components.Timelines.Summary.Parts
{
    /// <summary>
    /// Displays a background difficulty strain waveform graph across the entire beatmap summary timeline.
    /// </summary>
    public partial class StrainSummaryPart : TimelinePart, IHasTooltip
    {
        private const int display_granularity = 160;

        private readonly BarGraph graph;

        [Resolved]
        private EditorClock editorClock { get; set; } = null!;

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
                Alpha = 0.5f,
            });
        }

        [BackgroundDependencyLoader]
        private void load(OsuColour colours, OverlayColourProvider colourProvider)
        {
            graph.Colour = ColourInfo.GradientVertical(
                colours.Orange1.Opacity(0.85f),
                colourProvider.Colour2.Opacity(0.35f)
            );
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
                calculationCts = new CancellationTokenSource();
                var token = calculationCts.Token;

                Task.Run(() => computeStrain(token), token);
            }, 250);
        }

        private void computeStrain(CancellationToken token)
        {
            if (EditorBeatmap == null || EditorBeatmap.HitObjects.Count == 0)
            {
                Scheduler.Add(() =>
                {
                    if (token.IsCancellationRequested) return;

                    currentStrainValues = Array.Empty<float>();
                    graph.Values = Array.Empty<float>();
                });
                return;
            }

            try
            {
                token.ThrowIfCancellationRequested();

                var playable = EditorBeatmap.PlayableBeatmap;
                var ruleset = EditorBeatmap.BeatmapInfo.Ruleset.CreateInstance();
                var workingBeatmap = new FlatWorkingBeatmap(playable);
                var calculator = ruleset.CreateDifficultyCalculator(workingBeatmap);

                double[] peaks = calculator.CalculateStrainPeaks(token);
                token.ThrowIfCancellationRequested();

                double length = editorClock.TrackLength;
                if (!double.IsFinite(length) || length <= 0)
                    length = playable.GetLastObjectTime();
                if (length <= 0)
                    length = 60000;

                trackDuration = length;

                float[] displayValues = new float[display_granularity];

                if (peaks.Length > 0)
                {
                    double windowMs = length / display_granularity;

                    for (int i = 0; i < display_granularity; i++)
                    {
                        double startTime = i * windowMs;
                        double endTime = (i + 1) * windowMs;

                        int startPeak = Math.Clamp((int)(startTime / 400.0), 0, peaks.Length - 1);
                        int endPeak = Math.Clamp((int)(endTime / 400.0), 0, peaks.Length - 1);

                        double maxStrain = 0;

                        for (int p = startPeak; p <= endPeak; p++)
                        {
                            if (peaks[p] > maxStrain)
                                maxStrain = peaks[p];
                        }

                        displayValues[i] = (float)maxStrain;
                    }
                }

                Scheduler.Add(() =>
                {
                    if (token.IsCancellationRequested) return;

                    currentStrainValues = displayValues;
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
            graph.FadeTo(0.85f, 200, Easing.OutQuint);
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            graph.FadeTo(0.5f, 200, Easing.OutQuint);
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
