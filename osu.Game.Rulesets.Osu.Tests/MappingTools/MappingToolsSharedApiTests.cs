// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using NUnit.Framework;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Input.States;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Core;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Snap;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.SliderCompletion;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.VelocityCurves;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Util;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Components;
using osuTK;
using osuTK.Input;
using Box2 = osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry.Box2;

namespace osu.Game.Rulesets.Osu.Tests.MappingTools
{
    [TestFixture]
    public class MappingToolsSharedApiTests
    {
        [Test]
        public void TestGeometryMathSolveQuadratic()
        {
            // Two real roots: x^2 - 5x + 6 = 0 -> x1 = 3, x2 = 2
            Assert.IsTrue(GeometryMathExtensions.SolveQuadratic(1, -5, 6, out double t1, out double t2));
            Assert.AreEqual(3.0, System.Math.Max(t1, t2), 1e-5);
            Assert.AreEqual(2.0, System.Math.Min(t1, t2), 1e-5);

            // Single real root: x^2 - 4x + 4 = 0 -> x = 2
            Assert.IsTrue(GeometryMathExtensions.SolveQuadratic(1, -4, 4, out double r1, out double r2));
            Assert.AreEqual(2.0, r1, 1e-5);
            Assert.AreEqual(2.0, r2, 1e-5);

            // No real roots: x^2 + 1 = 0
            Assert.IsFalse(GeometryMathExtensions.SolveQuadratic(1, 0, 1, out double n1, out double n2));
            Assert.IsTrue(double.IsNaN(n1));
            Assert.IsTrue(double.IsNaN(n2));

            // Linear equation: a = 0, 2x + 4 = 0 -> x = -2
            Assert.IsTrue(GeometryMathExtensions.SolveQuadratic(0, 2, 4, out double l1, out double l2));
            Assert.AreEqual(-2.0, l1, 1e-5);
            Assert.IsTrue(double.IsNaN(l2));

            // Degenerate: a = 0, b = 0
            Assert.IsFalse(GeometryMathExtensions.SolveQuadratic(0, 0, 5, out _, out _));
        }

        [Test]
        public void TestGeometryMathVectorsAndTransforms()
        {
            var v = new Vector2(3, 4);

            // Perpendiculars
            var left = v.PerpendicularLeft();
            Assert.AreEqual(new Vector2(-4, 3), left);
            Assert.AreEqual(0f, Vector2.Dot(v, left), 1e-5f);

            var right = v.PerpendicularRight();
            Assert.AreEqual(new Vector2(4, -3), right);
            Assert.AreEqual(0f, Vector2.Dot(v, right), 1e-5f);

            // Rotation by 90 deg (pi/2)
            var rotated = new Vector2(1, 0).Rotate(System.Math.PI / 2);
            Assert.AreEqual(0f, rotated.X, 1e-4f);
            Assert.AreEqual(1f, rotated.Y, 1e-4f);

            // Mirror across axis Y=0
            var axis = new Line2(Vector2.Zero, Vector2.UnitX);
            var mirrored = new Vector2(5, 10).Mirror(axis);
            Assert.AreEqual(5f, mirrored.X, 1e-4f);
            Assert.AreEqual(-10f, mirrored.Y, 1e-4f);

            // Complex product & quotient
            var z1 = new Vector2(1, 2);
            var z2 = new Vector2(3, 4);
            var prod = GeometryMathExtensions.ComplexProduct(z1, z2);
            // (1+2i)*(3+4i) = 3 - 8 + (4+6)i = -5 + 10i
            Assert.AreEqual(-5f, prod.X, 1e-4f);
            Assert.AreEqual(10f, prod.Y, 1e-4f);

            var quot = GeometryMathExtensions.ComplexQuotient(prod, z2);
            Assert.AreEqual(z1.X, quot.X, 1e-4f);
            Assert.AreEqual(z1.Y, quot.Y, 1e-4f);
        }

