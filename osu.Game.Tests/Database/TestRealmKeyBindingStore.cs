// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Input;
using osu.Framework.Input.Bindings;
using osu.Game.Database;
using osu.Game.Input;
using osu.Game.Input.Bindings;
using osu.Game.Rulesets;
using Realms;

namespace osu.Game.Tests.Database
{
    [TestFixture]
    public partial class TestRealmKeyBindingStore : RealmTest
    {
        [Test]
        public void TestDefaultsPopulationAndQuery()
        {
            RunTestWithRealm((realm, _) =>
            {
                Assert.That(queryCount(realm), Is.EqualTo(0));

                KeyBindingContainer testContainer = new TestKeyBindingContainer();

                var keyBindingStore = new RealmKeyBindingStore(realm, new ReadableKeyCombinationProvider());
                keyBindingStore.Register(testContainer, Enumerable.Empty<RulesetInfo>());

                Assert.That(queryCount(realm), Is.EqualTo(3));

                Assert.That(queryCount(realm, GlobalAction.Back), Is.EqualTo(1));
                Assert.That(queryCount(realm, GlobalAction.Select), Is.EqualTo(2));
            });
        }

        [Test]
        public void TestDefaultsPopulationRemovesExcess()
        {
            RunTestWithRealm((realm, _) =>
            {
                Assert.That(queryCount(realm), Is.EqualTo(0));

                KeyBindingContainer testContainer = new TestKeyBindingContainer();

                // Add some excess bindings for an action which only supports 1.
                realm.Write(r =>
                {
                    r.Add(new RealmKeyBinding(GlobalAction.Back, new KeyCombination(InputKey.A)));
                    r.Add(new RealmKeyBinding(GlobalAction.Back, new KeyCombination(InputKey.S)));
                    r.Add(new RealmKeyBinding(GlobalAction.Back, new KeyCombination(InputKey.D)));
                });

                Assert.That(queryCount(realm, GlobalAction.Back), Is.EqualTo(3));

                var keyBindingStore = new RealmKeyBindingStore(realm, new ReadableKeyCombinationProvider());
                keyBindingStore.Register(testContainer, Enumerable.Empty<RulesetInfo>());

                Assert.That(queryCount(realm, GlobalAction.Back), Is.EqualTo(1));
            });
        }

        [Test]
        public void TestUpdateViaQueriedReference()
        {
            RunTestWithRealm((realm, _) =>
            {
                KeyBindingContainer testContainer = new TestKeyBindingContainer();

                var keyBindingStore = new RealmKeyBindingStore(realm, new ReadableKeyCombinationProvider());
                keyBindingStore.Register(testContainer, Enumerable.Empty<RulesetInfo>());

                realm.Run(outerRealm =>
                {
                    var backBinding = outerRealm.All<RealmKeyBinding>().Single(k => k.ActionInt == (int)GlobalAction.Back);

                    Assert.That(backBinding.KeyCombination.Keys, Is.EquivalentTo(new[] { InputKey.Escape }));

                    var tsr = ThreadSafeReference.Create(backBinding);

                    realm.Run(innerRealm =>
                    {
                        var binding = innerRealm.ResolveReference(tsr)!;
                        innerRealm.Write(() => binding.KeyCombination = new KeyCombination(InputKey.BackSpace));
                    });

                    Assert.That(backBinding.KeyCombination.Keys, Is.EquivalentTo(new[] { InputKey.BackSpace }));

                    // check still correct after re-query.
                    backBinding = outerRealm.All<RealmKeyBinding>().Single(k => k.ActionInt == (int)GlobalAction.Back);
                    Assert.That(backBinding.KeyCombination.Keys, Is.EquivalentTo(new[] { InputKey.BackSpace }));
                });
            });
        }

        [Test]
        public void TestRemediateMisalignedEditorBindings()
        {
            RunTestWithRealm((realm, _) =>
            {
                // Simulate historical enum shift where EditorSeekBackwards was mapped to Space
                realm.Write(r =>
                {
                    r.Add(new RealmKeyBinding(GlobalAction.EditorSeekBackwards, new KeyCombination(InputKey.Space)));
                    r.Add(new RealmKeyBinding(GlobalAction.EditorSeekForwards, new KeyCombination(InputKey.V)));
                });

                var container = new GlobalActionContainer(null);
                var keyBindingStore = new RealmKeyBindingStore(realm, new ReadableKeyCombinationProvider());
                keyBindingStore.Register(container, Enumerable.Empty<RulesetInfo>());

                realm.Run(r =>
                {
                    var seekBackwards = r.All<RealmKeyBinding>().Single(k => k.ActionInt == (int)GlobalAction.EditorSeekBackwards);
                    Assert.That(seekBackwards.KeyCombination.Keys, Is.EquivalentTo(new[] { InputKey.Left }));

                    var togglePause = r.All<RealmKeyBinding>().Where(k => k.ActionInt == (int)GlobalAction.EditorTogglePause).ToList();
                    Assert.That(togglePause.Any(k => k.KeyCombination.Keys.Contains(InputKey.Space)), Is.True);
                });
            });
        }


        private static int queryCount(RealmAccess realm, GlobalAction? match = null)
        {
            return realm.Run(r =>
            {
                var results = r.All<RealmKeyBinding>();
                if (match.HasValue)
                    results = results.Where(k => k.ActionInt == (int)match.Value);
                return results.Count();
            });
        }

        public partial class TestKeyBindingContainer : KeyBindingContainer
        {
            public override IEnumerable<IKeyBinding> DefaultKeyBindings =>
                new[]
                {
                    new KeyBinding(InputKey.Escape, GlobalAction.Back),
                    new KeyBinding(InputKey.Enter, GlobalAction.Select),
                    new KeyBinding(InputKey.Space, GlobalAction.Select),
                };
        }
    }
}

