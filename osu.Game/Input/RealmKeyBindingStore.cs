// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Framework.Localisation;
using osu.Game.Database;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;
using osu.Game.Rulesets;
using Realms;

namespace osu.Game.Input
{
    public class RealmKeyBindingStore
    {
        private readonly RealmAccess realm;
        private readonly ReadableKeyCombinationProvider keyCombinationProvider;

        public RealmKeyBindingStore(RealmAccess realm, ReadableKeyCombinationProvider keyCombinationProvider)
        {
            this.realm = realm;
            this.keyCombinationProvider = keyCombinationProvider;
        }

        /// <summary>
        /// For a given <see cref="GlobalAction"/>, return a human-readable string representing the bindings bound to the action.
        /// </summary>
        public LocalisableString GetBindingsStringFor(GlobalAction globalAction)
        {
            var combinations = GetReadableKeyCombinationsFor(globalAction);

            if (combinations.Count == 0)
                return ToastStrings.NoKeyBound;

            return string.Join(" / ", combinations);
        }

        /// <summary>
        /// Retrieve all user-defined key combinations (in a format that can be displayed) for a specific action.
        /// </summary>
        /// <param name="globalAction">The action to lookup.</param>
        /// <returns>A set of display strings for all the user's key configuration for the action.</returns>
        public IReadOnlyList<string> GetReadableKeyCombinationsFor(GlobalAction globalAction)
        {
            List<string> combinations = new List<string>();

            realm.Run(context =>
            {
                foreach (var action in context.All<RealmKeyBinding>().Where(b => string.IsNullOrEmpty(b.RulesetName) && (GlobalAction)b.ActionInt == globalAction))
                {
                    string str = keyCombinationProvider.GetReadableString(action.KeyCombination);

                    // even if found, the readable string may be empty for an unbound action.
                    if (str.Length > 0)
                        combinations.Add(str);
                }
            });

            return combinations;
        }

        /// <summary>
        /// Retrieve all user-defined key combinations (in a format that can be displayed) for a specific ruleset action.
        /// </summary>
        /// <param name="ruleset">The <see cref="RulesetInfo.ShortName"/> of the ruleset.</param>
        /// <param name="variant">The ID of the key binding variant to look up.</param>
        /// <param name="action">The ID of the specific action to look up.</param>
        /// <returns></returns>
        public IReadOnlyList<string> GetReadableKeyCombinationsFor(string ruleset, int variant, int action)
        {
            List<string> combinations = new List<string>();

            realm.Run(context =>
            {
                foreach (var binding in context.All<RealmKeyBinding>().Where(b => b.RulesetName == ruleset && b.Variant == variant && b.ActionInt == action))
                {
                    string str = keyCombinationProvider.GetReadableString(binding.KeyCombination);

                    // even if found, the readable string may be empty for an unbound action.
                    if (str.Length > 0)
                        combinations.Add(str);
                }
            });

            return combinations;
        }

        /// <summary>
        /// Register all defaults for this store.
        /// </summary>
        /// <param name="container">The container to populate defaults from.</param>
        /// <param name="rulesets">The rulesets to populate defaults from.</param>
        public void Register(KeyBindingContainer container, IEnumerable<RulesetInfo> rulesets)
        {
            realm.Run(r =>
            {
                // intentionally flattened to a list rather than querying against the IQueryable, as nullable fields being queried against aren't indexed.
                // this is much faster as a result.
                var existingBindings = r.All<RealmKeyBinding>().ToList();
                var existingLookup = new Dictionary<(string?, int?, int), List<RealmKeyBinding>>(existingBindings.Count);

                for (int i = 0; i < existingBindings.Count; i++)
                {
                    var binding = existingBindings[i];
                    var key = (binding.RulesetName, binding.Variant, binding.ActionInt);

                    if (!existingLookup.TryGetValue(key, out var list))
                        existingLookup[key] = list = new List<RealmKeyBinding>(2);

                    list.Add(binding);
                }

                Transaction? transaction = null;

                void ensureWrite() => transaction ??= r.BeginWrite();

                try
                {
                    remediateMisalignedEditorBindings(r, existingBindings, existingLookup, ensureWrite);

                    insertDefaults(r, existingLookup, container.DefaultKeyBindings, ensureWrite);

                    foreach (var ruleset in rulesets)
                    {
                        var instance = ruleset.GetCachedInstance() ?? ruleset.CreateInstance();
                        foreach (int variant in instance.AllVariants)
                            insertDefaults(r, existingLookup, instance.GetDefaultKeyBindings(variant), ensureWrite, ruleset.ShortName, variant);
                    }

                    transaction?.Commit();
                }
                finally
                {
                    transaction?.Dispose();
                }
            });
        }