        [Test]
        public void TestHitObjectGeometryExtensionsOnCircle()
        {
            var circle = new HitCircle
            {
                Position = new Vector2(100, 200),
                StartTime = 500
            };

            Assert.AreEqual(new Vector2(100, 200), circle.GetStartPosition());
            Assert.AreEqual(new Vector2(100, 200), circle.GetEndPosition());
            Assert.IsFalse(circle.IsLinearSlider());
            Assert.IsFalse(circle.IsPerfectCurveSlider());
            Assert.IsFalse(circle.TryGetPerfectCurveCircle(out _));
            Assert.IsNull(circle.GetExitFlowDirection());

            var cps = circle.GetControlPoints();
            Assert.AreEqual(1, cps.Count);
            Assert.AreEqual(new Vector2(100, 200), cps[0]);
        }

        [Test]
        public void TestHitObjectGeometryExtensionsOnLinearSlider()
        {
            var slider = new Slider
            {
                Position = new Vector2(100, 100),
                StartTime = 1000,
                Path = new SliderPath([
                    new PathControlPoint(Vector2.Zero, PathType.LINEAR),
                    new PathControlPoint(new Vector2(100, 0))
                ])
            };

            Assert.AreEqual(new Vector2(100, 100), slider.GetStartPosition());
            Assert.AreEqual(new Vector2(200, 100), slider.GetEndPosition());
            Assert.IsTrue(slider.IsLinearSlider());
            Assert.IsFalse(slider.IsPerfectCurveSlider());

            var cps = slider.GetControlPoints();
            Assert.AreEqual(2, cps.Count);
            Assert.AreEqual(new Vector2(100, 100), cps[0]);
            Assert.AreEqual(new Vector2(200, 100), cps[1]);

            var dir = slider.GetExitFlowDirection();
            Assert.IsNotNull(dir);
            Assert.AreEqual(1f, dir!.Value.X, 1e-4f);
            Assert.AreEqual(0f, dir.Value.Y, 1e-4f);
        }

        [Test]
        public void TestHitObjectGeometryExtensionsOnPerfectCurveSlider()
        {
            var slider = new Slider
            {
                Position = new Vector2(100, 100),
                StartTime = 1000,
                Path = new SliderPath([
                    new PathControlPoint(Vector2.Zero, PathType.PERFECT_CURVE),
                    new PathControlPoint(new Vector2(50, -50)),
                    new PathControlPoint(new Vector2(100, 0))
                ])
            };

            Assert.IsFalse(slider.IsLinearSlider());
            Assert.IsTrue(slider.IsPerfectCurveSlider());
            Assert.IsTrue(slider.TryGetPerfectCurveCircle(out var circle));
            Assert.IsTrue(circle.Radius > 0);
            Assert.AreEqual(150f, circle.Centre.X, 1e-3f);

            var sampled = slider.SamplePathPositions(density: 0.1);
            Assert.IsTrue(sampled.Count > 0);

            var sampledWithTime = slider.SamplePathWithTime(density: 0.1);
            Assert.AreEqual(sampled.Count, sampledWithTime.Count);
            Assert.AreEqual(slider.StartTime, sampledWithTime[0].Time, 1e-3);
        }

        [Test]
        public void TestHitObjectTemporalUtils()
        {
            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(50, 50) };
            var c2 = new HitCircle { StartTime = 2000, Position = new Vector2(150, 150) };
            var c3 = new HitCircle { StartTime = 3000, Position = new Vector2(250, 250) };

            // Combine selections
            var combined = HitObjectTemporalUtils.CombineSelections([c1, c2], [c2, c3]);
            Assert.AreEqual(3, combined.Count);
            Assert.AreEqual(c1, combined[0]);
            Assert.AreEqual(c2, combined[1]);
            Assert.AreEqual(c3, combined[2]);

            // Filter contained
            var filtered = HitObjectTemporalUtils.FilterContained([c1, c2, c3], [c2]);
            Assert.AreEqual(1, filtered.Count);
            Assert.AreEqual(c2, filtered[0]);

            // Recent objects around t=2000
            var all = new List<OsuHitObject> { c1, c2, c3 };
            var recent = HitObjectTemporalUtils.GetRecentHitObjects(all, currentTime: 2000, count: 2);
            Assert.AreEqual(2, recent.Count);
            Assert.AreEqual(c1, recent[0]);
            Assert.AreEqual(c2, recent[1]);

