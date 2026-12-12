// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using osu.Framework.Allocation;
using osu.Framework.Input.Bindings;
using osu.Game.Database;
using osu.Game.Rulesets;
using Realms;

namespace osu.Game.Input.Bindings
{
    /// <summary>
    /// A KeyBindingInputManager with a database backing for custom overrides.
    /// </summary>
    /// <typeparam name="T">The type of the custom action.</typeparam>
    public partial class DatabasedKeyBindingContainer<T> : KeyBindingContainer<T>
        where T : struct
    {
        private readonly RulesetInfo ruleset;

        private readonly int? variant;

        private SharedKeyBindingCache keyBindingCache;
        private Action onMappingsChangedAction;
        private IReadOnlyDictionary<int, int> defaultActionOrder;

        [Resolved]
        private RealmAccess realm { get; set; }

        public override IEnumerable<IKeyBinding> DefaultKeyBindings => ruleset.CreateInstance().GetDefaultKeyBindings(variant ?? 0);

        /// <summary>
        /// Create a new instance.
        /// </summary>
        /// <param name="ruleset">A reference to identify the current <see cref="Ruleset"/>. Used to lookup mappings. Null for global mappings.</param>
        /// <param name="variant">An optional variant for the specified <see cref="Ruleset"/>. Used when a ruleset has more than one possible keyboard layouts.</param>
        /// <param name="simultaneousMode">Specify how to deal with multiple matches of <see cref="KeyCombination"/>s and <typeparamref name="T"/>s.</param>
        /// <param name="matchingMode">Specify how to deal with exact <see cref="KeyCombination"/> matches.</param>
        public DatabasedKeyBindingContainer(RulesetInfo ruleset = null, int? variant = null, SimultaneousBindingMode simultaneousMode = SimultaneousBindingMode.None, KeyCombinationMatchingMode matchingMode = KeyCombinationMatchingMode.Any)
            : base(simultaneousMode, matchingMode)
        {
            this.ruleset = ruleset;
            this.variant = variant;

            if (ruleset != null && variant == null)
                throw new InvalidOperationException($"{nameof(variant)} can not be null when a non-null {nameof(ruleset)} is provided.");
        }

        protected override void LoadComplete()
        {
            onMappingsChangedAction ??= ReloadMappings;
            ensureCache().Subscribe(onMappingsChangedAction);

            base.LoadComplete();
        }

        private SharedKeyBindingCache ensureCache() =>
            keyBindingCache ??= SharedKeyBindingCache.GetFor(realm);

        protected sealed override void ReloadMappings()
        {
            var bindings = ensureCache().GetBindings(ruleset?.ShortName, variant);
            ReloadMappings(bindings.AsQueryable());
        }

        protected virtual void ReloadMappings(IQueryable<RealmKeyBinding> realmKeyBindings)
        {
            var newBindings = realmKeyBindings is ICollection<RealmKeyBinding> collection
                ? new List<RealmKeyBinding>(collection.Count)
                : new List<RealmKeyBinding>();

            foreach (var binding in realmKeyBindings)
            {
                newBindings.Add(binding.IsManaged
                    ? binding.Detach()
                    : new RealmKeyBinding(binding.ID, binding.ActionInt, binding.KeyCombinationString, binding.RulesetName, binding.Variant));
            }

            // In the case no bindings were found in the database, presume this usage is for a non-databased ruleset.
            // This actually should never be required and can be removed if it is ever deemed to cause a problem.
            // See https://github.com/ppy/osu/issues/8805 for original reasoning, which is no longer valid as we use ShortName
            // for lookups these days.
            if (newBindings.Count == 0)
            {
                KeyBindings = DefaultKeyBindings.ToList();
                return;
            }

            defaultActionOrder ??= SharedKeyBindingCache.GetOrCreateActionOrder(GetType(), ruleset?.ShortName, variant, () => DefaultKeyBindings);

            // Stable insertion sort preserves DB ordering for bindings with the same action (matching Enumerable.OrderBy)
            // so song select / UI actions aren't re-ordered relative to music controller bindings.
            for (int i = 1; i < newBindings.Count; i++)
            {
                var current = newBindings[i];
                int currentOrder = getActionOrder(defaultActionOrder, current.ActionInt);
                int j = i - 1;

                while (j >= 0 && getActionOrder(defaultActionOrder, newBindings[j].ActionInt) > currentOrder)
                {
                    newBindings[j + 1] = newBindings[j];
                    j--;
                }

                newBindings[j + 1] = current;
            }

            KeyBindings = newBindings;
        }

        private static int getActionOrder(IReadOnlyDictionary<int, int> orderMap, int actionInt) =>
            orderMap.TryGetValue(actionInt, out int order) ? order : -1;

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (keyBindingCache != null && onMappingsChangedAction != null)
            {
                keyBindingCache.Unsubscribe(onMappingsChangedAction);
                onMappingsChangedAction = null;
            }
        }
    }

    internal sealed class SharedKeyBindingCache
    {
        private static readonly ConditionalWeakTable<RealmAccess, SharedKeyBindingCache> caches = new ConditionalWeakTable<RealmAccess, SharedKeyBindingCache>();
        private static readonly Dictionary<(Type, string, int?), IReadOnlyDictionary<int, int>> action_order_cache = new Dictionary<(Type, string, int?), IReadOnlyDictionary<int, int>>();

        public static SharedKeyBindingCache GetFor(RealmAccess realm) => caches.GetValue(realm, static r => new SharedKeyBindingCache(r));

        public static IReadOnlyDictionary<int, int> GetOrCreateActionOrder(Type containerType, string rulesetName, int? variant, Func<IEnumerable<IKeyBinding>> getDefaults)
        {
            var key = (containerType, rulesetName, variant);

            lock (action_order_cache)
            {
                if (action_order_cache.TryGetValue(key, out var existing))
                    return existing;
            }

            var map = new Dictionary<int, int>();
            int index = 0;

            foreach (var d in getDefaults())
                map.TryAdd((int)d.Action, index++);

            lock (action_order_cache)
            {
                action_order_cache[key] = map;
            }

            return map;
        }

        private readonly RealmAccess realm;
        private readonly Dictionary<KeyBindingGroupKey, List<RealmKeyBinding>> bindingsByGroup = new Dictionary<KeyBindingGroupKey, List<RealmKeyBinding>>();

        private IDisposable subscription;
        private int subscriberCount;
        private bool initialized;
        private bool skipNextInitialNotification;

        private event Action bindingsChanged;

        private SharedKeyBindingCache(RealmAccess realm)
        {
            this.realm = realm;
        }

        public void Subscribe(Action handler)
        {
            bindingsChanged += handler;
            subscriberCount++;

            if (subscription == null)
            {
                refreshFromRealm();
                skipNextInitialNotification = true;
                subscription = realm.RegisterForNotifications(static r => r.All<RealmKeyBinding>(), onRealmBindingsChanged);
            }
        }

        public void Unsubscribe(Action handler)
        {
            bindingsChanged -= handler;
            subscriberCount = Math.Max(0, subscriberCount - 1);

            if (subscriberCount == 0)
            {
                subscription?.Dispose();
                subscription = null;
                bindingsByGroup.Clear();
                initialized = false;
                skipNextInitialNotification = false;
            }
        }

        public IReadOnlyList<RealmKeyBinding> GetBindings(string rulesetName, int? variant)
        {
            if (!initialized)
                refreshFromRealm();

            return bindingsByGroup.TryGetValue(new KeyBindingGroupKey(rulesetName, variant), out var list)
                ? list
                : Array.Empty<RealmKeyBinding>();
        }

        private void refreshFromRealm()
        {
            try
            {
                realm.Run(r => rebuild(r.All<RealmKeyBinding>()));
            }
            catch (ObjectDisposedException)
            {
                bindingsByGroup.Clear();
                initialized = false;
            }
        }

        private void onRealmBindingsChanged(IRealmCollection<RealmKeyBinding> sender, ChangeSet changes)
        {
            if (changes == null && skipNextInitialNotification && sender is not RealmResetEmptySet<RealmKeyBinding>)
            {
                skipNextInitialNotification = false;
                return;
            }

            if (sender is RealmResetEmptySet<RealmKeyBinding>)
            {
                skipNextInitialNotification = false;
                bindingsByGroup.Clear();
                initialized = true;
                bindingsChanged?.Invoke();
                return;
            }

            if (initialized && changes != null && !changes.HasCollectionChanges() && changes.NewModifiedIndices.Length == 0)
                return;

            skipNextInitialNotification = false;
            rebuild(sender);
            bindingsChanged?.Invoke();
        }

        private void rebuild(IEnumerable<RealmKeyBinding> source)
        {
            bindingsByGroup.Clear();

            foreach (var b in source)
            {
                var detached = b.IsManaged
                    ? new RealmKeyBinding(b.ID, b.ActionInt, b.KeyCombinationString, b.RulesetName, b.Variant)
                    : b;

                var key = new KeyBindingGroupKey(detached.RulesetName, detached.Variant);

                if (!bindingsByGroup.TryGetValue(key, out var list))
                    bindingsByGroup[key] = list = new List<RealmKeyBinding>(16);

                list.Add(detached);
            }

            initialized = true;
        }

        private readonly record struct KeyBindingGroupKey(string RulesetName, int? Variant);
    }
}
