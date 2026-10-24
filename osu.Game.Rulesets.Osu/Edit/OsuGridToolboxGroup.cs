// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Components.RadioButtons;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.Edit
{
    public partial class OsuGridToolboxGroup : EditorToolboxGroup, IKeyBindingHandler<GlobalAction>
    {
        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        [Resolved]
        private IExpandingContainer? expandingContainer { get; set; }

        private IBindable<bool>? expandedBindable;

        /// <summary>
        /// X position of the grid's origin.
        /// </summary>
        public BindableFloat StartPositionX { get; } = new BindableFloat(OsuPlayfield.BASE_SIZE.X / 2)
        {
            MinValue = 0f,
            MaxValue = OsuPlayfield.BASE_SIZE.X,
            Precision = 0.1f,
        };

        /// <summary>
        /// Y position of the grid's origin.
        /// </summary>
        public BindableFloat StartPositionY { get; } = new BindableFloat(OsuPlayfield.BASE_SIZE.Y / 2)
        {
            MinValue = 0f,
            MaxValue = OsuPlayfield.BASE_SIZE.Y,
            Precision = 0.1f,
        };

        /// <summary>
        /// The spacing between grid lines.
        /// </summary>
        public BindableFloat GridLineSpacing { get; } = new BindableFloat(4f)
        {
            MinValue = 4f,
            MaxValue = 256f,
            Precision = 0.1f,
        };

        /// <summary>
        /// Rotation of the grid lines in degrees.
        /// </summary>
        public BindableFloat GridLinesRotation { get; } = new BindableFloat
        {
            MinValue = -180f,
            MaxValue = 180f,
            Precision = 0.1f,
        };

        /// <summary>
        /// Read-only bindable representing the grid's origin.
        /// Equivalent to <code>new Vector2(StartPositionX, StartPositionY)</code>
        /// </summary>
        public Bindable<Vector2> StartPosition { get; } = new Bindable<Vector2>(OsuPlayfield.BASE_SIZE / 2);

        /// <summary>
        /// Read-only bindable representing the grid's spacing in both the X and Y dimension.
        /// Equivalent to <code>new Vector2(Spacing)</code>
        /// </summary>
        public Bindable<Vector2> SpacingVector { get; } = new Bindable<Vector2>();

        public Bindable<PositionSnapGridType> GridType { get; } = new Bindable<PositionSnapGridType>();

        private ExpandableSlider<float> startPositionXSlider = null!;
        private ExpandableSlider<float> startPositionYSlider = null!;
        private ExpandableSlider<float> spacingSlider = null!;
        private ExpandableSlider<float> gridLinesRotationSlider = null!;
        private EditorRadioButtonCollection gridTypeButtons = null!;

        public OsuGridToolboxGroup()
            : base("grid")
        {
        }

        private const float max_automatic_spacing = 64;

        public void SetGridFromPoints(Vector2 point1, Vector2 point2)
        {
            if (!float.IsFinite(point1.X) || !float.IsFinite(point1.Y) || !float.IsFinite(point2.X) || !float.IsFinite(point2.Y))
                return;

            float dist = Vector2.Distance(point1, point2);
            if (!float.IsFinite(dist) || dist <= Precision.FLOAT_EPSILON)
                return;

            StartPositionX.Value = Math.Clamp(point1.X, StartPositionX.MinValue, StartPositionX.MaxValue);
            StartPositionY.Value = Math.Clamp(point1.Y, StartPositionY.MinValue, StartPositionY.MaxValue);

            // Get the angle between the two points and normalize to the valid range.
            if (!GridLinesRotation.Disabled)
            {
                float period = GridLinesRotation.MaxValue - GridLinesRotation.MinValue;
                if (period > 0)
                    GridLinesRotation.Value = normalizeRotation(MathHelper.RadiansToDegrees(MathF.Atan2(point2.Y - point1.Y, point2.X - point1.X)), period);
            }

            // Divide the distance so that there is a good density of grid lines.
            // This matches the maximum grid size of the grid size cycling hotkey.
            while (dist >= max_automatic_spacing && float.IsFinite(dist))
                dist /= 2;

            if (float.IsFinite(dist))
                GridLineSpacing.Value = Math.Clamp(dist, GridLineSpacing.MinValue, GridLineSpacing.MaxValue);
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                startPositionXSlider = new ExpandableSlider<float>
                {
                    Current = new BindableFloat
                    {
                        MinValue = -OsuPlayfield.BASE_SIZE.X / 2,
                        MaxValue = OsuPlayfield.BASE_SIZE.X / 2,
                        Precision = 0.1f,
                    },
                    KeyboardStep = 1,
                    ExpandedLabelText = "X offset",
                },
                startPositionYSlider = new ExpandableSlider<float>
                {
                    Current = new BindableFloat
                    {
                        MinValue = -OsuPlayfield.BASE_SIZE.Y / 2,
                        MaxValue = OsuPlayfield.BASE_SIZE.Y / 2,
                        Precision = 0.1f,
                    },
                    KeyboardStep = 1,
                    ExpandedLabelText = "Y offset",
                },
                spacingSlider = new ExpandableSlider<float>
                {
                    Current = GridLineSpacing,
                    KeyboardStep = 1,
                    ExpandedLabelText = "Spacing",
                },
                gridLinesRotationSlider = new ExpandableSlider<float>
                {
                    Current = GridLinesRotation,
                    KeyboardStep = 1,
                    ExpandedLabelText = "Rotation",
                },
                new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Spacing = new Vector2(0f, 10f),
                    Children = new Drawable[]
                    {
                        gridTypeButtons = new EditorRadioButtonCollection
                        {
                            RelativeSizeAxes = Axes.X,
                        },
                    }
                },
            };

            gridTypeButtons.AddButton(new EditorRadioButton("Square",
                () => GridType.Value = PositionSnapGridType.Square,
                () => new SpriteIcon { Icon = FontAwesome.Regular.Square }));
            gridTypeButtons.AddButton(new EditorRadioButton("Triangle",
                () => GridType.Value = PositionSnapGridType.Triangle,
                () => new OutlineTriangle(true, 20)));
            gridTypeButtons.AddButton(new EditorRadioButton("Circle",
                () => GridType.Value = PositionSnapGridType.Circle,
                () => new SpriteIcon { Icon = FontAwesome.Regular.Circle }));

            GridType.Value = editorBeatmap.GridType;
            StartPositionX.Value = Math.Clamp(OsuPlayfield.BASE_SIZE.X / 2 + editorBeatmap.GridOffset.X, StartPositionX.MinValue, StartPositionX.MaxValue);
            StartPositionY.Value = Math.Clamp(OsuPlayfield.BASE_SIZE.Y / 2 + editorBeatmap.GridOffset.Y, StartPositionY.MinValue, StartPositionY.MaxValue);
            GridLinesRotation.Value = editorBeatmap.GridRotation;
            GridLineSpacing.Value = editorBeatmap.GridSize;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            int gridTypeIndex = (int)editorBeatmap.GridType;
            if (gridTypeIndex >= 0 && gridTypeIndex < gridTypeButtons.Items.Count)
                gridTypeButtons.Items[gridTypeIndex].Select();

            StartPositionX.BindValueChanged(x =>
            {
                startPositionXSlider.ContractedLabelText = $"X: {x.NewValue:#,0.##}";
                startPositionXSlider.Current.Value = x.NewValue - OsuPlayfield.BASE_SIZE.X / 2;
                StartPosition.Value = new Vector2(x.NewValue, StartPosition.Value.Y);
                editorBeatmap.GridOffset = new Vector2(x.NewValue - OsuPlayfield.BASE_SIZE.X / 2, editorBeatmap.GridOffset.Y);
            }, true);

            StartPositionY.BindValueChanged(y =>
            {
                startPositionYSlider.ContractedLabelText = $"Y: {y.NewValue:#,0.##}";
                startPositionYSlider.Current.Value = y.NewValue - OsuPlayfield.BASE_SIZE.Y / 2;
                StartPosition.Value = new Vector2(StartPosition.Value.X, y.NewValue);
                editorBeatmap.GridOffset = new Vector2(editorBeatmap.GridOffset.X, y.NewValue - OsuPlayfield.BASE_SIZE.Y / 2);
            }, true);

            startPositionXSlider.Current.BindValueChanged(x =>
            {
                StartPositionX.Value = x.NewValue + OsuPlayfield.BASE_SIZE.X / 2;
            });

            startPositionYSlider.Current.BindValueChanged(y =>
            {
                StartPositionY.Value = y.NewValue + OsuPlayfield.BASE_SIZE.Y / 2;
            });

            StartPosition.BindValueChanged(pos =>
            {
                StartPositionX.Value = pos.NewValue.X;
                StartPositionY.Value = pos.NewValue.Y;
            });

            GridLineSpacing.BindValueChanged(spacing =>
            {
                spacingSlider.ContractedLabelText = $"S: {spacing.NewValue:#,0.##}";
                SpacingVector.Value = new Vector2(spacing.NewValue);
                editorBeatmap.GridSize = (int)spacing.NewValue;
            }, true);

            GridLinesRotation.BindValueChanged(rotation =>
            {
                gridLinesRotationSlider.ContractedLabelText = $"R: {rotation.NewValue:#,0.##}";
                editorBeatmap.GridRotation = rotation.NewValue;
            }, true);

            GridType.BindValueChanged(v =>
            {
                GridLinesRotation.Disabled = v.NewValue == PositionSnapGridType.Circle;

                int typeIndex = (int)v.NewValue;
                if (typeIndex >= 0 && typeIndex < gridTypeButtons.Items.Count)
                    gridTypeButtons.Items[typeIndex].Select();

                switch (v.NewValue)
                {
                    case PositionSnapGridType.Square:
                        GridLinesRotation.Value = normalizeRotation(GridLinesRotation.Value, 90);
                        GridLinesRotation.MinValue = -45;
                        GridLinesRotation.MaxValue = 45;
                        break;

                    case PositionSnapGridType.Triangle:
                        GridLinesRotation.Value = normalizeRotation(GridLinesRotation.Value, 60);
                        GridLinesRotation.MinValue = -30;
                        GridLinesRotation.MaxValue = 30;
                        break;
                }

                editorBeatmap.GridType = v.NewValue;
            }, true);

            if (expandingContainer != null)
            {
                expandedBindable = expandingContainer.Expanded.GetBoundCopy();
                expandedBindable.BindValueChanged(v =>
                {
                    gridTypeButtons.FadeTo(v.NewValue ? 1f : 0f, 500, Easing.OutQuint);
                    gridTypeButtons.BypassAutoSizeAxes = !v.NewValue ? Axes.Y : Axes.None;

                    Spacing = v.NewValue ? new Vector2(5) : new Vector2(15);
                }, true);
            }
        }

        private float normalizeRotation(float rotation, float period)
        {
            if (period <= 0 || !float.IsFinite(period) || !float.IsFinite(rotation))
                return 0;

            float halfPeriod = period * 0.5f;

            if (Precision.AlmostEquals(MathF.Abs(rotation), halfPeriod))
                return rotation;

            float norm = (((rotation + halfPeriod) % period) + period) % period - halfPeriod;
            return Math.Clamp(norm, -halfPeriod, halfPeriod);
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            switch (e.Action)
            {
                case GlobalAction.EditorCycleGridSpacing:
                    GridLineSpacing.Value = GridLineSpacing.Value * 2 >= max_automatic_spacing ? GridLineSpacing.Value / 8 : GridLineSpacing.Value * 2;
                    return true;

                case GlobalAction.EditorCycleGridType:
                    GridType.Value = (PositionSnapGridType)(((int)GridType.Value + 1) % Enum.GetValues<PositionSnapGridType>().Length);
                    return true;
            }

            return false;
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            expandedBindable?.UnbindAll();
            StartPositionX.UnbindAll();
            StartPositionY.UnbindAll();
            GridLineSpacing.UnbindAll();
            GridLinesRotation.UnbindAll();
            StartPosition.UnbindAll();
            SpacingVector.UnbindAll();
            GridType.UnbindAll();
        }

        public partial class OutlineTriangle : BufferedContainer
        {
            public OutlineTriangle(bool outlineOnly, float size)
                : base(cachedFrameBuffer: true)
            {
                Size = new Vector2(size);

                InternalChildren = new Drawable[]
                {
                    new EquilateralTriangle { RelativeSizeAxes = Axes.Both },
                };

                if (outlineOnly)
                {
                    AddInternal(new EquilateralTriangle
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.Centre,
                        RelativePositionAxes = Axes.Y,
                        Y = 0.48f,
                        Colour = Color4.Black,
                        Size = new Vector2(size - 7),
                        Blending = BlendingParameters.None,
                    });
                }

                Blending = BlendingParameters.Additive;
            }
        }
    }
}