            // Visible hit objects
            var visible = HitObjectTemporalUtils.GetVisibleHitObjects(all, currentTime: 2000, maxLifespanMs: 500);
            Assert.IsTrue(visible.Contains(c2));

            // Time window
            Assert.IsTrue(HitObjectTemporalUtils.IsWithinTimeWindow([c1, c2], currentTime: 1500, windowBefore: 600, windowAfter: 600));
            Assert.IsFalse(HitObjectTemporalUtils.IsWithinTimeWindow([c1, c2], currentTime: 5000, windowBefore: 100, windowAfter: 100));
        }

        [Test]
        public void TestFrameworkLineInterop()
        {
            var fLine = new osu.Framework.Graphics.Primitives.Line(new Vector2(10, 20), new Vector2(30, 20));
            Line2 line2 = fLine; // Implicit conversion
            Assert.AreEqual(new Vector2(10, 20), line2.PositionVector);
            Assert.AreEqual(new Vector2(1, 0), line2.DirectionVector);

            var segment = line2.ToLineSegment(50);
            Assert.AreEqual(new Vector2(10, 20), segment.StartPoint);
            Assert.AreEqual(new Vector2(60, 20), segment.EndPoint);
        }

        [Test]
        public void TestBoundingBoxAndDistanceTo()
        {
            var circle = new HitCircle { Position = new Vector2(256, 192) };
            var bbox = circle.GetBoundingBox();
            Assert.IsTrue(bbox.Contains(new Vector2(256, 192)));
            Assert.IsTrue(bbox.Contains(new Vector2(256 + (float)OsuHitObject.OBJECT_RADIUS, 192)));
            Assert.IsFalse(bbox.Contains(new Vector2(256 + (float)OsuHitObject.OBJECT_RADIUS + 5, 192)));

            Assert.AreEqual(0.0, circle.DistanceTo(new Vector2(256, 192)), 1e-4);
            Assert.AreEqual(50.0, circle.DistanceTo(new Vector2(306, 192)), 1e-4);

            var linearSlider = new Slider
            {
                Position = new Vector2(100, 100),
                Path = new SliderPath([
                    new PathControlPoint(Vector2.Zero, PathType.LINEAR),
                    new PathControlPoint(new Vector2(100, 0), PathType.LINEAR),
                ])
            };

            var sBbox = linearSlider.GetBoundingBox();
            Assert.IsTrue(sBbox.Contains(new Vector2(100, 100)));
            Assert.IsTrue(sBbox.Contains(new Vector2(200, 100)));

            // Distance to midpoint of linear slider line
            Assert.AreEqual(20.0, linearSlider.DistanceTo(new Vector2(150, 120)), 1e-3);
        }

        [Test]
        public void TestMappingToolsRegistryAndPopovers()
        {
            var registry = MappingToolsRegistry.CreateDefault();
            Assert.AreEqual(3, registry.Tools.Count);

            var completionTool = registry.Tools[0];
            Assert.IsInstanceOf<SliderCompletionTool>(completionTool);
            Assert.AreEqual("Slider Completionator", completionTool.Name.ToString());
            Assert.IsNotNull(completionTool.CreatePopover());

            var velocityTool = registry.Tools[1];
            Assert.IsInstanceOf<VelocityCurveTool>(velocityTool);
            Assert.AreEqual("Velocity Curves & Streams", velocityTool.Name.ToString());
            Assert.IsNotNull(velocityTool.CreatePopover());

            var geometryTool = registry.Tools[2];
            Assert.IsInstanceOf<GeometryDashboardTool>(geometryTool);
            Assert.AreEqual("Geometry Dashboard", geometryTool.Name.ToString());
            Assert.IsNotNull(geometryTool.CreatePopover());
        }

        [Test]
        public void TestToolContextSelectionAndMutation()
        {
            var beatmap = new OsuBeatmap
            {
                BeatmapInfo =
                {
                    Ruleset = new OsuRuleset().RulesetInfo
                }
            };
            var editorBeatmap = new EditorBeatmap(beatmap);
            var clock = new EditorClock();
            var context = new ToolContext(editorBeatmap, null, clock);

            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(50, 50) };
            var c2 = new HitCircle { StartTime = 2000, Position = new Vector2(100, 100) };

