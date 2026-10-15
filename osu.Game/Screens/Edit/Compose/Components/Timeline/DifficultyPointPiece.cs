// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.IEnumerableExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Screens.Edit.Timing;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Edit.Compose.Components.Timeline
{
    public partial class DifficultyPointPiece : HitObjectPointPiece, IHasPopover
    {
        public readonly HitObject HitObject;

        private readonly BindableNumber<double> speedMultiplier;

        public DifficultyPointPiece(HitObject hitObject)
        {
            HitObject = hitObject;
            Y = -2.5f;

            speedMultiplier = (hitObject as IHasSliderVelocity)?.SliderVelocityMultiplierBindable.GetBoundCopy();
        }

        protected override Color4 GetRepresentingColour(OsuColour colours) => colours.Lime1;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            speedMultiplier?.BindValueChanged(multiplier =>
            {
                double val = multiplier.NewValue;
                Label.Text = double.IsFinite(val) ? $"{val:n2}x" : "1.00x";
            }, true);
        }

        protected override bool OnClick(ClickEvent e)
        {
            this.ShowPopover();
            return true;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            speedMultiplier?.UnbindAll();
        }

        public Popover GetPopover() => new DifficultyEditPopover(HitObject);

        public partial class DifficultyEditPopover : OsuPopover
        {
            private readonly HitObject hitObject;

            private SliderVelocityAdjustmentControl adjustmentControl;

            [Resolved(canBeNull: true)]
            private EditorBeatmap beatmap { get; set; }

            public DifficultyEditPopover(HitObject hitObject)
            {
                this.hitObject = hitObject;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                Children = new Drawable[]
                {
                    new OsuContextMenuContainer // required for `SliderVelocityAdjustmentControl`'s context menus to work when right-clicking velocity presets
                    {
                        Width = 250,
                        AutoSizeAxes = Axes.Y,
                        Child = new FillFlowContainer
                        {
                            Direction = FillDirection.Vertical,
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Spacing = new Vector2(0, 15),
                            Children = new Drawable[]
                            {
                                adjustmentControl = new SliderVelocityAdjustmentControl(),
                                new OsuTextFlowContainer
                                {
                                    AutoSizeAxes = Axes.Y,
                                    RelativeSizeAxes = Axes.X,
                                    Text = "Hold shift while dragging the end of an object to adjust velocity while snapping."
                                },
                                new SliderVelocityInspector(adjustmentControl.Current),
                            }
                        }
                    }
                };

                // if the piece belongs to a currently selected object, assume that the user wants to change all selected objects.
                // if the piece belongs to an unselected object, operate on that object alone, independently of the selection.
                adjustmentControl.ObjectsToAdjust.Clear();

                if (beatmap != null && beatmap.SelectedHitObjects.Contains(hitObject))
                {
                    var selected = beatmap.SelectedHitObjects;
                    for (int i = 0; i < selected.Count; i++)
                    {
                        if (selected[i] is IHasSliderVelocity sv)
                            adjustmentControl.ObjectsToAdjust.Add((HitObject)sv);
                    }
                }
                else if (hitObject is IHasSliderVelocity)
                {
                    adjustmentControl.ObjectsToAdjust.Add(hitObject);
                }
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                ScheduleAfterChildren(() => adjustmentControl.TakeFocus());
            }
        }
    }

    internal partial class SliderVelocityInspector : EditorInspector
    {
        private readonly IBindable<double> current;

        public SliderVelocityInspector(IBindable<double> current)
        {
            this.current = current;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            EditorBeatmap.TransactionBegan += updateInspectorText;
            EditorBeatmap.TransactionEnded += updateInspectorText;
            EditorBeatmap.BeatmapReprocessed += updateInspectorText;
            current.ValueChanged += _ => updateInspectorText();

            updateInspectorText();
        }

        private void updateInspectorText()
        {
            double beatmapVelocity = EditorBeatmap.Difficulty.SliderMultiplier;

            InspectorText.Clear();

            double minVelocity = double.PositiveInfinity;
            double maxVelocity = double.NegativeInfinity;
            bool hasVelocity = false;

            var hitObjects = EditorBeatmap.HitObjects;
            for (int i = 0; i < hitObjects.Count; i++)
            {
                if (hitObjects[i] is IHasSliderVelocity sv)
                {
                    double v = sv.SliderVelocityMultiplier;
                    if (v < minVelocity) minVelocity = v;
                    if (v > maxVelocity) maxVelocity = v;
                    hasVelocity = true;
                }
            }

            AddHeader("Base velocity (from beatmap setup)");
            AddValue(double.IsFinite(beatmapVelocity) ? $"{beatmapVelocity:#,0.00}x" : "1.00x");

            AddHeader("Final velocity");
            double finalVelocity = beatmapVelocity * current.Value;
            AddValue(double.IsFinite(finalVelocity) ? $"{finalVelocity:#,0.00}x" : "1.00x");

            if (!hasVelocity)
            {
                return;
            }

            if (minVelocity != maxVelocity)
            {
                AddHeader("Beatmap velocity range");

                string range = $"{minVelocity:#,0.00}x - {maxVelocity:#,0.00}x";
                if (beatmapVelocity != 1)
                    range += $" ({beatmapVelocity * minVelocity:#,0.00}x - {beatmapVelocity * maxVelocity:#,0.00}x)";

                AddValue(range);
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (EditorBeatmap != null)
            {
                EditorBeatmap.TransactionBegan -= updateInspectorText;
                EditorBeatmap.TransactionEnded -= updateInspectorText;
                EditorBeatmap.BeatmapReprocessed -= updateInspectorText;
            }
        }
    }
}
