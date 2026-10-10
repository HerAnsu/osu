// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Util;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Edit;
using osuTK;
using Box2 = osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry.Box2;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Core
{
    /// <summary>
    /// Default implementation of <see cref="IToolContext"/> backed by osu!lazer's live editor components.
    /// Supports both direct references and lazy lambda providers for DI lifecycle flexibility.
    /// </summary>
    public class ToolContext : IToolContext
    {
        private readonly Func<EditorBeatmap?> beatmapProvider;
        private readonly Func<IEditorChangeHandler?> changeHandlerProvider;
        private readonly Func<EditorClock?> clockProvider;
        private readonly Func<INotificationOverlay?>? notificationsProvider;

        public ToolContext(EditorBeatmap editorBeatmap, IEditorChangeHandler? changeHandler, EditorClock editorClock)
            : this(() => editorBeatmap, () => changeHandler, () => editorClock, null)
        {
            ArgumentNullException.ThrowIfNull(editorBeatmap);
            ArgumentNullException.ThrowIfNull(editorClock);
        }

        public ToolContext(EditorBeatmap editorBeatmap, IEditorChangeHandler? changeHandler, EditorClock editorClock, INotificationOverlay? notifications)
            : this(() => editorBeatmap, () => changeHandler, () => editorClock, () => notifications)
        {
            ArgumentNullException.ThrowIfNull(editorBeatmap);
            ArgumentNullException.ThrowIfNull(editorClock);
        }

        public ToolContext(Func<EditorBeatmap?> beatmapProvider, Func<IEditorChangeHandler?> changeHandlerProvider, Func<EditorClock?> clockProvider)
            : this(beatmapProvider, changeHandlerProvider, clockProvider, null)
        {
        }

        public ToolContext(Func<EditorBeatmap?> beatmapProvider, Func<IEditorChangeHandler?> changeHandlerProvider, Func<EditorClock?> clockProvider, Func<INotificationOverlay?>? notificationsProvider)
        {
            this.beatmapProvider = beatmapProvider ?? throw new ArgumentNullException(nameof(beatmapProvider));
            this.changeHandlerProvider = changeHandlerProvider ?? throw new ArgumentNullException(nameof(changeHandlerProvider));
            this.clockProvider = clockProvider ?? throw new ArgumentNullException(nameof(clockProvider));
            this.notificationsProvider = notificationsProvider;
        }

        public EditorBeatmap? EditorBeatmap => beatmapProvider();

        public IReadOnlyList<HitObject> SelectedHitObjects => (IReadOnlyList<HitObject>?)EditorBeatmap?.SelectedHitObjects ?? Array.Empty<HitObject>();

        public IEnumerable<OsuHitObject> SelectedOsuObjects => SelectedHitObjects.OfType<OsuHitObject>();

        public IReadOnlyList<HitObject> AllHitObjects => (IReadOnlyList<HitObject>?)EditorBeatmap?.HitObjects ?? Array.Empty<HitObject>();

        public IEnumerable<OsuHitObject> AllOsuObjects => AllHitObjects.OfType<OsuHitObject>();

        public ControlPointInfo ControlPoints => EditorBeatmap?.ControlPointInfo ?? new ControlPointInfo();

        public IBeatmapDifficultyInfo Difficulty => EditorBeatmap?.Difficulty ?? new BeatmapDifficulty();

        public double CurrentTime => clockProvider()?.CurrentTime ?? 0;

        public double SnapTime(double time, double? referenceTime = null)
            => EditorBeatmap?.SnapTime(time, referenceTime) ?? ControlPoints.GetClosestSnappedTime(time, BeatDivisor, referenceTime);

        public double GetBeatLengthAtTime(double referenceTime)
            => EditorBeatmap?.GetBeatLengthAtTime(referenceTime) ?? (ControlPoints.TimingPointAt(referenceTime).BeatLength / BeatDivisor);

        public int BeatDivisor => EditorBeatmap?.BeatDivisor ?? 4;

        public TimingControlPoint TimingPointAt(double time) => ControlPoints.TimingPointAt(time);

        public double BeatLengthAt(double time) => TimingPointAt(time).BeatLength;

        public DifficultyControlPoint DifficultyPointAt(double time)
            => (ControlPoints as LegacyControlPointInfo)?.DifficultyPointAt(time) ?? DifficultyControlPoint.DEFAULT;

        public EffectControlPoint EffectPointAt(double time) => ControlPoints.EffectPointAt(time);

        public double SliderVelocityAt(double time) => Difficulty.SliderMultiplier * DifficultyPointAt(time).SliderVelocity;

        public double SnapToDivisor(double time, int divisor, double? referenceTime = null)
            => ControlPoints.GetClosestSnappedTime(time, divisor, referenceTime);

        public int ClosestBeatDivisor(double time, double? referenceTime = null)
            => ControlPoints.GetClosestBeatDivisor(time, referenceTime);

        public bool IsSnapped(double time, int divisor, double tolerance = 2.0, double? referenceTime = null)
            => Math.Abs(time - SnapToDivisor(time, divisor, referenceTime)) <= tolerance;

        public void Add(HitObject hitObject) => EditorBeatmap?.Add(hitObject);

        public void AddRange(IEnumerable<HitObject> hitObjects) => EditorBeatmap?.AddRange(hitObjects);

        public void Remove(HitObject hitObject) => EditorBeatmap?.Remove(hitObject);

        public void RemoveRange(IEnumerable<HitObject> hitObjects) => EditorBeatmap?.RemoveRange(hitObjects);

        public void Update(HitObject hitObject) => EditorBeatmap?.Update(hitObject);

        public void UpdateRange(IEnumerable<HitObject> hitObjects)
        {
            if (EditorBeatmap is null) return;

            foreach (var h in hitObjects)
                EditorBeatmap.Update(h);
        }

        public void SetSelection(IEnumerable<HitObject> hitObjects)
        {
            if (EditorBeatmap is not null)
            {
                EditorBeatmap.SelectedHitObjects.Clear();
                EditorBeatmap.SelectedHitObjects.AddRange(hitObjects);
            }
        }

        public void ClearSelection() => EditorBeatmap?.SelectedHitObjects.Clear();

        public void Mutate(Action mutation)
        {
            ArgumentNullException.ThrowIfNull(mutation);

            var ch = changeHandlerProvider();
            if (ch != null)
            {
                ch.BeginChange();
                try
                {
                    mutation();
                }
                finally
                {
                    ch.EndChange();
                }
            }
            else if (EditorBeatmap != null)
            {
                EditorBeatmap.BeginChange();
                try
                {
                    mutation();
                }
                finally
                {
                    EditorBeatmap.EndChange();
                }
            }
            else
            {
                mutation();
            }
        }

        public void SaveState()
        {
            changeHandlerProvider()?.SaveState();
        }

        public Box2 GetSelectionBounds() => SelectedOsuObjects.GetBoundingBox();

        public Vector2 GetSelectionCenter() => SelectedOsuObjects.GetGeometricCenter();

        public void TranslateSelection(Vector2 delta)
        {
            Mutate(() =>
            {
                var selected = SelectedOsuObjects.ToList();
                if (selected.Count == 0) return;

                foreach (var ho in selected)
                {
                    ho.Translate(delta);
                    Update(ho);
                }
            });
        }

        public void RotateSelection(double angleRadians, Vector2? origin = null)
        {
            Mutate(() =>
            {
                var selected = SelectedOsuObjects.ToList();
                if (selected.Count == 0) return;

                var centre = origin ?? selected.GetGeometricCenter();
                foreach (var ho in selected)
                {
                    ho.Rotate(centre, angleRadians);
                    Update(ho);
                }
            });
        }

        public void RotateSelectionDegrees(float angleDegrees, Vector2? origin = null)
            => RotateSelection(float.DegreesToRadians(angleDegrees), origin);

        public void ScaleSelection(Vector2 scale, Vector2? origin = null)
        {
            Mutate(() =>
            {
                var selected = SelectedOsuObjects.ToList();
                if (selected.Count == 0) return;

                var centre = origin ?? selected.GetGeometricCenter();
                foreach (var ho in selected)
                {
                    ho.Scale(centre, scale);
                    Update(ho);
                }
            });
        }

        public void ScaleSelection(float scale, Vector2? origin = null)
            => ScaleSelection(new Vector2(scale), origin);

        public void FlipSelectionHorizontally(float? axisX = null)
        {
            Mutate(() =>
            {
                var selected = SelectedOsuObjects.ToList();
                if (selected.Count == 0) return;

                float x = axisX ?? selected.GetGeometricCenter().X;
                foreach (var ho in selected)
                {
                    ho.FlipHorizontally(x);
                    Update(ho);
                }
            });
        }

        public void FlipSelectionVertically(float? axisY = null)
        {
            Mutate(() =>
            {
                var selected = SelectedOsuObjects.ToList();
                if (selected.Count == 0) return;

                float y = axisY ?? selected.GetGeometricCenter().Y;
                foreach (var ho in selected)
                {
                    ho.FlipVertically(y);
                    Update(ho);
                }
            });
        }

        public bool Seek(double time) => clockProvider()?.Seek(time) ?? false;

        public void SeekSmoothlyTo(double time) => clockProvider()?.SeekSmoothlyTo(time);

        public bool SeekToSelectionStart()
        {
            var selected = SelectedHitObjects;
            if (selected.Count == 0) return false;

            double minTime = double.MaxValue;
            foreach (var ho in selected)
            {
                if (ho.StartTime < minTime)
                    minTime = ho.StartTime;
            }

            return minTime < double.MaxValue && Seek(minTime);
        }

        public bool SeekToSelectionEnd()
        {
            var selected = SelectedHitObjects;
            if (selected.Count == 0) return false;

            double maxTime = double.MinValue;
            foreach (var ho in selected)
            {
                double end = ho.GetEndTime();
                if (end > maxTime)
                    maxTime = end;
            }

            return maxTime > double.MinValue && Seek(maxTime);
        }

        public void Notify(LocalisableString message, bool error = false)
        {
            var overlay = notificationsProvider?.Invoke();
            if (overlay == null) return;

            if (error)
                overlay.Post(new SimpleErrorNotification { Text = message });
            else
                overlay.Post(new SimpleNotification { Text = message });
        }
    }
}
