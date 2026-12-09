// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using osu.Framework.Extensions.IEnumerableExtensions;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.UI;
using osuTK;

namespace osu.Game.Rulesets.Osu.Beatmaps
{
    public class OsuBeatmapConverter : BeatmapConverter<OsuHitObject>
    {
        public OsuBeatmapConverter(IBeatmap beatmap, Ruleset ruleset)
            : base(beatmap, ruleset)
        {
        }

        public override bool CanConvert()
        {
            var hitObjects = Beatmap.HitObjects;

            if (hitObjects is List<HitObject> list)
            {
                var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list);

                for (int i = 0; i < span.Length; i++)
                {
                    if (span[i] is not IHasPosition)
                        return false;
                }

                return true;
            }

            for (int i = 0; i < hitObjects.Count; i++)
            {
                if (hitObjects[i] is not IHasPosition)
                    return false;
            }

            return true;
        }

        protected override void ConvertHitObject(HitObject original, IBeatmap beatmap, List<OsuHitObject> target, CancellationToken cancellationToken)
        {
            if (original is IHasPathWithRepeats curveData)
            {
                var positionData = original as IHasPosition;
                var comboData = original as IHasCombo;
                Vector2 pos = positionData?.Position ?? Vector2.Zero;
                bool newCombo = comboData?.NewCombo ?? false;
                int comboOffset = comboData?.ComboOffset ?? 0;

                var sliderVelocityData = original as IHasSliderVelocity;
                var generateTicksData = original as IHasGenerateTicks;
                var slider = new Slider
                {
                    StartTime = original.StartTime,
                    Path = curveData.Path,
                    RepeatCount = curveData.RepeatCount,
                    NodeSamples = curveData.NodeSamples,
                    Position = pos,
                    NewCombo = newCombo,
                    ComboOffset = comboOffset,
                };
                slider.CopySamplesFrom(original);
                // prior to v8, speed multipliers don't adjust for how many ticks are generated over the same distance.
                // this results in more (or less) ticks being generated in <v8 maps for the same time duration.
                if (beatmap.BeatmapVersion < 8)
                    slider.TickDistanceMultiplier = 1f / ((LegacyControlPointInfo)beatmap.ControlPointInfo).DifficultyPointAt(original.StartTime).SliderVelocity;
                if (generateTicksData != null && !generateTicksData.GenerateTicks)
                    slider.GenerateTicks = false;
                if (sliderVelocityData != null && sliderVelocityData.SliderVelocityMultiplier != 1)
                    slider.SliderVelocityMultiplier = sliderVelocityData.SliderVelocityMultiplier;
                target.Add(slider);
            }
            else if (original is IHasDuration endTimeData)
            {
                var positionData = original as IHasPosition;
                var comboData = original as IHasCombo;
                var spinner = new Spinner
                {
                    StartTime = original.StartTime,
                    EndTime = endTimeData.EndTime,
                    Position = positionData != null ? positionData.Position : OsuPlayfield.BASE_SIZE / 2,
                    NewCombo = comboData?.NewCombo ?? false,
                    ComboOffset = comboData?.ComboOffset ?? 0,
                };
                spinner.CopySamplesFrom(original);
                target.Add(spinner);
            }
            else
            {
                var positionData = original as IHasPosition;
                var comboData = original as IHasCombo;
                var hitCircle = new HitCircle
                {
                    StartTime = original.StartTime,
                    Position = positionData?.Position ?? Vector2.Zero,
                    NewCombo = comboData?.NewCombo ?? false,
                    ComboOffset = comboData?.ComboOffset ?? 0,
                };
                hitCircle.CopySamplesFrom(original);
                target.Add(hitCircle);
            }
        }

        protected override IEnumerable<OsuHitObject> ConvertHitObject(HitObject original, IBeatmap beatmap, CancellationToken cancellationToken)
        {
            var list = new List<OsuHitObject>(1);
            ConvertHitObject(original, beatmap, list, cancellationToken);
            return list;
        }

        protected override Beatmap<OsuHitObject> CreateBeatmap() => new OsuBeatmap();
    }
}