            context.Mutate(() =>
            {
                context.Add(c1);
                context.Add(c2);
            });

            Assert.AreEqual(2, context.AllHitObjects.Count);
            Assert.AreEqual(2, System.Linq.Enumerable.Count(context.AllOsuObjects));

            context.SetSelection([c1]);
            Assert.AreEqual(1, context.SelectedHitObjects.Count);
            Assert.AreEqual(c1, System.Linq.Enumerable.First(context.SelectedOsuObjects));

            context.ClearSelection();
            Assert.AreEqual(0, context.SelectedHitObjects.Count);

            context.Mutate(() => context.Remove(c1));
            Assert.AreEqual(1, context.AllHitObjects.Count);

            // Test Update
            c2.StartTime = 2500;
            context.Mutate(() => context.Update(c2));
            Assert.AreEqual(2500, c2.StartTime);

            // Test TimeSpan extension
            var (start, end) = context.AllHitObjects.GetTimeSpan();
            Assert.AreEqual(2500, start);
            Assert.AreEqual(2500, end);

            // Test Context Menu Items for SliderCompletionTool
            var slider = new Slider { StartTime = 3000 };
            context.SetSelection([slider]);
            var completionTool = new SliderCompletionTool();
            var menuItems = System.Linq.Enumerable.ToList(completionTool.CreateContextMenuItems(context));
            Assert.AreEqual(3, menuItems.Count);
            Assert.AreEqual("Complete slider duration", menuItems[0].Text.ToString());
            Assert.AreEqual("Quick align duration", menuItems[1].Text.ToString());
            Assert.AreEqual("Snap duration to divisor", menuItems[2].Text.ToString());
            Assert.AreEqual(5, menuItems[1].Items.Count);

