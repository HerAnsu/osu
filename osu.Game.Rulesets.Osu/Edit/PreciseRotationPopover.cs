// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Input.Bindings;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Components.RadioButtons;
using osu.Game.Screens.Edit.Compose.Components;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit
{
    public partial class PreciseRotationPopover : OsuPopover
    {
        private readonly SelectionRotationHandler rotationHandler;

        private readonly OsuGridToolboxGroup gridToolbox;

        private readonly Bindable<PreciseRotationInfo> rotationInfo = new Bindable<PreciseRotationInfo>(new PreciseRotationInfo(0, EditorOrigin.GridCentre));

        private FormSliderBar<float> angleInput { get; set; } = null!;
        private EditorRadioButtonCollection rotationOrigin = null!;

        private EditorRadioButton gridCentreButton = null!;
        private EditorRadioButton playfieldCentreButton = null!;
        private EditorRadioButton selectionCentreButton = null!;

        private Bindable<EditorOrigin> configRotationOrigin = null!;

        private readonly BindableList<HitObject> selectedItems = new BindableList<HitObject>();

        public PreciseRotationPopover(SelectionRotationHandler rotationHandler, OsuGridToolboxGroup gridToolbox)
        {
            this.rotationHandler = rotationHandler;
            this.gridToolbox = gridToolbox;

            AllowableAnchors = new[] { Anchor.CentreLeft, Anchor.CentreRight };
        }

        [BackgroundDependencyLoader]
        private void load(EditorBeatmap editorBeatmap, OsuConfigManager config)
        {
            selectedItems.BindTo(editorBeatmap.SelectedHitObjects);
            configRotationOrigin = config.GetBindable<EditorOrigin>(OsuSetting.EditorRotationOrigin);

            Child = new FillFlowContainer
            {
                Width = 220,
                AutoSizeAxes = Axes.Y,
                Spacing = new Vector2(5),
                Children = new Drawable[]
                {
                    angleInput = new FormSliderBar<float>
                    {
                        Caption = "Angle (degrees)",
                        Current = new BindableNumber<float>
                        {
                            MinValue = -360,
                            MaxValue = 360,
                            Precision = 1
                        },
                        KeyboardStep = 1f,
                        TabbableContentContainer = this
                    },
                    rotationOrigin = new EditorRadioButtonCollection
                    {
                        RelativeSizeAxes = Axes.X,
                    }
                }
            };

            rotationOrigin.AddButton(gridCentreButton = new EditorRadioButton("Grid centre",
                () => rotationInfo.Value = rotationInfo.Value with { Origin = EditorOrigin.GridCentre },
                () => new SpriteIcon { Icon = FontAwesome.Regular.PlusSquare }));
            rotationOrigin.AddButton(playfieldCentreButton = new EditorRadioButton("Playfield centre",
                () => rotationInfo.Value = rotationInfo.Value with { Origin = EditorOrigin.PlayfieldCentre },
                () => new SpriteIcon { Icon = FontAwesome.Regular.Square }));
            rotationOrigin.AddButton(selectionCentreButton = new EditorRadioButton("Selection centre",
                () => rotationInfo.Value = rotationInfo.Value with { Origin = EditorOrigin.SelectionCentre },
                () => new SpriteIcon { Icon = FontAwesome.Solid.VectorSquare }));

            selectionCentreButton.Selected.DisabledChanged += isDisabled =>
            {
                selectionCentreButton.TooltipText = isDisabled ? "Select more than one object to perform selection-based rotation." : string.Empty;

                if (isDisabled && selectionCentreButton.Selected.Value)
                    selectFirstEnabledOrigin();
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            ScheduleAfterChildren(() => angleInput.TakeFocus());
            angleInput.Current.BindValueChanged(angle => rotationInfo.Value = rotationInfo.Value with { Degrees = angle.NewValue });

            selectedItems.CollectionChanged += (_, _) => onSelectionChanged();

            rotationHandler.CanRotateAroundSelectionOrigin.BindValueChanged(e =>
            {
                selectionCentreButton.Selected.Disabled = !e.NewValue;
            }, true);

            bool didSelect = false;

            configRotationOrigin.BindValueChanged(_ =>
            {
                switch (configRotationOrigin.Value)
                {
                    case EditorOrigin.GridCentre:
                        if (!gridCentreButton.Selected.Disabled)
                        {
                            gridCentreButton.Select();
                            didSelect = true;
                        }

                        break;

                    case EditorOrigin.PlayfieldCentre:
                        if (!playfieldCentreButton.Selected.Disabled)
                        {
                            playfieldCentreButton.Select();
                            didSelect = true;
                        }

                        break;

                    case EditorOrigin.SelectionCentre:
                        if (!selectionCentreButton.Selected.Disabled)
                        {
                            selectionCentreButton.Select();
                            didSelect = true;
                        }

                        break;
                }
            }, true);

            if (!didSelect)
                selectFirstEnabledOrigin();

            gridCentreButton.Selected.BindValueChanged(b =>
            {
                if (b.NewValue) configRotationOrigin.Value = EditorOrigin.GridCentre;
            });
            playfieldCentreButton.Selected.BindValueChanged(b =>
            {
                if (b.NewValue) configRotationOrigin.Value = EditorOrigin.PlayfieldCentre;
            });
            selectionCentreButton.Selected.BindValueChanged(b =>
            {
                if (b.NewValue) configRotationOrigin.Value = EditorOrigin.SelectionCentre;
            });

            rotationInfo.BindValueChanged(rotation =>
            {
                // can happen if the popover is dismissed by a keyboard key press while dragging UI controls
                if (!rotationHandler.OperationInProgress.Value)
                    return;

                if (!float.IsFinite(rotation.NewValue.Degrees))
                    return;

                rotationHandler.Update(rotation.NewValue.Degrees, getOriginPosition(rotation.NewValue));
            });
        }

        private void selectFirstEnabledOrigin()
        {
            for (int i = 0; i < rotationOrigin.Items.Count; i++)
            {
                var b = rotationOrigin.Items[i];
                if (!b.Selected.Disabled)
                {
                    b.Select();
                    break;
                }
            }
        }

        private static bool hasRotatableObjects(IReadOnlyList<HitObject> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] is OsuHitObject and not Spinner)
                    return true;
            }

            return false;
        }

        private void onSelectionChanged()
        {
            if (operationActive)
            {
                rotationHandler.Commit();
                operationActive = false;
            }

            if (State.Value != Visibility.Visible)
                return;

            if (!hasRotatableObjects(selectedItems))
                return;

            bool currentDisabled = false;
            for (int i = 0; i < rotationOrigin.Items.Count; i++)
            {
                var b = rotationOrigin.Items[i];
                if (b.Selected.Value && b.Selected.Disabled)
                {
                    currentDisabled = true;
                    break;
                }
            }

            if (currentDisabled)
                selectFirstEnabledOrigin();

            angleInput.Current.Value = 0;

            rotationHandler.Begin();
            operationActive = true;
        }

        private Vector2? getOriginPosition(PreciseRotationInfo rotation) =>
            rotation.Origin switch
            {
                EditorOrigin.GridCentre => gridToolbox.StartPosition.Value,
                EditorOrigin.PlayfieldCentre => OsuPlayfield.BASE_SIZE / 2,
                EditorOrigin.SelectionCentre => null,
                _ => throw new ArgumentOutOfRangeException(nameof(rotation))
            };

        private bool operationActive;

        protected override void PopIn()
        {
            base.PopIn();

            if (!operationActive && hasRotatableObjects(selectedItems))
            {
                rotationHandler.Begin();
                operationActive = true;
            }
        }

        protected override void PopOut()
        {
            base.PopOut();

            if (operationActive)
            {
                rotationHandler.Commit();
                operationActive = false;
            }
        }

        public override bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (e.Action == GlobalAction.Select && !e.Repeat)
            {
                this.HidePopover();
                return true;
            }

            return base.OnPressed(e);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (operationActive && rotationHandler?.OperationInProgress.Value == true)
            {
                rotationHandler.Commit();
                operationActive = false;
            }

            selectedItems.UnbindAll();
            configRotationOrigin.UnbindAll();
            rotationInfo.UnbindAll();

            base.Dispose(isDisposing);
        }
    }

    public record PreciseRotationInfo(float Degrees, EditorOrigin Origin);
}
