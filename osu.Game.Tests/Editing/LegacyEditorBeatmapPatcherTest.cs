// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using NUnit.Framework;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.Beatmaps.Timing;
using osu.Game.IO;
using osu.Framework.Graphics;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Edit;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;
using Decoder = osu.Game.Beatmaps.Formats.Decoder;

namespace osu.Game.Tests.Editing
{
    [TestFixture]
    public class LegacyEditorBeatmapPatcherTest
    {
        private LegacyEditorBeatmapPatcher patcher;
        private EditorBeatmap current;

        [SetUp]
        public void Setup()
        {
            patcher = new LegacyEditorBeatmapPatcher(current = new EditorBeatmap(new OsuBeatmap
            {
                BeatmapInfo =
                {
                    Ruleset = new OsuRuleset().RulesetInfo
                }
            }));
        }

        [Test]
        public void TestPatchNoObjectChanges()
        {
            runTest(new OsuBeatmap());
        }

        [Test]
        public void TestAddHitObject()
        {
            var patch = new OsuBeatmap
            {
                HitObjects =
                {
                    new HitCircle { StartTime = 1000, NewCombo = true }
                }
            };

            runTest(patch);
        }

        [Test]
        public void TestInsertHitObject()
        {
            current.AddRange(new[]
            {
                new HitCircle { StartTime = 1000, NewCombo = true },
                new HitCircle { StartTime = 3000 },
            });

            var patch = new OsuBeatmap
            {
                HitObjects =
                {
                    (OsuHitObject)current.HitObjects[0],
                    new HitCircle { StartTime = 2000 },
                    (OsuHitObject)current.HitObjects[1],
                }
            };

            runTest(patch);
        }

        [Test]
        public void TestDeleteHitObject()
        {
            current.AddRange(new[]
            {
                new HitCircle { StartTime = 1000, NewCombo = true },
                new HitCircle { StartTime = 2000 },
                new HitCircle { StartTime = 3000 },
            });

            var patch = new OsuBeatmap
            {
                HitObjects =
                {
                    (OsuHitObject)current.HitObjects[0],
                    (OsuHitObject)current.HitObjects[2],
                }
            };

            runTest(patch);
        }

        [Test]
        public void TestChangeStartTime()
        {
            current.AddRange(new[]
            {
                new HitCircle { StartTime = 1000, NewCombo = true },
                new HitCircle { StartTime = 2000 },
                new HitCircle { StartTime = 3000 },
            });

            var patch = new OsuBeatmap
            {
                HitObjects =
                {
                    new HitCircle { StartTime = 500, NewCombo = true },
                    (OsuHitObject)current.HitObjects[1],
                    (OsuHitObject)current.HitObjects[2],
                }
            };

            runTest(patch);
        }

        [Test]
        public void TestChangeSample()
        {
            current.AddRange(new[]
            {
                new HitCircle { StartTime = 1000, NewCombo = true },
                new HitCircle { StartTime = 2000 },
                new HitCircle { StartTime = 3000 },
            });

            var patch = new OsuBeatmap
            {
                HitObjects =
                {
                    (OsuHitObject)current.HitObjects[0],
                    new HitCircle { StartTime = 2000, Samples = { new HitSampleInfo(HitSampleInfo.HIT_FINISH) } },
                    (OsuHitObject)current.HitObjects[2],
                }
            };

            runTest(patch);
        }

        [Test]
        public void TestChangeSliderPath()
        {
            current.AddRange(new OsuHitObject[]
            {
                new HitCircle { StartTime = 1000, NewCombo = true },
                new Slider
                {
                    StartTime = 2000,
                    Path = new SliderPath(new[]
                    {
                        new PathControlPoint(Vector2.Zero),
                        new PathControlPoint(Vector2.One),
                        new PathControlPoint(new Vector2(2), PathType.BEZIER),
                        new PathControlPoint(new Vector2(3)),
                    }, 50)
                },
                new HitCircle { StartTime = 3000 },
            });

            var patch = new OsuBeatmap
            {
                HitObjects =
                {
                    (OsuHitObject)current.HitObjects[0],
                    new Slider
                    {
                        StartTime = 2000,
                        Path = new SliderPath(new[]
                        {
                            new PathControlPoint(Vector2.Zero, PathType.BEZIER),
                            new PathControlPoint(new Vector2(4)),
                            new PathControlPoint(new Vector2(5)),
                        }, 100)
                    },
                    (OsuHitObject)current.HitObjects[2],
                }
            };

            runTest(patch);
        }

