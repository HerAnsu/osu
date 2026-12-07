// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Scoring;
using osu.Game.Rulesets.Scoring;
using osuTK;

namespace osu.Game.Rulesets.Osu.Objects
{
    public abstract class OsuHitObject : HitObject, IHasComboInformation, IHasPosition, IHasTimePreempt
    {
        /// <summary>
        /// The radius of hit objects (ie. the radius of a <see cref="HitCircle"/>).
        /// </summary>
        public const float OBJECT_RADIUS = 64;

        /// <summary>
        /// The width and height any element participating in display of a hitcircle (or similarly sized object) should be.
        /// </summary>
        public static readonly Vector2 OBJECT_DIMENSIONS = new Vector2(OBJECT_RADIUS * 2);

        /// <summary>
        /// Scoring distance with a speed-adjusted beat length of 1 second (ie. the speed slider balls move through their track).
        /// </summary>
        internal const float BASE_SCORING_DISTANCE = 100;

        /// <summary>
        /// Minimum preempt time at AR=10.
        /// </summary>
        public const double PREEMPT_MIN = 450;

        /// <summary>
        /// Median preempt time at AR=5.
        /// </summary>
        public const double PREEMPT_MID = 1200;

        /// <summary>
        /// Maximum preempt time at AR=0.
        /// </summary>
        public const double PREEMPT_MAX = 1800;

        public static readonly DifficultyRange PREEMPT_RANGE = new DifficultyRange(PREEMPT_MAX, PREEMPT_MID, PREEMPT_MIN);

        public double TimePreempt { get; set; } = 600;
        public double TimeFadeIn = 400;

        private HitObjectProperty<Vector2> position;

        public Bindable<Vector2> PositionBindable => position.Bindable;

        public virtual Vector2 Position
        {
            get => position.Value;
            set => position.Value = value;
        }

        public float X
        {
            get => Position.X;
            set => Position = new Vector2(value, Position.Y);
        }

        public float Y
        {
            get => Position.Y;
            set => Position = new Vector2(Position.X, value);
        }

        public Vector2 StackedPosition => Position + StackOffset;

        public virtual Vector2 EndPosition => Position;

        public Vector2 StackedEndPosition => EndPosition + StackOffset;

        private HitObjectProperty<int> stackHeight;

        private bool stackHeightBindableSubscribed;

        public Bindable<int> StackHeightBindable
        {
            get
            {
                var bindable = stackHeight.Bindable;

                if (!stackHeightBindableSubscribed)
                {
                    stackHeightBindableSubscribed = true;
                    bindable.ValueChanged += onStackHeightBindableChanged;
                }

                return bindable;
            }
        }

        private void onStackHeightBindableChanged(ValueChangedEvent<int> height) => updateNestedStackHeight(height.NewValue);

        public int StackHeight
        {
            get => stackHeight.Value;
            set
            {
                stackHeight.Value = value;
                updateNestedStackHeight(value);
            }
        }

        private void updateNestedStackHeight(int value)
        {
            var nested = NestedHitObjects;
            int count = nested.Count;
            if (count == 0) return;

            for (int i = 0; i < count; i++)
            {
                if (nested[i] is OsuHitObject osuHitObject)
                    osuHitObject.StackHeight = value;
            }
        }

        public virtual Vector2 StackOffset => new Vector2(StackHeight * Scale * -6.4f);

        public double Radius => OBJECT_RADIUS * Scale;

        private HitObjectProperty<float> scale = new HitObjectProperty<float>(1);

        public Bindable<float> ScaleBindable => scale.Bindable;

        public float Scale
        {
            get => scale.Value;
            set => scale.Value = value;
        }

        public virtual bool NewCombo { get; set; }

        private HitObjectProperty<int> comboOffset;

        public Bindable<int> ComboOffsetBindable => comboOffset.Bindable;

        public int ComboOffset
        {
            get => comboOffset.Value;
            set => comboOffset.Value = value;
        }

        protected override bool PropagateComboToNestedDirectly => true;

        private HitObjectProperty<int> indexInCurrentCombo;
        private bool indexInCurrentComboBindableSubscribed;

        public Bindable<int> IndexInCurrentComboBindable
        {
            get
            {
                var bindable = indexInCurrentCombo.Bindable;

                if (!indexInCurrentComboBindableSubscribed)
                {
                    indexInCurrentComboBindableSubscribed = true;
                    bindable.ValueChanged += onIndexInCurrentComboChanged;
                }

                return bindable;
            }
        }

        private void onIndexInCurrentComboChanged(ValueChangedEvent<int> e) => propagateIndexInCurrentCombo(e.NewValue);

        public virtual int IndexInCurrentCombo
        {
            get => indexInCurrentCombo.Value;
            set
            {
                indexInCurrentCombo.Value = value;
                if (!indexInCurrentComboBindableSubscribed)
                    propagateIndexInCurrentCombo(value);
            }
        }

        private void propagateIndexInCurrentCombo(int value)
        {
            var nested = NestedHitObjects;
            int count = nested.Count;
            if (count == 0) return;

            for (int i = 0; i < count; i++)
            {
                if (nested[i] is IHasComboInformation hasCombo)
                    hasCombo.IndexInCurrentCombo = value;
            }
        }

        private HitObjectProperty<int> comboIndex;
        private bool comboIndexBindableSubscribed;

