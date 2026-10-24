// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Game.Audio;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;

namespace osu.Game.Screens.Edit.Compose.Components
{
    public partial class PlacementStateManager : Component
    {
        public bool PerformBeatmapUpdates { get; init; }

        private readonly HitObject[] hitObjects;

        private bool automaticBankAssignment;
        private bool automaticAdditionBankAssignment;

        public PlacementStateManager(params HitObject[] hitObjects)
        {
            this.hitObjects = hitObjects;
        }

        [Resolved]
        private HitObjectComposer? composer { get; set; }

        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        [BackgroundDependencyLoader]
        private void load()
        {
            if (composer != null)
                composer.SelectionStateChanged += updatePlacementFromSelectionStateChange;

            updatePlacementFromSelectionStateChange();
            CopyStateFromPreviousObject();
        }

        private void updatePlacementFromSelectionStateChange()
        {
            updatePlacementNewCombo();
            updatePlacementSamples();
        }

        private void updatePlacementNewCombo()
        {
            if (composer == null)
                return;

            IHasComboInformation? comboStarter = null;

            for (int i = 0; i < hitObjects.Length; ++i)
            {
                var hitObject = hitObjects[i];

                if (hitObject is not IHasComboInformation withCombo)
                    continue;

                if (comboStarter == null)
                {
                    withCombo.NewCombo = composer.SelectionNewComboState?.Value == TernaryState.True;
                    comboStarter = withCombo;
                }
                else
                    withCombo.NewCombo = false;

                if (PerformBeatmapUpdates)
                    editorBeatmap.Update(hitObject);
            }
        }

        private void updatePlacementSamples()
        {
            if (composer == null)
                return;

            foreach (var hitObject in hitObjects)
            {
                foreach (var kvp in composer.SelectionSampleStates)
                    sampleChanged(hitObject, kvp.Key, kvp.Value.Value);

                foreach (var kvp in composer.SelectionBankStates)
                    bankChanged(hitObject, kvp.Key, kvp.Value.Value);

                foreach (var kvp in composer.SelectionAdditionBankStates)
                    additionBankChanged(hitObject, kvp.Key, kvp.Value.Value);
            }
        }

        private void sampleChanged(HitObject hitObject, string sampleName, TernaryState state)
        {
            var samples = hitObject.Samples;

            var existingSample = samples.FirstOrDefault(s => s.Name == sampleName);

            switch (state)
            {
                case TernaryState.False:
                    if (existingSample != null)
                        samples.Remove(existingSample);
                    break;

                case TernaryState.True:
                    if (existingSample == null)
                        samples.Add(hitObject.CreateHitSampleInfo(sampleName));
                    break;
            }

            if (PerformBeatmapUpdates)
                editorBeatmap.Update(hitObject);
        }

        private void bankChanged(HitObject hitObject, string bankName, TernaryState state)
        {
            if (bankName == HitObjectComposer.HIT_BANK_AUTO)
            {
                automaticBankAssignment = state == TernaryState.True;
                if (automaticBankAssignment)
                    CopyStateFromPreviousObject();
            }
            else if (state == TernaryState.True)
            {
                var currentSamples = hitObject.Samples;
                var newSamples = new List<HitSampleInfo>(currentSamples.Count);
                for (int i = 0; i < currentSamples.Count; i++)
                {
                    var s = currentSamples[i];
                    newSamples.Add(s.Name == HitSampleInfo.HIT_NORMAL ? s.With(newBank: bankName, newEditorAutoBank: false) : s);
                }
                hitObject.Samples = newSamples;

                if (PerformBeatmapUpdates)
                    editorBeatmap.Update(hitObject);
            }
        }

        private void additionBankChanged(HitObject hitObject, string bankName, TernaryState state)
        {
            if (bankName == HitObjectComposer.HIT_BANK_AUTO)
            {
                automaticAdditionBankAssignment = state == TernaryState.True;
                if (automaticAdditionBankAssignment)
                    CopyStateFromPreviousObject();
            }
            else if (state == TernaryState.True)
            {
                var currentSamples = hitObject.Samples;
                var newSamples = new List<HitSampleInfo>(currentSamples.Count);
                for (int i = 0; i < currentSamples.Count; i++)
                {
                    var s = currentSamples[i];
                    newSamples.Add(s.Name != HitSampleInfo.HIT_NORMAL ? s.With(newBank: bankName, newEditorAutoBank: false) : s);
                }
                hitObject.Samples = newSamples;

                if (PerformBeatmapUpdates)
                    editorBeatmap.Update(hitObject);
            }
        }

