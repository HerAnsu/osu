// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using Newtonsoft.Json;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Overlay;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    [Serializable]
    public class GeometryDashboardOverlaySettingsData
    {
        [JsonProperty("isEnabled", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsEnabled { get; set; }

        [JsonProperty("snappingActive", NullValueHandling = NullValueHandling.Ignore)]
        public bool? SnappingActive { get; set; }

        [JsonProperty("inceptionLevel", NullValueHandling = NullValueHandling.Ignore)]
        public int? InceptionLevel { get; set; }

        [JsonProperty("selectionMode", NullValueHandling = NullValueHandling.Ignore)]
        public SelectedHitObjectMode? SelectionMode { get; set; }

        [JsonProperty("recentNotesCount", NullValueHandling = NullValueHandling.Ignore)]
        public int? RecentNotesCount { get; set; }

        [JsonProperty("geometryLifespanMs", NullValueHandling = NullValueHandling.Ignore)]
        public double? GeometryLifespanMs { get; set; }

        [JsonProperty("acceptableDifference", NullValueHandling = NullValueHandling.Ignore)]
        public double? AcceptableDifference { get; set; }

        [JsonProperty("snapDistance", NullValueHandling = NullValueHandling.Ignore)]
        public double? SnapDistance { get; set; }

        [JsonProperty("pointSizeMultiplier", NullValueHandling = NullValueHandling.Ignore)]
        public double? PointSizeMultiplier { get; set; }

        [JsonProperty("pointOpacity", NullValueHandling = NullValueHandling.Ignore)]
        public double? PointOpacity { get; set; }

        [JsonProperty("lineThicknessMultiplier", NullValueHandling = NullValueHandling.Ignore)]
        public double? LineThicknessMultiplier { get; set; }

        [JsonProperty("lineOpacity", NullValueHandling = NullValueHandling.Ignore)]
        public double? LineOpacity { get; set; }

        [JsonProperty("circleThicknessMultiplier", NullValueHandling = NullValueHandling.Ignore)]
        public double? CircleThicknessMultiplier { get; set; }

        [JsonProperty("circleOpacity", NullValueHandling = NullValueHandling.Ignore)]
        public double? CircleOpacity { get; set; }

        [JsonProperty("colorByLayer", NullValueHandling = NullValueHandling.Ignore)]
        public bool? ColorByLayer { get; set; }

        [JsonProperty("smartRetentionEnabled", NullValueHandling = NullValueHandling.Ignore)]
        public bool? SmartRetentionEnabled { get; set; }
    }
}
