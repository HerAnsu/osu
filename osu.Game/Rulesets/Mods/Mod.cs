// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using osu.Framework.Bindables;
using osu.Framework.Extensions.TypeExtensions;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Extensions;
using osu.Game.Scoring;
using osu.Game.Utils;

namespace osu.Game.Rulesets.Mods
{
    /// <summary>
    /// The base class for gameplay modifiers.
    /// </summary>
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    public abstract class Mod : IMod, IEquatable<Mod>, IDeepCloneable<Mod>, IConfiguredMod
    {
        [JsonIgnore]
        public abstract string Name { get; }

        public abstract string Acronym { get; }

        [JsonIgnore]
        public virtual string ExtendedIconInformation => string.Empty;

        [JsonIgnore]
        public virtual IconUsage? Icon => null;

        [JsonIgnore]
        public virtual ModType Type => ModType.Fun;

        [JsonIgnore]
        public abstract LocalisableString Description { get; }

        /// <summary>
        /// The description of editable settings of a mod.
        /// </summary>
        /// <remarks>
        /// Parentheses are added to the tooltip, surrounding the value of this property. If this property is <c>string.Empty</c>,
        /// the tooltip will not have parentheses.
        /// </remarks>
        public virtual IEnumerable<(LocalisableString setting, LocalisableString value)> SettingDescription
        {
            get
            {
                foreach ((SettingSourceAttribute attr, PropertyInfo property) in this.GetOrderedSettingsSourceProperties())
                {
                    var bindable = (IBindable)property.GetValue(this)!;

                    if (bindable.IsDefault)
                        continue;

                    yield return (attr.Label, GetSettingTooltipText(bindable));
                }
            }
        }

        /// <summary>
        /// Gets the tooltip text for a specific mod setting.
        /// Can be overridden to provide custom formatting for specific settings.
        /// </summary>
        protected virtual LocalisableString GetSettingTooltipText(IBindable bindable)
        {
            switch (bindable)
            {
                case Bindable<bool> b:
                    return b.Value ? "On" : "Off";

                default:
                    return bindable.ToString() ?? string.Empty;
            }
        }

        /// <summary>
        /// The score multiplier of this mod.
        /// </summary>
        [JsonIgnore]
        [Obsolete("This property is no longer used to calculate the score multiplier. Use `Ruleset.CreateScoreMultiplierCalculator()` instead.")]
        public virtual double ScoreMultiplier => 1;

        /// <summary>
        /// Returns true if this mod is implemented (and playable).
        /// </summary>
        [JsonIgnore]
        public virtual bool HasImplementation => this is IApplicableMod;

        [JsonIgnore]
        public virtual bool UserPlayable => true;

        [JsonIgnore]
        public virtual bool ValidForMultiplayer => true;

        public virtual bool ValidForFreestyleAsRequiredMod => false;

        [JsonIgnore]
        public virtual bool ValidForMultiplayerAsFreeMod => true;

        [JsonIgnore]
        public virtual bool AlwaysValidForSubmission => false;

        /// <summary>
        /// Whether this mod requires configuration to apply changes to the game.
        /// </summary>
        [JsonIgnore]
        public virtual bool RequiresConfiguration => false;

        [JsonIgnore]
        public virtual bool Ranked => false;

        /// <summary>
        /// The mods this mod cannot be enabled with.
        /// </summary>
        [JsonIgnore]
        public virtual Type[] IncompatibleMods => Array.Empty<Type>();

        private static readonly ConcurrentDictionary<Type, (string Key, PropertyInfo Property)[]> setting_properties_cache = new ConcurrentDictionary<Type, (string Key, PropertyInfo Property)[]>();

        private IBindable[]? orderedSettingsBacking;
        private IReadOnlyDictionary<string, IBindable>? settingsBacking;

        private (string Key, PropertyInfo Property)[] getSettingProperties()
        {
            var type = GetType();

            if (!setting_properties_cache.TryGetValue(type, out var cached))
            {
                var sourceProperties = this.GetSettingsSourceProperties();
                var list = new List<(string Key, PropertyInfo Property)>();

                foreach (var (_, property) in sourceProperties)
                    list.Add((property.Name.ToSnakeCase(), property));

                if (list.Count == 0)
                {
                    cached = Array.Empty<(string, PropertyInfo)>();
                }
                else
                {
                    list.Sort(static (a, b) => Comparer<string>.Default.Compare(a.Key, b.Key));
                    cached = list.ToArray();
                }

                setting_properties_cache[type] = cached;
            }

            return cached;
        }

        private IBindable[] getOrderedSettings()
        {
            if (orderedSettingsBacking != null)
                return orderedSettingsBacking;

            var properties = getSettingProperties();

            if (properties.Length == 0)
                return orderedSettingsBacking = Array.Empty<IBindable>();

            var bindables = new IBindable[properties.Length];

            for (int i = 0; i < properties.Length; i++)
                bindables[i] = (IBindable)properties[i].Property.GetValue(this)!;

            return orderedSettingsBacking = bindables;
        }

        /// <summary>
        /// All <see cref="IBindable"/> settings within this mod.
        /// </summary>
        /// <remarks>
        /// The settings are returned in ascending key order as per <see cref="SettingsMap"/>.
        /// The ordering is intentionally enforced manually, as ordering of <see cref="Dictionary{TKey,TValue}.Values"/> is unspecified.
        /// </remarks>
        internal IEnumerable<IBindable> SettingsBindables => getOrderedSettings();

        /// <summary>
        /// Provides mapping of names to <see cref="IBindable"/>s of all settings within this mod.
        /// </summary>
        internal IReadOnlyDictionary<string, IBindable> SettingsMap
        {
            get
            {
                if (settingsBacking != null)
                    return settingsBacking;

                var properties = getSettingProperties();

                if (properties.Length == 0)
                    return settingsBacking = ReadOnlyDictionary<string, IBindable>.Empty;

                var bindables = getOrderedSettings();
                var dict = new Dictionary<string, IBindable>(properties.Length);

                for (int i = 0; i < properties.Length; i++)
                    dict[properties[i].Key] = bindables[i];

                return settingsBacking = dict;
            }
        }

        /// <summary>
        /// Whether all settings in this mod are set to their default state.
        /// </summary>
        public virtual bool UsesDefaultConfiguration
        {
            get
            {
                var settings = getOrderedSettings();

                for (int i = 0; i < settings.Length; i++)
                {
                    if (!settings[i].IsDefault)
                        return false;
                }

                return true;
            }
        }

        /// <summary>
        /// Creates a copy of this <see cref="Mod"/> initialised to a default state.
        /// </summary>
        public virtual Mod DeepClone()
        {
            var result = (Mod)Activator.CreateInstance(GetType())!;

            if (getOrderedSettings().Length > 0)
                result.CopyFrom(this);

            return result;
        }

        /// <summary>
        /// Copies mod setting values from <paramref name="source"/> into this instance, overwriting all existing settings.
        /// </summary>
        /// <param name="source">The mod to copy properties from.</param>
        public void CopyFrom(Mod source)
        {
            if (source.GetType() != GetType())
                throw new ArgumentException($"Expected mod of type {GetType()}, got {source.GetType()}.", nameof(source));

            var targetSettings = getOrderedSettings();
            var sourceSettings = source.getOrderedSettings();

            for (int i = 0; i < targetSettings.Length; i++)
                CopyAdjustedSetting(targetSettings[i], sourceSettings[i]);
        }

        /// <summary>
        /// This method copies the values of all settings from <paramref name="source"/> that share the same names with this mod instance.
        /// The most frequent use of this is when switching rulesets, in order to preserve values of common settings during the switch.
        /// </summary>
        /// <remarks>
        /// The values are copied directly, without adjusting for possibly different allowed ranges of values.
        /// If the value of a setting is not valid for this instance due to not falling inside of the allowed range, it will be clamped accordingly.
        /// </remarks>
        /// <param name="source">The mod to extract settings from.</param>
        public void CopyCommonSettingsFrom(Mod source)
        {
            if (source.UsesDefaultConfiguration)
                return;

            foreach (var (name, targetSetting) in SettingsMap)
            {
                if (!source.SettingsMap.TryGetValue(name, out IBindable? sourceSetting))
                    continue;

                if (sourceSetting.IsDefault)
                    continue;

                var targetBindableType = targetSetting.GetType();
                var sourceBindableType = sourceSetting.GetType();

                // if either the target is assignable to the source or the source is assignable to the target,
                // then we presume that the data types contained in both bindables are compatible and we can proceed with the copy.
                // this handles cases like `Bindable<int>` and `BindableInt`.
                if (!targetBindableType.IsAssignableFrom(sourceBindableType) && !sourceBindableType.IsAssignableFrom(targetBindableType))
                    continue;

                // TODO: special case for handling number types

                BindableValueAccessor.SetValue(targetSetting, BindableValueAccessor.GetValue(sourceSetting));
            }
        }

        /// <summary>
        /// When creating copies or clones of a Mod, this method will be called
        /// to copy explicitly adjusted user settings from <paramref name="target"/>.
        /// The base implementation will transfer the value via <see cref="Bindable{T}.Parse"/>
        /// or by binding and unbinding (if <paramref name="source"/> is an <see cref="IBindable"/>)
        /// and should be called unless replaced with custom logic.
        /// </summary>
        /// <param name="target">The target bindable to apply the adjustment to.</param>
        /// <param name="source">The adjustment to apply.</param>
        internal virtual void CopyAdjustedSetting(IBindable target, object source)
        {
            if (source is IBindable sourceBindable)
            {
                // copy including transfer of default values.
                target.BindTo(sourceBindable);
                target.UnbindFrom(sourceBindable);
            }
            else
            {
                if (!(target is IParseable parseable))
                    throw new InvalidOperationException($"Bindable type {target.GetType().ReadableName()} is not {nameof(IParseable)}.");

                parseable.Parse(source, CultureInfo.InvariantCulture);
            }
        }

        public bool Equals(IMod? other) => other is Mod them && Equals(them);

        public bool Equals(Mod? other)
        {
            if (ReferenceEquals(null, other)) return false;
            if (ReferenceEquals(this, other)) return true;

            if (GetType() != other.GetType())
                return false;

            var thisSettings = getOrderedSettings();
            var otherSettings = other.getOrderedSettings();

            if (thisSettings.Length != otherSettings.Length)
                return false;

            for (int i = 0; i < thisSettings.Length; i++)
            {
                if (!areSettingsEqual(thisSettings[i], otherSettings[i]))
                    return false;
            }

            return true;
        }

        public override int GetHashCode()
        {
            var hashCode = new HashCode();

            hashCode.Add(GetType());

            var settings = getOrderedSettings();
            for (int i = 0; i < settings.Length; i++)
                addSettingHashCode(ref hashCode, settings[i]);

            return hashCode.ToHashCode();
        }

        /// <summary>
        /// Reset all custom settings for this mod back to their defaults.
        /// </summary>
        public virtual void ResetSettingsToDefaults() => CopyFrom((Mod)Activator.CreateInstance(GetType())!);

        private static bool areSettingsEqual(IBindable x, IBindable y)
        {
            switch (x)
            {
                case Bindable<double> dx when y is Bindable<double> dy:
                    return dx.Value.Equals(dy.Value);

                case Bindable<int> ix when y is Bindable<int> iy:
                    return ix.Value == iy.Value;

                case Bindable<float> fx when y is Bindable<float> fy:
                    return fx.Value.Equals(fy.Value);

                case Bindable<bool> bx when y is Bindable<bool> by:
                    return bx.Value == by.Value;

                case Bindable<float?> nfx when y is Bindable<float?> nfy:
                    return EqualityComparer<float?>.Default.Equals(nfx.Value, nfy.Value);

                case Bindable<double?> ndx when y is Bindable<double?> ndy:
                    return EqualityComparer<double?>.Default.Equals(ndx.Value, ndy.Value);

                case Bindable<int?> nix when y is Bindable<int?> niy:
                    return EqualityComparer<int?>.Default.Equals(nix.Value, niy.Value);

                default:
                    return EqualityComparer<object>.Default.Equals(x.GetUnderlyingSettingValue(), y.GetUnderlyingSettingValue());
            }
        }

        private static void addSettingHashCode(ref HashCode hashCode, IBindable setting)
        {
            switch (setting)
            {
                case Bindable<double> d:
                    hashCode.Add(d.Value);
                    break;

                case Bindable<int> i:
                    hashCode.Add(i.Value);
                    break;

                case Bindable<float> f:
                    hashCode.Add(f.Value);
                    break;

                case Bindable<bool> b:
                    hashCode.Add(b.Value);
                    break;

                case Bindable<float?> nf:
                    hashCode.Add(nf.Value);
                    break;

                case Bindable<double?> nd:
                    hashCode.Add(nd.Value);
                    break;

                case Bindable<int?> ni:
                    hashCode.Add(ni.Value);
                    break;

                default:
                    hashCode.Add(setting.GetUnderlyingSettingValue());
                    break;
            }
        }

        #region IConfiguredMod

        IReadOnlyDictionary<string, object> IConfiguredMod.Settings => SettingsMap.ToDictionary(kv => kv.Key, kv => kv.Value.GetUnderlyingSettingValue());

        #endregion
    }
}
