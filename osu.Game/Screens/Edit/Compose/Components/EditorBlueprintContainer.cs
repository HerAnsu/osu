// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Input;
using osu.Framework.Input.Events;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;

namespace osu.Game.Screens.Edit.Compose.Components
{
    public abstract partial class EditorBlueprintContainer : BlueprintContainer<HitObject>
    {
        [Resolved]
        protected EditorClock EditorClock { get; private set; }

        [Resolved]
        protected EditorBeatmap Beatmap { get; private set; }

        protected readonly HitObjectComposer Composer;

        private HitObjectUsageEventBuffer usageEventBuffer;

        protected InputManager InputManager { get; private set; }

        protected EditorBlueprintContainer(HitObjectComposer composer)
        {
            Composer = composer;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            SelectedItems.BindTo(Beatmap.SelectedHitObjects);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            InputManager = GetContainingInputManager();

            Beatmap.HitObjectAdded += AddBlueprintFor;
            Beatmap.HitObjectRemoved += RemoveBlueprintFor;
            Beatmap.SelectedHitObjects.CollectionChanged += updateSelectionLifetime;

            if (Composer != null)
            {
                foreach (var obj in Composer.HitObjects)
                    AddBlueprintFor(obj.HitObject);

                usageEventBuffer = new HitObjectUsageEventBuffer(Composer.Playfield);
                usageEventBuffer.HitObjectUsageBegan += AddBlueprintFor;
                usageEventBuffer.HitObjectUsageFinished += RemoveBlueprintFor;
                usageEventBuffer.HitObjectUsageTransferred += TransferBlueprintFor;
            }
        }

        protected override void Update()
        {
            base.Update();
            usageEventBuffer?.Update();
        }

        protected override IEnumerable<SelectionBlueprint<HitObject>> SortForMovement(IReadOnlyList<SelectionBlueprint<HitObject>> blueprints)
        {
            if (blueprints.Count <= 1)
                return blueprints;

            bool isSorted = true;
            for (int i = 1; i < blueprints.Count; i++)
            {
                if (blueprints[i].Item.StartTime < blueprints[i - 1].Item.StartTime)
                {
                    isSorted = false;
                    break;
                }
            }

            if (isSorted)
                return blueprints;

            var sorted = new List<SelectionBlueprint<HitObject>>(blueprints);
            sorted.Sort((a, b) => a.Item.StartTime.CompareTo(b.Item.StartTime));
            return sorted;
        }

        protected void ApplySnapResultTime(SnapResult result, double referenceTime)
        {
            if (!result.Time.HasValue || !double.IsFinite(result.Time.Value) || !double.IsFinite(referenceTime))
                return;

            // Apply the start time at the newly snapped-to position
            double offset = result.Time.Value - referenceTime;

            if (offset != 0 && double.IsFinite(offset))
                Beatmap.PerformOnSelection(obj => obj.StartTime += offset);
        }

        protected override void AddBlueprintFor(HitObject item)
        {
            if (item is IBarLine)
                return;

            base.AddBlueprintFor(item);
        }

        /// <summary>
        /// Invoked when a <see cref="HitObject"/> has been transferred to another <see cref="DrawableHitObject"/>.
        /// </summary>
        /// <param name="hitObject">The hit object which has been assigned to a new drawable.</param>
        /// <param name="drawableObject">The new drawable that is representing the hit object.</param>
        protected virtual void TransferBlueprintFor(HitObject hitObject, DrawableHitObject drawableObject)
        {
        }

        protected override void DragOperationCompleted()
        {
            base.DragOperationCompleted();

            // handle positional change etc.
            foreach (var item in SelectedItems)
                Beatmap.Update(item);
        }

        protected override bool OnDoubleClick(DoubleClickEvent e)
        {
            if (!base.OnDoubleClick(e))
                return false;

            if (ClickedBlueprint?.Item != null && double.IsFinite(ClickedBlueprint.Item.StartTime))
                EditorClock?.SeekSmoothlyTo(ClickedBlueprint.Item.StartTime);
            return true;
        }

        protected override SelectionBlueprintContainer CreateSelectionBlueprintContainer() => new HitObjectOrderedSelectionContainer { RelativeSizeAxes = Axes.Both };

