// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Rulesets.Edit;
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
    /// Decoupled facade providing mapping tools access to active editor state and safe transactional mutations.
    /// Shields tool business logic from direct coupling to heavy editor presentation containers.
    /// Implements <see cref="IBeatSnapProvider"/> for native timeline and beat snap integration.
    /// </summary>
    public interface IToolContext : IBeatSnapProvider
    {
        /// <summary>
        /// Currently selected hit objects in the editor.
        /// </summary>
        IReadOnlyList<HitObject> SelectedHitObjects { get; }

        /// <summary>
        /// Selected hit objects filtered and typed as <see cref="OsuHitObject"/>.
        /// </summary>
        IEnumerable<OsuHitObject> SelectedOsuObjects => SelectedHitObjects.OfType<OsuHitObject>();

        /// <summary>
        /// All hit objects on the active beatmap.
        /// </summary>
        IReadOnlyList<HitObject> AllHitObjects { get; }

        /// <summary>
        /// All hit objects on the active beatmap filtered and typed as <see cref="OsuHitObject"/>.
        /// </summary>
        IEnumerable<OsuHitObject> AllOsuObjects => AllHitObjects.OfType<OsuHitObject>();

        /// <summary>
        /// Timing and difficulty control points of the active beatmap.
        /// </summary>
        ControlPointInfo ControlPoints { get; }

        /// <summary>
        /// Beatmap difficulty settings (SliderMultiplier, CS, AR, etc.).
        /// </summary>
        IBeatmapDifficultyInfo Difficulty { get; }

        /// <summary>
        /// Current timeline playback position in milliseconds.
        /// </summary>
        double CurrentTime { get; }

        /// <summary>
        /// The active <see cref="EditorBeatmap"/> if available.
        /// </summary>
        EditorBeatmap? EditorBeatmap => null;

        /// <summary>
        /// Adds a hit object to the active beatmap.
        /// </summary>
        void Add(HitObject hitObject) => EditorBeatmap?.Add(hitObject);

        /// <summary>
        /// Adds a sequence of hit objects to the active beatmap.
        /// </summary>
        void AddRange(IEnumerable<HitObject> hitObjects) => EditorBeatmap?.AddRange(hitObjects);

        /// <summary>
        /// Removes a hit object from the active beatmap.
        /// </summary>
        void Remove(HitObject hitObject) => EditorBeatmap?.Remove(hitObject);

        /// <summary>
        /// Removes a sequence of hit objects from the active beatmap.
        /// </summary>
        void RemoveRange(IEnumerable<HitObject> hitObjects) => EditorBeatmap?.RemoveRange(hitObjects);

        /// <summary>
        /// Updates a hit object, re-applying defaults and reprocessing the beatmap.
        /// </summary>
        void Update(HitObject hitObject) => EditorBeatmap?.Update(hitObject);

        /// <summary>
        /// Updates a collection of hit objects, re-applying defaults and reprocessing the beatmap.
        /// </summary>
        void UpdateRange(IEnumerable<HitObject> hitObjects)
        {
            if (EditorBeatmap is null) return;
            foreach (var h in hitObjects)
                EditorBeatmap.Update(h);
        }

        /// <summary>
        /// Sets the editor's active selection.
        /// </summary>
        void SetSelection(IEnumerable<HitObject> hitObjects)
        {
            if (EditorBeatmap is not null)
            {
                EditorBeatmap.SelectedHitObjects.Clear();
                EditorBeatmap.SelectedHitObjects.AddRange(hitObjects);
            }
        }

        /// <summary>
        /// Clears the editor's active selection.
        /// </summary>
        void ClearSelection() => EditorBeatmap?.SelectedHitObjects.Clear();

        /// <summary>
        /// Executes an atomic mutation to the beatmap with transactional undo/redo registration.
        /// </summary>
        void Mutate(Action mutation);

        /// <summary>
        /// Commits the current state explicitly into the editor's change history.
        /// </summary>
        void SaveState();

        double IBeatSnapProvider.SnapTime(double time, double? referenceTime)
            => EditorBeatmap?.SnapTime(time, referenceTime) ?? ControlPoints.GetClosestSnappedTime(time, BeatDivisor, referenceTime);

        double IBeatSnapProvider.GetBeatLengthAtTime(double referenceTime)
            => EditorBeatmap?.GetBeatLengthAtTime(referenceTime) ?? (ControlPoints.TimingPointAt(referenceTime).BeatLength / BeatDivisor);

        int IBeatSnapProvider.BeatDivisor => EditorBeatmap?.BeatDivisor ?? 4;

        /// <summary>
        /// Retrieves the active <see cref="TimingControlPoint"/> at <paramref name="time"/>.
        /// </summary>
        TimingControlPoint TimingPointAt(double time) => ControlPoints.TimingPointAt(time);

        /// <summary>
        /// Retrieves the active full beat length in milliseconds at <paramref name="time"/>.
        /// </summary>
        double BeatLengthAt(double time) => TimingPointAt(time).BeatLength;

        /// <summary>
        /// Retrieves the active <see cref="DifficultyControlPoint"/> at <paramref name="time"/>.
        /// </summary>
        DifficultyControlPoint DifficultyPointAt(double time) => (ControlPoints as LegacyControlPointInfo)?.DifficultyPointAt(time) ?? DifficultyControlPoint.DEFAULT;

        /// <summary>
        /// Retrieves the active <see cref="EffectControlPoint"/> at <paramref name="time"/>.
        /// </summary>
        EffectControlPoint EffectPointAt(double time) => ControlPoints.EffectPointAt(time);

        /// <summary>
        /// Calculates the effective slider velocity multiplier at <paramref name="time"/>,
        /// combining beatmap base <see cref="IBeatmapDifficultyInfo.SliderMultiplier"/> and the active difficulty point multiplier.
        /// </summary>
        double SliderVelocityAt(double time) => Difficulty.SliderMultiplier * DifficultyPointAt(time).SliderVelocity;

        /// <summary>
        /// Snaps <paramref name="time"/> to a specific beat divisor (e.g. 1/4, 1/3, 1/8) rather than the global editor divisor.
        /// </summary>
        double SnapToDivisor(double time, int divisor, double? referenceTime = null)
            => ControlPoints.GetClosestSnappedTime(time, divisor, referenceTime);

        /// <summary>
        /// Returns the closest beat snap divisor for <paramref name="time"/>.
        /// </summary>
        int ClosestBeatDivisor(double time, double? referenceTime = null)
            => ControlPoints.GetClosestBeatDivisor(time, referenceTime);

        /// <summary>
        /// Checks whether <paramref name="time"/> aligns with the given beat divisor within a specified tolerance in milliseconds.
        /// </summary>
        bool IsSnapped(double time, int divisor, double tolerance = 2.0, double? referenceTime = null)
            => Math.Abs(time - SnapToDivisor(time, divisor, referenceTime)) <= tolerance;

        /// <summary>
        /// Computes the bounding box covering all currently selected osu! hit objects.
        /// </summary>
        Box2 GetSelectionBounds() => SelectedOsuObjects.GetBoundingBox();

        /// <summary>
        /// Computes the geometric center point of the current selection.
        /// </summary>
        Vector2 GetSelectionCenter() => SelectedOsuObjects.GetGeometricCenter();

        /// <summary>
        /// Translates all currently selected hit objects by <paramref name="delta"/>,
        /// registering the mutation atomically in editor history.
        /// </summary>
        void TranslateSelection(Vector2 delta)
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

        /// <summary>
        /// Rotates all currently selected hit objects around <paramref name="origin"/> (or selection center if null)
        /// by <paramref name="angleRadians"/>, registering the mutation atomically in editor history.
        /// </summary>
        void RotateSelection(double angleRadians, Vector2? origin = null)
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

        /// <summary>
        /// Rotates all currently selected hit objects around <paramref name="origin"/> (or selection center if null)
        /// by <paramref name="angleDegrees"/>, registering the mutation atomically in editor history.
        /// </summary>
        void RotateSelectionDegrees(float angleDegrees, Vector2? origin = null)
            => RotateSelection(float.DegreesToRadians(angleDegrees), origin);

        /// <summary>
        /// Scales all currently selected hit objects relative to <paramref name="origin"/> (or selection center if null)
        /// by <paramref name="scale"/>, registering the mutation atomically in editor history.
        /// </summary>
        void ScaleSelection(Vector2 scale, Vector2? origin = null)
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

        /// <summary>
        /// Scales all currently selected hit objects uniformly relative to <paramref name="origin"/> (or selection center if null)
        /// by <paramref name="scale"/>, registering the mutation atomically in editor history.
        /// </summary>
        void ScaleSelection(float scale, Vector2? origin = null)
            => ScaleSelection(new Vector2(scale), origin);

        /// <summary>
        /// Flips all currently selected hit objects horizontally across <paramref name="axisX"/> (or selection center X if null),
        /// registering the mutation atomically in editor history.
        /// </summary>
        void FlipSelectionHorizontally(float? axisX = null)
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

        /// <summary>
        /// Flips all currently selected hit objects vertically across <paramref name="axisY"/> (or selection center Y if null),
        /// registering the mutation atomically in editor history.
        /// </summary>
        void FlipSelectionVertically(float? axisY = null)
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

        /// <summary>
        /// Seeks playback to the specified <paramref name="time"/> in milliseconds.
        /// </summary>
        bool Seek(double time) => false;

        /// <summary>
        /// Seeks playback smoothly to the specified <paramref name="time"/> in milliseconds.
        /// </summary>
        void SeekSmoothlyTo(double time) { }

        /// <summary>
        /// Seeks playback to the start time of the earliest selected hit object.
        /// </summary>
        bool SeekToSelectionStart()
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

        /// <summary>
        /// Seeks playback to the end time of the latest selected hit object.
        /// </summary>
        bool SeekToSelectionEnd()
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

        /// <summary>
        /// Posts an in-game notification to the user via the notification overlay.
        /// </summary>
        void Notify(LocalisableString message, bool error = false) { }
    }
}
