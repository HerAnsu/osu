// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using Humanizer;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Game.Audio;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Screens.Edit.Components.TernaryButtons;
using osu.Game.Screens.Edit.Compose.Components.Timeline;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Rulesets.Edit
{
    public abstract partial class HitObjectComposer<TObject, TAction>
        where TObject : HitObject
        where TAction : struct, Enum
    {
        #region Selection State

        public override IReadOnlyDictionary<string, Bindable<TernaryState>> SelectionSampleStates => selectionSampleStates;
        private readonly Dictionary<string, Bindable<TernaryState>> selectionSampleStates = new Dictionary<string, Bindable<TernaryState>>();

        public override IReadOnlyDictionary<string, Bindable<TernaryState>> SelectionBankStates => selectionBankStates;
        private readonly Dictionary<string, Bindable<TernaryState>> selectionBankStates = new Dictionary<string, Bindable<TernaryState>>();

        public override IReadOnlyDictionary<string, Bindable<TernaryState>> SelectionAdditionBankStates => selectionAdditionBankStates;
        private readonly Dictionary<string, Bindable<TernaryState>> selectionAdditionBankStates = new Dictionary<string, Bindable<TernaryState>>();

        public override Bindable<bool> AutoSelectionBankEnabled { get; } = new Bindable<bool>();

        /// <summary>
        /// Set up ternary state bindables and bind them to selection/hitobject changes (in both directions)
        /// </summary>
        private void createSelectionStateBindables()
        {
            foreach (string bankName in HitSampleInfo.ALL_BANKS.Prepend(HIT_BANK_AUTO))
            {
                var bindable = new Bindable<TernaryState>
                {
                    Description = bankName.Titleize()
                };

                bindable.ValueChanged += state =>
                {
                    switch (state.NewValue)
                    {
                        case TernaryState.False:
                            if (EditorBeatmap.SelectedHitObjects.Count == 0)
                            {
                                // Ensure that if this is the last selected bank, it should remain selected.
                                if (selectionBankStates.Values.All(b => b.Value == TernaryState.False))
                                    bindable.Value = TernaryState.True;
                            }
                            else
                            {
                                // Auto should never apply when there is a selection made.
                                // This is also required to stop a bindable feedback loop when a HitObject has zero samples (and LINQ `All` below becomes true).
                                if (bankName == HIT_BANK_AUTO)
                                    break;

                                // Never remove a sample bank.
                                // These are basically radio buttons, not toggles.
                                bool allMatch = true;
                                var selected = EditorBeatmap.SelectedHitObjects;
                                for (int idx = 0; idx < selected.Count; idx++)
                                {
                                    var samples = selected[idx].Samples;
                                    for (int sIdx = 0; sIdx < samples.Count; sIdx++)
                                    {
                                        if (samples[sIdx].Name == HitSampleInfo.HIT_NORMAL && samples[sIdx].Bank != bankName)
                                        {
                                            allMatch = false;
                                            break;
                                        }
                                    }

                                    if (!allMatch)
                                        break;
                                }

                                if (allMatch)
                                    bindable.Value = TernaryState.True;
                            }

                            break;

                        case TernaryState.True:
                            if (EditorBeatmap.SelectedHitObjects.Count == 0)
                            {
                                // Ensure the user can't stack multiple bank selections when there's no hitobject selection.
                                // Note that in normal scenarios this is sorted out by the feedback from applying the bank to the selected objects.
                                foreach (var other in selectionBankStates.Values)
                                {
                                    if (other != bindable)
                                        other.Value = TernaryState.False;
                                }
                            }
                            else
                            {
                                // Auto should just not apply if there's a selection already made.
                                // Maybe we could make it a disabled button in the future, but right now the editor buttons don't support disabled state.
                                if (bankName == HIT_BANK_AUTO)
                                {
                                    bindable.Value = TernaryState.False;
                                    break;
                                }

                                SetSampleBank(bankName);
                            }

                            break;
                    }

                    InvokeSelectionStateChanged();
                };

                selectionBankStates[bankName] = bindable;
            }

            foreach (string bankName in HitSampleInfo.ALL_BANKS.Prepend(HIT_BANK_AUTO))
            {
                var bindable = new Bindable<TernaryState>
                {
                    Description = bankName.Titleize()
                };

                bindable.ValueChanged += state =>
                {
                    switch (state.NewValue)
                    {
                        case TernaryState.False:
                            if (EditorBeatmap.SelectedHitObjects.Count == 0)
                            {
                                // Ensure that if this is the last selected bank, it should remain selected.
                                if (selectionAdditionBankStates.Values.All(b => b.Value == TernaryState.False))
                                    bindable.Value = TernaryState.True;
                            }
                            else
                            {
                                // Completely empty selections should be allowed in the case that none of the selected objects have any addition samples.
                                // This is also required to stop a bindable feedback loop when a HitObject has zero addition samples (and LINQ `All` below becomes true).
                                if (!hasAnyAdditionSamples(EditorBeatmap.SelectedHitObjects))
                                    break;

                                // Never remove a sample bank.
                                // These are basically radio buttons, not toggles.
                                if (bankName == HIT_BANK_AUTO)
                                {
                                    if (allAdditionsAutoBank(EditorBeatmap.SelectedHitObjects))
                                        bindable.Value = TernaryState.True;
                                }
                                else
                                {
                                    if (allAdditionsMatchBank(EditorBeatmap.SelectedHitObjects, bankName))
                                        bindable.Value = TernaryState.True;
                                }
                            }

                            break;

                        case TernaryState.True:
                            // If any of the selected objects have any addition samples, we should apply the addition bank.
                            if (hasAnyAdditionSamples(EditorBeatmap.SelectedHitObjects))
                                SetSampleAdditionBank(bankName);

                            // There are either no selected items, or none of the selected items have addition sounds.
                            // This state is basically the user pre-selecting an addition bank before actually adding an addition.
                            // Ensure the user can't stack multiple bank selections in this state.
                            // Note that in normal scenarios this is sorted out by the feedback from applying the bank to the selected objects.
                            foreach (var other in selectionAdditionBankStates.Values)
                            {
                                if (other != bindable)
                                    other.Value = TernaryState.False;
                            }

                            break;
                    }

                    InvokeSelectionStateChanged();
                };

                selectionAdditionBankStates[bankName] = bindable;
            }

            resetTernaryStates();

            foreach (string sampleName in HitSampleInfo.ALL_ADDITIONS)
            {
                var bindable = new Bindable<TernaryState>
                {
                    Description = sampleName.Replace("hit", string.Empty).Titleize()
                };

                bindable.ValueChanged += state =>
                {
                    switch (state.NewValue)
                    {
                        case TernaryState.False:
                            RemoveHitSample(sampleName);
                            break;

                        case TernaryState.True:
                            AddHitSample(sampleName);
                            break;
                    }

                    InvokeSelectionStateChanged();
                };

                selectionSampleStates[sampleName] = bindable;
            }

            // new combo
            if (SelectionNewComboState != null)
            {
                SelectionNewComboState.ValueChanged += state =>
                {
                    switch (state.NewValue)
                    {
                        case TernaryState.False:
                            SetNewCombo(false);
                            break;

                        case TernaryState.True:
                            SetNewCombo(true);
                            break;
                    }

                    InvokeSelectionStateChanged();
                };
            }
        }

        private void resetTernaryStates()
        {
            if (EditorBeatmap.SelectedHitObjects.Count > 0)
                return;

            SelectionNewComboState?.Value = TernaryState.False;
            AutoSelectionBankEnabled.Value = true;
            selectionBankStates[HIT_BANK_AUTO].Value = TernaryState.True;
            selectionAdditionBankStates[HIT_BANK_AUTO].Value = TernaryState.True;
            foreach (var (_, sampleState) in selectionSampleStates)
                sampleState.Value = TernaryState.False;
        }

        private readonly List<IList<HitSampleInfo>> samplesInSelectionCache = new List<IList<HitSampleInfo>>();
        private readonly List<HitSampleInfo> normalSamplesCache = new List<HitSampleInfo>();
        private readonly List<HitSampleInfo> additionSamplesCache = new List<HitSampleInfo>();

        /// <summary>
        /// Called when context menu ternary states may need to be recalculated (selection changed or hitobject updated).
        /// </summary>
        protected virtual void UpdateTernaryStates()
        {
            var selectedObjects = EditorBeatmap.SelectedHitObjects;
            int selectedCount = selectedObjects.Count;

            if (selectedCount > 0 && SelectionNewComboState != null)
            {
                bool anyCombo = false;
                bool allCombo = true;
                bool hasComboObj = false;

                for (int i = 0; i < selectedCount; i++)
                {
                    if (selectedObjects[i] is IHasComboInformation comboInfo)
                    {
                        hasComboObj = true;
                        if (comboInfo.NewCombo)
                            anyCombo = true;
                        else
                            allCombo = false;
                    }
                }

                SelectionNewComboState.Value = hasComboObj && anyCombo
                    ? (allCombo ? TernaryState.True : TernaryState.Indeterminate)
                    : TernaryState.False;
            }

            AutoSelectionBankEnabled.Value = selectedCount == 0;

            samplesInSelectionCache.Clear();
            for (int i = 0; i < selectedCount; i++)
            {
                var hitObject = selectedObjects[i];
                samplesInSelectionCache.Add(hitObject.Samples);

                if (hitObject is IHasRepeats withRepeats)
                {
                    var nodeSamples = withRepeats.NodeSamples;
                    for (int j = 0; j < nodeSamples.Count; j++)
                        samplesInSelectionCache.Add(nodeSamples[j]);
                }
            }

            if (samplesInSelectionCache.Count > 0)
            {
                foreach ((string sampleName, var bindable) in selectionSampleStates)
                {
                    bool any = false;
                    bool all = true;

                    for (int i = 0; i < samplesInSelectionCache.Count; i++)
                    {
                        var sampleList = samplesInSelectionCache[i];
                        bool sampleInList = false;
                        for (int j = 0; j < sampleList.Count; j++)
                        {
                            if (sampleList[j].Name == sampleName)
                            {
                                sampleInList = true;
                                break;
                            }
                        }

                        if (sampleInList)
                            any = true;
                        else
                            all = false;
                    }

                    bindable.Value = any ? (all ? TernaryState.True : TernaryState.Indeterminate) : TernaryState.False;
                }

                normalSamplesCache.Clear();
                additionSamplesCache.Clear();

                for (int i = 0; i < samplesInSelectionCache.Count; i++)
                {
                    var sampleList = samplesInSelectionCache[i];
                    for (int j = 0; j < sampleList.Count; j++)
                    {
                        var sample = sampleList[j];
                        if (sample.Name == HitSampleInfo.HIT_NORMAL)
                            normalSamplesCache.Add(sample);
                        else
                            additionSamplesCache.Add(sample);
                    }
                }

                foreach ((string bankName, var bindable) in selectionBankStates)
                {
                    if (normalSamplesCache.Count == 0)
                    {
                        bindable.Value = TernaryState.False;
                        continue;
                    }

                    bool any = false;
                    bool all = true;

                    for (int i = 0; i < normalSamplesCache.Count; i++)
                    {
                        if (normalSamplesCache[i].Bank == bankName)
                            any = true;
                        else
                            all = false;
                    }

                    bindable.Value = any ? (all ? TernaryState.True : TernaryState.Indeterminate) : TernaryState.False;
                }

                // if there are no addition samples in the selection, do not touch the state of addition bank bindables.
                // this is to reduce annoyance from the bank resetting if the user wants to e.g. remove the only addition sound on an object, but then add another addition sound
                // while keeping the bank the same.
                // note that deselecting all objects will still reset the addition bank selection to auto via `ResetTernaryStates()`. this may need to be reconsidered later.
                if (additionSamplesCache.Count > 0)
                {
                    foreach ((string bankName, var bindable) in selectionAdditionBankStates)
                    {
                        bool any = false;
                        bool all = true;

                        for (int i = 0; i < additionSamplesCache.Count; i++)
                        {
                            var h = additionSamplesCache[i];
                            bool matches = (bankName != HIT_BANK_AUTO && h.Bank == bankName && !h.EditorAutoBank)
                                        || (bankName == HIT_BANK_AUTO && h.EditorAutoBank);

                            if (matches)
                                any = true;
                            else
                                all = false;
                        }

                        bindable.Value = any ? (all ? TernaryState.True : TernaryState.Indeterminate) : TernaryState.False;
                    }
                }
            }
        }

        private static bool hasAnyAdditionSamples(IReadOnlyList<HitObject> hitObjects)
        {
            for (int i = 0; i < hitObjects.Count; i++)
            {
                var ho = hitObjects[i];
                if (hasAdditionSample(ho.Samples))
                    return true;

                if (ho is IHasRepeats withRepeats)
                {
                    var nodeSamples = withRepeats.NodeSamples;
                    for (int j = 0; j < nodeSamples.Count; j++)
                    {
                        if (hasAdditionSample(nodeSamples[j]))
                            return true;
                    }
                }
            }

            return false;
        }

        private static bool hasAdditionSample(IList<HitSampleInfo> samples)
        {
            for (int i = 0; i < samples.Count; i++)
            {
                if (samples[i].Name != HitSampleInfo.HIT_NORMAL)
                    return true;
            }

            return false;
        }

        private static bool allAdditionsAutoBank(IReadOnlyList<HitObject> hitObjects)
        {
            for (int i = 0; i < hitObjects.Count; i++)
            {
                var ho = hitObjects[i];
                if (!sampleListAllAutoBank(ho.Samples))
                    return false;

                if (ho is IHasRepeats withRepeats)
                {
                    var nodeSamples = withRepeats.NodeSamples;
                    for (int j = 0; j < nodeSamples.Count; j++)
                    {
                        if (!sampleListAllAutoBank(nodeSamples[j]))
                            return false;
                    }
                }
            }

            return true;
        }

        private static bool sampleListAllAutoBank(IList<HitSampleInfo> samples)
        {
            for (int i = 0; i < samples.Count; i++)
            {
                var sample = samples[i];
                if (sample.Name != HitSampleInfo.HIT_NORMAL && !sample.EditorAutoBank)
                    return false;
            }

            return true;
        }

        private static bool allAdditionsMatchBank(IReadOnlyList<HitObject> hitObjects, string bankName)
        {
            for (int i = 0; i < hitObjects.Count; i++)
            {
                var ho = hitObjects[i];
                if (!sampleListAllMatchBank(ho.Samples, bankName))
                    return false;

                if (ho is IHasRepeats withRepeats)
                {
                    var nodeSamples = withRepeats.NodeSamples;
                    for (int j = 0; j < nodeSamples.Count; j++)
                    {
                        if (!sampleListAllMatchBank(nodeSamples[j], bankName))
                            return false;
                    }
                }
            }

            return true;
        }

        private static bool sampleListAllMatchBank(IList<HitSampleInfo> samples, string bankName)
        {
            for (int i = 0; i < samples.Count; i++)
            {
                var sample = samples[i];
                if (sample.Name != HitSampleInfo.HIT_NORMAL && (sample.Bank != bankName || sample.EditorAutoBank))
                    return false;
            }

            return true;
        }

        #endregion

        #region Ternary button creation

        /// <summary>
        /// Create all ternary states required to be displayed to the user.
        /// </summary>
        protected virtual IEnumerable<Drawable> CreateTernaryButtons()
        {
            if (SelectionNewComboState != null && CompositionTools.Count > 0)
            {
                yield return new NewComboTernaryButton
                {
                    Current = SelectionNewComboState,
                    CreateIcon = () => new Container
                    {
                        Children = new[]
                        {
                            CompositionTools[0].CreateIcon()?.With(d =>
                            {
                                d.Anchor = Anchor.BottomLeft;
                                d.Origin = Anchor.BottomLeft;
                                d.Size = new Vector2(15);
                            }) ?? Empty(),
                            new SpriteIcon
                            {
                                Icon = OsuIcon.EditorNewComboSparkles,
                                Size = new Vector2(20),
                            }
                        },
                    },
                };
            }

            foreach (var kvp in SelectionSampleStates)
            {
                yield return new DrawableTernaryButton<GlobalAction>
                {
                    Current = kvp.Value,
                    Description = kvp.Key.Replace(@"hit", string.Empty).Titleize(),
                    CreateIcon = () => GetIconForSample(kvp.Key),
                    Action = GetActionForSample(kvp.Key),
                    Hotkey = new Hotkey(GetActionForSample(kvp.Key)),
                };
            }
        }

        private IEnumerable<SampleBankTernaryButton> createSampleBankTernaryButtons()
        {
            foreach (string bankName in HitSampleInfo.ALL_BANKS.Prepend(HIT_BANK_AUTO))
            {
                yield return new SampleBankTernaryButton(bankName)
                {
                    NormalState = { Current = SelectionBankStates[bankName], },
                    AdditionsState = { Current = SelectionAdditionBankStates[bankName], },
                    NormalHotkey = getHotkeyForBank(bankName, false),
                    AdditionsHotkey = getHotkeyForBank(bankName, true),
                    CreateIcon = () => getIconForBank(bankName),
                    CreateCompactIcon = () => getCompactIconForBank(bankName),
                };
            }

            AutoSelectionBankEnabled.BindValueChanged(_ => updateAutoBankTernaryButtonTooltip(), true);
        }

        private Drawable getIconForBank(string sampleName)
        {
            return new SpriteIcon
            {
                Size = new Vector2(20, 20),
                Icon = sampleName switch
                {
                    HIT_BANK_AUTO => OsuIcon.EditorBankAuto,
                    HitSampleInfo.BANK_NORMAL => OsuIcon.EditorBankNormal,
                    HitSampleInfo.BANK_SOFT => OsuIcon.EditorBankSoft,
                    HitSampleInfo.BANK_DRUM => OsuIcon.EditorBankDrum,
                    _ => throw new ArgumentOutOfRangeException(nameof(sampleName), sampleName, null)
                },
            };
        }

        private Drawable getCompactIconForBank(string sampleName)
        {
            return new SpriteIcon
            {
                Size = new Vector2(10, 20),
                Icon = sampleName switch
                {
                    HIT_BANK_AUTO => OsuIcon.EditorBankAutoCompact,
                    HitSampleInfo.BANK_NORMAL => OsuIcon.EditorBankNormalCompact,
                    HitSampleInfo.BANK_SOFT => OsuIcon.EditorBankSoftCompact,
                    HitSampleInfo.BANK_DRUM => OsuIcon.EditorBankDrumCompact,
                    _ => throw new ArgumentOutOfRangeException(nameof(sampleName), sampleName, null)
                },
            };
        }

        private GlobalAction getHotkeyForBank(string sampleName, bool addition) => (sampleName, addition) switch
        {
            (HIT_BANK_AUTO, false) => GlobalAction.EditorToggleNormalAutoBank,
            (HitSampleInfo.BANK_NORMAL, false) => GlobalAction.EditorToggleNormalNormalBank,
            (HitSampleInfo.BANK_SOFT, false) => GlobalAction.EditorToggleNormalSoftBank,
            (HitSampleInfo.BANK_DRUM, false) => GlobalAction.EditorToggleNormalDrumBank,

            (HIT_BANK_AUTO, true) => GlobalAction.EditorToggleAdditionAutoBank,
            (HitSampleInfo.BANK_NORMAL, true) => GlobalAction.EditorToggleAdditionNormalBank,
            (HitSampleInfo.BANK_SOFT, true) => GlobalAction.EditorToggleAdditionSoftBank,
            (HitSampleInfo.BANK_DRUM, true) => GlobalAction.EditorToggleAdditionDrumBank,

            _ => throw new ArgumentOutOfRangeException(nameof(sampleName), sampleName, null)
        };

        private void updateAutoBankTernaryButtonTooltip()
        {
            bool enabled = AutoSelectionBankEnabled.Value;

            var autoBankButton = sampleBankTogglesCollection.Single(t => t.BankName == HIT_BANK_AUTO);
            autoBankButton.NormalButton.Enabled.Value = enabled;
            autoBankButton.NormalButton.TooltipText = !enabled ? "Auto normal bank can only be used during hit object placement" : string.Empty;
        }

        #endregion

        #region Ternary state changes

        /// <summary>
        /// Sets the sample bank for all selected <see cref="HitObject"/>s.
        /// </summary>
        /// <remarks>
        /// Should be kept in sync with <see cref="SamplePointPiece.SampleEditPopover.setBank"/>.
        /// </remarks>
        /// <param name="bankName">The name of the sample bank.</param>
        public void SetSampleBank(string bankName)
        {
            if (string.IsNullOrEmpty(bankName) || bankName == "(multiple)")
                return;

            bool hasRelevantBank(HitObject hitObject)
            {
                var samples = hitObject.Samples;
                for (int i = 0; i < samples.Count; i++)
                {
                    if (samples[i].Name == HitSampleInfo.HIT_NORMAL && samples[i].Bank != bankName)
                        return false;
                }

                if (hitObject is IHasRepeats hasRepeats)
                {
                    var nodeSamples = hasRepeats.NodeSamples;
                    for (int i = 0; i < nodeSamples.Count; i++)
                    {
                        var node = nodeSamples[i];
                        for (int j = 0; j < node.Count; j++)
                        {
                            if (node[j].Name == HitSampleInfo.HIT_NORMAL && node[j].Bank != bankName)
                                return false;
                        }
                    }
                }

                return true;
            }

            var selectedHitObjects = EditorBeatmap.SelectedHitObjects;
            bool allHaveBank = true;
            for (int i = 0; i < selectedHitObjects.Count; i++)
            {
                if (!hasRelevantBank(selectedHitObjects[i]))
                {
                    allHaveBank = false;
                    break;
                }
            }

            if (allHaveBank)
                return;

            EditorBeatmap.PerformOnSelection(h =>
            {
                if (hasRelevantBank(h))
                    return;

                var samples = h.Samples;
                var newSamples = new List<HitSampleInfo>(samples.Count);
                for (int i = 0; i < samples.Count; i++)
                {
                    var s = samples[i];
                    newSamples.Add(s.Name == HitSampleInfo.HIT_NORMAL || s.EditorAutoBank ? s.With(newBank: bankName) : s);
                }
                h.Samples = newSamples;

                if (h is IHasRepeats hasRepeats)
                {
                    for (int i = 0; i < hasRepeats.NodeSamples.Count; ++i)
                    {
                        var node = hasRepeats.NodeSamples[i];
                        var newNode = new List<HitSampleInfo>(node.Count);
                        for (int j = 0; j < node.Count; j++)
                        {
                            var s = node[j];
                            newNode.Add(s.Name == HitSampleInfo.HIT_NORMAL || s.EditorAutoBank ? s.With(newBank: bankName) : s);
                        }
                        hasRepeats.NodeSamples[i] = newNode;
                    }
                }
            });
        }

        /// <summary>
        /// Sets the sample addition bank for all selected <see cref="HitObject"/>s.
        /// </summary>
        /// <remarks>
        /// Should be kept in sync with <see cref="SamplePointPiece.SampleEditPopover.setAdditionBank"/>.
        /// </remarks>
        /// <param name="bankName">The name of the sample bank.</param>
        public void SetSampleAdditionBank(string bankName)
        {
            if (string.IsNullOrEmpty(bankName) || bankName == "(multiple)")
                return;

            bool checkAdditionSamples(IList<HitSampleInfo> samples)
            {
                for (int i = 0; i < samples.Count; i++)
                {
                    var s = samples[i];
                    if (s.Name != HitSampleInfo.HIT_NORMAL)
                    {
                        if (bankName == HIT_BANK_AUTO)
                        {
                            if (!s.EditorAutoBank) return false;
                        }
                        else
                        {
                            if (s.Bank != bankName || s.EditorAutoBank) return false;
                        }
                    }
                }

                return true;
            }

            bool hasRelevantBank(HitObject hitObject)
            {
                if (!checkAdditionSamples(hitObject.Samples))
                    return false;

                if (hitObject is IHasRepeats hasRepeats)
                {
                    var nodeSamples = hasRepeats.NodeSamples;
                    for (int i = 0; i < nodeSamples.Count; i++)
                    {
                        if (!checkAdditionSamples(nodeSamples[i]))
                            return false;
                    }
                }

                return true;
            }

            var selectedHitObjects = EditorBeatmap.SelectedHitObjects;
            bool allHaveBank = true;
            for (int i = 0; i < selectedHitObjects.Count; i++)
            {
                if (!hasRelevantBank(selectedHitObjects[i]))
                {
                    allHaveBank = false;
                    break;
                }
            }

            if (allHaveBank)
                return;

            EditorBeatmap.PerformOnSelection(h =>
            {
                if (hasRelevantBank(h))
                    return;

                string normalBank = HitSampleInfo.BANK_SOFT;
                var hSamples = h.Samples;
                for (int i = 0; i < hSamples.Count; i++)
                {
                    if (hSamples[i].Name == HitSampleInfo.HIT_NORMAL)
                    {
                        normalBank = hSamples[i].Bank;
                        break;
                    }
                }

                var newSamples = new List<HitSampleInfo>(hSamples.Count);
                for (int i = 0; i < hSamples.Count; i++)
                {
                    var s = hSamples[i];
                    newSamples.Add(s.Name != HitSampleInfo.HIT_NORMAL
                        ? (bankName == HIT_BANK_AUTO ? s.With(newBank: normalBank, newEditorAutoBank: true) : s.With(newBank: bankName, newEditorAutoBank: false))
                        : s);
                }
                h.Samples = newSamples;

                if (h is IHasRepeats hasRepeats)
                {
                    for (int i = 0; i < hasRepeats.NodeSamples.Count; ++i)
                    {
                        var node = hasRepeats.NodeSamples[i];
                        string nodeNormalBank = HitSampleInfo.BANK_SOFT;
                        for (int j = 0; j < node.Count; j++)
                        {
                            if (node[j].Name == HitSampleInfo.HIT_NORMAL)
                            {
                                nodeNormalBank = node[j].Bank;
                                break;
                            }
                        }

                        var newNode = new List<HitSampleInfo>(node.Count);
                        for (int j = 0; j < node.Count; j++)
                        {
                            var s = node[j];
                            newNode.Add(s.Name != HitSampleInfo.HIT_NORMAL
                                ? (bankName == HIT_BANK_AUTO ? s.With(newBank: nodeNormalBank, newEditorAutoBank: true) : s.With(newBank: bankName, newEditorAutoBank: false))
                                : s);
                        }
                        hasRepeats.NodeSamples[i] = newNode;
                    }
                }
            });
        }

        private bool hasRelevantSample(HitObject hitObject, string sampleName)
        {
            var samples = hitObject.Samples;
            bool hitObjectHas = false;
            for (int i = 0; i < samples.Count; i++)
            {
                if (samples[i].Name == sampleName)
                {
                    hitObjectHas = true;
                    break;
                }
            }

            if (!hitObjectHas)
                return false;

            if (hitObject is IHasRepeats hasRepeats)
            {
                var nodeSamples = hasRepeats.NodeSamples;
                for (int i = 0; i < nodeSamples.Count; i++)
                {
                    var node = nodeSamples[i];
                    bool nodeHas = false;
                    for (int j = 0; j < node.Count; j++)
                    {
                        if (node[j].Name == sampleName)
                        {
                            nodeHas = true;
                            break;
                        }
                    }

                    if (!nodeHas)
                        return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Adds a hit sample to all selected <see cref="HitObject"/>s.
        /// </summary>
        /// <remarks>
        /// Should be kept in sync with <see cref="SamplePointPiece.SampleEditPopover.addHitSample"/>.
        /// </remarks>
        /// <param name="sampleName">The name of the hit sample.</param>
        public void AddHitSample(string sampleName)
        {
            var selectedHitObjects = EditorBeatmap.SelectedHitObjects;
            bool allHaveSample = true;
            for (int i = 0; i < selectedHitObjects.Count; i++)
            {
                if (!hasRelevantSample(selectedHitObjects[i], sampleName))
                {
                    allHaveSample = false;
                    break;
                }
            }

            if (allHaveSample)
                return;

            EditorBeatmap.PerformOnSelection(h =>
            {
                string? forcedBank = null;
                // if the selected object(s) only have normal samples, check whether the user has preselected a singular non-auto bank using `SelectionAdditionBankStates`.
                // other scenarios are already handled by `CreateHitSampleInfo()`:
                // - if the selected object(s) already have addition samples, `CreateHitSampleInfo()` will copy the bank from said addition samples.
                // - if the selected object(s) do not have addition samples but the user has preselected auto bank, `CreateHitSampleInfo()` will use the auto bank anyway.
                bool allNormal = true;
                bool hasSampleAlready = false;
                for (int i = 0; i < h.Samples.Count; i++)
                {
                    if (h.Samples[i].Name != HitSampleInfo.HIT_NORMAL)
                        allNormal = false;
                    if (h.Samples[i].Name == sampleName)
                        hasSampleAlready = true;
                }

                if (allNormal)
                {
                    foreach (var (key, state) in selectionAdditionBankStates)
                    {
                        if (state.Value == TernaryState.True)
                        {
                            forcedBank = key;
                            break;
                        }
                    }
                }

                // Make sure there isn't already an existing sample
                if (!hasSampleAlready)
                {
                    var hitSample = h.CreateHitSampleInfo(sampleName);

                    if (forcedBank != null && forcedBank != HIT_BANK_AUTO)
                        hitSample = hitSample.With(newBank: forcedBank, newEditorAutoBank: false);

                    h.Samples.Add(hitSample);
                }

                if (h is IHasRepeats hasRepeats)
                {
                    var nodeSamples = hasRepeats.NodeSamples;
                    for (int i = 0; i < nodeSamples.Count; i++)
                    {
                        var node = nodeSamples[i];
                        bool nodeHasSample = false;
                        HitSampleInfo? existingAddition = null;

                        for (int j = 0; j < node.Count; j++)
                        {
                            if (node[j].Name == sampleName)
                                nodeHasSample = true;
                            if (node[j].Name != HitSampleInfo.HIT_NORMAL && existingAddition == null)
                                existingAddition = node[j];
                        }

                        if (nodeHasSample)
                            continue;

                        var hitSample = h.CreateHitSampleInfo(sampleName);

                        if (existingAddition != null)
                            hitSample = hitSample.With(newBank: existingAddition.Bank, newEditorAutoBank: existingAddition.EditorAutoBank);

                        node.Add(hitSample);
                    }
                }
            });
        }

        /// <summary>
        /// Removes a hit sample from all selected <see cref="HitObject"/>s.
        /// </summary>
        /// <param name="sampleName">The name of the hit sample.</param>
        public void RemoveHitSample(string sampleName)
        {
            var selectedHitObjects = EditorBeatmap.SelectedHitObjects;
            bool noneHaveSample = true;
            for (int i = 0; i < selectedHitObjects.Count; i++)
            {
                if (hasRelevantSample(selectedHitObjects[i], sampleName))
                {
                    noneHaveSample = false;
                    break;
                }
            }

            if (noneHaveSample)
                return;

            EditorBeatmap.PerformOnSelection(h =>
            {
                h.SamplesBindable.RemoveAll(s => s.Name == sampleName);

                if (h is IHasRepeats hasRepeats)
                {
                    for (int i = 0; i < hasRepeats.NodeSamples.Count; ++i)
                    {
                        var node = hasRepeats.NodeSamples[i];
                        for (int j = node.Count - 1; j >= 0; j--)
                        {
                            if (node[j].Name == sampleName)
                                node.RemoveAt(j);
                        }
                    }
                }
            });
        }

        /// <summary>
        /// Set the new combo state of all selected <see cref="HitObject"/>s.
        /// </summary>
        /// <param name="state">Whether to set or unset.</param>
        /// <exception cref="InvalidOperationException">Throws if any selected object doesn't implement <see cref="IHasComboInformation"/></exception>
        public void SetNewCombo(bool state)
        {
            var selectedHitObjects = EditorBeatmap.SelectedHitObjects;
            bool allMatch = true;
            for (int i = 0; i < selectedHitObjects.Count; i++)
            {
                if (selectedHitObjects[i] is IHasComboInformation comboInfo && comboInfo.NewCombo != state)
                {
                    allMatch = false;
                    break;
                }
            }

            if (allMatch)
                return;

            EditorBeatmap.PerformOnSelection(h =>
            {
                var comboInfo = h as IHasComboInformation;

                if (comboInfo == null || comboInfo.NewCombo == state) return;

                comboInfo.NewCombo = state;
            });
        }

        #endregion
    }

    public abstract partial class HitObjectComposer
    {
        #region Selection State

        /// <summary>
        /// A special bank name that is only used in the editor UI.
        /// When selected and in placement mode, the bank of the last hit object will always be used.
        /// </summary>
        public const string HIT_BANK_AUTO = @"auto";

        public event Action? SelectionStateChanged;

        public void InvokeSelectionStateChanged() => SelectionStateChanged?.Invoke();

        /// <summary>
        /// The state of "new combo" for all selected hitobjects.
        /// </summary>
        public abstract Bindable<TernaryState>? SelectionNewComboState { get; }

        /// <summary>
        /// The state of each sample type for all selected hitobjects. Keys match with <see cref="HitSampleInfo"/> constant specifications.
        /// </summary>
        public abstract IReadOnlyDictionary<string, Bindable<TernaryState>> SelectionSampleStates { get; }

        /// <summary>
        /// The state of each sample bank type for all selected hitobjects.
        /// </summary>
        public abstract IReadOnlyDictionary<string, Bindable<TernaryState>> SelectionBankStates { get; }

        /// <summary>
        /// The state of each sample addition bank type for all selected hitobjects.
        /// </summary>
        public abstract IReadOnlyDictionary<string, Bindable<TernaryState>> SelectionAdditionBankStates { get; }

        /// <summary>
        /// Whether there is no selection and the auto <see cref="SelectionBankStates"/> can be used.
        /// </summary>
        public abstract Bindable<bool> AutoSelectionBankEnabled { get; }

        #endregion

        public static GlobalAction GetActionForSample(string sampleName) => sampleName switch
        {
            HitSampleInfo.HIT_CLAP => GlobalAction.EditorToggleClapSound,
            HitSampleInfo.HIT_WHISTLE => GlobalAction.EditorToggleWhistleSound,
            HitSampleInfo.HIT_FINISH => GlobalAction.EditorToggleFinishSound,
            _ => throw new ArgumentOutOfRangeException(nameof(sampleName), sampleName, null),
        };

        public static Drawable GetIconForSample(string sampleName)
        {
            switch (sampleName)
            {
                case HitSampleInfo.HIT_CLAP:
                    return new SpriteIcon { Icon = OsuIcon.EditorClap };

                case HitSampleInfo.HIT_WHISTLE:
                    return new SpriteIcon { Icon = OsuIcon.EditorWhistle };

                case HitSampleInfo.HIT_FINISH:
                    return new SpriteIcon { Icon = OsuIcon.EditorFinish };
            }

            throw new ArgumentOutOfRangeException(nameof(sampleName), sampleName, null);
        }
    }
}
