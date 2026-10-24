// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input;
using osu.Framework.Input.Events;
using osu.Framework.Threading;
using osu.Framework.Utils;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Edit.Compose.Components.Timeline
{
    public partial class TimelineHitObjectBlueprint : SelectionBlueprint<HitObject>
    {
        private const float circle_size = 32;

        private static readonly string[] combo_number_strings = Enumerable.Range(1, 256).Select(i => i.ToString()).ToArray();

        private static string getComboNumberString(int comboNumber)
        {
            if ((uint)(comboNumber - 1) < (uint)combo_number_strings.Length)
                return combo_number_strings[comboNumber - 1];

            return comboNumber.ToString();
        }

        private Container? repeatsContainer;

        public Action<DragEvent?>? OnDragHandled = null!;

        [UsedImplicitly]
        private readonly Bindable<double> startTime;

        private Bindable<int>? indexInCurrentComboBindable;

        private Bindable<int>? comboIndexBindable;
        private Bindable<int>? comboIndexWithOffsetsBindable;

        private Bindable<Color4> displayColourBindable = null!;

        private readonly ExtendableCircle circle;
        private readonly Border border;

        private readonly Container colouredComponents;
        private readonly Container sampleComponents;
        private readonly OsuSpriteText comboIndexText;
        private readonly SamplePointPiece samplePointPiece;
        private readonly DifficultyPointPiece? difficultyPointPiece;
        private readonly DragArea? dragArea;
        private int lastRepeatCount = -1;

        [Resolved]
        private ISkinSource skin { get; set; } = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        public TimelineHitObjectBlueprint(HitObject item)
            : base(item)
        {
            Anchor = Anchor.CentreLeft;
            Origin = Anchor.CentreLeft;

            startTime = item.StartTimeBindable.GetBoundCopy();
            startTime.BindValueChanged(time => X = float.IsFinite((float)time.NewValue) ? (float)time.NewValue : 0f, true);

            RelativePositionAxes = Axes.X;

            RelativeSizeAxes = Axes.X;
            Height = circle_size;

            AddRangeInternal(new Drawable[]
            {
                circle = new ExtendableCircle
                {
                    RelativeSizeAxes = Axes.Both,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                },
                border = new Border
                {
                    RelativeSizeAxes = Axes.Both,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Alpha = 0,
                },
                colouredComponents = new Container
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        comboIndexText = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.Centre,
                            Y = -1,
                            Font = OsuFont.Default.With(size: circle_size * 0.5f, weight: FontWeight.Regular),
                        },
                    }
                },
                samplePointPiece = new SamplePointPiece(Item)
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.TopCentre,
                    RelativePositionAxes = Axes.X,
                    AlternativeColor = Item is IHasRepeats
                },
                sampleComponents = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                },
            });

            if (item is IHasDuration)
            {
                colouredComponents.Add(dragArea = new DragArea(item)
                {
                    OnDragHandled = e => OnDragHandled?.Invoke(e)
                });
            }

            if (item is IHasSliderVelocity)
            {
                AddInternal(difficultyPointPiece = new DifficultyPointPiece(Item)
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.BottomCentre
                });
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            switch (Item)
            {
                case IHasDisplayColour displayColour:
                    displayColourBindable = displayColour.DisplayColour.GetBoundCopy();
                    displayColourBindable.BindValueChanged(_ => updateColour(), true);
                    break;

                case IHasComboInformation comboInfo:
                    indexInCurrentComboBindable = comboInfo.IndexInCurrentComboBindable.GetBoundCopy();
                    indexInCurrentComboBindable.BindValueChanged(_ =>
                    {
                        comboIndexText.Text = getComboNumberString(indexInCurrentComboBindable.Value + 1);
                    }, true);

                    comboIndexBindable = comboInfo.ComboIndexBindable.GetBoundCopy();
                    comboIndexWithOffsetsBindable = comboInfo.ComboIndexWithOffsetsBindable.GetBoundCopy();

                    comboIndexBindable.BindValueChanged(_ => updateColour());
                    comboIndexWithOffsetsBindable.BindValueChanged(_ => updateColour(), true);

                    skin.SourceChanged += updateColour;
                    break;
            }
        }

        protected override void OnSelected()
        {
            // base logic hides selected blueprints when not selected, but timeline doesn't do that.
            updateColour();
        }

        protected override void OnDeselected()
        {
            // base logic hides selected blueprints when not selected, but timeline doesn't do that.
            updateColour();
        }

        private void updateColour()
        {
            Color4 colour;

            switch (Item)
            {
                case IHasDisplayColour displayColour:
                    colour = displayColour.DisplayColour.Value;
                    break;

                case IHasComboInformation combo:
                    colour = combo.GetComboColour(skin);
                    break;

                default:
                    colour = colourProvider.Highlight1;
                    break;
            }

            if (IsSelected)
                border.Show();
            else
                border.Hide();

            if (Item is IHasDuration duration && duration.Duration > 0)
                circle.Colour = ColourInfo.GradientHorizontal(colour, colour.Lighten(0.4f));
            else
                circle.Colour = colour;

            var averageColour = Interpolation.ValueAt(0.5, circle.Colour.TopLeft, circle.Colour.TopRight, 0, 1);
            colouredComponents.Colour = OsuColour.ForegroundTextColourFor(averageColour);
        }

        protected override void Update()
        {
            base.Update();

            // no bindable so we perform this every update
            double rawDuration = Item.GetEndTime() - Item.StartTime;
            float duration = double.IsFinite(rawDuration) && rawDuration > 0 ? (float)rawDuration : 0f;

            int currentRepeatCount = (Item as IHasRepeats)?.RepeatCount ?? 0;
            if (Width != duration || (Item is IHasRepeats && lastRepeatCount != currentRepeatCount))
            {
                Width = duration;
                lastRepeatCount = currentRepeatCount;

                // kind of haphazard but yeah, no bindables.
                if (Item is IHasRepeats repeats)
                    updateRepeats(repeats);
            }
        }

        private void updateRepeats(IHasRepeats repeats)
        {
            repeatsContainer?.Expire();

            colouredComponents.Add(repeatsContainer = new Container
            {
                RelativeSizeAxes = Axes.Both,
            });

            int repeatCount = Math.Clamp(repeats.RepeatCount, 0, 1000);

            for (int i = 0; i < repeatCount; i++)
            {
                repeatsContainer.Add(new Tick
                {
                    X = (float)(i + 1) / (repeatCount + 1)
                });
            }

            // Add node sample pieces
            sampleComponents.Clear();

            for (int i = 0; i < repeatCount + 2; i++)
            {
                sampleComponents.Add(new NodeSamplePointPiece(Item, i)
                {
                    X = (float)i / (repeatCount + 1),
                    RelativePositionAxes = Axes.X,
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.TopCentre
                });
            }

            samplePointPiece.X = 1f / (repeatCount + 1) / 2;
        }

        protected override bool ShouldBeConsideredForInput(Drawable child) => true;

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) =>
            circle.ReceivePositionalInputAt(screenSpacePos);

        public override Quad SelectionQuad => circle.ScreenSpaceDrawQuad;

        public override Vector2 ScreenSpaceSelectionPoint => ScreenSpaceDrawQuad.TopLeft;

        protected override bool ComputeIsMaskedAway(RectangleF maskingBounds)
        {
            if (dragArea?.IsDragging == true)
                return false;

            // Since children are exceeding the component size, we need to use a custom quad to compute whether it should be masked away.

            // If the component isn't considered masked away by itself, there's no need to apply custom logic.
            if (!base.ComputeIsMaskedAway(maskingBounds))
                return false;

            // If the component is considered masked away, we'll use children to create an extended quad that encapsulates all parts of this blueprint
            // to ensure it doesn't pop in and out of existence abruptly when scrolling the timeline.
            var rect = RectangleF.Union(ScreenSpaceDrawQuad.AABBFloat, circle.ScreenSpaceDrawQuad.AABBFloat);
            rect = RectangleF.Union(rect, samplePointPiece.ScreenSpaceDrawQuad.AABBFloat);

            if (difficultyPointPiece != null)
                rect = RectangleF.Union(rect, difficultyPointPiece.ScreenSpaceDrawQuad.AABBFloat);

            return !Precision.AlmostIntersects(maskingBounds, rect);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (skin.IsNotNull())
                skin.SourceChanged -= updateColour;

            OnDragHandled = null;
            startTime.UnbindAll();
            displayColourBindable?.UnbindAll();
            indexInCurrentComboBindable?.UnbindAll();
            comboIndexBindable?.UnbindAll();
            comboIndexWithOffsetsBindable?.UnbindAll();
        }

        private partial class Tick : FastCircle
        {
            public Tick()
            {
                Size = new Vector2(circle_size / 4);
                Anchor = Anchor.CentreLeft;
                Origin = Anchor.Centre;
                RelativePositionAxes = Axes.X;
            }
        }

        public partial class DragArea : FastCircle
        {
            private readonly HitObject? hitObject;

            private readonly List<HitObject> objsToAdjust = new List<HitObject>();

            [Resolved]
            private EditorBeatmap beatmap { get; set; } = null!;

            [Resolved]
            private IBeatSnapProvider beatSnapProvider { get; set; } = null!;

            [Resolved]
            private Timeline timeline { get; set; } = null!;

            [Resolved]
            private IEditorChangeHandler? changeHandler { get; set; }

            private InputManager? inputManager;

            private bool isDragging;

            public bool IsDragging => isDragging;

            public Action<DragEvent?>? OnDragHandled;

            public override bool HandlePositionalInput => hitObject != null;

            public DragArea(HitObject? hitObject)
            {
                this.hitObject = hitObject;

                Size = new Vector2(circle_size);
                Anchor = Anchor.CentreRight;
                Origin = Anchor.Centre;
                RelativePositionAxes = Axes.X;
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                inputManager = GetContainingInputManager();

                updateState();
                FinishTransforms();
            }

            protected override bool OnHover(HoverEvent e)
            {
                updateState();

                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                updateState();
                base.OnHoverLost(e);
            }

            private bool hasMouseDown;

            protected override bool OnMouseDown(MouseDownEvent e)
            {
                hasMouseDown = true;
                updateState();
                return true;
            }

            protected override void OnMouseUp(MouseUpEvent e)
            {
                hasMouseDown = false;
                updateState();
                base.OnMouseUp(e);
            }

            private void updateState()
            {
                float scale = 0.5f;

                if (hasMouseDown)
                    scale = 0.6f;
                else if (IsHovered)
                    scale = 0.7f;

                this.ScaleTo(scale, 200, Easing.OutQuint);
                this.FadeTo(IsHovered || hasMouseDown ? 1f : 0.9f, 200, Easing.OutQuint);
            }

            protected override bool OnDragStart(DragStartEvent e)
            {
                changeHandler?.BeginChange();
                isDragging = true;
                objsToAdjust.Clear();

                var selectionItems = beatmap.SelectedHitObjects;

                if (selectionItems.Contains(hitObject))
                {
                    for (int i = 0; i < selectionItems.Count; i++)
                    {
                        var item = selectionItems[i];
                        if (item == hitObject || item is not IHasDuration durationItem) continue;

                        if (Precision.AlmostEquals(durationItem.Duration, (hitObject as IHasDuration)!.Duration, 1) &&
                            Precision.AlmostEquals(item.StartTime, hitObject!.StartTime, 1))
                        {
                            objsToAdjust.Add(item);
                        }
                    }
                }

                updateDrag(e.ScreenSpaceMousePosition, e.CurrentState.Keyboard.ShiftPressed);
                return true;
            }

            protected override void Update()
            {
                base.Update();

                if (isDragging && inputManager != null)
                    updateDrag(inputManager.CurrentState.Mouse.Position, inputManager.CurrentState.Keyboard.ShiftPressed);
            }

            protected override void OnDrag(DragEvent e)
            {
                base.OnDrag(e);

                OnDragHandled?.Invoke(e);

                updateDrag(e.ScreenSpaceMousePosition, e.CurrentState.Keyboard.ShiftPressed);
            }

            protected override void OnDragEnd(DragEndEvent e)
            {
                base.OnDragEnd(e);

                if (isDragging)
                {
                    updateDrag(e.ScreenSpaceMousePosition, e.CurrentState.Keyboard.ShiftPressed);
                    changeHandler?.EndChange();
                    isDragging = false;
                }

                OnDragHandled?.Invoke(null);
                objsToAdjust.Clear();
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);

                if (isDragging)
                {
                    changeHandler?.EndChange();
                    isDragging = false;
                }

                OnDragHandled = null;
                objsToAdjust.Clear();
            }

            private void updateDrag(Vector2 screenSpacePosition, bool shiftPressed)
            {
                if (timeline.FindSnappedPositionAndTime(screenSpacePosition).Time is double time)
                {
                    switch (hitObject)
                    {
                        case IHasRepeats repeatHitObject:
                            double proposedDuration = time - hitObject.StartTime;

                            if (proposedDuration <= 0 || !double.IsFinite(proposedDuration))
                                return;

                            if (shiftPressed && hitObject is IHasSliderVelocity hasSliderVelocity)
                            {
                                double newVelocity = hasSliderVelocity.SliderVelocityMultiplier * (repeatHitObject.Duration / proposedDuration);

                                if (!double.IsFinite(newVelocity) || newVelocity <= 0 || Precision.AlmostEquals(newVelocity, hasSliderVelocity.SliderVelocityMultiplier))
                                    return;

                                hasSliderVelocity.SliderVelocityMultiplier = newVelocity;
                                beatmap.Update(hitObject);
                            }
                            else
                            {
                                // find the number of repeats which can fit in the requested time.
                                double lengthOfOneRepeat = repeatHitObject.Duration / (repeatHitObject.RepeatCount + 1);
                                if (lengthOfOneRepeat <= 0 || !double.IsFinite(lengthOfOneRepeat) || Precision.AlmostEquals(lengthOfOneRepeat, 0, 1))
                                    return;

                                double repeats = proposedDuration / lengthOfOneRepeat;
                                if (!double.IsFinite(repeats))
                                    return;

                                int proposedCount = Math.Clamp((int)Math.Round(repeats, MidpointRounding.AwayFromZero) - 1, 0, 9000);

                                if (proposedCount == repeatHitObject.RepeatCount)
                                    return;

                                repeatHitObject.RepeatCount = proposedCount;
                                beatmap.Update(hitObject);
                            }

                            break;

                        case IHasDuration endTimeHitObject:
                            if (!double.IsFinite(time))
                                return;

                            double snappedTime = Math.Max(hitObject.StartTime + beatSnapProvider.GetBeatLengthAtTime(hitObject.StartTime), beatSnapProvider.SnapTime(time));

                            if (!double.IsFinite(snappedTime) || endTimeHitObject.EndTime == snappedTime)
                                return;

                            if (!objsToAdjust.Contains(hitObject))
                                objsToAdjust.Add(hitObject);

                            for (int i = 0; i < objsToAdjust.Count; i++)
                            {
                                var obj = objsToAdjust[i];
                                double newDuration = snappedTime - obj.StartTime;
                                if (newDuration > 0 && double.IsFinite(newDuration))
                                {
                                    (obj as IHasDuration)!.Duration = newDuration;
                                    beatmap.Update(obj);
                                }
                            }

                            break;
                    }
                }
            }
        }

        public partial class Border : ExtendableCircle
        {
            [BackgroundDependencyLoader]
            private void load(OsuColour colours)
            {
                Content.Child.Alpha = 0;
                Content.Child.AlwaysPresent = true;

                Content.BorderColour = colours.Yellow;
            }
        }

        /// <summary>
        /// A circle with externalised end caps so it can take up the full width of a relative width area.
        /// </summary>
        public partial class ExtendableCircle : CompositeDrawable
        {
            public new ColourInfo Colour
            {
                get => Content.Colour;
                set => Content.Colour = value;
            }

            protected readonly Circle Content;

            public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) => Content.ReceivePositionalInputAt(screenSpacePos);

            public override Quad ScreenSpaceDrawQuad => Content.ScreenSpaceDrawQuad;

            public ExtendableCircle()
            {
                Padding = new MarginPadding { Horizontal = -circle_size / 2f };
                InternalChild = Content = new Circle
                {
                    BorderColour = OsuColour.Gray(0.75f),
                    BorderThickness = 4,
                    Masking = true,
                    RelativeSizeAxes = Axes.Both,
                };
            }
        }
    }
}
