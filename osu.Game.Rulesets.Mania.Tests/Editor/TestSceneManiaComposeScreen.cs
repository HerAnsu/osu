// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Database;
using osu.Game.Overlays;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Mania.Beatmaps;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Compose;
using osu.Game.Skinning;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.Mania.Tests.Editor
{
    public partial class TestSceneManiaComposeScreen : EditorClockTestScene
    {
        [Resolved]
        private SkinManager skins { get; set; } = null!;

        [Cached]
        private EditorClipboard clipboard = new EditorClipboard();

        private EditorBeatmap editorBeatmap = null!;
        private ComposeScreen composeScreen = null!;

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("setup compose screen", () =>
            {
                var beatmap = new ManiaBeatmap(new StageDefinition(4))
                {
                    BeatmapInfo = { Ruleset = new ManiaRuleset().RulesetInfo },
                };

                beatmap.ControlPointInfo.Add(0, new TimingControlPoint());

                editorBeatmap = new EditorBeatmap(beatmap, new LegacyBeatmapSkin(beatmap.BeatmapInfo, null));

                Beatmap.Value = CreateWorkingBeatmap(editorBeatmap.PlayableBeatmap);

                Child = new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    CachedDependencies = new (Type, object)[]
                    {
                        (typeof(EditorBeatmap), editorBeatmap),
                        (typeof(IBeatSnapProvider), editorBeatmap),
                        (typeof(OverlayColourProvider), new OverlayColourProvider(OverlayColourScheme.Green)),
                    },
                    Children = new Drawable[]
                    {
                        editorBeatmap,
                        composeScreen = new ComposeScreen { State = { Value = Visibility.Visible } },
                    }
                };
            });

            AddUntilStep("wait for composer", () => this.ChildrenOfType<HitObjectComposer>().SingleOrDefault()?.IsLoaded == true);
        }

        [Test]
        public void TestPasteReplacesNoteInSameColumnOnly()
        {
            Note existingCol0 = null!;
            Note existingCol1 = null!;
            Note copiedCol0 = null!;

            AddStep("add notes", () =>
            {
                editorBeatmap.Add(existingCol0 = new Note { StartTime = 1000, Column = 0 });
                editorBeatmap.Add(existingCol1 = new Note { StartTime = 1000, Column = 1 });
                editorBeatmap.Add(copiedCol0 = new Note { StartTime = 2000, Column = 0 });
            });

            AddStep("select copied note", () =>
            {
                editorBeatmap.SelectedHitObjects.Clear();
                editorBeatmap.SelectedHitObjects.Add(copiedCol0);
            });

            AddStep("copy note", () => composeScreen.Copy());
            AddStep("seek to 1000", () => EditorClock.Seek(1000));
            AddStep("paste note", () => composeScreen.Paste());

            AddAssert("three notes exist total", () => editorBeatmap.HitObjects.Count == 3);
            AddAssert("col 0 note at 1000 was replaced", () =>
            {
                var col0 = editorBeatmap.HitObjects.OfType<Note>().Single(n => Precision.AlmostEquals(n.StartTime, 1000) && n.Column == 0);
                return col0 != existingCol0;
            });
            AddAssert("col 1 note at 1000 was preserved", () =>
            {
                var col1 = editorBeatmap.HitObjects.OfType<Note>().Single(n => Precision.AlmostEquals(n.StartTime, 1000) && n.Column == 1);
                return col1 == existingCol1;
            });
        }

        [Test]
        public void TestDefaultSkin()
        {
            AddStep("set default skin", () => skins.CurrentSkinInfo.Value = TrianglesSkin.CreateInfo().ToLiveUnmanaged());
        }

        [Test]
        public void TestLegacySkin()
        {
            AddStep("set legacy skin", () => skins.CurrentSkinInfo.Value = DefaultLegacySkin.CreateInfo().ToLiveUnmanaged());
        }
    }
}
