// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Linq;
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

        private IDisposable realmSubscription;
        private bool skipNextInitialNotification;
        private Dictionary<int, int> defaultActionOrder;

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
            skipNextInitialNotification = true;

            realmSubscription = realm.RegisterForNotifications(queryRealmKeyBindings, (sender, changes) =>
            {
                if (changes == null && skipNextInitialNotification && sender is not RealmResetEmptySet<RealmKeyBinding>)
                {
                    skipNextInitialNotification = false;
                    return;
                }

                // Reload on changes or after a context recycle.
                ReloadMappings(sender.AsQueryable());
            });

            base.LoadComplete();
        }

        protected sealed override void ReloadMappings() => ReloadMappings(queryRealmKeyBindings(realm.Realm));

        private IQueryable<RealmKeyBinding> queryRealmKeyBindings(Realm realm)
        {
            string rulesetName = ruleset?.ShortName;
            return realm.All<RealmKeyBinding>()
                        .Where(b => b.RulesetName == rulesetName && b.Variant == variant);
        }

        protected virtual void ReloadMappings(IQueryable<RealmKeyBinding> realmKeyBindings)
        {
            var newBindings = new List<RealmKeyBinding>();

            foreach (var binding in realmKeyBindings)
                newBindings.Add(binding.Detach());

            // In the case no bindings were found in the database, presume this usage is for a non-databased ruleset.
            // This actually should never be required and can be removed if it is ever deemed to cause a problem.
            // See https://github.com/ppy/osu/issues/8805 for original reasoning, which is no longer valid as we use ShortName
            // for lookups these days.
            if (newBindings.Count == 0)
            {
                KeyBindings = DefaultKeyBindings.ToList();
                return;
            }

            if (defaultActionOrder == null)
            {
                defaultActionOrder = new Dictionary<int, int>();
                int index = 0;

                foreach (var d in DefaultKeyBindings)
                    defaultActionOrder.TryAdd((int)d.Action, index++);
            }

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

        private static int getActionOrder(Dictionary<int, int> orderMap, int actionInt) =>
            orderMap.TryGetValue(actionInt, out int order) ? order : -1;

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            realmSubscription?.Dispose();
        }
    }
}
