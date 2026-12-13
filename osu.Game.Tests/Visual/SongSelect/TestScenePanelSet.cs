// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics.Carousel;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Osu;
using osu.Game.Screens.Select;
using osu.Game.Tests.Resources;
using osu.Game.Tests.Visual.UserInterface;
using osuTK;

namespace osu.Game.Tests.Visual.SongSelect
{
    public partial class TestScenePanelSet : ThemeComparisonTestScene
    {
        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        private BeatmapSetInfo beatmapSet = null!;

        public TestScenePanelSet()
            : base(false)
        {
        }

        [SetUp]
        public void SetUp() => Schedule(() =>
        {
            beatmapSet = beatmaps.GetAllUsableBeatmapSets().FirstOrDefault(b => b.OnlineID == 241526)
                         ?? beatmaps.GetAllUsableBeatmapSets().FirstOrDefault(b => !b.Protected)
                         ?? TestResources.CreateTestBeatmapSetInfo();
        });

        [Test]
        public void TestDisplay()
        {
            AddStep("display", () => CreateThemedContent(OverlayColourScheme.Aquamarine));
        }

        [Test]
        public void TestRandomBeatmap()
        {
            AddStep("random beatmap", () =>
            {
                var randomSet = beatmaps.GetAllUsableBeatmapSets().MinBy(_ => RNG.Next());
                randomSet ??= TestResources.CreateTestBeatmapSetInfo();
                beatmapSet = randomSet;

                CreateThemedContent(OverlayColourScheme.Aquamarine);
            });
        }

        [Test]
        public void TestLazyUpdateButton()
        {
            AddStep("display up-to-date set", () =>
            {
                beatmapSet = TestResources.CreateTestBeatmapSetInfo();
                CreateThemedContent(OverlayColourScheme.Aquamarine);
            });

            AddAssert("no update button allocated", () => !this.ChildrenOfType<PanelUpdateBeatmapButton>().Any());

            AddStep("assign outdated beatmap set", () =>
            {
                var outdatedSet = TestResources.CreateTestBeatmapSetInfo();
                outdatedSet.Beatmaps[0].MD5Hash = "local";
                outdatedSet.Beatmaps[0].OnlineMD5Hash = "remote";
                outdatedSet.Beatmaps[0].LastOnlineUpdate = DateTimeOffset.Now;

                var firstPanel = this.ChildrenOfType<PanelBeatmapSet>().First();
                firstPanel.Item = new CarouselItem(new GroupedBeatmapSet(null, outdatedSet));
            });

            AddUntilStep("update button lazily loaded and visible", () =>
            {
                var buttons = this.ChildrenOfType<PanelBeatmapSet>().First().ChildrenOfType<PanelUpdateBeatmapButton>().ToList();
                return buttons.Count == 1 && buttons[0].IsLoaded && buttons[0].Alpha == 1f;
            });

            AddStep("assign up-to-date set again", () =>
            {
                var firstPanel = this.ChildrenOfType<PanelBeatmapSet>().First();
                firstPanel.Item = new CarouselItem(new GroupedBeatmapSet(null, TestResources.CreateTestBeatmapSetInfo()));
            });

            AddAssert("update button hidden", () => this.ChildrenOfType<PanelBeatmapSet>().First().ChildrenOfType<PanelUpdateBeatmapButton>().Single().Alpha == 0f);
        }

