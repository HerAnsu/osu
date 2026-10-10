// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    [Serializable]
    public class CustomPresetData
    {
        [JsonProperty("id")]
        public string Id { get; set; } = Guid.NewGuid().ToString();

        [JsonProperty("name")]
        public string Name { get; set; } = string.Empty;

        [JsonProperty("activeGenerators")]
        public List<string> ActiveGenerators { get; set; } = [];

        [JsonProperty("generatorSettings", NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<string, GeneratorCustomSettingsData> GeneratorSettings { get; set; } = [];
    }

    [Serializable]
    public class GeneratorCustomSettingsData
    {
        [JsonProperty("sequential")]
        public bool IsSequential { get; set; }

        [JsonProperty("deep")]
        public bool IsDeep { get; set; }

        [JsonProperty("relevancyRatio")]
        public double RelevancyRatio { get; set; } = 0.8;

        [JsonProperty("generatesInheritable")]
        public bool GeneratesInheritable { get; set; } = true;

        [JsonProperty("needSelected")]
        public bool NeedSelected { get; set; }

        [JsonProperty("needLocked")]
        public bool NeedLocked { get; set; }

        [JsonProperty("needGeneratedByThis")]
        public bool NeedGeneratedByThis { get; set; }

        [JsonProperty("needGeneratedNotByThis")]
        public bool NeedGeneratedNotByThis { get; set; }

        [JsonProperty("angle", NullValueHandling = NullValueHandling.Ignore)]
        public double? Angle { get; set; }

        [JsonProperty("scalar", NullValueHandling = NullValueHandling.Ignore)]
        public double? Scalar { get; set; }

        [JsonProperty("radius", NullValueHandling = NullValueHandling.Ignore)]
        public double? Radius { get; set; }

        [JsonProperty("pointDensity", NullValueHandling = NullValueHandling.Ignore)]
        public double? PointDensity { get; set; }
    }
}