        private void remediateMisalignedEditorBindings(Realm realm, List<RealmKeyBinding> existingBindings, Dictionary<(string?, int?, int), List<RealmKeyBinding>> existingLookup, System.Action ensureWrite)
        {
            // Detect historical enum insertion shift where editor actions were offset by +6,
            // or where actions >= 99 have shifted keys (e.g. ActionInt 99 having Ctrl+G, or 105 having Number1,
            // or 118 having Left, or 124 having Space, or 125 having V).
            bool isShifted = false;

            for (int i = 0; i < existingBindings.Count; i++)
            {
                var b = existingBindings[i];

                if (!string.IsNullOrEmpty(b.RulesetName) || b.Variant != null)
                    continue;

                int action = b.ActionInt;

                if (action != (int)GlobalAction.EditorSeekBackwards
                    && action != (int)GlobalAction.EditorSeekForwards
                    && action != (int)GlobalAction.EditorToggleAdditionSoftBank
                    && (action < 99 || action > 125))
                    continue;

                var keys = b.KeyCombination.Keys;

                if ((action == (int)GlobalAction.EditorSeekBackwards && keys.Contains(InputKey.Space))
                    || (action == (int)GlobalAction.EditorSeekForwards && keys.Contains(InputKey.V))
                    || (action == (int)GlobalAction.EditorToggleAdditionSoftBank && keys.Contains(InputKey.Z))
                    || (action == 99 && keys.Contains(InputKey.G))
                    || (action == 100 && keys.Contains(InputKey.Period))
                    || (action == 101 && keys.Contains(InputKey.Comma))
                    || (action == 102 && keys.Contains(InputKey.M))
                    || (action == 105 && keys.Contains(InputKey.Number1))
                    || (action == 118 && keys.Contains(InputKey.Left))
                    || (action == 119 && keys.Contains(InputKey.Right))
                    || (action == 124 && keys.Contains(InputKey.Space))
                    || (action == 125 && keys.Contains(InputKey.V)))
                {
                    isShifted = true;
                    break;
                }
            }

            if (!isShifted)
                return;

            ensureWrite();

            // When shifted, all editor actions in the shifted range (99 through 126) must be wiped
            // so insertDefaults can repopulate the clean, unshifted defaults identical to the base client.
            for (int i = existingBindings.Count - 1; i >= 0; i--)
            {
                var b = existingBindings[i];

                if (string.IsNullOrEmpty(b.RulesetName) && b.Variant == null && b.ActionInt >= 99 && b.ActionInt <= 126)
                {
                    var key = (b.RulesetName, b.Variant, b.ActionInt);
                    if (existingLookup.TryGetValue(key, out var list))
                        list.Remove(b);

                    realm.Remove(b);
                    existingBindings.RemoveAt(i);
                }
            }
        }

        private void insertDefaults(Realm realm, Dictionary<(string?, int?, int), List<RealmKeyBinding>> existingLookup, IEnumerable<IKeyBinding> defaults, System.Action ensureWrite, string? rulesetName = null, int? variant = null)
        {
            var groupedDefaults = new Dictionary<int, List<IKeyBinding>>();

            foreach (var defaultBinding in defaults)
            {
                int actionInt = (int)defaultBinding.Action;

                if (!groupedDefaults.TryGetValue(actionInt, out var list))
                    groupedDefaults[actionInt] = list = new List<IKeyBinding>(2);

                list.Add(defaultBinding);
            }

            // compare counts in database vs defaults for each action type.
            foreach (var (actionInt, defaultsForAction) in groupedDefaults)
            {
                var lookupKey = (rulesetName, variant, actionInt);
                existingLookup.TryGetValue(lookupKey, out var existing);

                int defaultsCount = defaultsForAction.Count;
                int existingCount = existing?.Count ?? 0;

                if (defaultsCount == existingCount)
                    continue;

                ensureWrite();

                if (defaultsCount > existingCount)
                {
                    if (existing == null)
                        existingLookup[lookupKey] = existing = new List<RealmKeyBinding>(defaultsCount);

                    // insert any defaults which are missing.
                    for (int i = existingCount; i < defaultsCount; i++)
                    {
                        var k = defaultsForAction[i];
                        var created = new RealmKeyBinding(k.Action, k.KeyCombination, rulesetName, variant);
                        realm.Add(created);
                        existing.Add(created);
                    }
                }
                else
                {
                    // generally this shouldn't happen, but if the user has more key bindings for an action than we expect,
                    // remove the last entries until the count matches for sanity.
                    for (int i = existingCount - 1; i >= defaultsCount; i--)
                    {
                        var k = existing![i];
                        realm.Remove(k);
                        existing.RemoveAt(i);
                    }
                }
            }
        }

        /// <summary>
        /// Keys which should not be allowed for gameplay input purposes.
        /// </summary>
        private static readonly IEnumerable<InputKey> banned_keys = new[]
        {
            InputKey.MouseWheelDown,
            InputKey.MouseWheelLeft,
            InputKey.MouseWheelUp,
            InputKey.MouseWheelRight
        };

        public static bool CheckValidForGameplay(KeyCombination combination)
        {
            foreach (var key in banned_keys)
            {
                if (combination.Keys.Contains(key))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Clears all <see cref="RealmKeyBinding.KeyCombination"/>s from the provided <paramref name="keyBindings"/>
        /// which are assigned to more than one binding.
        /// </summary>
        /// <param name="keyBindings">The <see cref="RealmKeyBinding"/>s to de-duplicate.</param>
        /// <returns>Number of bindings cleared.</returns>
        public static int ClearDuplicateBindings(IEnumerable<IKeyBinding> keyBindings)
        {
            int countRemoved = 0;

            var lookup = keyBindings.ToLookup(kb => kb.KeyCombination);

            foreach (var group in lookup)
            {
                if (group.Select(kb => kb.Action).Distinct().Count() <= 1)
                    continue;

                foreach (var binding in group)
                    binding.KeyCombination = new KeyCombination(InputKey.None);

                countRemoved += group.Count();
            }

            return countRemoved;
        }
    }
}
