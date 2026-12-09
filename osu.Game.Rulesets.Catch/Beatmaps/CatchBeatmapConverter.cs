// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using osu.Framework.Extensions.IEnumerableExtensions;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Legacy;
using osu.Game.Rulesets.Catch.Objects;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;

namespace osu.Game.Rulesets.Catch.Beatmaps
{
    public class CatchBeatmapConverter : BeatmapConverter<CatchHitObject>
    {
        public CatchBeatmapConverter(IBeatmap beatmap, Ruleset ruleset)
            : base(beatmap, ruleset)
        {
        }

        public override bool CanConvert()
        {
            var hitObjects = Beatmap.HitObjects;
            for (int i = 0; i < hitObjects.Count; i++)
            {
                if (hitObjects[i] is not IHasXPosition)
                    return false;
            }

            return true;
        }

        protected override void ConvertHitObject(HitObject obj, IBeatmap beatmap, List<CatchHitObject> target, CancellationToken cancellationToken)
        {
            var comboData = obj as IHasCombo;

            switch (obj)
            {
                case IHasPathWithRepeats curveData:
                    var xPositionData = obj as IHasXPosition;
                    var yPositionData = obj as IHasYPosition;
                    var sliderVelocityData = obj as IHasSliderVelocity;
                    var juiceStream = new JuiceStream
                    {
                        StartTime = obj.StartTime,
                        Path = curveData.Path,
                        NodeSamples = curveData.NodeSamples,
                        RepeatCount = curveData.RepeatCount,
                        X = xPositionData?.X ?? 0,
                        NewCombo = comboData?.NewCombo ?? false,
                        ComboOffset = comboData?.ComboOffset ?? 0,
                        LegacyConvertedY = yPositionData?.Y ?? CatchHitObject.DEFAULT_LEGACY_CONVERT_Y,
                        // prior to v8, speed multipliers don't adjust for how many ticks are generated over the same distance.
                        // this results in more (or less) ticks being generated in <v8 maps for the same time duration.
                        TickDistanceMultiplier = beatmap.BeatmapVersion < 8 ? 1f / ((LegacyControlPointInfo)beatmap.ControlPointInfo).DifficultyPointAt(obj.StartTime).SliderVelocity : 1,
                        SliderVelocityMultiplier = sliderVelocityData?.SliderVelocityMultiplier ?? 1
                    };
                    juiceStream.CopySamplesFrom(obj);
                    target.Add(juiceStream);
                    break;

                case IHasDuration endTime:
                    var bananaShower = new BananaShower
                    {
                        StartTime = obj.StartTime,
                        Duration = endTime.Duration,
                        NewCombo = comboData?.NewCombo ?? false,
                        ComboOffset = comboData?.ComboOffset ?? 0,
                    };
                    bananaShower.CopySamplesFrom(obj);
                    target.Add(bananaShower);
                    break;

                default:
                    var xPos = obj as IHasXPosition;
                    var yPos = obj as IHasYPosition;
                    var fruit = new Fruit
                    {
                        StartTime = obj.StartTime,
                        NewCombo = comboData?.NewCombo ?? false,
                        ComboOffset = comboData?.ComboOffset ?? 0,
                        X = xPos?.X ?? 0,
                        LegacyConvertedY = yPos?.Y ?? CatchHitObject.DEFAULT_LEGACY_CONVERT_Y
                    };
                    fruit.CopySamplesFrom(obj);
                    target.Add(fruit);
                    break;
            }
        }

        protected override IEnumerable<CatchHitObject> ConvertHitObject(HitObject obj, IBeatmap beatmap, CancellationToken cancellationToken)
        {
            var list = new List<CatchHitObject>(1);
            ConvertHitObject(obj, beatmap, list, cancellationToken);
            return list;
        }

        protected override Beatmap<CatchHitObject> CreateBeatmap() => new CatchBeatmap();
    }
}
