// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Utils;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Difficulty.Utils;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Difficulty.Evaluators.Aim;
using osu.Game.Rulesets.Osu.Difficulty.Preprocessing;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;

namespace osu.Game.Rulesets.Osu.Difficulty.Skills
{
    /// <summary>
    /// Represents the skill required to correctly aim at every object in the map with a uniform CircleSize and normalized distances.
    /// </summary>
    public class Aim : VariableLengthStrainSkill
    {
        public readonly bool IncludeSliders;

        private readonly bool hasAutopilot;
        private readonly bool hasMagnetised;
        private readonly float magnetisedStrength;
        private readonly bool hasTouchDevice;
        private readonly bool hasRelax;

        public Aim(Mod[] mods, bool includeSliders)
            : base(mods)
        {
            IncludeSliders = includeSliders;

            for (int i = 0; i < mods.Length; i++)
            {
                switch (mods[i])
                {
                    case OsuModAutopilot:
                        hasAutopilot = true;
                        break;

                    case OsuModMagnetised magnetised:
                        hasMagnetised = true;
                        magnetisedStrength = magnetised.AttractionStrength.Value;
                        break;

                    case OsuModTouchDevice:
                        hasTouchDevice = true;
                        break;

                    case OsuModRelax:
                        hasRelax = true;
                        break;
                }
            }
        }

        private double currentStrain;

        private readonly List<double> sliderStrains = new List<double>();

        public override void EnsureCapacity(int expectedHitObjects)
        {
            base.EnsureCapacity(expectedHitObjects);
            if (expectedHitObjects / 2 > sliderStrains.Capacity)
                sliderStrains.EnsureCapacity(expectedHitObjects / 2);
        }

        private static readonly double strain_decay_log = Math.Log(0.2) / 1000.0;

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private static double strainDecay(double ms) => Math.Exp(ms * strain_decay_log);

        protected override double CalculateInitialStrain(double time, DifficultyHitObject current) =>
            currentStrain * strainDecay(time - current.Previous().StartTime);

        protected override double StrainValueAt(DifficultyHitObject current)
        {
            if (hasAutopilot)
                return 0;

            var osuCurrent = (OsuDifficultyHitObject)current;
            double decay = strainDecay(osuCurrent.AdjustedDeltaTime);

            currentStrain *= decay;
            currentStrain += calculateAdjustedDifficulty(osuCurrent, decay) * (1 - decay);

            if (current.BaseObject is Slider)
                sliderStrains.Add(currentStrain);

            return currentStrain;
        }

        private double calculateAdjustedDifficulty(OsuDifficultyHitObject current, double decay)
        {
            const double skill_multiplier_snap = 70.9;
            const double skill_multiplier_agility = 2.35;
            const double skill_multiplier_flow = 242.0;

            bool sliderIndependent = current.Index > 1
                                     && current.BaseObject is not Slider
                                     && current.Previous() is OsuDifficultyHitObject prevObj
                                     && prevObj.BaseObject is not Slider
                                     && current.LazyJumpDistance == current.JumpDistance
                                     && prevObj.LazyJumpDistance == prevObj.JumpDistance;

            double snapRaw;
            double flowRaw;

            if (sliderIndependent)
            {
                snapRaw = current.CachedSliderIndependentSnapDifficulty;
                if (double.IsNaN(snapRaw))
                    current.CachedSliderIndependentSnapDifficulty = snapRaw = SnapAimEvaluator.EvaluateDifficultyOf(current, IncludeSliders);

                flowRaw = current.CachedSliderIndependentFlowDifficulty;
                if (double.IsNaN(flowRaw))
                    current.CachedSliderIndependentFlowDifficulty = flowRaw = FlowAimEvaluator.EvaluateDifficultyOf(current, IncludeSliders);
            }
            else
            {
                snapRaw = SnapAimEvaluator.EvaluateDifficultyOf(current, IncludeSliders);
                flowRaw = FlowAimEvaluator.EvaluateDifficultyOf(current, IncludeSliders);
            }

            double snapDifficulty = snapRaw * skill_multiplier_snap;
            double agilityRaw = current.CachedAgilityDifficulty;
            if (double.IsNaN(agilityRaw))
                current.CachedAgilityDifficulty = agilityRaw = AgilityEvaluator.EvaluateDifficultyOf(current, decay);
            double agilityDifficulty = agilityRaw * skill_multiplier_agility;
            double flowDifficulty = flowRaw * skill_multiplier_flow;

            double totalDifficulty = calculateTotalValue(snapDifficulty, agilityDifficulty, flowDifficulty);

            if (hasMagnetised)
            {
                totalDifficulty *= 1.0 - magnetisedStrength;
            }

            double od = Math.Max(0, current.OverallDifficulty);
            totalDifficulty *= 0.985 + od * od * (1.0 / 4000.0);

            return totalDifficulty;
        }

