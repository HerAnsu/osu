// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Extensions;
using osu.Framework.Input.Bindings;
using osu.Framework.Localisation;
using osu.Game.Input.Bindings;
using osu.Game.Localisation;

namespace osu.Game.Tests.Editing
{
    [TestFixture]
    public class EditorKeyBindingsTest
    {
        private static readonly GlobalAction[] custom_mapping_actions =
        {
            GlobalAction.EditorReverseSelection,
            GlobalAction.EditorRotateClockwise,
            GlobalAction.EditorRotateCounterClockwise,
            GlobalAction.EditorMergeSelection,
            GlobalAction.EditorIncreaseSliderVelocity,
            GlobalAction.EditorDecreaseSliderVelocity,
        };

        private static readonly GlobalAction[] all_editor_actions =
        {
            GlobalAction.EditorReverseSelection,
            GlobalAction.EditorRotateClockwise,
            GlobalAction.EditorRotateCounterClockwise,
            GlobalAction.EditorMergeSelection,
            GlobalAction.EditorIncreaseSliderVelocity,
            GlobalAction.EditorDecreaseSliderVelocity,
            GlobalAction.EditorTogglePause,
            GlobalAction.EditorSeekBackwards,
            GlobalAction.EditorSeekForwards,
            GlobalAction.EditorSeekToPreviousTimingPoint,
            GlobalAction.EditorSeekToNextTimingPoint,
            GlobalAction.EditorPlayFromStart,
            GlobalAction.EditorSeekToStart,
            GlobalAction.EditorSeekToEnd,
        };

        [Test]
        public void TestGlobalActionEnumValuesDoNotShiftBaseClient()
        {
            Assert.That((int)GlobalAction.EditorSelectTool, Is.EqualTo(99));
            Assert.That((int)GlobalAction.EditorTogglePause, Is.EqualTo(118));
            Assert.That((int)GlobalAction.TakeAndUploadScreenshot, Is.EqualTo(120));
            Assert.That((int)GlobalAction.EditorReverseSelection, Is.EqualTo(121));
            Assert.That((int)GlobalAction.EditorRotateClockwise, Is.EqualTo(122));
            Assert.That((int)GlobalAction.EditorRotateCounterClockwise, Is.EqualTo(123));
            Assert.That((int)GlobalAction.EditorMergeSelection, Is.EqualTo(124));
            Assert.That((int)GlobalAction.EditorIncreaseSliderVelocity, Is.EqualTo(125));
            Assert.That((int)GlobalAction.EditorDecreaseSliderVelocity, Is.EqualTo(126));
        }

        [Test]
        public void TestCustomEditorActionsDefaultToNoKey()
        {
            var defaultBindings = GlobalActionContainer.GetDefaultBindingsFor(GlobalActionCategory.Editor).ToArray();

            foreach (var action in custom_mapping_actions)
            {
                var binding = defaultBindings.FirstOrDefault(b => (GlobalAction)b.Action == action);
                Assert.That(binding, Is.Not.Null, $"Action {action} should exist in defaultBindings");
                Assert.That(binding!.KeyCombination.Keys, Is.EquivalentTo(new[] { InputKey.None }), $"Action {action} should default to InputKey.None");
            }
        }

        [Test]
        public void TestNewEditorActionsPresentInEditorCategory()
        {
            var editorActions = GlobalActionContainer.GetGlobalActionsFor(GlobalActionCategory.Editor).ToArray();

            foreach (var action in all_editor_actions)
            {
                Assert.That(editorActions, Contains.Item(action), $"Action {action} should be in GlobalActionCategory.Editor");
            }
        }

        [Test]
        public void TestNewEditorActionsHaveDefaultKeyBindings()
        {
            var defaultBindings = GlobalActionContainer.GetDefaultBindingsFor(GlobalActionCategory.Editor).ToArray();

            foreach (var action in all_editor_actions)
            {
                Assert.That(defaultBindings.Any(b => (GlobalAction)b.Action == action), Is.True, $"Action {action} should have at least one default keybinding");
            }
        }

        [Test]
        public void TestNewEditorActionsHaveEnglishDescriptions()
        {
            foreach (var action in all_editor_actions)
            {
                LocalisableString description = action.GetLocalisableDescription();
                Assert.That(description.ToString(), Is.Not.Null.And.Not.Empty, $"Action {action} should have an English description");

                var translatable = getTranslatableString(description);
                Assert.That(translatable, Is.Not.Null, $"Action {action} should be backed by a TranslatableString");
                Assert.That(translatable!.Format, Is.Not.Null.And.Not.Empty, $"Action {action} should have a fallback format");
            }
        }

        [Test]
        public void TestRussianLocalisationsResolve()
        {
            var ruStore = new ResourceManagerLocalisationStore("ru");

            Assert.That(ruStore.Get("osu.Game.Resources.Localisation.GlobalActionKeyBinding:editor_reverse_selection"), Is.EqualTo("Обратить выделение"));
            Assert.That(ruStore.Get("osu.Game.Resources.Localisation.GlobalActionKeyBinding:editor_rotate_clockwise"), Is.EqualTo("Повернуть на 90° по часовой стрелке"));
            Assert.That(ruStore.Get("osu.Game.Resources.Localisation.GlobalActionKeyBinding:editor_rotate_counter_clockwise"), Is.EqualTo("Повернуть на 90° против часовой стрелки"));
            Assert.That(ruStore.Get("osu.Game.Resources.Localisation.GlobalActionKeyBinding:editor_merge_selection"), Is.EqualTo("Объединить выделенное"));
            Assert.That(ruStore.Get("osu.Game.Resources.Localisation.GlobalActionKeyBinding:editor_increase_slider_velocity"), Is.EqualTo("Увеличить скорость слайдера"));
            Assert.That(ruStore.Get("osu.Game.Resources.Localisation.GlobalActionKeyBinding:editor_decrease_slider_velocity"), Is.EqualTo("Уменьшить скорость слайдера"));

            foreach (var action in custom_mapping_actions)
            {
                var translatable = getTranslatableString(action.GetLocalisableDescription());
                Assert.That(translatable, Is.Not.Null, $"Action {action} should be backed by a TranslatableString");

                string? ruText = ruStore.Get(translatable!.Key);
                Assert.That(ruText, Is.Not.Null.And.Not.Empty, $"Action {action} should have a Russian translation for key '{translatable.Key}'");
                Assert.That(ruText, Is.Not.EqualTo(translatable.Format), $"Action {action} Russian translation should differ from English format");
            }
        }

        [Test]
        public void TestEnglishCultureUsesFallbacks()
        {
            var enStore = new ResourceManagerLocalisationStore("en");

            foreach (var action in custom_mapping_actions)
            {
                var translatable = getTranslatableString(action.GetLocalisableDescription());
                Assert.That(translatable, Is.Not.Null, $"Action {action} should be backed by a TranslatableString");

                // In osu!, enStore.Get returns null so the system falls back to code-first TranslatableString.Format
                Assert.That(enStore.Get(translatable!.Key), Is.Null);
            }
        }

        private static TranslatableString? getTranslatableString(LocalisableString localisableString)
        {
            var field = typeof(LocalisableString).GetField("Data", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            return field?.GetValue(localisableString) as TranslatableString;
        }
    }
}