        protected override SelectionHandler<HitObject> CreateSelectionHandler() => new EditorSelectionHandler();

        private const int max_bulk_keep_alive = 64;
        private readonly HashSet<HitObject> keptAliveObjects = new HashSet<HitObject>();

        protected override void SelectAll()
        {
            // Do not KeepAllAlive() on large beatmaps as holding all DHOs alive simultaneously
            // across an entire song forces GPU overdraw of thousands of sliders and drops FPS to single digits.
            if (Beatmap.HitObjects.Count <= max_bulk_keep_alive)
                Composer.Playfield.KeepAllAlive();

            if (SelectedItems.Count == 0)
            {
                SelectedItems.AddRange(Beatmap.HitObjects);
            }
            else
            {
                var selectedSet = new HashSet<HitObject>(SelectedItems);
                var unselected = new List<HitObject>(Math.Max(0, Beatmap.HitObjects.Count - SelectedItems.Count));
                var hitObjects = Beatmap.HitObjects;
                for (int i = 0; i < hitObjects.Count; i++)
                {
                    var ho = hitObjects[i];
                    if (!selectedSet.Contains(ho))
                        unselected.Add(ho);
                }

                if (unselected.Count > 0)
                    SelectedItems.AddRange(unselected);
            }
        }

        /// <summary>
        /// Ensures that newly-selected hitobjects are kept alive
        /// and drops that keep-alive from newly-deselected objects.
        /// </summary>
        private void updateSelectionLifetime(object sender, NotifyCollectionChangedEventArgs e)
        {
            // For large selections (e.g. Select All or large pattern editing),
            // do not force thousands of HitObjects to stay alive across the entire beatmap simultaneously,
            // as this keeps thousands of DrawableHitObjects loaded in the Playfield and crushes frame rate.
            // When selection exceeds threshold, only objects naturally in view will have active drawables/blueprints.
            if (Beatmap.SelectedHitObjects.Count > max_bulk_keep_alive)
            {
                if (keptAliveObjects.Count > 0)
                {
                    foreach (var obj in keptAliveObjects)
                        Composer.Playfield.SetKeepAlive(obj, false);
                    keptAliveObjects.Clear();
                }

                return;
            }

            if (e.NewItems != null)
            {
                for (int i = 0; i < e.NewItems.Count; i++)
                {
                    var hitObject = (HitObject)e.NewItems[i]!;
                    if (keptAliveObjects.Add(hitObject))
                        Composer.Playfield.SetKeepAlive(hitObject, true);
                }
            }

            if (e.OldItems != null)
            {
                for (int i = 0; i < e.OldItems.Count; i++)
                {
                    var hitObject = (HitObject)e.OldItems[i]!;
                    if (keptAliveObjects.Remove(hitObject))
                        Composer.Playfield.SetKeepAlive(hitObject, false);
                }
            }

            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                foreach (var obj in keptAliveObjects)
                    Composer.Playfield.SetKeepAlive(obj, false);
                keptAliveObjects.Clear();
            }
        }

        protected override void OnBlueprintSelected(SelectionBlueprint<HitObject> blueprint)
        {
            base.OnBlueprintSelected(blueprint);

            if (Beatmap.SelectedHitObjects.Count <= max_bulk_keep_alive && keptAliveObjects.Add(blueprint.Item))
                Composer.Playfield.SetKeepAlive(blueprint.Item, true);
        }

        protected override void OnBlueprintDeselected(SelectionBlueprint<HitObject> blueprint)
        {
            base.OnBlueprintDeselected(blueprint);

            if (keptAliveObjects.Remove(blueprint.Item))
                Composer.Playfield.SetKeepAlive(blueprint.Item, false);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            SelectedItems.UnbindAll();

            if (Beatmap != null)
            {
                Beatmap.HitObjectAdded -= AddBlueprintFor;
                Beatmap.HitObjectRemoved -= RemoveBlueprintFor;
                Beatmap.SelectedHitObjects.CollectionChanged -= updateSelectionLifetime;
            }

            if (Composer != null)
            {
                foreach (var obj in keptAliveObjects)
                    Composer.Playfield.SetKeepAlive(obj, false);
                keptAliveObjects.Clear();
            }

            usageEventBuffer?.Dispose();
        }
    }
}
