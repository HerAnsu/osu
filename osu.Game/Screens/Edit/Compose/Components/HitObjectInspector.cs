// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Threading;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;

namespace osu.Game.Screens.Edit.Compose.Components
{
    public partial class HitObjectInspector : EditorInspector
    {
        private readonly NotifyCollectionChangedEventHandler onSelectedHitObjectsChanged;
        private IBindable<HitObject>? placementObject;

        public HitObjectInspector()
        {
            onSelectedHitObjectsChanged = (_, _) => updateInspectorText();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            EditorBeatmap.SelectedHitObjects.CollectionChanged += onSelectedHitObjectsChanged;
            placementObject = EditorBeatmap.PlacementObject.GetBoundCopy();
            placementObject.BindValueChanged(_ => updateInspectorText());
            EditorBeatmap.TransactionBegan += updateInspectorText;
            EditorBeatmap.TransactionEnded += updateInspectorText;
            updateInspectorText();
        }

        private ScheduledDelegate? rollingTextUpdate;

        private void updateInspectorText()
        {
            InspectorText.Clear();
            rollingTextUpdate?.Cancel();
            rollingTextUpdate = null;

            IReadOnlyList<HitObject> objects;

            if (EditorBeatmap.SelectedHitObjects.Count > 0)
                objects = EditorBeatmap.SelectedHitObjects;
            else if (EditorBeatmap.PlacementObject.Value != null)
                objects = [EditorBeatmap.PlacementObject.Value];
            else
                objects = Array.Empty<HitObject>();

            AddInspectorValues(objects);

            // Only continuously roll updates when actively placing or examining a single object whose properties might be modified live.
            // For multi-object selections, the displayed range and count are static and already update via collection changed and transaction events.
            if (objects.Count == 1 || EditorBeatmap.PlacementObject.Value != null)
                rollingTextUpdate ??= Scheduler.AddDelayed(updateInspectorText, 250);
        }

        protected virtual void AddInspectorValues(IReadOnlyList<HitObject> objects)
        {
            switch (objects.Count)
            {
                case 0:
                    AddValue("No selection");
                    break;

                case 1:
                    var selected = objects[0];

                    if (selected is IHasDuration duration)
                    {
                        AddHeader("Time");
                        AddValue($"{selected.StartTime:#,0.##} - {duration.EndTime:#,0.##} ms");

                        if (selected is IHasRepeats repeats && repeats.RepeatCount > 0)
                        {
                            AddHeader("Duration");
                            AddValue($"{duration.Duration:#,0.##} ms");
                            AddValue($"({repeats.RepeatCount:#,0.##} repeats)");
                        }
                        else
                        {
                            AddHeader("Duration");
                            AddValue($"{duration.Duration:#,0.##} ms");
                        }
                    }
                    else
                    {
                        AddHeader("Time");
                        AddValue($"{selected.StartTime:#,0.##} ms");
                    }

                    switch (selected)
                    {
                        case IHasPosition pos:
                            AddHeader("Position");
                            AddValue($"({pos.X:#,0.##}, {pos.Y:#,0.##})");
                            break;

                        case IHasXPosition x:
                            AddHeader("Position");
                            AddValue($"{x.X:#,0.##}");
                            break;

                        case IHasYPosition y:
                            AddHeader("Position");
                            AddValue($"{y.Y:#,0.##}");
                            break;
                    }

                    if (selected is IHasSliderVelocity sliderVelocity)
                    {
                        AddHeader("Slider Velocity");
                        AddValue($"{sliderVelocity.SliderVelocityMultiplier:#,0.00}x");
                        AddValue($"(actual: {sliderVelocity.SliderVelocityMultiplier * EditorBeatmap.Difficulty.SliderMultiplier:#,0.00}x)");
                    }

                    if (selected is IHasDistance distance)
                    {
                        AddHeader("Distance covered");
                        AddValue($"{distance.Distance:#,0.##} px");
                    }

                    break;

                default:
                    AddHeader("Object count");
                    AddValue($"{objects.Count:#,0.##}");

                    AddHeader("Selection");
                    double minStartTime = double.PositiveInfinity;
                    double maxEndTime = double.NegativeInfinity;
                    for (int i = 0; i < objects.Count; i++)
                    {
                        var ho = objects[i];
                        if (double.IsFinite(ho.StartTime) && ho.StartTime < minStartTime) minStartTime = ho.StartTime;
                        double end = ho.GetEndTime();
                        if (double.IsFinite(end) && end > maxEndTime) maxEndTime = end;
                    }
                    if (!double.IsFinite(minStartTime)) minStartTime = 0;
                    if (!double.IsFinite(maxEndTime)) maxEndTime = 0;
                    AddValue($"{minStartTime:#,0.##} ms - {maxEndTime:#,0.##} ms");
                    break;
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            rollingTextUpdate?.Cancel();
            rollingTextUpdate = null;

            placementObject?.UnbindAll();

            if (EditorBeatmap != null)
            {
                EditorBeatmap.SelectedHitObjects.CollectionChanged -= onSelectedHitObjectsChanged;
                EditorBeatmap.TransactionBegan -= updateInspectorText;
                EditorBeatmap.TransactionEnded -= updateInspectorText;
            }
        }
    }
}