        private double calculateTotalValue(double snapDifficulty, double agilityDifficulty, double flowDifficulty)
        {
            const double skill_multiplier_total = 1.12;
            const double combined_snap_norm_exponent = 1.2;

            // We compare flow to combined snap and agility because snap by itself doesn't have enough difficulty to be above flow on streams
            // Agility on the other hand is supposed to measure the rate of cursor velocity changes while snapping
            // So snapping every circle on a stream requires an enormous amount of agility at which point it's easier to flow
            double combinedSnapDifficulty = DiffUtils.Norm(combined_snap_norm_exponent, snapDifficulty, agilityDifficulty);

            double pSnap = calculateSnapFlowProbability(flowDifficulty / combinedSnapDifficulty);
            double pFlow = 1 - pSnap;

            if (hasTouchDevice)
            {
                // we don't adjust agility here since agility represents TD difficulty in a decent enough way
                snapDifficulty = DiffUtils.Pow(snapDifficulty, 0.89);
                combinedSnapDifficulty = DiffUtils.Norm(combined_snap_norm_exponent, snapDifficulty, agilityDifficulty);
            }

            if (hasRelax)
            {
                combinedSnapDifficulty *= 0.75;
                flowDifficulty *= 0.6;
            }

            double totalDifficulty = combinedSnapDifficulty * pSnap + flowDifficulty * pFlow;

            double totalStrain = totalDifficulty * skill_multiplier_total;

            return totalStrain;
        }

        // A function that turns the ratio of snap : flow into the probability of snapping/flowing
        // It has the constraints:
        // P(snap) + P(flow) = 1 (the object is always either snapped or flowed)
        // P(snap) = f(snap/flow), P(flow) = f(flow/snap) (ie snap and flow are symmetric and reversible)
        // Therefore: f(x) + f(1/x) = 1
        // 0 <= f(x) <= 1 (cannot have negative or greater than 100% probability of snapping or flowing)
        // This logistic function is a solution, which fits nicely with the general idea of interpolation and provides a tuneable constant
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private static double calculateSnapFlowProbability(double ratio)
        {
            const double k = 7.27;

            if (ratio == 0)
                return 0;

            if (double.IsNaN(ratio))
                return 1;

            return DiffUtils.Logistic(-k * Math.Log(ratio));
        }

        public double GetDifficultSliders()
        {
            if (sliderStrains.Count == 0)
                return 0;

            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sliderStrains);
            double maxSliderStrain = 0;
            for (int i = 0; i < span.Length; i++)
            {
                if (span[i] > maxSliderStrain)
                    maxSliderStrain = span[i];
            }

            if (maxSliderStrain == 0)
                return 0;

            double invMaxSliderStrain = 1.0 / maxSliderStrain;
            double sum = 0;
            for (int i = 0; i < span.Length; i++)
                sum += DiffUtils.Logistic(span[i] * invMaxSliderStrain, 0.5, 12.0);

            return sum;
        }