            // Test Context Menu Items for VelocityCurveTool
            var velocityTool = new VelocityCurveTool();
            var velItems = System.Linq.Enumerable.ToList(velocityTool.CreateContextMenuItems(context));
            Assert.AreEqual(2, velItems.Count);
            Assert.AreEqual("Generate Sliderator curve", velItems[0].Text.ToString());
            Assert.AreEqual("Sliderator Presets", velItems[1].Text.ToString());
            Assert.AreEqual(4, velItems[1].Items.Count);
        }

        [Test]
        public void TestToolContextBeatSnapAndTimingExtensions()
        {
            var beatmap = new OsuBeatmap
            {
                BeatmapInfo =
                {
                    Ruleset = new OsuRuleset().RulesetInfo
                }
            };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 }); // 120 BPM, 500ms per beat
            var editorBeatmap = new EditorBeatmap(beatmap);
            var clock = new EditorClock();
            var context = new ToolContext(editorBeatmap, null, clock);

            // IBeatSnapProvider methods
            Assert.AreEqual(1, context.BeatDivisor);
            Assert.AreEqual(500.0, context.GetBeatLengthAtTime(0), 1e-4); // 500 / 1 = 500ms per 1/1 beat
            Assert.AreEqual(500.0, context.SnapTime(480), 1e-4);
            Assert.AreEqual(1000.0, context.SnapTime(980), 1e-4);

            // Timing extensions
            var tp = context.TimingPointAt(100);
            Assert.AreEqual(500.0, tp.BeatLength);
            Assert.AreEqual(500.0, context.BeatLengthAt(100), 1e-4);

            // Snap to specific divisors
            Assert.AreEqual(500.0, context.SnapToDivisor(480, 1), 1e-4); // 1/1 beat snap
            Assert.AreEqual(250.0, context.SnapToDivisor(240, 2), 1e-4); // 1/2 beat snap
            Assert.AreEqual(125.0, context.SnapToDivisor(130, 4), 1e-4); // 1/4 beat snap
            Assert.AreEqual(4, context.ClosestBeatDivisor(125));

            // IsSnapped
            Assert.IsTrue(context.IsSnapped(500, 1));
            Assert.IsTrue(context.IsSnapped(250, 2));
            Assert.IsTrue(context.IsSnapped(125, 4));
            Assert.IsFalse(context.IsSnapped(80, 4));

            // SliderVelocityAt
            Assert.AreEqual(1.4, context.SliderVelocityAt(0), 1e-4);
        }

        [Test]
        public void TestSliderCompletionBeatAlignmentAndSnapping()
        {
            var beatmap = new OsuBeatmap
            {
                BeatmapInfo =
                {
                    Ruleset = new OsuRuleset().RulesetInfo
                }
            };
            beatmap.ControlPointInfo.Add(0, new TimingControlPoint { BeatLength = 500 });
            var editorBeatmap = new EditorBeatmap(beatmap);
            var clock = new EditorClock();
            var context = new ToolContext(editorBeatmap, null, clock);

            var slider = new Slider
            {
                StartTime = 1000,
                Path = new SliderPath([
                    new PathControlPoint(Vector2.Zero, PathType.LINEAR),
                    new PathControlPoint(new Vector2(100, 0), PathType.LINEAR)
                ])
            };
            editorBeatmap.Add(slider);
            context.SetSelection([slider]);

            var tool = new SliderCompletionTool();
            var alignResult = tool.AlignDurationToBeats(context, 2.0); // 2 beats = 1000ms duration
            Assert.IsTrue(alignResult.IsSuccess);
            Assert.IsTrue(slider.SliderVelocityMultiplier > 0);

            var snapResult = tool.SnapDurationToDivisor(context);
            Assert.IsTrue(snapResult.IsSuccess);
        }

        [Test]
        public void TestVelocityCurvePresetsAndKeyDispatch()
        {
            var beatmap = new OsuBeatmap
            {
                BeatmapInfo =
                {
                    Ruleset = new OsuRuleset().RulesetInfo
                }
            };
            var editorBeatmap = new EditorBeatmap(beatmap);
            var clock = new EditorClock();
            var context = new ToolContext(editorBeatmap, null, clock);

            var slider = new Slider
            {
                StartTime = 1000,
                Path = new SliderPath([
                    new PathControlPoint(Vector2.Zero, PathType.PERFECT_CURVE),
                    new PathControlPoint(new Vector2(50, 50), PathType.PERFECT_CURVE),
                    new PathControlPoint(new Vector2(100, 0), PathType.PERFECT_CURVE),
                ])
            };
            editorBeatmap.Add(slider);
            context.SetSelection([slider]);

            var velocityTool = new VelocityCurveTool();
            var presetResult = velocityTool.ApplySlideratorPreset(context, CurveType.EaseIn, 0.5, 2.0);
            Assert.IsTrue(presetResult.IsSuccess);
            Assert.IsTrue(slider.Path.ControlPoints.Count > 3);

            // Registry key dispatching
            var registry = MappingToolsRegistry.CreateDefault();
            var keyEvent = new KeyDownEvent(new InputState(), Key.Unknown);
            Assert.IsFalse(registry.HandleKeyDown(keyEvent, context));
        }

        [Test]
        public void TestHitObjectGeometrySpatialTransforms()
        {
            var circle = new HitCircle { Position = new Vector2(100, 100) };

            // Translate
            circle.Translate(new Vector2(20, -10));
            Assert.AreEqual(new Vector2(120, 90), circle.Position);

            // Rotate around origin (100, 90) by 90 degrees (pi/2)
            circle.RotateDegrees(new Vector2(100, 90), 90);
            Assert.AreEqual(100f, circle.Position.X, 1e-3f);
            Assert.AreEqual(110f, circle.Position.Y, 1e-3f);

            // Scale relative to (100, 100)
            circle.Scale(new Vector2(100, 100), 2f);
            Assert.AreEqual(100f, circle.Position.X, 1e-3f);
            Assert.AreEqual(120f, circle.Position.Y, 1e-3f);

            // Flip horizontally across x = 150 -> 2*150 - 100 = 200
            circle.FlipHorizontally(150);
            Assert.AreEqual(200f, circle.Position.X, 1e-3f);
            Assert.AreEqual(120f, circle.Position.Y, 1e-3f);

            // Flip vertically across y = 100 -> 2*100 - 120 = 80
            circle.FlipVertically(100);
            Assert.AreEqual(200f, circle.Position.X, 1e-3f);
            Assert.AreEqual(80f, circle.Position.Y, 1e-3f);
        }

        [Test]
        public void TestSliderGeometrySpatialTransforms()
        {
            var slider = new Slider
            {
                Position = new Vector2(100, 100),
                Path = new SliderPath([
                    new PathControlPoint(Vector2.Zero, PathType.LINEAR),
                    new PathControlPoint(new Vector2(50, 0), PathType.LINEAR),
                    new PathControlPoint(new Vector2(100, 0), PathType.LINEAR),
                ], 100)
            };

            // Translate
            slider.Translate(new Vector2(50, 50));
            Assert.AreEqual(new Vector2(150, 150), slider.Position);
            Assert.AreEqual(new Vector2(250, 150), slider.GetEndPosition());

            // Rotate 90 degrees around slider head (150, 150)
            slider.RotateDegrees(new Vector2(150, 150), 90);
            Assert.AreEqual(150f, slider.Position.X, 1e-3f);
            Assert.AreEqual(150f, slider.Position.Y, 1e-3f);
            Assert.AreEqual(0f, slider.Path.ControlPoints[1].Position.X, 1e-3f);
            Assert.AreEqual(50f, slider.Path.ControlPoints[1].Position.Y, 1e-3f);
            Assert.AreEqual(0f, slider.Path.ControlPoints[2].Position.X, 1e-3f);
            Assert.AreEqual(100f, slider.Path.ControlPoints[2].Position.Y, 1e-3f);

            // Scale 2x relative to head
            slider.Scale(new Vector2(150, 150), 2f);
            Assert.AreEqual(0f, slider.Path.ControlPoints[2].Position.X, 1e-3f);
            Assert.AreEqual(200f, slider.Path.ControlPoints[2].Position.Y, 1e-3f);
            Assert.AreEqual(200.0, slider.Path.ExpectedDistance.Value!.Value, 1e-2);

            // Flip vertically across y = 150 -> control points Y inverted
            slider.FlipVertically(150);
            Assert.AreEqual(0f, slider.Path.ControlPoints[2].Position.X, 1e-3f);
            Assert.AreEqual(-200f, slider.Path.ControlPoints[2].Position.Y, 1e-3f);
        }

        [Test]
        public void TestSelectionBoundsAndGeometricCenter()
        {
            var c1 = new HitCircle { Position = new Vector2(100, 100) };
            var c2 = new HitCircle { Position = new Vector2(200, 300) };
            var list = new[] { c1, c2 };

            var bounds = list.GetBoundingBox();
            Assert.IsTrue(bounds.Left < 100);
            Assert.IsTrue(bounds.Right > 200);
            Assert.IsTrue(bounds.Top < 100);
            Assert.IsTrue(bounds.Bottom > 300);

            var center = list.GetGeometricCenter();
            Assert.AreEqual(150f, center.X, 1e-3f);
            Assert.AreEqual(200f, center.Y, 1e-3f);
        }

        [Test]
        public void TestContextSelectionTransformsAndMutations()
        {
            var beatmap = new Beatmap<OsuHitObject>
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo }
            };
            var editorBeatmap = new EditorBeatmap(beatmap);
            var clock = new EditorClock();
            var context = new ToolContext(editorBeatmap, null, clock);

            var c1 = new HitCircle { Position = new Vector2(100, 100) };
            var c2 = new HitCircle { Position = new Vector2(200, 200) };
            editorBeatmap.AddRange([c1, c2]);
            context.SetSelection([c1, c2]);

            // Center should be (150, 150)
            Assert.AreEqual(new Vector2(150, 150), context.GetSelectionCenter());

            // Translate selection
            context.TranslateSelection(new Vector2(50, -50));
            Assert.AreEqual(new Vector2(150, 50), c1.Position);
            Assert.AreEqual(new Vector2(250, 150), c2.Position);

            // Rotate selection 180 degrees around selection center
            context.RotateSelectionDegrees(180);
            Assert.AreEqual(250f, c1.Position.X, 1e-2f);
            Assert.AreEqual(150f, c1.Position.Y, 1e-2f);
            Assert.AreEqual(150f, c2.Position.X, 1e-2f);
            Assert.AreEqual(50f, c2.Position.Y, 1e-2f);

            // Flip horizontally across selection center
            context.FlipSelectionHorizontally();
            Assert.AreEqual(150f, c1.Position.X, 1e-2f);
            Assert.AreEqual(250f, c2.Position.X, 1e-2f);
        }

        [Test]
        public void TestTimelineSeekingAndSelectionNavigation()
        {
            var beatmap = new Beatmap<OsuHitObject>
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo }
            };
            var editorBeatmap = new EditorBeatmap(beatmap);
            var clock = new EditorClock();
            var context = new ToolContext(editorBeatmap, null, clock);

            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            var c2 = new HitCircle { StartTime = 3000, Position = new Vector2(200, 200) };
            editorBeatmap.AddRange([c1, c2]);
            context.SetSelection([c1, c2]);

            // Seek directly
            Assert.IsTrue(context.Seek(500));
            Assert.AreEqual(500, clock.CurrentTime, 1.0);

            // Seek to selection start
            Assert.IsTrue(context.SeekToSelectionStart());
            Assert.AreEqual(1000, clock.CurrentTime, 1.0);

            // Seek to selection end
            Assert.IsTrue(context.SeekToSelectionEnd());
            Assert.AreEqual(3000, clock.CurrentTime, 1.0);
        }

        [Test]
        public void TestNotificationOverlayAndToolResultPost()
        {
            var beatmap = new Beatmap<OsuHitObject>
            {
                BeatmapInfo = { Ruleset = new OsuRuleset().RulesetInfo }
            };
            var editorBeatmap = new EditorBeatmap(beatmap);
            var clock = new EditorClock();
            var mockNotifications = new MockNotificationOverlay();
            var context = new ToolContext(editorBeatmap, null, clock, mockNotifications);

            // Standard notification
            context.Notify("Test Notification", error: false);
            Assert.AreEqual(1, mockNotifications.Posted.Count);
            Assert.IsInstanceOf<SimpleNotification>(mockNotifications.Posted[0]);
            Assert.AreEqual("Test Notification", mockNotifications.Posted[0].Text.ToString());

            // Error notification
            context.Notify("Error Notification", error: true);
            Assert.AreEqual(2, mockNotifications.Posted.Count);
            Assert.IsInstanceOf<SimpleErrorNotification>(mockNotifications.Posted[1]);
            Assert.AreEqual("Error Notification", mockNotifications.Posted[1].Text.ToString());

            // ToolResult chaining
            var successResult = ToolResult.Success("Completed successfully").PostNotification(context);
            Assert.IsTrue(successResult.IsSuccess);
            Assert.AreEqual(3, mockNotifications.Posted.Count);
            Assert.IsInstanceOf<SimpleNotification>(mockNotifications.Posted[2]);

            var failureResult = ToolResult.Failure("Execution failed").PostNotification(context);
            Assert.IsFalse(failureResult.IsSuccess);
            Assert.AreEqual(4, mockNotifications.Posted.Count);
            Assert.IsInstanceOf<SimpleErrorNotification>(mockNotifications.Posted[3]);
        }

        [Test]
        public void TestEditorToolButtonTooltipIntegration()
        {
            var button = new EditorToolButton("Test Tool", () => new SpriteIcon(), () => null)
            {
                TooltipText = "Test Description"
            };

            Assert.AreEqual("Test Description", button.TooltipText.ToString());
        }

        private class MockNotificationOverlay : INotificationOverlay
        {
            public readonly List<Notification> Posted = new();

            public void Post(Notification notification) => Posted.Add(notification);
            public void Hide() { }
            public IBindable<int> UnreadCount => new BindableInt();
            public IEnumerable<Notification> AllNotifications => Posted;
        }
    }
}