        [Test]
        public void TestAddMultipleHitObjects()
        {
            current.AddRange(new[]
            {
                new HitCircle { StartTime = 1000, NewCombo = true },
                new HitCircle { StartTime = 2000 },
                new HitCircle { StartTime = 3000 },
            });

            var patch = new OsuBeatmap
            {
                HitObjects =
                {
                    new HitCircle { StartTime = 500, NewCombo = true },
                    (OsuHitObject)current.HitObjects[0],
                    new HitCircle { StartTime = 1500 },
                    (OsuHitObject)current.HitObjects[1],
                    new HitCircle { StartTime = 2250 },
                    new HitCircle { StartTime = 2500 },
                    (OsuHitObject)current.HitObjects[2],
                    new HitCircle { StartTime = 3500 },
                }
            };

            runTest(patch);
        }

        [Test]
        public void TestDeleteMultipleHitObjects()
        {
            current.AddRange(new[]
            {
                new HitCircle { StartTime = 500, NewCombo = true },
                new HitCircle { StartTime = 1000 },
                new HitCircle { StartTime = 1500 },
                new HitCircle { StartTime = 2000 },
                new HitCircle { StartTime = 2250 },
                new HitCircle { StartTime = 2500 },
                new HitCircle { StartTime = 3000 },
                new HitCircle { StartTime = 3500 },
            });

            var patchedFirst = (HitCircle)current.HitObjects[1];
            patchedFirst.NewCombo = true;

            var patch = new OsuBeatmap
            {
                HitObjects =
                {
                    (OsuHitObject)current.HitObjects[1],
                    (OsuHitObject)current.HitObjects[3],
                    (OsuHitObject)current.HitObjects[6],
                }
            };

            runTest(patch);
        }

        [Test]
        public void TestChangeSamplesOfMultipleHitObjects()
        {
            current.AddRange(new[]
            {
                new HitCircle { StartTime = 500, NewCombo = true },
                new HitCircle { StartTime = 1000 },
                new HitCircle { StartTime = 1500 },
                new HitCircle { StartTime = 2000 },
                new HitCircle { StartTime = 2250 },
                new HitCircle { StartTime = 2500 },
                new HitCircle { StartTime = 3000 },
                new HitCircle { StartTime = 3500 },
            });

            var patch = new OsuBeatmap
            {
                HitObjects =
                {
                    (OsuHitObject)current.HitObjects[0],
                    new HitCircle { StartTime = 1000, Samples = { new HitSampleInfo(HitSampleInfo.HIT_FINISH) } },
                    (OsuHitObject)current.HitObjects[2],
                    (OsuHitObject)current.HitObjects[3],
                    new HitCircle { StartTime = 2250, Samples = { new HitSampleInfo(HitSampleInfo.HIT_WHISTLE) } },
                    (OsuHitObject)current.HitObjects[5],
                    new HitCircle { StartTime = 3000, Samples = { new HitSampleInfo(HitSampleInfo.HIT_CLAP) } },
                    (OsuHitObject)current.HitObjects[7],
                }
            };

            runTest(patch);
        }

