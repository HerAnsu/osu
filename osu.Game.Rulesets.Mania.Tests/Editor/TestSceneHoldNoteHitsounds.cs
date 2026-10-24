// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Audio;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.Objects.Drawables;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.Mania.Tests.Editor
{
    public partial class TestSceneHoldNoteHitsounds : EditorTestScene
    {
        protected override Ruleset CreateEditorRuleset() => new ManiaRuleset();

        [SetUpSteps]
        public override void SetUpSteps()
        {
            base.SetUpSteps();
            AddStep("Clear objects", () => EditorBeatmap.Clear());
        }

        [Test]
        public void TestAssignHitsoundUpdatesHeadAndDrawable()
        {
            HoldNote holdNote = null!;

            AddStep("Add hold note", () =>
            {
                EditorBeatmap.Add(holdNote = new HoldNote
                {
                    StartTime = 1000,
                    Duration = 1000,
                    Column = 0
                });
            });

            AddUntilStep("wait for drawable head", () => this.ChildrenOfType<DrawableHoldNoteHead>().Any());

            AddAssert("head has no clap", () => !holdNote.Head.Samples.Any(s => s.Name == HitSampleInfo.HIT_CLAP));

            AddStep("add clap hitsound to hold note", () =>
            {
                holdNote.Samples.Add(new HitSampleInfo(HitSampleInfo.HIT_CLAP));
                EditorBeatmap.Update(holdNote);
            });

            AddAssert("hold note head samples has clap", () => holdNote.Head.Samples.Any(s => s.Name == HitSampleInfo.HIT_CLAP));
            AddAssert("hold note node samples has clap", () => holdNote.GetNodeSamples(0).Any(s => s.Name == HitSampleInfo.HIT_CLAP));
            AddUntilStep("drawable hold note head has clap", () => this.ChildrenOfType<DrawableHoldNoteHead>().Single().HitObject.Samples.Any(s => s.Name == HitSampleInfo.HIT_CLAP));
        }

        [Test]
        public void TestChangeSampleBankUpdatesHeadAndDrawable()
        {
            HoldNote holdNote = null!;

            AddStep("Add hold note with normal bank", () =>
            {
                EditorBeatmap.Add(holdNote = new HoldNote
                {
                    StartTime = 1000,
                    Duration = 1000,
                    Column = 0,
                    Samples = [new HitSampleInfo(HitSampleInfo.HIT_NORMAL, HitSampleInfo.BANK_NORMAL)]
                });
            });

            AddUntilStep("wait for drawable head", () => this.ChildrenOfType<DrawableHoldNoteHead>().Any());

            AddAssert("head bank is normal", () => holdNote.Head.Samples.First().Bank == HitSampleInfo.BANK_NORMAL);

            AddStep("change bank to soft", () =>
            {
                holdNote.Samples = [new HitSampleInfo(HitSampleInfo.HIT_NORMAL, HitSampleInfo.BANK_SOFT)];
                EditorBeatmap.Update(holdNote);
            });

            AddAssert("hold note head bank is soft", () => holdNote.Head.Samples.First().Bank == HitSampleInfo.BANK_SOFT);
            AddAssert("hold note node samples bank is soft", () => holdNote.GetNodeSamples(0).First().Bank == HitSampleInfo.BANK_SOFT);
            AddUntilStep("drawable hold note head bank is soft", () => this.ChildrenOfType<DrawableHoldNoteHead>().Single().HitObject.Samples.First().Bank == HitSampleInfo.BANK_SOFT);
        }
    }
}
