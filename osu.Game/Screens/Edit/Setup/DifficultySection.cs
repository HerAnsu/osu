// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using static System.Math;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Localisation;

namespace osu.Game.Screens.Edit.Setup
{
    public partial class DifficultySection : SetupSection
    {
        private FormSliderBar<float> circleSizeSlider { get; set; } = null!;
        private FormSliderBar<float> healthDrainSlider { get; set; } = null!;
        private FormSliderBar<float> approachRateSlider { get; set; } = null!;
        private FormSliderBar<float> overallDifficultySlider { get; set; } = null!;
        private FormSliderBar<double> baseVelocitySlider { get; set; } = null!;
        private FormSliderBar<double> tickRateSlider { get; set; } = null!;

        public override LocalisableString Title => EditorSetupStrings.DifficultyHeader;

        [BackgroundDependencyLoader]
        private void load()
        {
            float initialCs = float.IsFinite(Beatmap.Difficulty.CircleSize) ? Clamp(Beatmap.Difficulty.CircleSize, 0, 10) : BeatmapDifficulty.DEFAULT_DIFFICULTY;
            float initialHp = float.IsFinite(Beatmap.Difficulty.DrainRate) ? Clamp(Beatmap.Difficulty.DrainRate, 0, 10) : BeatmapDifficulty.DEFAULT_DIFFICULTY;
            float initialAr = float.IsFinite(Beatmap.Difficulty.ApproachRate) ? Clamp(Beatmap.Difficulty.ApproachRate, 0, 10) : BeatmapDifficulty.DEFAULT_DIFFICULTY;
            float initialOd = float.IsFinite(Beatmap.Difficulty.OverallDifficulty) ? Clamp(Beatmap.Difficulty.OverallDifficulty, 0, 10) : BeatmapDifficulty.DEFAULT_DIFFICULTY;
            double initialSm = double.IsFinite(Beatmap.Difficulty.SliderMultiplier) ? Clamp(Beatmap.Difficulty.SliderMultiplier, 0.4, 3.6) : 1.4;
            double initialTr = double.IsFinite(Beatmap.Difficulty.SliderTickRate) ? Clamp(Beatmap.Difficulty.SliderTickRate, 1, 4) : 1;

            Children = new Drawable[]
            {
                circleSizeSlider = new FormSliderBar<float>
                {
                    Caption = BeatmapsetsStrings.ShowStatsCs,
                    HintText = EditorSetupStrings.CircleSizeDescription,
                    Current = new BindableFloat(initialCs)
                    {
                        Default = BeatmapDifficulty.DEFAULT_DIFFICULTY,
                        MinValue = 0,
                        MaxValue = 10,
                        Precision = 0.1f,
                    },
                    TransferValueOnCommit = true,
                    TabbableContentContainer = this,
                },
                healthDrainSlider = new FormSliderBar<float>
                {
                    Caption = BeatmapsetsStrings.ShowStatsDrain,
                    HintText = EditorSetupStrings.DrainRateDescription,
                    Current = new BindableFloat(initialHp)
                    {
                        Default = BeatmapDifficulty.DEFAULT_DIFFICULTY,
                        MinValue = 0,
                        MaxValue = 10,
                        Precision = 0.1f,
                    },
                    TransferValueOnCommit = true,
                    TabbableContentContainer = this,
                },
                approachRateSlider = new FormSliderBar<float>
                {
                    Caption = BeatmapsetsStrings.ShowStatsAr,
                    HintText = EditorSetupStrings.ApproachRateDescription,
                    Current = new BindableFloat(initialAr)
                    {
                        Default = BeatmapDifficulty.DEFAULT_DIFFICULTY,
                        MinValue = 0,
                        MaxValue = 10,
                        Precision = 0.1f,
                    },
                    TransferValueOnCommit = true,
                    TabbableContentContainer = this,
                },
                overallDifficultySlider = new FormSliderBar<float>
                {
                    Caption = BeatmapsetsStrings.ShowStatsAccuracy,
                    HintText = EditorSetupStrings.OverallDifficultyDescription,
                    Current = new BindableFloat(initialOd)
                    {
                        Default = BeatmapDifficulty.DEFAULT_DIFFICULTY,
                        MinValue = 0,
                        MaxValue = 10,
                        Precision = 0.1f,
                    },
                    TransferValueOnCommit = true,
                    TabbableContentContainer = this,
                },
                baseVelocitySlider = new FormSliderBar<double>
                {
                    Caption = EditorSetupStrings.BaseVelocity,
                    HintText = EditorSetupStrings.BaseVelocityDescription,
                    Current = new BindableDouble(initialSm)
                    {
                        Default = 1.4,
                        MinValue = 0.4,
                        MaxValue = 3.6,
                        Precision = 0.01f,
                    },
                    TransferValueOnCommit = true,
                    TabbableContentContainer = this,
                },
                tickRateSlider = new FormSliderBar<double>
                {
                    Caption = EditorSetupStrings.TickRate,
                    HintText = EditorSetupStrings.TickRateDescription,
                    KeyboardStep = 1,
                    Current = new BindableDouble(initialTr)
                    {
                        Default = 1,
                        MinValue = 1,
                        MaxValue = 4,
                        Precision = 1,
                    },
                    TransferValueOnCommit = true,
                    TabbableContentContainer = this,
                },
            };

            foreach (var item in Children.OfType<FormSliderBar<float>>())
                item.Current.ValueChanged += _ => updateValues();

            foreach (var item in Children.OfType<FormSliderBar<double>>())
                item.Current.ValueChanged += _ => updateValues();
        }

        private void updateValues()
        {
            // for now, update these on commit rather than making BeatmapMetadata bindables.
            // after switching database engines we can reconsider if switching to bindables is a good direction.
            Beatmap.Difficulty.CircleSize = float.IsFinite(circleSizeSlider.Current.Value) ? circleSizeSlider.Current.Value : BeatmapDifficulty.DEFAULT_DIFFICULTY;
            Beatmap.Difficulty.DrainRate = float.IsFinite(healthDrainSlider.Current.Value) ? healthDrainSlider.Current.Value : BeatmapDifficulty.DEFAULT_DIFFICULTY;
            Beatmap.Difficulty.ApproachRate = float.IsFinite(approachRateSlider.Current.Value) ? approachRateSlider.Current.Value : BeatmapDifficulty.DEFAULT_DIFFICULTY;
            Beatmap.Difficulty.OverallDifficulty = float.IsFinite(overallDifficultySlider.Current.Value) ? overallDifficultySlider.Current.Value : BeatmapDifficulty.DEFAULT_DIFFICULTY;
            Beatmap.Difficulty.SliderMultiplier = double.IsFinite(baseVelocitySlider.Current.Value) ? baseVelocitySlider.Current.Value : 1.4;
            Beatmap.Difficulty.SliderTickRate = double.IsFinite(tickRateSlider.Current.Value) ? tickRateSlider.Current.Value : 1;

            Beatmap.UpdateAllHitObjects();
            Beatmap.SaveState();
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            circleSizeSlider?.Current.UnbindAll();
            healthDrainSlider?.Current.UnbindAll();
            approachRateSlider?.Current.UnbindAll();
            overallDifficultySlider?.Current.UnbindAll();
            baseVelocitySlider?.Current.UnbindAll();
            tickRateSlider?.Current.UnbindAll();
        }
    }
}