        [Test]
        public void TestAddAndDeleteHitObjects()
        {
            current.AddRange(new[]
            {
                new HitCircle { StartTime = 500, NewCombo = true },
                new HitCircle { StartTime = 1000 },
                new HitCircle { StartTime = 1500 },
                new HitCircle { StartTime = 2000 },
                new HitCircle { StartTime = 2250 },
                new HitCircle { StartTime = 2500 },
                new HitCircle { StartTime = 3000 },
                new HitCircle { StartTime = 3500 },
            });

            var patch = new OsuBeatmap
            {
                HitObjects =
                {
                    new HitCircle { StartTime = 750, NewCombo = true },
                    (OsuHitObject)current.HitObjects[1],
                    (OsuHitObject)current.HitObjects[4],
                    (OsuHitObject)current.HitObjects[5],
                    new HitCircle { StartTime = 2650 },
                    new HitCircle { StartTime = 2750 },
                    new HitCircle { StartTime = 4000 },
                }
            };

            runTest(patch);
        }

        [Test]
        public void TestChangeHitObjectAtSameTime()
        {
            current.AddRange(new[]
            {
                new HitCircle { StartTime = 500, Position = new Vector2(50), NewCombo = true },
                new HitCircle { StartTime = 500, Position = new Vector2(100), NewCombo = true },
                new HitCircle { StartTime = 500, Position = new Vector2(150), NewCombo = true },
                new HitCircle { StartTime = 500, Position = new Vector2(200), NewCombo = true },
            });

            var patch = new OsuBeatmap
            {
                HitObjects =
                {
                    new HitCircle { StartTime = 500, Position = new Vector2(150), NewCombo = true },
                    new HitCircle { StartTime = 500, Position = new Vector2(100), NewCombo = true },
                    new HitCircle { StartTime = 500, Position = new Vector2(50), NewCombo = true },
                    new HitCircle { StartTime = 500, Position = new Vector2(200), NewCombo = true },
                }
            };

            runTest(patch);
        }

        [Test]
        public void TestChangeSingleHitObjectInLargeBeatmap()
        {
            var initialObjects = new List<OsuHitObject>();

            for (int i = 0; i < 500; i++)
                initialObjects.Add(new HitCircle { StartTime = i * 100, Position = new Vector2(i % 512, (i * 2) % 384) });

            current.AddRange(initialObjects);

            var patchObjects = new List<OsuHitObject>(initialObjects.Count);
            patchObjects.AddRange(initialObjects);
            patchObjects[250] = new HitCircle { StartTime = 250 * 100, Position = new Vector2(300, 200) };

            var patch = new OsuBeatmap();
            patch.HitObjects.AddRange(patchObjects);

            runTest(patch);
        }

        [Test]
        public void TestInsertHitObjectInLargeBeatmap()
        {
            var initialObjects = new List<OsuHitObject>();

            for (int i = 0; i < 500; i++)
                initialObjects.Add(new HitCircle { StartTime = i * 100, Position = new Vector2(i % 512, (i * 2) % 384) });

            current.AddRange(initialObjects);

            var patchObjects = new List<OsuHitObject>(initialObjects.Count + 1);
            patchObjects.AddRange(initialObjects);
            patchObjects.Insert(250, new HitCircle { StartTime = 250 * 100 + 50, Position = new Vector2(200, 200) });

            var patch = new OsuBeatmap();
            patch.HitObjects.AddRange(patchObjects);

            runTest(patch);
        }

        [Test]
        public void TestDeleteHitObjectInLargeBeatmap()
        {
            var initialObjects = new List<OsuHitObject>();

            for (int i = 0; i < 500; i++)
                initialObjects.Add(new HitCircle { StartTime = i * 100, Position = new Vector2(i % 512, (i * 2) % 384) });

            current.AddRange(initialObjects);

            var patchObjects = new List<OsuHitObject>(initialObjects.Count);
            patchObjects.AddRange(initialObjects);
            patchObjects.RemoveAt(250);

            var patch = new OsuBeatmap();
            patch.HitObjects.AddRange(patchObjects);

            runTest(patch);
        }