        [Test]
        public void TestSpreadDisplayReusePreservesDrawables()
        {
            PanelBeatmapSet panel = null!;
            PanelBeatmapSet.SpreadDisplay spread = null!;
            List<Circle> initialCircles = null!;

            AddStep("display single set", () =>
            {
                beatmapSet = TestResources.CreateTestBeatmapSetInfo(3);
                CreateThemedContent(OverlayColourScheme.Aquamarine);
                panel = this.ChildrenOfType<PanelBeatmapSet>().First();
                spread = panel.ChildrenOfType<PanelBeatmapSet.SpreadDisplay>().Single();
            });

            AddUntilStep("wait for initial circles", () => spread.ChildrenOfType<Circle>().Count(c => c.Alpha > 0) == 3);
            AddStep("capture circle references", () => initialCircles = spread.ChildrenOfType<Circle>().Where(c => c.Alpha > 0).ToList());

            AddStep("assign mixed ruleset set with mania", () =>
            {
                Dependencies.Get<OsuConfigManager>().SetValue(OsuSetting.ShowConvertedBeatmaps, true);
                Ruleset.Value = new ManiaRuleset().RulesetInfo;

                var mixedSet = TestResources.CreateTestBeatmapSetInfo(4);
                mixedSet.Beatmaps[2].Ruleset = new ManiaRuleset().RulesetInfo;
                mixedSet.Beatmaps[3].Ruleset = new ManiaRuleset().RulesetInfo;
                panel.Item = new CarouselItem(new GroupedBeatmapSet(null, mixedSet));
            });

            AddUntilStep("wait for mixed spread", () => spread.ChildrenOfType<Circle>().Count(c => c.Alpha > 0) == 4);
            AddAssert("initial circles reused without disposal", () => initialCircles.All(c => spread.ChildrenOfType<Circle>().Contains(c)));

            AddStep("assign single osu set again", () =>
            {
                Ruleset.Value = new OsuRuleset().RulesetInfo;
                panel.Item = new CarouselItem(new GroupedBeatmapSet(null, TestResources.CreateTestBeatmapSetInfo(2)));
            });

            AddUntilStep("wait for shrunk spread", () => spread.ChildrenOfType<Circle>().Count(c => c.Alpha > 0) == 2);
            AddAssert("initial circles still alive", () => initialCircles.All(c => spread.ChildrenOfType<Circle>().Contains(c)));

            AddStep("assign collapsed overflow set", () =>
            {
                var overflowSet = TestResources.CreateTestBeatmapSetInfo(15);
                panel.VisibleBeatmaps.Value = new HashSet<BeatmapInfo>(overflowSet.Beatmaps);
                panel.Item = new CarouselItem(new GroupedBeatmapSet(null, overflowSet));
            });

            AddUntilStep("wait for visible overflow count text", () =>
                spread.ChildrenOfType<OsuSpriteText>().Any(t => t.Alpha == 1 && t.Text.ToString() == "15"));
            AddStep("hide all beatmaps in overflow set", () =>
            {
                panel.VisibleBeatmaps.Value = new HashSet<BeatmapInfo>();
            });

            AddUntilStep("wait for hidden overflow count text", () =>
                spread.ChildrenOfType<OsuSpriteText>().Any(t => Math.Abs(t.Alpha - 0.7f) < 0.01f && t.Text.ToString() == "+15"));
            AddAssert("previous circles still pooled in flow", () => initialCircles.All(c => spread.ChildrenOfType<Circle>().Contains(c)));
        }

        protected override Drawable CreateContent()
        {
            return new OsuContextMenuContainer
            {
                RelativeSizeAxes = Axes.Both,
                Child = new FillFlowContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Width = 0.5f,
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0f, 5f),
                    Children = new Drawable[]
                    {
                        new PanelBeatmapSet
                        {
                            Item = new CarouselItem(new GroupedBeatmapSet(null, beatmapSet))
                        },
                        new PanelBeatmapSet
                        {
                            Item = new CarouselItem(new GroupedBeatmapSet(null, beatmapSet)),
                            KeyboardSelected = { Value = true }
                        },
                        new PanelBeatmapSet
                        {
                            Item = new CarouselItem(new GroupedBeatmapSet(null, beatmapSet)),
                            Expanded = { Value = true }
                        },
                        new PanelBeatmapSet
                        {
                            Item = new CarouselItem(new GroupedBeatmapSet(null, beatmapSet)),
                            KeyboardSelected = { Value = true },
                            Expanded = { Value = true }
                        },
                    }
                }
            };
        }
    }
}
