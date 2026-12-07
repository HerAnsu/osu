// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Models;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Difficulty.Preprocessing;
using osu.Game.Rulesets.Difficulty.Skills;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Skinning.Components;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Tests.Visual.UserInterface
{
    public partial class TestSceneBeatmapAttributeText : OsuTestScene
    {
        private readonly BeatmapAttributeText text;

        public TestSceneBeatmapAttributeText()
        {
            Child = text = new BeatmapAttributeText
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre
            };
        }

        [SetUp]
        public void Setup() => Schedule(() =>
        {
            text.Attribute.SetDefault();
            text.Template.SetDefault();
            SelectedMods.SetDefault();
            Ruleset.Value = new OsuRuleset().RulesetInfo;
            Beatmap.Value = CreateWorkingBeatmap(new TestBeatmap(new OsuRuleset().RulesetInfo)
            {
                BeatmapInfo =
                {
                    BPM = 100,
                    DifficultyName = "_Difficulty",
                    Status = BeatmapOnlineStatus.Loved,
                    Metadata =
                    {
                        Title = "_Title",
                        TitleUnicode = "_Title",
                        Artist = "_Artist",
                        ArtistUnicode = "_Artist",
                        Author = new RealmUser { Username = "_Creator" },
                        Source = "_Source",
                    },
                    Difficulty =
                    {
                        CircleSize = 1,
                        DrainRate = 2,
                        OverallDifficulty = 3,
                        ApproachRate = 4,
                    }
                }
            });
        });

        [TestCase(BeatmapAttribute.CircleSize, "Circle Size: 1")]
        [TestCase(BeatmapAttribute.HPDrain, "HP Drain: 2")]
        [TestCase(BeatmapAttribute.Accuracy, "Accuracy: 3")]
        [TestCase(BeatmapAttribute.ApproachRate, "Approach Rate: 4")]
        [TestCase(BeatmapAttribute.Title, "Title: _Title")]
        [TestCase(BeatmapAttribute.Artist, "Artist: _Artist")]
        [TestCase(BeatmapAttribute.Creator, "Creator: _Creator")]
        [TestCase(BeatmapAttribute.DifficultyName, "Difficulty: _Difficulty")]
        [TestCase(BeatmapAttribute.Source, "Source: _Source")]
        [TestCase(BeatmapAttribute.RankedStatus, "Beatmap Status: Loved")]
        public void TestAttributeDisplay(BeatmapAttribute attribute, string expectedText)
        {
            AddStep($"set attribute: {attribute}", () => text.Attribute.Value = attribute);
            AddAssert("check correct text", getText, () => Is.EqualTo(expectedText));
        }

        [Test]
        public void TestChangeBeatmap()
        {
            AddStep("set title attribute", () => text.Attribute.Value = BeatmapAttribute.Title);
            AddAssert("check initial title", getText, () => Is.EqualTo("Title: _Title"));

            AddStep("change to beatmap with another title", () => Beatmap.Value = CreateWorkingBeatmap(new TestBeatmap(new OsuRuleset().RulesetInfo)
            {
                BeatmapInfo =
                {
                    Metadata =
                    {
                        Title = "Another"
                    }
                }
            }));

            AddAssert("check new title", getText, () => Is.EqualTo("Title: Another"));
        }

        [Test]
        public void TestWithMods()
        {
            AddStep("set beatmap", () => Beatmap.Value = CreateWorkingBeatmap(new TestBeatmap(new OsuRuleset().RulesetInfo)
            {
                BeatmapInfo =
                {
                    BPM = 100,
                    Length = 30000,
                    Difficulty =
                    {
                        ApproachRate = 10,
                        CircleSize = 9.5f
                    }
                }
            }));

            test(BeatmapAttribute.BPM, new OsuModDoubleTime(), "BPM: 100", "BPM: 150");
            test(BeatmapAttribute.Length, new OsuModDoubleTime(), "Length: 00:30", "Length: 00:20");
            test(BeatmapAttribute.ApproachRate, new OsuModDoubleTime(), "Approach Rate: 10", "Approach Rate: 11");
            test(BeatmapAttribute.CircleSize, new OsuModHardRock(), "Circle Size: 9.5", "Circle Size: 10");

            void test(BeatmapAttribute attribute, Mod mod, string before, string after)
            {
                AddStep($"set attribute: {attribute}", () => text.Attribute.Value = attribute);
                AddAssert("check text is correct", getText, () => Is.EqualTo(before));

                AddStep("add DT mod", () => SelectedMods.Value = new[] { mod });
                AddAssert("check text is correct", getText, () => Is.EqualTo(after));
                AddStep("clear mods", () => SelectedMods.SetDefault());
            }
        }

        [Test]
        public void TestStarRating()
        {
            AddStep("set test ruleset", () => Ruleset.Value = new TestRuleset().RulesetInfo);
            AddStep("set star rating attribute", () => text.Attribute.Value = BeatmapAttribute.StarRating);
            AddAssert("check star rating is 0", getText, () => Is.EqualTo("Star Rating: 0.00"));

            // Adding mod
            TestMod mod = null!;
            AddStep("add mod with difficulty 1", () => SelectedMods.Value = new[] { mod = new TestMod { Difficulty = { Value = 1 } } });
            AddUntilStep("check star rating is 1", getText, () => Is.EqualTo("Star Rating: 1.00"));

            // Changing mod setting
            AddStep("change mod difficulty to 2", () => mod.Difficulty.Value = 2);
            AddUntilStep("check star rating is 2", getText, () => Is.EqualTo("Star Rating: 2.00"));
        }

        [Test]
        public void TestMaxPp()
        {
            AddStep("set test ruleset", () => Ruleset.Value = new TestRuleset().RulesetInfo);
            AddStep("set max pp attribute", () => text.Attribute.Value = BeatmapAttribute.MaxPP);
            AddAssert("check max pp is 0", getText, () => Is.EqualTo("Max PP: 0"));

            // Adding mod
            TestMod mod = null!;
            AddStep("add mod with pp 1", () => SelectedMods.Value = new[] { mod = new TestMod { Performance = { Value = 1 } } });
            AddUntilStep("check max pp is 1", getText, () => Is.EqualTo("Max PP: 1"));

            // Changing mod setting
            AddStep("change mod pp to 2", () => mod.Performance.Value = 2);
            AddUntilStep("check max pp is 2", getText, () => Is.EqualTo("Max PP: 2"));
        }

        [Test]
        public void TestChangeBeatmapWithStarRatingAndDifficulty()
        {
            AddStep("set test ruleset", () => Ruleset.Value = new TestRuleset().RulesetInfo);
            AddStep("set star rating attribute", () => text.Attribute.Value = BeatmapAttribute.StarRating);

            TestMod mod = null!;
            AddStep("set beatmap 1 with mod diff 3.5", () =>
            {
                SelectedMods.Value = new[] { mod = new TestMod { Difficulty = { Value = 3.5 } } };
                Beatmap.Value = CreateWorkingBeatmap(new TestBeatmap(new TestRuleset().RulesetInfo)
                {
                    BeatmapInfo = { DifficultyName = "Normal" }
                });
            });
            AddUntilStep("check star rating is 3.50", getText, () => Is.EqualTo("Star Rating: 3.50"));

            AddStep("change to beatmap 2 with mod diff 5.2", () =>
            {
                mod.Difficulty.Value = 5.2;
                Beatmap.Value = CreateWorkingBeatmap(new TestBeatmap(new TestRuleset().RulesetInfo)
                {
                    BeatmapInfo = { DifficultyName = "Insane" }
                });
            });
            AddUntilStep("check star rating is 5.20", getText, () => Is.EqualTo("Star Rating: 5.20"));
        }

        [Test]
        public void TestComplexTemplateWithMultipleAttributes()
        {
            AddStep("set custom template", () => text.Template.Value = "{Artist} - {Title} [{DifficultyName}] (AR{ApproachRate} CS{CircleSize})");
            AddAssert("check multi-attribute template text", getText, () => Is.EqualTo("_Artist - _Title [_Difficulty] (AR4 CS1)"));
        }

        [Test]
        public void TestAttributeAliases()
        {
            AddStep("set test ruleset", () => Ruleset.Value = new TestRuleset().RulesetInfo);
            TestMod mod = null!;
            AddStep("add mod with pp 5 and diff 4", () => SelectedMods.Value = new[] { mod = new TestMod { Performance = { Value = 5 }, Difficulty = { Value = 4 } } });
            AddStep("set template with aliases", () => text.Template.Value = "PP: {pp} | AR: {ar} | CS: {cs} | SR: {sr}");
            AddUntilStep("check text with aliases", getText, () => Is.EqualTo("PP: 5 | AR: 4 | CS: 1 | SR: 4.00"));
        }

        [Test]
        public void TestDisposedCancellationDoesNotCrashDifficultyCache()
        {
            AddStep("create and dispose temporary component", () =>
            {
                var temp = new BeatmapAttributeText();
                Add(temp);
                Remove(temp, true);
            });

            AddStep("change ruleset to trigger tracked bindables update", () =>
            {
                Ruleset.Value = new TestRuleset().RulesetInfo;
            });

            AddStep("change mods to trigger tracked bindables update", () =>
            {
                SelectedMods.Value = new[] { new TestMod { Performance = { Value = 10 } } };
            });

            AddStep("set max pp attribute", () => text.Attribute.Value = BeatmapAttribute.MaxPP);
            AddUntilStep("check text updated without crash", getText, () => Is.EqualTo("Max PP: 10"));
        }

        [Test]
        public void TestBeatmapChangeUpdatesAllAttributesDynamically()
        {
            AddStep("set custom multi-attribute template", () => text.Template.Value = "{Title} | CS: {cs} | PP: {pp}");

            AddStep("set beatmap 1", () =>
            {
                Beatmap.Value = CreateWorkingBeatmap(new TestBeatmap(new TestRuleset().RulesetInfo)
                {
                    BeatmapInfo =
                    {
                        Metadata = { Title = "Map One" },
                        Difficulty = { CircleSize = 3 }
                    }
                });
            });
            AddUntilStep("check text for beatmap 1", getText, () => Is.EqualTo("Map One | CS: 3 | PP: 0"));

            AddStep("set beatmap 2", () =>
            {
                Beatmap.Value = CreateWorkingBeatmap(new TestBeatmap(new TestRuleset().RulesetInfo)
                {
                    BeatmapInfo =
                    {
                        Metadata = { Title = "Map Two" },
                        Difficulty = { CircleSize = 5 }
                    }
                });
            });
            AddUntilStep("check text for beatmap 2", getText, () => Is.EqualTo("Map Two | CS: 5 | PP: 0"));
        }

        private string getText() => text.ChildrenOfType<SpriteText>().Single().Text.ToString();

        private class TestRuleset : Ruleset
        {
            public override IEnumerable<Mod> GetModsFor(ModType type) => new[]
            {
                new TestMod()
            };

            public override IBeatmapConverter CreateBeatmapConverter(IBeatmap beatmap)
                => new OsuRuleset().CreateBeatmapConverter(beatmap);

            public override DifficultyCalculator CreateDifficultyCalculator(IWorkingBeatmap beatmap)
                => new TestDifficultyCalculator(new TestRuleset().RulesetInfo, beatmap);

            public override PerformanceCalculator CreatePerformanceCalculator()
                => new TestPerformanceCalculator(new TestRuleset());

            public override DrawableRuleset CreateDrawableRulesetWith(IBeatmap beatmap, IReadOnlyList<Mod>? mods = null)
                => null!;

            public override string Description => string.Empty;
            public override string ShortName => string.Empty;
        }

        private class TestDifficultyCalculator : DifficultyCalculator
        {
            public TestDifficultyCalculator(IRulesetInfo ruleset, IWorkingBeatmap beatmap)
                : base(ruleset, beatmap)
            {
            }

            protected override DifficultyAttributes CreateDifficultyAttributes(IBeatmap beatmap, Mod[] mods, Skill[] skills)
                => new DifficultyAttributes(mods, mods.OfType<TestMod>().SingleOrDefault()?.Difficulty.Value ?? 0);

            protected override IEnumerable<DifficultyHitObject> CreateDifficultyHitObjects(IBeatmap beatmap, Mod[] mods)
                => Array.Empty<DifficultyHitObject>();

            protected override Skill[] CreateSkills(IBeatmap beatmap, Mod[] mods)
                => Array.Empty<Skill>();
        }

        private class TestPerformanceCalculator : PerformanceCalculator
        {
            public TestPerformanceCalculator(Ruleset ruleset)
                : base(ruleset)
            {
            }

            protected override PerformanceAttributes CreatePerformanceAttributes(IScoreInfo score, Mod[] mods, DifficultyAttributes attributes)
                => new PerformanceAttributes { Total = mods.OfType<TestMod>().SingleOrDefault()?.Performance.Value ?? 0 };
        }

        private class TestMod : Mod
        {
            [SettingSource("difficulty")]
            public BindableDouble Difficulty { get; } = new BindableDouble(0);

            [SettingSource("performance")]
            public BindableDouble Performance { get; } = new BindableDouble(0);

            [JsonConstructor]
            public TestMod()
            {
            }

            public override string Name => string.Empty;
            public override LocalisableString Description => string.Empty;
            public override string Acronym => "Test";
        }
    }
}