        [Test]
        public void TestChangeBookmarksOnly()
        {
            current.AddRange(new[]
            {
                new HitCircle { StartTime = 1000, NewCombo = true },
                new HitCircle { StartTime = 2000 },
            });
            current.Bookmarks.AddRange(new[] { 500, 1500 });

            var patch = new OsuBeatmap
            {
                HitObjects =
                {
                    (OsuHitObject)current.HitObjects[0],
                    (OsuHitObject)current.HitObjects[1],
                },
                Bookmarks = new[] { 500, 2500 }
            };

            runTest(patch);
        }

        [Test]
        public void TestChangeBreaksOnly()
        {
            current.AddRange(new[]
            {
                new HitCircle { StartTime = 1000, NewCombo = true },
                new HitCircle { StartTime = 5000 },
            });
            current.Breaks.Add(new BreakPeriod(1500, 3000));

            var patch = new OsuBeatmap
            {
                HitObjects =
                {
                    (OsuHitObject)current.HitObjects[0],
                    (OsuHitObject)current.HitObjects[1],
                },
                Breaks = { new BreakPeriod(2000, 4000) }
            };

            runTest(patch);
        }

        [Test]
        public void TestChangeDifficulty()
        {
            current.Difficulty.CircleSize = 4;
            current.Difficulty.ApproachRate = 9;
            current.Difficulty.OverallDifficulty = 8;
            current.Difficulty.DrainRate = 6;
            current.Difficulty.SliderMultiplier = 1.4;
            current.Difficulty.SliderTickRate = 1;

            var patch = new OsuBeatmap
            {
                Difficulty =
                {
                    CircleSize = 5.5f,
                    ApproachRate = 9.8f,
                    OverallDifficulty = 9.2f,
                    DrainRate = 7.1f,
                    SliderMultiplier = 2.0,
                    SliderTickRate = 2,
                }
            };

            runTest(patch);
        }

        [Test]
        public void TestChangeGeneral()
        {
            current.StackLeniency = 0.7f;
            current.Countdown = CountdownType.None;
            current.LetterboxInBreaks = false;

            var patch = new OsuBeatmap
            {
                StackLeniency = 0.2f,
                Countdown = CountdownType.Normal,
                LetterboxInBreaks = true,
            };

            runTest(patch);
        }

        [Test]
        public void TestChangeColours()
        {
            var skin = new LegacyBeatmapSkin(new BeatmapInfo(), null);
            var editorBeatmap = new EditorBeatmap(new OsuBeatmap
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo }
            }, skin);
            var localPatcher = new LegacyEditorBeatmapPatcher(editorBeatmap);

            editorBeatmap.BeatmapSkin!.ComboColours.Add(new Colour4(255, 0, 0, 255));
            editorBeatmap.BeatmapSkin.ComboColours.Add(new Colour4(0, 255, 0, 255));