        public Bindable<int> ComboIndexBindable
        {
            get
            {
                var bindable = comboIndex.Bindable;

                if (!comboIndexBindableSubscribed)
                {
                    comboIndexBindableSubscribed = true;
                    bindable.ValueChanged += onComboIndexChanged;
                }

                return bindable;
            }
        }

        private void onComboIndexChanged(ValueChangedEvent<int> e) => propagateComboIndex(e.NewValue);

        public virtual int ComboIndex
        {
            get => comboIndex.Value;
            set
            {
                comboIndex.Value = value;
                if (!comboIndexBindableSubscribed)
                    propagateComboIndex(value);
            }
        }

        private void propagateComboIndex(int value)
        {
            var nested = NestedHitObjects;
            int count = nested.Count;
            if (count == 0) return;

            for (int i = 0; i < count; i++)
            {
                if (nested[i] is IHasComboInformation hasCombo)
                    hasCombo.ComboIndex = value;
            }
        }

        private HitObjectProperty<int> comboIndexWithOffsets;
        private bool comboIndexWithOffsetsBindableSubscribed;

        public Bindable<int> ComboIndexWithOffsetsBindable
        {
            get
            {
                var bindable = comboIndexWithOffsets.Bindable;

                if (!comboIndexWithOffsetsBindableSubscribed)
                {
                    comboIndexWithOffsetsBindableSubscribed = true;
                    bindable.ValueChanged += onComboIndexWithOffsetsChanged;
                }

                return bindable;
            }
        }

        private void onComboIndexWithOffsetsChanged(ValueChangedEvent<int> e) => propagateComboIndexWithOffsets(e.NewValue);

        public int ComboIndexWithOffsets
        {
            get => comboIndexWithOffsets.Value;
            set
            {
                comboIndexWithOffsets.Value = value;
                if (!comboIndexWithOffsetsBindableSubscribed)
                    propagateComboIndexWithOffsets(value);
            }
        }

        private void propagateComboIndexWithOffsets(int value)
        {
            var nested = NestedHitObjects;
            int count = nested.Count;
            if (count == 0) return;

            for (int i = 0; i < count; i++)
            {
                if (nested[i] is IHasComboInformation hasCombo)
                    hasCombo.ComboIndexWithOffsets = value;
            }
        }

        private HitObjectProperty<bool> lastInCombo;

        public Bindable<bool> LastInComboBindable => lastInCombo.Bindable;

        public bool LastInCombo
        {
            get => lastInCombo.Value;
            set => lastInCombo.Value = value;
        }

        [ThreadStatic]
        private static (float ar, float cs, double preempt, double fadeIn, float scale) last_preempt_cache;

        protected override void ApplyDefaultsToSelf(ControlPointInfo controlPointInfo, IBeatmapDifficultyInfo difficulty)
        {
            base.ApplyDefaultsToSelf(controlPointInfo, difficulty);

            float ar = difficulty.ApproachRate;
            float cs = difficulty.CircleSize;

            if (last_preempt_cache.ar == ar && last_preempt_cache.cs == cs && last_preempt_cache.preempt != 0)
            {
                TimePreempt = last_preempt_cache.preempt;
                TimeFadeIn = last_preempt_cache.fadeIn;
                Scale = last_preempt_cache.scale;
            }
            else
            {
                double preempt = IBeatmapDifficultyInfo.DifficultyRangeInt(ar, PREEMPT_RANGE);
                double fadeIn = 400 * Math.Min(1, preempt / PREEMPT_MIN);
                float scale = LegacyRulesetExtensions.CalculateScaleFromCircleSize(cs, true);

                last_preempt_cache = (ar, cs, preempt, fadeIn, scale);

                TimePreempt = preempt;
                TimeFadeIn = fadeIn;
                Scale = scale;
            }
        }

        public void UpdateComboInformation(IHasComboInformation? lastObj)
        {
            // Note that this implementation is shared with the osu!catch ruleset's implementation.
            // If a change is made here, CatchHitObject.cs should also be updated.
            int index = lastObj?.ComboIndex ?? 0;
            int indexWithOffsets = lastObj?.ComboIndexWithOffsets ?? 0;
            int inCurrentCombo = (lastObj?.IndexInCurrentCombo + 1) ?? 0;

            // - For the purpose of combo colours, spinners never start a new combo even if they are flagged as doing so.
            // - At decode time, the first hitobject in the beatmap and the first hitobject after a spinner are both enforced to be a new combo,
            //   but this isn't directly enforced by the editor so the extra checks against the last hitobject are duplicated here.
            if (this is not Spinner && (NewCombo || lastObj == null || lastObj is Spinner))
            {
                inCurrentCombo = 0;
                index++;
                indexWithOffsets += ComboOffset + 1;

                lastObj?.LastInCombo = true;
            }

            ComboIndex = index;
            ComboIndexWithOffsets = indexWithOffsets;
            IndexInCurrentCombo = inCurrentCombo;
        }

        private static readonly string[] combo_string_cache = createComboStringCache();

        private static string[] createComboStringCache()
        {
            var cache = new string[256];
            for (int i = 0; i < cache.Length; i++)
                cache[i] = (i + 1).ToString();
            return cache;
        }

        public static string GetComboIndexString(int index) => (uint)index < (uint)combo_string_cache.Length ? combo_string_cache[index] : (index + 1).ToString();

        protected override HitWindows CreateHitWindows() => new OsuHitWindows();

        protected override bool TryComputeDefaultHitWindow(HitResult result, double difficulty, out double window)
        {
            window = OsuHitWindows.WindowForDifficulty(result, difficulty);
            return true;
        }
    }
}