        private HitObject? getPreviousHitObject()
        {
            if (hitObjects.Length == 0)
                return null;

            double targetTime = hitObjects[0].GetEndTime();
            var allObjects = editorBeatmap.HitObjects;

            int low = 0;
            int high = allObjects.Count - 1;
            int result = -1;

            while (low <= high)
            {
                int mid = low + ((high - low) >> 1);

                if (allObjects[mid].StartTime < targetTime)
                {
                    result = mid;
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            return result >= 0 ? allObjects[result] : null;
        }

        /// <summary>
        /// Updates the state of combo and sample information to inherit the required pieces from the previous object.
        /// Should be manually called by the consumer whenever a placement-in-progress changes its temporal placement
        /// (as it can change which previous object the information should be inherited from).
        /// </summary>
        public void CopyStateFromPreviousObject()
        {
            var lastHitObject = getPreviousHitObject();
            HitSampleInfo? lastHitNormal = null;

            if (lastHitObject?.Samples != null)
            {
                var lastSamples = lastHitObject.Samples;
                for (int i = 0; i < lastSamples.Count; i++)
                {
                    if (lastSamples[i].Name == HitSampleInfo.HIT_NORMAL)
                    {
                        lastHitNormal = lastSamples[i];
                        break;
                    }
                }
            }

            foreach (var hitObject in hitObjects)
            {
                if (hitObject is IHasComboInformation comboInformation)
                    comboInformation.UpdateComboInformation(lastHitObject as IHasComboInformation);

                var currentSamples = hitObject.Samples;
                string normalBank = HitSampleInfo.BANK_SOFT;

                if (automaticBankAssignment && lastHitNormal != null)
                {
                    normalBank = lastHitNormal.Bank;
                }
                else
                {
                    for (int i = 0; i < currentSamples.Count; i++)
                    {
                        if (currentSamples[i].Name == HitSampleInfo.HIT_NORMAL)
                        {
                            normalBank = currentSamples[i].Bank;
                            break;
                        }
                    }
                }

                var updatedSamples = new List<HitSampleInfo>(currentSamples.Count);

                for (int i = 0; i < currentSamples.Count; i++)
                {
                    var s = currentSamples[i];

                    string newBank = s.Bank;
                    bool newAutoBank = s.EditorAutoBank;

                    if (s.Name == HitSampleInfo.HIT_NORMAL)
                    {
                        if (automaticBankAssignment && lastHitNormal != null)
                        {
                            newBank = lastHitNormal.Bank;
                            newAutoBank = true;
                        }
                        else
                        {
                            newAutoBank = false;
                        }
                    }
                    else if (automaticAdditionBankAssignment)
                    {
                        newBank = normalBank;
                        newAutoBank = true;
                    }

                    int newVolume = lastHitNormal?.Volume ?? s.Volume;
                    string? newSuffix = lastHitNormal != null ? lastHitNormal.Suffix : s.Suffix;
                    bool newUseBeatmapSamples = lastHitNormal != null ? lastHitNormal.UseBeatmapSamples : s.UseBeatmapSamples;

                    updatedSamples.Add(s.With(
                        newBank: newBank,
                        newVolume: newVolume,
                        newEditorAutoBank: newAutoBank,
                        newSuffix: newSuffix,
                        newUseBeatmapSamples: newUseBeatmapSamples));
                }

                hitObject.Samples = updatedSamples;

                if (hitObject is IHasRepeats hasRepeats)
                {
                    // Make sure all the node samples are identical to the hit object's samples
                    for (int i = 0; i < hasRepeats.NodeSamples.Count; i++)
                    {
                        var node = new List<HitSampleInfo>(updatedSamples.Count);
                        for (int j = 0; j < updatedSamples.Count; j++)
                            node.Add(updatedSamples[j].With());
                        hasRepeats.NodeSamples[i] = node;
                    }
                }

                if (PerformBeatmapUpdates)
                    editorBeatmap.Update(hitObject);

                lastHitObject = hitObject;
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            if (composer != null)
                composer.SelectionStateChanged -= updatePlacementFromSelectionStateChange;

            base.Dispose(isDisposing);
        }
    }
}
