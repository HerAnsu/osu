// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using Humanizer;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.IEnumerableExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Utils;
using osu.Game.Audio;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Screens.Edit.Components.TernaryButtons;
using osu.Game.Skinning;
using osu.Game.Utils;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Screens.Edit.Compose.Components.Timeline
{
    public partial class SamplePointPiece : HitObjectPointPiece, IHasPopover
    {
        public readonly HitObject HitObject;

        [Resolved]
        private EditorClock? editorClock { get; set; }

        [Resolved]
        private Editor? editor { get; set; }

        [Resolved]
        private TimelineBlueprintContainer? timelineBlueprintContainer { get; set; }

        public SamplePointPiece(HitObject hitObject)
        {
            HitObject = hitObject;
            Y = 2.5f;
        }

        public bool AlternativeColor { get; init; }

        protected override Color4 GetRepresentingColour(OsuColour colours) => AlternativeColor ? colours.Pink2 : colours.Pink1;

        protected virtual double GetTime()
        {
            double startTime = double.IsFinite(HitObject.StartTime) ? HitObject.StartTime : 0;
            if (HitObject is IHasRepeats r)
            {
                double duration = double.IsFinite(r.Duration) ? Math.Max(0, r.Duration) : 0;
                int spanCount = Math.Max(1, r.SpanCount());
                return startTime + duration / spanCount / 2;
            }

            return startTime;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Label.AllowMultiline = false;
            LabelContainer.AutoSizeAxes = Axes.None;
            updateText();

            if (editor != null)
                editor.ShowSampleEditPopoverRequested += onShowSampleEditPopoverRequested;
        }

        private readonly Bindable<bool> contracted = new Bindable<bool>();

        protected override void LoadComplete()
        {
            base.LoadComplete();

            HitObject.DefaultsApplied += onDefaultsApplied;

            if (timelineBlueprintContainer != null)
                contracted.BindTo(timelineBlueprintContainer.SamplePointContracted);

            contracted.BindValueChanged(v =>
            {
                if (v.NewValue)
                {
                    Label.FadeOut(200, Easing.OutQuint);
                    LabelContainer.ResizeTo(new Vector2(12), 200, Easing.OutQuint);
                    LabelContainer.CornerRadius = 6;
                }
                else
                {
                    Label.FadeIn(200, Easing.OutQuint);
                    LabelContainer.ResizeTo(new Vector2(Label.Width, 16), 200, Easing.OutQuint);
                    LabelContainer.CornerRadius = 8;
                }
            }, true);

            FinishTransforms();
        }

        private void onDefaultsApplied(HitObject hitObject)
        {
            updateText();
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            contracted.UnbindAll();

            if (editor != null)
                editor.ShowSampleEditPopoverRequested -= onShowSampleEditPopoverRequested;

            HitObject.DefaultsApplied -= onDefaultsApplied;
        }

        private void onShowSampleEditPopoverRequested(double time)
        {
            if (!Precision.AlmostEquals(time, GetTime())) return;

            editorClock?.SeekSmoothlyTo(GetTime());
            this.ShowPopover();
        }

        protected override bool OnClick(ClickEvent e)
        {
            this.ShowPopover();
            return true;
        }

        private void updateText()
        {
            Label.Text = $"{abbreviateBank(GetBankValue(GetSamples()))}{GetSuffix(GetSamples())} {GetVolumeValue(GetSamples())}";

            if (!contracted.Value)
                LabelContainer.ResizeWidthTo(Label.Width, 200, Easing.OutQuint);
        }

        private static string? abbreviateBank(string? bank)
        {
            return bank switch
            {
                HitSampleInfo.BANK_NORMAL => @"N",
                HitSampleInfo.BANK_SOFT => @"S",
                HitSampleInfo.BANK_DRUM => @"D",
                _ => bank
            };
        }

        public static string? GetBankValue(IEnumerable<HitSampleInfo> samples)
        {
            if (samples is IList<HitSampleInfo> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var s = list[i];
                    if (s.Name == HitSampleInfo.HIT_NORMAL)
                    {
                        string? bank = s.Bank;
                        return HitSampleInfo.ALL_BANKS.Contains(bank) ? bank : null;
                    }
                }
                return null;
            }

            foreach (var s in samples)
            {
                if (s.Name == HitSampleInfo.HIT_NORMAL)
                {
                    string? bank = s.Bank;
                    return HitSampleInfo.ALL_BANKS.Contains(bank) ? bank : null;
                }
            }
            return null;
        }

        public static string GetSuffix(IEnumerable<HitSampleInfo> samples)
        {
            string? commonSuffix = null;
            bool hasAny = false;

            if (samples is IList<HitSampleInfo> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    string? suffix = list[i].Suffix;
                    if (!hasAny)
                    {
                        commonSuffix = suffix;
                        hasAny = true;
                    }
                    else if (commonSuffix != suffix)
                    {
                        return string.Empty;
                    }
                }
            }
            else
            {
                foreach (var sample in samples)
                {
                    string? suffix = sample.Suffix;
                    if (!hasAny)
                    {
                        commonSuffix = suffix;
                        hasAny = true;
                    }
                    else if (commonSuffix != suffix)
                    {
                        return string.Empty;
                    }
                }
            }

            if (!hasAny || string.IsNullOrEmpty(commonSuffix))
                return string.Empty;

            return $@":{commonSuffix}";
        }

        public static string? GetAdditionBankValue(IEnumerable<HitSampleInfo> samples)
        {
            string? firstBank = null;
            bool hasAdditions = false;

            if (samples is IList<HitSampleInfo> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var s = list[i];
                    if (s.Name == HitSampleInfo.HIT_NORMAL)
                        continue;

                    string bank = s.EditorAutoBank ? HitObjectComposer.HIT_BANK_AUTO : s.Bank;
                    if (!hasAdditions)
                    {
                        firstBank = bank;
                        hasAdditions = true;
                    }
                    else if (firstBank != bank)
                    {
                        return null;
                    }
                }
            }
            else
            {
                foreach (var s in samples)
                {
                    if (s.Name == HitSampleInfo.HIT_NORMAL)
                        continue;

                    string bank = s.EditorAutoBank ? HitObjectComposer.HIT_BANK_AUTO : s.Bank;
                    if (!hasAdditions)
                    {
                        firstBank = bank;
                        hasAdditions = true;
                    }
                    else if (firstBank != bank)
                    {
                        return null;
                    }
                }
            }

            if (!hasAdditions)
                return null;

            return (firstBank == HitObjectComposer.HIT_BANK_AUTO || HitSampleInfo.ALL_BANKS.Contains(firstBank)) ? firstBank : null;
        }

        public static int GetVolumeValue(ICollection<HitSampleInfo> samples)
        {
            if (samples.Count == 0)
                return 0;

            int max = 0;
            if (samples is IList<HitSampleInfo> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    int vol = list[i].Volume;
                    if (vol > max) max = vol;
                }
                return max;
            }

            foreach (var s in samples)
            {
                if (s.Volume > max) max = s.Volume;
            }
            return max;
        }

        /// <summary>
        /// Gets the samples to be edited by this sample point piece.
        /// This could be the samples of the hit object itself, or of one of the nested hit objects. For example a slider repeat.
        /// </summary>
        /// <returns>The samples to be edited.</returns>
        protected virtual IList<HitSampleInfo> GetSamples() => HitObject.Samples;

        public virtual Popover GetPopover() => new SampleEditPopover(HitObject);

        public partial class SampleEditPopover : OsuPopover
        {
            private const string multiple_values = "(multiple)";

            private readonly HitObject hitObject;

            private FormDropdown<string> bank = null!;
            private FormDropdown<string> additionBank = null!;
            private FillFlowContainer<SampleSetTernaryButton>? sampleSetsFlow;
            private FormDropdown<EditorBeatmapSkin.SampleSet>? sampleSetDropdown;
            private VolumeControl volume = null!;
            private SkinnableSound demoSample = null!;

            private FillFlowContainer togglesCollection = null!;

            private HitObject[] relevantObjects = null!;
            private (HitObject hitObject, IList<HitSampleInfo> samples)[] allRelevantSamples = null!;

            /// <summary>
            /// Gets the sub-set of samples relevant to this sample point piece.
            /// For example, to edit node samples this should return the samples at the index of the node.
            /// </summary>
            /// <param name="hitObjects">The hit objects to get the relevant samples from.</param>
            /// <returns>The relevant list of samples.</returns>
            protected virtual IEnumerable<(HitObject hitObject, IList<HitSampleInfo> samples)> GetRelevantSamples(HitObject[] hitObjects)
            {
                if (hitObjects.Length == 1)
                {
                    yield return (hitObjects[0], hitObjects[0].Samples);

                    yield break;
                }

                foreach (var ho in hitObjects)
                {
                    yield return (ho, ho.Samples);

                    if (ho is IHasRepeats hasRepeats)
                    {
                        foreach (var node in hasRepeats.NodeSamples)
                            yield return (ho, node);
                    }
                }
            }

            [Resolved(canBeNull: true)]
            private EditorBeatmap beatmap { get; set; } = null!;

            public SampleEditPopover(HitObject hitObject)
            {
                this.hitObject = hitObject;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                FillFlowContainer flow;

                Children = new Drawable[]
                {
                    flow = new FillFlowContainer
                    {
                        Width = 220,
                        Direction = FillDirection.Vertical,
                        AutoSizeAxes = Axes.Y,
                        Spacing = new Vector2(0, 10),
                        Children = new[]
                        {
                            togglesCollection = new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(5, 5),
                            },
                            bank = new FormDropdown<string>
                            {
                                Caption = EditorStrings.NormalBank,
                                Items = HitSampleInfo.ALL_BANKS,
                            },
                            additionBank = new FormDropdown<string>
                            {
                                Caption = EditorStrings.AdditionBank,
                                Items = HitSampleInfo.ALL_BANKS.Prepend(HitObjectComposer.HIT_BANK_AUTO),
                            },
                            createSampleSetContent(),
                            volume = new VolumeControl
                            {
                                Caption = EditorStrings.SampleVolume,
                                Current = new BindableInt(100)
                                {
                                    MinValue = DrawableHitObject.MINIMUM_SAMPLE_VOLUME,
                                    MaxValue = 100,
                                }
                            }
                        }
                    },
                    new EditorSkinProvidingContainer(beatmap)
                    {
                        Child = demoSample = new SkinnableSound()
                    }
                };

                volume.TabbableContentContainer = flow;

                // if the piece belongs to a currently selected object, assume that the user wants to change all selected objects.
                // if the piece belongs to an unselected object, operate on that object alone, independently of the selection.
                if (beatmap.SelectedHitObjects.Contains(hitObject))
                {
                    relevantObjects = new HitObject[beatmap.SelectedHitObjects.Count];
                    for (int i = 0; i < beatmap.SelectedHitObjects.Count; i++)
                        relevantObjects[i] = beatmap.SelectedHitObjects[i];
                }
                else
                {
                    relevantObjects = new[] { hitObject };
                }

                allRelevantSamples = GetRelevantSamples(relevantObjects).ToArray();

                // even if there are multiple objects selected, we can still display sample volume or bank if they all have the same value.
                int? commonVolume = getCommonVolume();
                volume.Current.Value = commonVolume ?? 100;
                volume.IsMultipleValues = commonVolume == null;

                updatePrimaryBankState();
                bank.Current.BindValueChanged(val =>
                {
                    if (string.IsNullOrEmpty(val.NewValue) || val.NewValue == multiple_values)
                        return;

                    setBank(val.NewValue);
                    playDemoSample();
                });

                updateAdditionBankState();
                additionBank.Current.BindValueChanged(val =>
                {
                    if (string.IsNullOrEmpty(val.NewValue) || val.NewValue == multiple_values)
                        return;

                    setAdditionBank(val.NewValue);
                    playDemoSample();
                });

                updateSampleSetState();

                volume.Current.BindValueChanged(val =>
                {
                    setVolume(val.NewValue);
                });

                createStateBindables();
                updateTernaryStates();
                togglesCollection.AddRange(createTernaryButtons());
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                ScheduleAfterChildren(() => volume.TakeFocus());
            }

            private Drawable createSampleSetContent()
            {
                if (beatmap.BeatmapSkin == null)
                    return Empty().With(d => d.Alpha = 0);

                var sampleSets = beatmap.BeatmapSkin.GetAvailableSampleSets();

                if (sampleSets.Count == 0)
                    return Empty().With(d => d.Alpha = 0);

                sampleSets.Insert(0, new EditorBeatmapSkin.SampleSet(0, "User skin"));

                if (sampleSets.Count < 20)
                {
                    var ternaryButtons = new SampleSetTernaryButton[sampleSets.Count];
                    for (int i = 0; i < sampleSets.Count; i++)
                        ternaryButtons[i] = new SampleSetTernaryButton(sampleSets[i]) { Description = sampleSets[i].Name };

                    sampleSetsFlow = new FillFlowContainer<SampleSetTernaryButton>
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Spacing = new Vector2(5),
                        Children = ternaryButtons,
                    };

                    foreach (var ternary in sampleSetsFlow)
                    {
                        ternary.Current.BindValueChanged(val =>
                        {
                            if (val.NewValue == TernaryState.True)
                                setSampleSet(ternary.SampleSet);

                            updateSampleSetState();
                            playDemoSample();
                        });
                    }

                    return sampleSetsFlow;
                }

                sampleSetDropdown = new FormDropdown<EditorBeatmapSkin.SampleSet>
                {
                    Caption = EditorStrings.SampleSet,
                    Items = sampleSets,
                };
                sampleSetDropdown.Current.BindValueChanged(val =>
                {
                    if (val.NewValue == null || val.NewValue.SampleSetIndex < 0)
                        return;

                    setSampleSet(val.NewValue);
                    updateSampleSetState();
                    playDemoSample();
                });

                return sampleSetDropdown;
            }

            private string? getCommonBank()
            {
                if (allRelevantSamples.Length == 0)
                    return null;

                string? firstBank = GetBankValue(allRelevantSamples[0].samples);
                for (int i = 1; i < allRelevantSamples.Length; i++)
                {
                    if (GetBankValue(allRelevantSamples[i].samples) != firstBank)
                        return null;
                }

                return firstBank;
            }

            private string? getCommonAdditionBank()
            {
                if (allRelevantSamples.Length == 0)
                    return null;

                string? commonBank = null;
                for (int i = 0; i < allRelevantSamples.Length; i++)
                {
                    string? bankVal = GetAdditionBankValue(allRelevantSamples[i].samples);
                    if (bankVal == null)
                        continue;

                    if (commonBank == null)
                        commonBank = bankVal;
                    else if (commonBank != bankVal)
                        return null;
                }

                return commonBank;
            }

            private int? getCommonVolume()
            {
                if (allRelevantSamples.Length == 0)
                    return null;

                int? firstVolume = GetVolumeValue(allRelevantSamples[0].samples);
                for (int i = 1; i < allRelevantSamples.Length; i++)
                {
                    if (GetVolumeValue(allRelevantSamples[i].samples) != firstVolume)
                        return null;
                }

                return firstVolume;
            }

            private void updatePrimaryBankState()
            {
                string? commonBank = getCommonBank();
                bank.Current.Value = !string.IsNullOrEmpty(commonBank) ? commonBank : multiple_values;
            }

            private void updateAdditionBankState()
            {
                string? commonAdditionBank = getCommonAdditionBank();
                additionBank.Current.Value = !string.IsNullOrEmpty(commonAdditionBank) ? commonAdditionBank : multiple_values;

                bool anyAdditions = false;
                for (int i = 0; i < allRelevantSamples.Length; i++)
                {
                    var samples = allRelevantSamples[i].samples;
                    for (int j = 0; j < samples.Count; j++)
                    {
                        if (samples[j].Name != HitSampleInfo.HIT_NORMAL)
                        {
                            anyAdditions = true;
                            break;
                        }
                    }

                    if (anyAdditions)
                        break;
                }

                if (anyAdditions)
                    additionBank.Show();
                else
                    additionBank.Hide();
            }

            private void updateSampleSetState()
            {
                HashSet<int> activeSets = new HashSet<int>();

                for (int i = 0; i < allRelevantSamples.Length; i++)
                {
                    var samples = allRelevantSamples[i].samples;
                    for (int j = 0; j < samples.Count; j++)
                    {
                        var sample = samples[j];
                        if (sample.Suffix == null)
                            activeSets.Add(sample.UseBeatmapSamples ? 1 : 0);
                        else if (int.TryParse(sample.Suffix, out int suffix))
                            activeSets.Add(suffix);
                    }
                }

                if (sampleSetsFlow != null)
                {
                    var onState = activeSets.Count > 1 ? TernaryState.Indeterminate : TernaryState.True;

                    foreach (var ternary in sampleSetsFlow)
                        ternary.Current.Value = activeSets.Contains(ternary.SampleSet.SampleSetIndex) ? onState : TernaryState.False;
                }

                if (sampleSetDropdown != null)
                {
                    EditorBeatmapSkin.SampleSet? matchingSet = null;
                    if (activeSets.Count == 1)
                    {
                        int targetSet = -1;
                        foreach (int s in activeSets)
                        {
                            targetSet = s;
                            break;
                        }

                        foreach (var item in sampleSetDropdown.Items)
                        {
                            if (item.SampleSetIndex == targetSet)
                            {
                                matchingSet = item;
                                break;
                            }
                        }
                    }

                    sampleSetDropdown.Current.Value = matchingSet ?? new EditorBeatmapSkin.SampleSet(-1, multiple_values);
                }
            }

            private void playDemoSample() => Scheduler.AddOnce(() =>
            {
                if (allRelevantSamples.Length == 0)
                    return;

                var first = allRelevantSamples[0];
                if (first.samples == null || first.samples.Count == 0)
                    return;

                var samples = new ISampleInfo[first.samples.Count];
                for (int i = 0; i < samples.Length; i++)
                    samples[i] = first.samples[i];

                demoSample.Samples = samples;
                demoSample.Play();
            });

            /// <summary>
            /// Applies the given update action on all samples of <see cref="allRelevantSamples"/>
            /// and invokes the necessary update notifiers for the beatmap and hit objects.
            /// </summary>
            /// <param name="updateAction">The action to perform on each element of <see cref="allRelevantSamples"/>.</param>
            private void updateAllRelevantSamples(Action<HitObject, IList<HitSampleInfo>> updateAction)
            {
                beatmap.BeginChange();
                try
                {
                    for (int i = 0; i < allRelevantSamples.Length; i++)
                    {
                        var (relevantHitObject, relevantSamples) = allRelevantSamples[i];
                        updateAction(relevantHitObject, relevantSamples);
                        beatmap.Update(relevantHitObject);
                    }
                }
                finally
                {
                    beatmap.EndChange();
                }
            }

            /// <remarks>
            /// Should be kept in sync with <see cref="HitObjectComposer{T,T}.SetSampleBank"/>.
            /// </remarks>
            private void setBank(string newBank)
            {
                if (string.IsNullOrEmpty(newBank) || newBank == multiple_values)
                    return;

                updateAllRelevantSamples((_, relevantSamples) =>
                {
                    for (int i = 0; i < relevantSamples.Count; i++)
                    {
                        if (relevantSamples[i].Name != HitSampleInfo.HIT_NORMAL && !relevantSamples[i].EditorAutoBank) continue;

                        relevantSamples[i] = relevantSamples[i].With(newBank: newBank);
                    }
                });

                updatePrimaryBankState();
            }

            /// <remarks>
            /// Should be kept in sync with <see cref="HitObjectComposer{T,T}.SetSampleAdditionBank"/>.
            /// </remarks>
            private void setAdditionBank(string newBank)
            {
                if (string.IsNullOrEmpty(newBank) || newBank == multiple_values)
                    return;

                updateAllRelevantSamples((_, relevantSamples) =>
                {
                    string normalBank = HitSampleInfo.BANK_SOFT;
                    for (int i = 0; i < relevantSamples.Count; i++)
                    {
                        if (relevantSamples[i].Name == HitSampleInfo.HIT_NORMAL)
                        {
                            normalBank = relevantSamples[i].Bank ?? HitSampleInfo.BANK_SOFT;
                            break;
                        }
                    }

                    for (int i = 0; i < relevantSamples.Count; i++)
                    {
                        if (relevantSamples[i].Name == HitSampleInfo.HIT_NORMAL)
                            continue;

                        // Addition samples with bank set to auto should inherit the bank of the normal sample
                        if (newBank == HitObjectComposer.HIT_BANK_AUTO)
                        {
                            relevantSamples[i] = relevantSamples[i].With(newBank: normalBank, newEditorAutoBank: true);
                        }
                        else
                            relevantSamples[i] = relevantSamples[i].With(newBank: newBank, newEditorAutoBank: false);
                    }
                });

                updateAdditionBankState();
            }

            private void setSampleSet(EditorBeatmapSkin.SampleSet newSampleSet)
            {
                if (newSampleSet == null || newSampleSet.SampleSetIndex < 0)
                    return;

                updateAllRelevantSamples((_, relevantSamples) =>
                {
                    for (int i = 0; i < relevantSamples.Count; i++)
                    {
                        relevantSamples[i] = relevantSamples[i].With(
                            newSuffix: newSampleSet.SampleSetIndex >= 2 ? newSampleSet.SampleSetIndex.ToString() : null,
                            newUseBeatmapSamples: newSampleSet.SampleSetIndex >= 1);
                    }
                });
            }

            private void setVolume(int newVolume)
            {
                updateAllRelevantSamples((_, relevantSamples) =>
                {
                    for (int i = 0; i < relevantSamples.Count; i++)
                    {
                        relevantSamples[i] = relevantSamples[i].With(newVolume: newVolume);
                    }
                });
                volume.IsMultipleValues = false;
            }

            #region hitsound toggles

            private readonly Dictionary<string, Bindable<TernaryState>> selectionSampleStates = new Dictionary<string, Bindable<TernaryState>>();

            private void createStateBindables()
            {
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
                                removeHitSample(sampleName);
                                break;

                            case TernaryState.True:
                                addHitSample(sampleName);
                                break;
                        }

                        playDemoSample();
                    };

                    selectionSampleStates[sampleName] = bindable;
                }
            }

            private void updateTernaryStates()
            {
                if (allRelevantSamples.Length == 0)
                {
                    foreach (var (_, bindable) in selectionSampleStates)
                        bindable.Value = TernaryState.False;
                    return;
                }

                foreach ((string sampleName, var bindable) in selectionSampleStates)
                {
                    bool any = false;
                    bool all = true;

                    for (int i = 0; i < allRelevantSamples.Length; i++)
                    {
                        var samples = allRelevantSamples[i].samples;
                        bool hasSample = false;
                        for (int j = 0; j < samples.Count; j++)
                        {
                            if (samples[j].Name == sampleName)
                            {
                                hasSample = true;
                                break;
                            }
                        }

                        if (hasSample)
                            any = true;
                        else
                            all = false;
                    }

                    bindable.Value = any ? (all ? TernaryState.True : TernaryState.Indeterminate) : TernaryState.False;
                }
            }

            private IEnumerable<DrawableTernaryButton> createTernaryButtons()
            {
                foreach ((string sampleName, var bindable) in selectionSampleStates)
                {
                    yield return new DrawableTernaryButton<GlobalAction>(null)
                    {
                        Current = bindable,
                        Description = string.Empty,
                        CreateIcon = () => HitObjectComposer.GetIconForSample(sampleName),
                        RelativeSizeAxes = Axes.None,
                        Size = new Vector2(40, 40),
                        Action = HitObjectComposer.GetActionForSample(sampleName),
                        Hotkey = new Hotkey(HitObjectComposer.GetActionForSample(sampleName)),
                    };
                }
            }

            /// <remarks>
            /// Should be kept in sync with <see cref="HitObjectComposer{T,T}.AddHitSample"/>.
            /// </remarks>
            private void addHitSample(string sampleName)
            {
                if (string.IsNullOrEmpty(sampleName))
                    return;

                updateAllRelevantSamples((h, relevantSamples) =>
                {
                    HitSampleInfo? existingAddition = null;
                    HitSampleInfo? existingNormal = null;

                    for (int i = 0; i < relevantSamples.Count; i++)
                    {
                        var s = relevantSamples[i];
                        if (s.Name == sampleName)
                            return; // Make sure there isn't already an existing sample

                        if (existingAddition == null && s.Name != HitSampleInfo.HIT_NORMAL)
                            existingAddition = s;

                        if (existingNormal == null && s.Name == HitSampleInfo.HIT_NORMAL)
                            existingNormal = s;
                    }

                    // First try inheriting the sample info from existing addition samples, then normal sample with auto-bank, then fallback
                    if (existingAddition != null)
                    {
                        relevantSamples.Add(existingAddition.With(sampleName));
                    }
                    else if (existingNormal != null)
                    {
                        relevantSamples.Add(existingNormal.With(newName: sampleName, newEditorAutoBank: true));
                    }
                    else
                    {
                        relevantSamples.Add(h.CreateHitSampleInfo(sampleName));
                    }
                });

                updateAdditionBankState();
            }

            private void removeHitSample(string sampleName)
            {
                if (string.IsNullOrEmpty(sampleName))
                    return;

                updateAllRelevantSamples((_, relevantSamples) =>
                {
                    for (int i = 0; i < relevantSamples.Count; i++)
                    {
                        if (relevantSamples[i].Name == sampleName)
                            relevantSamples.RemoveAt(i--);
                    }
                });

                updateAdditionBankState();
            }

            public override bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
            {
                if (e.Repeat)
                    return base.OnPressed(e);

                switch (e.Action)
                {
                    case GlobalAction.EditorToggleNormalNormalBank:
                        setBank(HitSampleInfo.BANK_NORMAL);
                        break;

                    case GlobalAction.EditorToggleNormalSoftBank:
                        setBank(HitSampleInfo.BANK_SOFT);
                        break;

                    case GlobalAction.EditorToggleNormalDrumBank:
                        setBank(HitSampleInfo.BANK_DRUM);
                        break;

                    case GlobalAction.EditorToggleAdditionAutoBank:
                        setAdditionBank(HitObjectComposer.HIT_BANK_AUTO);
                        break;

                    case GlobalAction.EditorToggleAdditionNormalBank:
                        setAdditionBank(HitSampleInfo.BANK_NORMAL);
                        break;

                    case GlobalAction.EditorToggleAdditionSoftBank:
                        setAdditionBank(HitSampleInfo.BANK_SOFT);
                        break;

                    case GlobalAction.EditorToggleAdditionDrumBank:
                        setAdditionBank(HitSampleInfo.BANK_DRUM);
                        break;
                }

                return base.OnPressed(e);
            }

            #endregion
        }

        internal partial class VolumeControl : FormSliderBar<int>
        {
            private bool isMultipleValues;

            /// <summary>
            /// This is a hack to allow the text box to show an indication that multiple slider velocity values are active
            /// when the selection contains multiple objects with different velocities.
            /// </summary>
            public bool IsMultipleValues
            {
                get => isMultipleValues;
                set
                {
                    if (isMultipleValues == value)
                        return;

                    isMultipleValues = value;
                    updateLabelFormat();
                }
            }

            private void updateLabelFormat()
            {
                LabelFormat = isMultipleValues
                    ? static _ => "(multiple)"
                    : v => LocalisableString.Interpolate($"{v / 100.0:P0}");
                TextBox.PlaceholderText = isMultipleValues ? "(multiple)" : string.Empty;
            }

            public VolumeControl()
            {
                // The `IsMultipleValues` / `updateLabelFormat()` hack to jam an indicator of multiple active values does not work for tooltip
                // because the tooltip machinery framework-side is too smart for it (the tooltip text is only regenerated on direct changes to `Current`).
                // Just disable it to hide the skeleton. It's of little use anyhow.
                TooltipFormat = _ => default;
                TransferValueOnCommit = true;
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                updateLabelFormat();
                TextBox.Focused.BindValueChanged(focused =>
                {
                    if (focused.NewValue && IsMultipleValues)
                        TextBox.Text = string.Empty;
                });
            }

            internal override FormNumberBox.InnerNumberBox CreateTextBox() => new VolumeTextBox();

            private partial class VolumeTextBox : FormNumberBox.InnerNumberBox
            {
                public VolumeTextBox()
                    : base(true)
                {
                }

                public override bool OnPressed(KeyBindingPressEvent<PlatformAction> e)
                {
                    if (e.Action == PlatformAction.SelectBackwardWord || e.Action == PlatformAction.SelectForwardWord)
                        return false;

                    return base.OnPressed(e);
                }

                protected override bool OnKeyDown(KeyDownEvent e)
                {
                    // mappers wish to be able to use sample sound / bank toggles while this text box is focused
                    // to facilitate this, only use standard text box handling for relevant inputs
                    // and let all other inputs fall through unhandled so that overarching composer elements
                    // can handle the hitsounding toggles
                    switch (e.Key)
                    {
                        // inputting volume number
                        case >= Key.Keypad0 and <= Key.Keypad9:
                        case >= Key.Number0 and <= Key.Number9:
                        // committing the number
                        case Key.Enter:
                        case Key.KeypadEnter:
                        // releasing focus
                        case Key.Escape:
                            return base.OnKeyDown(e);

                        default:
                            return false;
                    }
                }

                protected override void NotifyInputError()
                {
                    // base call intentionally suppressed.
                    // as most keypresses are allowed to fall through this text box to allow other interactions via composer elements,
                    // it feels wrong to have those fall-through inputs additionally flash this text box red as if something bad happened.
                }
            }
        }
    }
}