        public double CountTopWeightedSliders(double difficultyValue)
        {
            if (sliderStrains.Count == 0)
                return 0;

            double consistentTopStrain = difficultyValue * (1 - DecayWeight); // What would the top strain be if all strain values were identical

            if (consistentTopStrain == 0)
                return 0;

            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sliderStrains);
            double invConsistentTopStrain = 1.0 / consistentTopStrain;
            double sum = 0;
            for (int i = 0; i < span.Length; i++)
                sum += DiffUtils.Logistic(span[i] * invConsistentTopStrain, 0.88, 10, 1.1);

            return sum;
        }

        public override double DifficultyValue()
        {
            double difficulty = 0;
            double time = 0;
            double prevPow = 1;

            List<StrainPeak> strains = getReducedStrainPeaks(out int skipCount);
            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(strains).Slice(skipCount);
            double invMaxSectionLength = 1.0 / MaxSectionLength;
            double logDecayWeight = Math.Log(DecayWeight);

            // Difficulty is a continuous weighted sum of the sorted strains
            for (int i = 0; i < span.Length; i++)
            {
                /* Weighting function can be thought of as:
                        b
                        ∫ DecayWeight^x dx
                        a
                    where a = startTime and b = endTime

                    Technically, the function below has been slightly modified from the equation above.
                    The real function would be
                        double weight = DiffUtils.Pow(DecayWeight, startTime) - DiffUtils.Pow(DecayWeight, endTime);
                        ...
                        return difficulty / Math.Log(1 / DecayWeight);
                    E.g. for a DecayWeight of 0.9, we're multiplying by 10 instead of 9.49122...

                    This change makes it so that a map composed solely of MaxSectionLength chunks will have the exact same value when summed in this class and StrainSkill.
                    Doing this ensures the relationship between strain values and difficulty values remains the same between the two classes.
                */
                StrainPeak strain = span[i];
                double endTime = time + strain.SectionLength * invMaxSectionLength;
                double endPow = Math.Exp(endTime * logDecayWeight);

                double weight = prevPow - endPow;

                difficulty += strain.Value * weight;
                time = endTime;
                prevPow = endPow;
            }

            return difficulty / (1 - DecayWeight);
        }

        /// <summary>
        /// Returns a sorted list of strain peaks (starting at <paramref name="skipCount"/>) with the highest values reduced.
        /// </summary>
        private List<StrainPeak> getReducedStrainPeaks(out int skipCount)
        {
            const int reduced_section_time = 4000;
            const double reduced_strain_baseline = 0.727;

            // Sections with 0 strain are excluded to avoid worst-case time complexity of the following sort (e.g. /b/2351871).
            // These sections will not contribute to the difficulty.
            var sourcePeaks = GetCurrentStrainPeaksList();
            var sourceSpan = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sourcePeaks);
            List<StrainPeak> strains = new List<StrainPeak>(sourceSpan.Length + 200);

            for (int i = 0; i < sourceSpan.Length; i++)
            {
                if (sourceSpan[i].Value > 0)
                    strains.Add(sourceSpan[i]);
            }

            const int chunk_size = 20;
            double time = 0;
            skipCount = 0;

            // We are reducing the highest strains first to account for extreme difficulty spikes
            // Strains are split into 20ms chunks to try to mitigate inconsistencies caused by reducing strains
            while (strains.Count > skipCount && time < reduced_section_time)
            {
                StrainPeak strain = strains[skipCount];

                for (double addedTime = 0; addedTime < strain.SectionLength; addedTime += chunk_size)
                {
                    double scale = Math.Log10(Interpolation.Lerp(1, 10, Math.Clamp((time + addedTime) / reduced_section_time, 0, 1)));

                    // intentionally add at end and sort afterwards, should be cheaper.
                    strains.Add(new StrainPeak(
                        strain.Value * Interpolation.Lerp(reduced_strain_baseline, 1.0, scale),
                        Math.Min(chunk_size, strain.SectionLength - addedTime)
                    ));
                }

                time += strain.SectionLength;
                skipCount++;
            }

            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(strains).Slice(skipCount).Sort();
            return strains;
        }
    }
}
