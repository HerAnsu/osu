// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Testing;
using osu.Game.Audio;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Edit;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Edit;
using osu.Game.Tests.Visual;

namespace osu.Game.Tests.Editing
{
    [HeadlessTest]
    public partial class TestSceneHitObjectComposerSampleBanks : EditorClockTestScene
    {
        private TestHitObjectComposer composer = null!;
        private EditorBeatmap editorBeatmap = null!;

        [SetUp]
        public void Setup() => Schedule(() =>
        {
            editorBeatmap = new EditorBeatmap(new OsuBeatmap
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo },
            });
            editorBeatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 1000 });

            Child = new DependencyProvidingContainer
            {
                RelativeSizeAxes = Axes.Both,
                CachedDependencies =
                [
                    (typeof(EditorBeatmap), editorBeatmap),
                    (typeof(IBeatSnapProvider), editorBeatmap)
                ],
                Children = new Drawable[]
                {
                    editorBeatmap,
                    new PopoverContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Child = composer = new TestHitObjectComposer()
                    }
                }
            };
        });

        [Test]
        public void TestAdditionBankWhenNoAdditionsPresent()
        {
            AddStep("add normal hitcircle", () =>
            {
                editorBeatmap.Clear();
                var circle = new HitCircle { StartTime = 1000 };
                circle.Samples.Add(new HitSampleInfo(HitSampleInfo.HIT_NORMAL, HitSampleInfo.BANK_NORMAL));
                editorBeatmap.Add(circle);
                editorBeatmap.SelectedHitObjects.Add(circle);
            });

            AddAssert("bank can be toggled without loop", () =>
            {
                var autoBank = composer.SelectionAdditionBankStates[HitObjectComposer.HIT_BANK_AUTO];
                autoBank.Value = TernaryState.False;
                return autoBank.Value == TernaryState.False;
            });
        }

        [Test]
        public void TestAdditionBankWhenAdditionsPresent()
        {
            HitCircle circle = null!;

            AddStep("add hitcircle with explicit soft whistle addition", () =>
            {
                editorBeatmap.Clear();
                circle = new HitCircle { StartTime = 1000 };
                circle.Samples.Add(new HitSampleInfo(HitSampleInfo.HIT_NORMAL, HitSampleInfo.BANK_NORMAL));
                circle.Samples.Add(new HitSampleInfo(HitSampleInfo.HIT_WHISTLE, HitSampleInfo.BANK_SOFT, editorAutoBank: false));
                editorBeatmap.Add(circle);
                editorBeatmap.SelectedHitObjects.Add(circle);
            });

            AddUntilStep("soft addition bank is true", () =>
                composer.SelectionAdditionBankStates[HitSampleInfo.BANK_SOFT].Value == TernaryState.True);

            AddStep("set addition bank to drum", () =>
            {
                composer.SelectionAdditionBankStates[HitSampleInfo.BANK_DRUM].Value = TernaryState.True;
            });

            AddUntilStep("drum addition bank is true", () =>
                composer.SelectionAdditionBankStates[HitSampleInfo.BANK_DRUM].Value == TernaryState.True);

            AddAssert("circle addition sample updated to drum", () =>
            {
                var whistle = circle.Samples.FirstOrDefault(s => s.Name == HitSampleInfo.HIT_WHISTLE);
                return whistle != null && whistle.Bank == HitSampleInfo.BANK_DRUM && !whistle.EditorAutoBank;
            });
        }

        [Test]
        public void TestAdditionBankPerformanceBenchmark()
        {
            AddStep("add 100 hit objects with additions", () =>
            {
                editorBeatmap.Clear();
                for (int i = 0; i < 100; i++)
                {
                    var circle = new HitCircle { StartTime = i * 100 };
                    circle.Samples.Add(new HitSampleInfo(HitSampleInfo.HIT_NORMAL, HitSampleInfo.BANK_NORMAL));
                    circle.Samples.Add(new HitSampleInfo(HitSampleInfo.HIT_WHISTLE, HitSampleInfo.BANK_SOFT, editorAutoBank: false));
                    editorBeatmap.Add(circle);
                    editorBeatmap.SelectedHitObjects.Add(circle);
                }
            });

            AddStep("benchmark bank toggles", () =>
            {
                var sw = Stopwatch.StartNew();
                for (int iter = 0; iter < 10; iter++)
                {
                    string targetBank = (iter % 2 == 0) ? HitSampleInfo.BANK_DRUM : HitSampleInfo.BANK_SOFT;
                    composer.SelectionAdditionBankStates[targetBank].Value = TernaryState.True;
                }
                sw.Stop();
                TestContext.Out.WriteLine($"[Benchmark] 10 addition bank changes across 100 objects took {sw.ElapsedMilliseconds} ms");
                Assert.That(sw.ElapsedMilliseconds, Is.LessThan(2000));
            });
        }

        private partial class TestHitObjectComposer : OsuHitObjectComposer
        {
            public TestHitObjectComposer()
                : base(new OsuRuleset())
            {
            }
        }
    }
}
