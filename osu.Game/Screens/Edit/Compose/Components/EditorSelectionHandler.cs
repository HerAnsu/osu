// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Game.Audio;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osuTK.Input;

namespace osu.Game.Screens.Edit.Compose.Components
{
    public partial class EditorSelectionHandler : SelectionHandler<HitObject>
    {
        /// <summary>
        /// Whether right click should delete even when shift is not held.
        /// </summary>
        public bool RightClickAlwaysQuickDeletes { get; set; }

        [Resolved]
        protected EditorBeatmap EditorBeatmap { get; private set; } = null!;

        [Resolved]
        private HitObjectComposer composer { get; set; } = null!;

        protected override bool ShouldQuickDelete(MouseButtonEvent e)
        {
            if (RightClickAlwaysQuickDeletes && e.Button == MouseButton.Right)
                return true;

            return base.ShouldQuickDelete(e);
        }

        protected override void DeleteItems(IEnumerable<HitObject> items) => EditorBeatmap.RemoveRange(items);

        #region Context Menu

        /// <summary>
        /// Provide context menu items relevant to current selection. Calling base is not required.
        /// </summary>
        /// <param name="selection">The current selection.</param>
        /// <returns>The relevant menu items.</returns>
        protected override IEnumerable<MenuItem> GetContextMenuItemsForSelection(IEnumerable<SelectionBlueprint<HitObject>> selection)
        {
            bool allCombo = true;
            for (int i = 0; i < SelectedBlueprints.Count; i++)
            {
                if (SelectedBlueprints[i].Item is not IHasComboInformation)
                {
                    allCombo = false;
                    break;
                }
            }

            if (allCombo && composer.SelectionNewComboState != null)
            {
                yield return new TernaryStateToggleMenuItem(EditorStrings.NewCombo)
                {
                    State = { BindTarget = composer.SelectionNewComboState },
                    Hotkey = new Hotkey(new KeyCombination(InputKey.Q))
                };
            }

            yield return new OsuMenuItem(EditorStrings.Sample) { Items = getSampleSubmenuItems(), };
            yield return new OsuMenuItem(EditorStrings.Bank) { Items = getBankSubmenuItems(), };
        }

        private MenuItem[] getSampleSubmenuItems()
        {
            var whistle = composer.SelectionSampleStates[HitSampleInfo.HIT_WHISTLE];
            var finish = composer.SelectionSampleStates[HitSampleInfo.HIT_FINISH];
            var clap = composer.SelectionSampleStates[HitSampleInfo.HIT_CLAP];

            return new MenuItem[]
            {
                new TernaryStateToggleMenuItem(whistle.Description)
                {
                    State = { BindTarget = whistle },
                    Hotkey = new Hotkey(new KeyCombination(InputKey.W))
                },
                new TernaryStateToggleMenuItem(finish.Description)
                {
                    State = { BindTarget = finish },
                    Hotkey = new Hotkey(new KeyCombination(InputKey.E))
                },
                new TernaryStateToggleMenuItem(clap.Description)
                {
                    State = { BindTarget = clap },
                    Hotkey = new Hotkey(new KeyCombination(InputKey.R))
                }
            };
        }

        private MenuItem[] getBankSubmenuItems()
        {
            var auto = composer.SelectionBankStates[HitObjectComposer.HIT_BANK_AUTO];
            var normal = composer.SelectionBankStates[HitSampleInfo.BANK_NORMAL];
            var soft = composer.SelectionBankStates[HitSampleInfo.BANK_SOFT];
            var drum = composer.SelectionBankStates[HitSampleInfo.BANK_DRUM];

            var additionStates = composer.SelectionAdditionBankStates;
            var additionItems = new MenuItem[additionStates.Count];
            int idx = 0;
            foreach (var kvp in additionStates)
            {
                additionItems[idx++] = new TernaryStateToggleMenuItem(kvp.Value.Description)
                {
                    State = { BindTarget = kvp.Value }
                };
            }

            return new MenuItem[]
            {
                new TernaryStateToggleMenuItem(auto.Description)
                {
                    State = { BindTarget = auto },
                    Hotkey = new Hotkey(new KeyCombination(InputKey.Shift, InputKey.Q))
                },
                new TernaryStateToggleMenuItem(normal.Description)
                {
                    State = { BindTarget = normal },
                    Hotkey = new Hotkey(new KeyCombination(InputKey.Shift, InputKey.W))
                },
                new TernaryStateToggleMenuItem(soft.Description)
                {
                    State = { BindTarget = soft },
                    Hotkey = new Hotkey(new KeyCombination(InputKey.Shift, InputKey.E))
                },
                new TernaryStateToggleMenuItem(drum.Description)
                {
                    State = { BindTarget = drum },
                    Hotkey = new Hotkey(new KeyCombination(InputKey.Shift, InputKey.R))
                },
                new OsuMenuItem(EditorStrings.AdditionBank)
                {
                    Items = additionItems
                }
            };
        }

        #endregion
    }
}
