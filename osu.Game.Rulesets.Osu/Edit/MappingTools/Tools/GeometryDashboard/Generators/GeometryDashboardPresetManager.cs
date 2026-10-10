// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Localisation;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Overlay;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    public class GeometryDashboardPresetManager
    {
        private const string filename = "geometry_dashboard_presets.json";

        private readonly Storage? storage;
        private readonly string? fallbackFilePath;
        private readonly List<CustomPresetData> customPresets = [];

        public string LastActivePresetId { get; set; } = "builtin_default";

        public string? SavedLanguage { get; set; }
        public List<string>? SavedActiveGenerators { get; set; }
        public Dictionary<string, GeneratorCustomSettingsData>? SavedGeneratorSettings { get; set; }
        public GeometryDashboardOverlaySettingsData? SavedOverlaySettings { get; set; }

        private class PresetStorageModel
        {
            [JsonProperty("language", NullValueHandling = NullValueHandling.Ignore)]
            public string? Language { get; set; }

            [JsonProperty("lastActivePresetId", NullValueHandling = NullValueHandling.Ignore)]
            public string? LastActivePresetId { get; set; }

            [JsonProperty("activeGenerators", NullValueHandling = NullValueHandling.Ignore)]
            public List<string>? ActiveGenerators { get; set; }

            [JsonProperty("generatorSettings", NullValueHandling = NullValueHandling.Ignore)]
            public Dictionary<string, GeneratorCustomSettingsData>? GeneratorSettings { get; set; }

            [JsonProperty("overlaySettings", NullValueHandling = NullValueHandling.Ignore)]
            public GeometryDashboardOverlaySettingsData? OverlaySettings { get; set; }

            [JsonProperty("presets", NullValueHandling = NullValueHandling.Ignore)]
            public List<CustomPresetData>? Presets { get; set; }
        }

        public event Action? PresetsChanged;

        public GeometryDashboardPresetManager(Storage? storage = null)
        {
            this.storage = storage?.GetStorageForDirectory("mapping-tools");
            if (this.storage is null)
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                fallbackFilePath = Path.Combine(appData, "osu", "mapping-tools", filename);
            }

            loadPresets();
        }

        private void loadPresets()
        {
            customPresets.Clear();
            try
            {
                string? json = null;

                if (storage is not null && storage.Exists(filename))
                {
                    using var stream = storage.GetStream(filename, FileAccess.Read);
                    using var reader = new StreamReader(stream);
                    json = reader.ReadToEnd();
                }
                else if (fallbackFilePath is not null && File.Exists(fallbackFilePath))
                {
                    json = File.ReadAllText(fallbackFilePath);
                }

                if (!string.IsNullOrWhiteSpace(json))
                {
                    string trimmed = json.Trim();
                    if (trimmed.StartsWith('['))
                    {
                        var loaded = JsonConvert.DeserializeObject<List<CustomPresetData>>(json);
                        if (loaded is not null)
                            customPresets.AddRange(loaded);
                    }
                    else
                    {
                        var model = JsonConvert.DeserializeObject<PresetStorageModel>(json);
                        if (model is not null)
                        {
                            if (model.Presets is not null)
                                customPresets.AddRange(model.Presets);
                            if (!string.IsNullOrWhiteSpace(model.LastActivePresetId))
                                LastActivePresetId = model.LastActivePresetId;
                            if (!string.IsNullOrWhiteSpace(model.Language))
                                SavedLanguage = model.Language;
                            if (model.ActiveGenerators is not null)
                                SavedActiveGenerators = model.ActiveGenerators;
                            if (model.GeneratorSettings is not null)
                                SavedGeneratorSettings = model.GeneratorSettings;
                            if (model.OverlaySettings is not null)
                                SavedOverlaySettings = model.OverlaySettings;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Log($"Failed to load geometry presets: {ex}", LoggingTarget.Runtime, LogLevel.Important);
            }
        }

        public void Save()
        {
            try
            {
                var model = new PresetStorageModel
                {
                    Language = SavedLanguage,
                    LastActivePresetId = LastActivePresetId,
                    ActiveGenerators = SavedActiveGenerators,
                    GeneratorSettings = SavedGeneratorSettings,
                    OverlaySettings = SavedOverlaySettings,
                    Presets = customPresets
                };
                string json = JsonConvert.SerializeObject(model, Formatting.Indented);

                if (storage is not null)
                {
                    using var stream = storage.GetStream(filename, FileAccess.Write, FileMode.Create);
                    using var writer = new StreamWriter(stream);
                    writer.Write(json);
                }
                else if (fallbackFilePath is not null)
                {
                    string? dir = Path.GetDirectoryName(fallbackFilePath);
                    if (!string.IsNullOrEmpty(dir))
                        Directory.CreateDirectory(dir);

                    File.WriteAllText(fallbackFilePath, json);
                }
            }
            catch (Exception ex)
            {
                Logger.Log($"Failed to save geometry presets: {ex}", LoggingTarget.Runtime, LogLevel.Important);
            }
        }

        public IReadOnlyList<GeneratorPresetItem> GetAllPresetItems()
        {
            List<GeneratorPresetItem> items =
            [
                new GeneratorPresetItem
                {
                    Id = "builtin_default",
                    Name = GeometryDashboardStrings.GetPresetName(GeneratorPreset.Default),
                    IsCustom = false,
                    BuiltInType = GeneratorPreset.Default
                },
                new GeneratorPresetItem
                {
                    Id = "builtin_flow",
                    Name = GeometryDashboardStrings.GetPresetName(GeneratorPreset.FlowAndJumps),
                    IsCustom = false,
                    BuiltInType = GeneratorPreset.FlowAndJumps
                },
                new GeneratorPresetItem
                {
                    Id = "builtin_blankets",
                    Name = GeometryDashboardStrings.GetPresetName(GeneratorPreset.BlanketsAndCircles),
                    IsCustom = false,
                    BuiltInType = GeneratorPreset.BlanketsAndCircles
                },
                new GeneratorPresetItem
                {
                    Id = "builtin_polygons",
                    Name = GeometryDashboardStrings.GetPresetName(GeneratorPreset.PolygonsAndSymmetry),
                    IsCustom = false,
                    BuiltInType = GeneratorPreset.PolygonsAndSymmetry
                },
                new GeneratorPresetItem
                {
                    Id = "builtin_transforms",
                    Name = GeometryDashboardStrings.GetPresetName(GeneratorPreset.PatternTransforms),
                    IsCustom = false,
                    BuiltInType = GeneratorPreset.PatternTransforms
                },
                new GeneratorPresetItem
                {
                    Id = "builtin_minimal",
                    Name = GeometryDashboardStrings.GetPresetName(GeneratorPreset.MinimalLines),
                    IsCustom = false,
                    BuiltInType = GeneratorPreset.MinimalLines
                }
            ];

            foreach (var cp in customPresets)
            {
                items.Add(new GeneratorPresetItem
                {
                    Id = cp.Id,
                    Name = cp.Name,
                    IsCustom = true,
                    ActiveGeneratorTypeNames = [.. cp.ActiveGenerators]
                });
            }

            return items;
        }

        private static Dictionary<string, GeneratorCustomSettingsData> getGeneratorSettingsMap(RelevantObjectsGeneratorCollection generators)
        {
            var map = new Dictionary<string, GeneratorCustomSettingsData>();
            foreach (var g in generators)
            {
                var s = g.Settings;
                var data = new GeneratorCustomSettingsData
                {
                    IsSequential = s.IsSequential.Value,
                    IsDeep = s.IsDeep.Value,
                    RelevancyRatio = s.RelevancyRatio.Value,
                    GeneratesInheritable = s.GeneratesInheritable.Value,
                    NeedSelected = s.PredicateNeedSelected.Value,
                    NeedLocked = s.PredicateNeedLocked.Value,
                    NeedGeneratedByThis = s.PredicateNeedGeneratedByThis.Value,
                    NeedGeneratedNotByThis = s.PredicateNeedGeneratedNotByThis.Value
                };

                if (s is ScaleRotateGeneratorSettings sr)
                {
                    data.Angle = sr.Angle.Value;
                    data.Scalar = sr.Scalar.Value;
                }
                else if (s is SinglePointCircleGeneratorSettings spc)
                {
                    data.Radius = spc.Radius.Value;
                }
                else if (s is SliderPathGeneratorSettings spg)
                {
                    data.PointDensity = spg.PointDensity.Value;
                }

                map[g.GetType().Name] = data;
            }
            return map;
        }

        private static List<string> getActiveGeneratorNames(RelevantObjectsGeneratorCollection generators)
        {
            var list = new List<string>(generators.Count);
            for (int i = 0; i < generators.Count; i++)
            {
                var g = generators[i];
                if (g.Settings.IsActive.Value)
                    list.Add(g.GetType().Name);
            }
            return list;
        }

        public GeneratorPresetItem SaveCustomPreset(string name, RelevantObjectsGeneratorCollection generators)
        {
            string trimmed = string.IsNullOrWhiteSpace(name) ? "Мой пресет" : name.Trim();
            var activeNames = getActiveGeneratorNames(generators);
            var settingsMap = getGeneratorSettingsMap(generators);

            var existing = findCustomPresetByName(trimmed);
            if (existing is not null)
            {
                existing.ActiveGenerators = activeNames;
                existing.GeneratorSettings = settingsMap;
                Save();
                PresetsChanged?.Invoke();
                return new GeneratorPresetItem
                {
                    Id = existing.Id,
                    Name = existing.Name,
                    IsCustom = true,
                    ActiveGeneratorTypeNames = activeNames
                };
            }

            var created = new CustomPresetData
            {
                Id = Guid.NewGuid().ToString(),
                Name = trimmed,
                ActiveGenerators = activeNames,
                GeneratorSettings = settingsMap
            };

            customPresets.Add(created);
            Save();
            PresetsChanged?.Invoke();

            return new GeneratorPresetItem
            {
                Id = created.Id,
                Name = created.Name,
                IsCustom = true,
                ActiveGeneratorTypeNames = activeNames
            };
        }

        public void UpdateCustomPreset(string id, RelevantObjectsGeneratorCollection generators)
        {
            var existing = findCustomPresetById(id);
            if (existing is null) return;

            existing.ActiveGenerators = getActiveGeneratorNames(generators);
            existing.GeneratorSettings = getGeneratorSettingsMap(generators);
            Save();
            PresetsChanged?.Invoke();
        }

        public bool DeleteCustomPreset(string id)
        {
            int removed = customPresets.RemoveAll(p => p.Id == id);
            if (removed > 0)
            {
                Save();
                PresetsChanged?.Invoke();
                return true;
            }

            return false;
        }

        public void ApplyPreset(GeneratorPresetItem item, RelevantObjectsGeneratorCollection generators)
        {
            LastActivePresetId = item.Id;

            if (item.IsCustom)
            {
                var activeSet = new HashSet<string>(item.ActiveGeneratorTypeNames);
                var custom = findCustomPresetById(item.Id);

                foreach (var gen in generators)
                {
                    string name = gen.GetType().Name;
                    gen.Settings.IsActive.Value = activeSet.Contains(name);

                    if (custom?.GeneratorSettings != null && custom.GeneratorSettings.TryGetValue(name, out var data))
                    {
                        applySettingsData(gen, data);
                    }
                }
            }
            else if (item.BuiltInType.HasValue)
            {
                GeometryDashboardPresets.ApplyPreset(generators, item.BuiltInType.Value);

                var defaults = GeometryDashboardGenerators.CreateDefaultGenerators();
                foreach (var gen in generators)
                {
                    var def = findGeneratorByType(defaults, gen.GetType());
                    if (def is not null)
                    {
                        bool wasActive = gen.Settings.IsActive.Value;
                        gen.Settings.CopyFrom(def.Settings);
                        gen.Settings.IsActive.Value = wasActive;
                    }
                }
            }

            SavedActiveGenerators = getActiveGeneratorNames(generators);
            SavedGeneratorSettings = getGeneratorSettingsMap(generators);
            Save();
        }

        public void SaveLanguage(Language language)
        {
            SavedLanguage = language == Language.ru ? "ru" : "en";
            Save();
        }

        public void SaveCurrentState(
            RelevantObjectsGeneratorCollection generators,
            string? currentPresetId = null,
            GeometryDashboardOverlaySettingsData? overlaySettings = null,
            Language? language = null)
        {
            if (language.HasValue)
                SavedLanguage = language.Value == Language.ru ? "ru" : "en";

            if (!string.IsNullOrEmpty(currentPresetId))
                LastActivePresetId = currentPresetId;

            SavedActiveGenerators = getActiveGeneratorNames(generators);
            SavedGeneratorSettings = getGeneratorSettingsMap(generators);

            if (overlaySettings is not null)
                SavedOverlaySettings = overlaySettings;

            Save();
        }

        public void RestoreState(RelevantObjectsGeneratorCollection generators, GeometryDashboardOverlay? overlay = null)
        {
            // 1. Restore Language
            if (!string.IsNullOrEmpty(SavedLanguage))
            {
                GeometryDashboardStrings.ActiveLanguage.Value =
                    SavedLanguage.Equals("ru", StringComparison.OrdinalIgnoreCase) ? Language.ru : Language.en;
            }

            // 2. Restore Overlay Settings if available
            if (overlay is not null && SavedOverlaySettings is not null)
                restoreOverlaySettings(overlay, SavedOverlaySettings);

            if (overlay is not null && !string.IsNullOrEmpty(LastActivePresetId))
                overlay.CurrentPresetId.Value = LastActivePresetId;

            // 3. Restore Generators
            if (SavedGeneratorSettings is { Count: > 0 })
            {
                var activeSet = SavedActiveGenerators is not null ? new HashSet<string>(SavedActiveGenerators) : null;

                foreach (var gen in generators)
                {
                    string name = gen.GetType().Name;

                    if (activeSet is not null)
                        gen.Settings.IsActive.Value = activeSet.Contains(name);

                    if (SavedGeneratorSettings.TryGetValue(name, out var data))
                    {
                        applySettingsData(gen, data);
                    }
                }
            }
            else if (!string.IsNullOrEmpty(LastActivePresetId) && LastActivePresetId != "builtin_default")
            {
                var item = findPresetItemById(GetAllPresetItems(), LastActivePresetId);
                if (item is not null)
                    ApplyPreset(item, generators);
            }
        }

        private static void restoreOverlaySettings(GeometryDashboardOverlay overlay, GeometryDashboardOverlaySettingsData s)
        {
            if (s.IsEnabled.HasValue) overlay.IsEnabled.Value = s.IsEnabled.Value;
            if (s.SnappingActive.HasValue) overlay.SnappingActive.Value = s.SnappingActive.Value;
            if (s.InceptionLevel.HasValue) overlay.InceptionLevel.Value = s.InceptionLevel.Value;
            if (s.SelectionMode.HasValue) overlay.SelectionMode.Value = s.SelectionMode.Value;
            if (s.RecentNotesCount.HasValue) overlay.RecentNotesCount.Value = s.RecentNotesCount.Value;
            if (s.GeometryLifespanMs.HasValue) overlay.GeometryLifespanMs.Value = s.GeometryLifespanMs.Value;
            if (s.AcceptableDifference.HasValue && double.IsFinite(s.AcceptableDifference.Value))
                overlay.AcceptableDifference.Value = s.AcceptableDifference.Value;
            if (s.SnapDistance.HasValue && double.IsFinite(s.SnapDistance.Value))
                overlay.SnapProvider.SnapDistance.Value = s.SnapDistance.Value;
            if (s.PointSizeMultiplier.HasValue) overlay.PointSizeMultiplier.Value = s.PointSizeMultiplier.Value;
            if (s.PointOpacity.HasValue) overlay.PointOpacity.Value = s.PointOpacity.Value;
            if (s.LineThicknessMultiplier.HasValue) overlay.LineThicknessMultiplier.Value = s.LineThicknessMultiplier.Value;
            if (s.LineOpacity.HasValue) overlay.LineOpacity.Value = s.LineOpacity.Value;
            if (s.CircleThicknessMultiplier.HasValue) overlay.CircleThicknessMultiplier.Value = s.CircleThicknessMultiplier.Value;
            if (s.CircleOpacity.HasValue) overlay.CircleOpacity.Value = s.CircleOpacity.Value;
            if (s.ColorByLayer.HasValue) overlay.ColorByLayer.Value = s.ColorByLayer.Value;
            if (s.SmartRetentionEnabled.HasValue) overlay.SmartRetentionEnabled.Value = s.SmartRetentionEnabled.Value;
        }

        private static void applySettingsData(RelevantObjectsGenerator gen, GeneratorCustomSettingsData data)
        {
            gen.Settings.IsSequential.Value = data.IsSequential;
            if (!gen.Settings.IsDeep.Disabled)
                gen.Settings.IsDeep.Value = data.IsDeep;
            if (double.IsFinite(data.RelevancyRatio))
                gen.Settings.RelevancyRatio.Value = data.RelevancyRatio;
            gen.Settings.GeneratesInheritable.Value = data.GeneratesInheritable;
            gen.Settings.PredicateNeedSelected.Value = data.NeedSelected;
            gen.Settings.PredicateNeedLocked.Value = data.NeedLocked;
            gen.Settings.PredicateNeedGeneratedByThis.Value = data.NeedGeneratedByThis;
            gen.Settings.PredicateNeedGeneratedNotByThis.Value = data.NeedGeneratedNotByThis;

            if (gen.Settings is ScaleRotateGeneratorSettings sr)
            {
                if (data.Angle.HasValue && double.IsFinite(data.Angle.Value)) sr.Angle.Value = data.Angle.Value;
                if (data.Scalar.HasValue && double.IsFinite(data.Scalar.Value)) sr.Scalar.Value = data.Scalar.Value;
            }
            else if (gen.Settings is SinglePointCircleGeneratorSettings spc)
            {
                if (data.Radius.HasValue && double.IsFinite(data.Radius.Value)) spc.Radius.Value = data.Radius.Value;
            }
            else if (gen.Settings is SliderPathGeneratorSettings spg)
            {
                if (data.PointDensity.HasValue && double.IsFinite(data.PointDensity.Value)) spg.PointDensity.Value = data.PointDensity.Value;
            }
        }

        private CustomPresetData? findCustomPresetByName(string name)
        {
            for (int i = 0; i < customPresets.Count; i++)
            {
                if (string.Equals(customPresets[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    return customPresets[i];
            }
            return null;
        }

        private CustomPresetData? findCustomPresetById(string id)
        {
            for (int i = 0; i < customPresets.Count; i++)
            {
                if (customPresets[i].Id == id)
                    return customPresets[i];
            }
            return null;
        }

        private static RelevantObjectsGenerator? findGeneratorByType(IReadOnlyList<RelevantObjectsGenerator> list, Type type)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].GetType() == type)
                    return list[i];
            }
            return null;
        }

        private static GeneratorPresetItem? findPresetItemById(IReadOnlyList<GeneratorPresetItem> list, string id)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Id == id)
                    return list[i];
            }
            return null;
        }
    }
}