            var patch = new OsuBeatmap
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo }
            };
            var patchSkin = new LegacyBeatmapSkin(new BeatmapInfo(), null);
            patchSkin.Configuration.CustomComboColours.Add(new Color4(0, 0, 255, 255));
            patchSkin.Configuration.CustomComboColours.Add(new Color4(255, 255, 0, 255));

            byte[] currentBytes;
            using (var ms = new MemoryStream())
            {
                using (var sw = new StreamWriter(ms))
                    new LegacyBeatmapEncoder(editorBeatmap, editorBeatmap.BeatmapSkin, null).Encode(sw);
                currentBytes = ms.ToArray();
            }

            byte[] patchBytes;
            using (var ms = new MemoryStream())
            {
                using (var sw = new StreamWriter(ms))
                    new LegacyBeatmapEncoder(patch, patchSkin, null).Encode(sw);
                patchBytes = ms.ToArray();
            }

            localPatcher.Patch(currentBytes, patchBytes);

            Assert.That(editorBeatmap.BeatmapSkin.Skin.Configuration.CustomComboColours, Has.Count.EqualTo(2));
            Assert.That(editorBeatmap.BeatmapSkin.Skin.Configuration.CustomComboColours[0], Is.EqualTo(new Color4(0, 0, 255, 255)));
            Assert.That(editorBeatmap.BeatmapSkin.Skin.Configuration.CustomComboColours[1], Is.EqualTo(new Color4(255, 255, 0, 255)));
        }

        [Test]
        public void TestBreakRemovalAndAddition()
        {
            current.Breaks.Add(new BreakPeriod(1000, 2000));
            current.Breaks.Add(new BreakPeriod(3000, 4000));
            current.Breaks.Add(new BreakPeriod(5000, 6000));

            var patch = new OsuBeatmap();
            patch.Breaks.Add(new BreakPeriod(3000, 4000));
            patch.Breaks.Add(new BreakPeriod(7000, 8000));

            runTest(patch);

            Assert.That(current.Breaks, Has.Count.EqualTo(2));
            Assert.That(current.Breaks[0].StartTime, Is.EqualTo(3000));
            Assert.That(current.Breaks[0].EndTime, Is.EqualTo(4000));
            Assert.That(current.Breaks[1].StartTime, Is.EqualTo(7000));
            Assert.That(current.Breaks[1].EndTime, Is.EqualTo(8000));
        }

        [Test]
        public void TestBookmarksRemovalAndAddition()
        {
            current.Bookmarks.AddRange(new[] { 1000, 2000, 3000, 4000 });

            var patch = new OsuBeatmap();
            patch.Bookmarks = new[] { 2000, 4000, 5000 };

            runTest(patch);

            Assert.That(current.Bookmarks, Has.Count.EqualTo(3));
            Assert.That(current.Bookmarks, Is.EqualTo(new[] { 2000, 4000, 5000 }));
        }

        [Test]
        public void TestLargeBeatmapPatchBenchmark()
        {
            var largeBeatmap = new OsuBeatmap
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo }
            };

            for (int i = 0; i < 2000; i++)
            {
                largeBeatmap.HitObjects.Add(new HitCircle
                {
                    StartTime = i * 200,
                    Position = new Vector2(i % 512, (i * 37) % 384)
                });
            }

            var editorLarge = new EditorBeatmap(largeBeatmap);
            var localPatcher = new LegacyEditorBeatmapPatcher(editorLarge);

            byte[] currentBytes = encode(editorLarge);

            // Create a patch where one hitobject has velocity/sample change
            var patchedBeatmap = decode(currentBytes);
            patchedBeatmap.Difficulty.ApproachRate = 9.5f;

            byte[] patchBytes = encode(patchedBeatmap);

            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 5; i++)
                localPatcher.Patch(currentBytes, patchBytes);
            sw.Stop();

            Assert.That(sw.ElapsedMilliseconds, Is.LessThan(2000), $"5 patch passes took {sw.ElapsedMilliseconds} ms");
        }

        private void runTest(IBeatmap patch)
        {
            // Due to the method of testing, "patch" comes in without having been decoded via a beatmap decoder.
            // This causes issues because the decoder adds various default properties (e.g. new combo on first object, default samples).
            // To resolve "patch" into a sane state it is encoded and then re-decoded.
            patch = decode(encode(patch));

            // Apply the patch.
            patcher.Patch(encode(current), encode(patch));

            // Convert beatmaps to strings for assertion purposes.
            string currentStr = Encoding.ASCII.GetString(encode(current));
            string patchStr = Encoding.ASCII.GetString(encode(patch));

            Assert.That(currentStr, Is.EqualTo(patchStr));
        }

        private byte[] encode(IBeatmap beatmap)
        {
            using (var encoded = new MemoryStream())
            {
                using (var sw = new StreamWriter(encoded))
                    new LegacyBeatmapEncoder(beatmap, null, null).Encode(sw);

                return encoded.ToArray();
            }
        }

        private IBeatmap decode(byte[] state)
        {
            using (var stream = new MemoryStream(state))
            using (var reader = new LineBufferedReader(stream))
                return Decoder.GetDecoder<Beatmap>(reader).Decode(reader);
        }
    }
}
