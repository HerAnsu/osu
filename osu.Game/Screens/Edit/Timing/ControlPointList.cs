// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Utils;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osuTK;

namespace osu.Game.Screens.Edit.Timing
{
    public partial class ControlPointList : CompositeDrawable
    {
        public Action? SelectClosestTimingPoint { get; init; }

        private ControlPointTable table = null!;
        private Container controls = null!;
        private OsuButton deleteButton = null!;
        private RoundedButton addButton = null!;

        [Resolved]
        private EditorClock clock { get; set; } = null!;

        [Resolved]
        protected EditorBeatmap Beatmap { get; private set; } = null!;

        [Resolved]
        private Bindable<ControlPointGroup?> selectedGroup { get; set; } = null!;

        private readonly Bindable<ControlPointGroup?> localSelectedGroup = new Bindable<ControlPointGroup?>();

        [Resolved]
        private IEditorChangeHandler? editorChangeHandler { get; set; }

        [BackgroundDependencyLoader]
        private void load(OsuColour colours, OverlayColourProvider colourProvider)
        {
            RelativeSizeAxes = Axes.Both;

            const float margins = 10;
            InternalChildren = new Drawable[]
            {
                table = new ControlPointTable
                {
                    RelativeSizeAxes = Axes.Both,
                    Groups = { BindTarget = Beatmap.ControlPointInfo.Groups, },
                },
                controls = new Container
                {
                    AutoSizeAxes = Axes.Y,
                    RelativeSizeAxes = Axes.X,
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = colourProvider.Background2,
                        },
                        new FillFlowContainer
                        {
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Horizontal,
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Padding = new MarginPadding { Left = margins, Vertical = margins, },
                            Children = new Drawable[]
                            {
                                new RoundedButton
                                {
                                    Text = "Select closest to current time",
                                    Action = SelectClosestTimingPoint,
                                    Size = new Vector2(220, 30),
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                },
                            }
                        },
                        new FillFlowContainer
                        {
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Horizontal,
                            Anchor = Anchor.CentreRight,
                            Origin = Anchor.CentreRight,
                            Spacing = new Vector2(5),
                            Padding = new MarginPadding { Right = margins, Vertical = margins, },
                            Children = new Drawable[]
                            {
                                deleteButton = new RoundedButton
                                {
                                    Text = "-",
                                    Size = new Vector2(30, 30),
                                    Action = delete,
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    BackgroundColour = colours.Red3,
                                },
                                addButton = new RoundedButton
                                {
                                    Action = addNew,
                                    Size = new Vector2(160, 30),
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                },
                            }
                        },
                    }
                },
            };

            if (editorChangeHandler != null)
                editorChangeHandler.OnStateChange += onUndoRedo;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            localSelectedGroup.BindTo(selectedGroup);
            localSelectedGroup.BindValueChanged(selected =>
            {
                deleteButton.Enabled.Value = selected.NewValue != null;

                addButton.Text = selected.NewValue != null
                    ? "+ Clone to current time"
                    : "+ Add at current time";
            }, true);
        }

        protected override bool OnClick(ClickEvent e)
        {
            selectedGroup.Value = null;
            return true;
        }

        protected override void Update()
        {
            base.Update();

            addButton.Enabled.Value = double.IsFinite(clock.CurrentTime) && (selectedGroup.Value == null || !Precision.AlmostEquals(clock.CurrentTime, selectedGroup.Value.Time, 1));
            if (table.Padding.Bottom != controls.DrawHeight)
                table.Padding = new MarginPadding { Bottom = controls.DrawHeight };
        }

        private void delete()
        {
            if (selectedGroup.Value == null)
                return;

            editorChangeHandler?.BeginChange();
            try
            {
                Beatmap.ControlPointInfo.RemoveGroup(selectedGroup.Value);

                double clockTime = clock.CurrentTime;
                ControlPointGroup? nextGroup = null;

                if (double.IsFinite(clockTime))
                {
                    var groups = Beatmap.ControlPointInfo.Groups;
                    int count = groups.Count;
                    int low = 0;
                    int high = count - 1;
                    int index = -1;

                    while (low <= high)
                    {
                        int mid = low + ((high - low) >> 1);
                        if (groups[mid].Time >= clockTime)
                        {
                            index = mid;
                            high = mid - 1;
                        }
                        else
                        {
                            low = mid + 1;
                        }
                    }

                    if (index >= 0)
                        nextGroup = groups[index];
                }

                selectedGroup.Value = nextGroup;
            }
            finally
            {
                editorChangeHandler?.EndChange();
            }
        }

        private void addNew()
        {
            if (!double.IsFinite(clock.CurrentTime))
                return;

            editorChangeHandler?.BeginChange();
            try
            {
                bool isFirstControlPoint = Beatmap.ControlPointInfo.TimingPoints.Count == 0;

                var group = Beatmap.ControlPointInfo.GroupAt(clock.CurrentTime, true);

                if (isFirstControlPoint)
                    group.Add(new TimingControlPoint());
                else
                {
                    // Try and create matching types from the currently selected control point.
                    var selected = selectedGroup.Value;

                    if (selected != null && !ReferenceEquals(selected, group))
                    {
                        foreach (var controlPoint in selected.ControlPoints)
                        {
                            group.Add(controlPoint.DeepClone());
                        }
                    }
                    else if (selected == null && group.ControlPoints.Count == 0)
                    {
                        // If no group was selected and the new group is empty, clone the active timing point at current time to prevent ghost empty groups.
                        var activeTimingPoint = Beatmap.ControlPointInfo.TimingPointAt(clock.CurrentTime);
                        group.Add(activeTimingPoint.DeepClone());
                    }
                }

                selectedGroup.Value = group;
            }
            finally
            {
                editorChangeHandler?.EndChange();
            }
        }

        private void onUndoRedo()
        {
            // Best effort. We have no tracking of control points through undo/redo changes.
            // If we don't deselect, things like offset changes could spawn groups to be added from previous states (see https://github.com/ppy/osu/issues/31098).
            var selected = selectedGroup.Value;
            if (selected == null)
                return;

            var groups = Beatmap.ControlPointInfo.Groups;
            int count = groups.Count;
            int low = 0;
            int high = count - 1;
            bool found = false;

            while (low <= high)
            {
                int mid = low + ((high - low) >> 1);
                var cur = groups[mid];

                if (ReferenceEquals(cur, selected))
                {
                    found = true;
                    break;
                }

                if (cur.Time < selected.Time)
                    low = mid + 1;
                else if (cur.Time > selected.Time)
                    high = mid - 1;
                else
                {
                    int left = mid - 1;
                    while (left >= 0 && groups[left].Time == selected.Time)
                    {
                        if (ReferenceEquals(groups[left], selected)) { found = true; break; }
                        left--;
                    }
                    if (found) break;

                    int right = mid + 1;
                    while (right < count && groups[right].Time == selected.Time)
                    {
                        if (ReferenceEquals(groups[right], selected)) { found = true; break; }
                        right++;
                    }
                    break;
                }
            }

            if (!found)
                selectedGroup.Value = null;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            localSelectedGroup.UnbindAll();

            if (editorChangeHandler != null)
                editorChangeHandler.OnStateChange -= onUndoRedo;
        }
    }
}
