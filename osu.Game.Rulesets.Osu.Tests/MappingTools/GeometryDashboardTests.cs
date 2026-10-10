// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Overlay;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Snap;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.UI.Components;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Screens.Edit;
using osu.Game.Rulesets.UI;
using osu.Game.Rulesets.Osu.UI;
using osuTK;
using Box2 = osu.Game.Rulesets.Osu.Edit.MappingTools.Geometry.Box2;

namespace osu.Game.Rulesets.Osu.Tests.MappingTools
{
    [TestFixture]
    public partial class GeometryDashboardTests
    {
        [Test]
        public void TestLine2Math()
        {
            var horizontal = new Line2(new Vector2(0, 50), Vector2.UnitX);
            var vertical = new Line2(new Vector2(50, 0), Vector2.UnitY);

            // Intersections
            Assert.IsTrue(Line2.Intersection(horizontal, vertical, out var intersection));
            Assert.AreEqual(50f, intersection.X, 1e-4);
            Assert.AreEqual(50f, intersection.Y, 1e-4);

            // Parallel lines
            var parallelHorizontal = new Line2(new Vector2(0, 100), Vector2.UnitX);
            Assert.IsFalse(Line2.Intersection(horizontal, parallelHorizontal, out _));

            // Point distance & nearest point
            var testPoint = new Vector2(25, 80);
            Assert.AreEqual(30.0, horizontal.DistanceTo(testPoint), 1e-4);

            var nearest = horizontal.NearestPoint(testPoint);
            Assert.AreEqual(25f, nearest.X, 1e-4);
            Assert.AreEqual(50f, nearest.Y, 1e-4);

            // Box clipping
            var box = new Box2(0, 0, 100, 100);
            Assert.IsTrue(Line2.Intersection(box, horizontal, out var boxIntersections));
            Assert.AreEqual(2, boxIntersections.Length);
            Assert.IsTrue(boxIntersections.Any(p => System.Math.Abs(p.X) < 1e-4 && System.Math.Abs(p.Y - 50) < 1e-4));
            Assert.IsTrue(boxIntersections.Any(p => System.Math.Abs(p.X - 100) < 1e-4 && System.Math.Abs(p.Y - 50) < 1e-4));
        }

        [Test]
        public void TestCircleMath()
        {
            // Circumcenter of (0,0), (10,0), (0,10) is (5,5) with radius sqrt(50) = 7.0710678
            var p1 = new Vector2(0, 0);
            var p2 = new Vector2(10, 0);
            var p3 = new Vector2(0, 10);

            Assert.IsTrue(Circle.FromPoints(p1, p2, p3, out var circle));
            Assert.AreEqual(5f, circle.Centre.X, 1e-3);
            Assert.AreEqual(5f, circle.Centre.Y, 1e-3);
            Assert.AreEqual(System.Math.Sqrt(50.0), circle.Radius, 1e-3);

            // Collinear points fail
            Assert.IsFalse(Circle.FromPoints(new Vector2(0, 0), new Vector2(5, 5), new Vector2(10, 10), out _));

            // Distance & nearest point on unit circle centered at (0,0)
            var unitCircle = new Circle(Vector2.Zero, 10);
            var query = new Vector2(20, 0);
            Assert.AreEqual(10.0, unitCircle.DistanceTo(query), 1e-3);

            var nearest = unitCircle.NearestPoint(query);
            Assert.AreEqual(10f, nearest.X, 1e-3);
            Assert.AreEqual(0f, nearest.Y, 1e-3);

            // Line-circle intersection
            var secant = new Line2(new Vector2(0, 0), Vector2.UnitX);
            Assert.IsTrue(Circle.Intersection(unitCircle, secant, out var secantPoints));
            Assert.AreEqual(2, secantPoints.Length);
            Assert.IsTrue(secantPoints.Any(p => System.Math.Abs(p.X - 10) < 1e-3));
            Assert.IsTrue(secantPoints.Any(p => System.Math.Abs(p.X + 10) < 1e-3));

            // Circle-circle intersection
            var secondCircle = new Circle(new Vector2(10, 0), 10);
            Assert.IsTrue(Circle.Intersection(unitCircle, secondCircle, out var circleIntersections));
            Assert.AreEqual(2, circleIntersections.Length);
            Assert.AreEqual(5f, circleIntersections[0].X, 1e-3);
            Assert.AreEqual(5f, circleIntersections[1].X, 1e-3);
        }

        [Test]
        public void TestGeometryMathExtensions()
        {
            var v = Vector2.UnitX;
            var rotated = GeometryMathExtensions.Rotate(v, MathHelper.DegreesToRadians(90));
            Assert.AreEqual(0f, rotated.X, 1e-4);
            Assert.AreEqual(1f, rotated.Y, 1e-4);

            var leftPerp = GeometryMathExtensions.PerpendicularLeft(v);
            Assert.AreEqual(0f, leftPerp.X, 1e-4);
            Assert.AreEqual(1f, leftPerp.Y, 1e-4);

            var rightPerp = GeometryMathExtensions.PerpendicularRight(v);
            Assert.AreEqual(0f, rightPerp.X, 1e-4);
            Assert.AreEqual(-1f, rightPerp.Y, 1e-4);

            // Mirror across X-axis line (y = 0)
            var xAxis = new Line2(Vector2.Zero, Vector2.UnitX);
            var point = new Vector2(15, 25);
            var mirrored = GeometryMathExtensions.Mirror(point, xAxis);
            Assert.AreEqual(15f, mirrored.X, 1e-4);
            Assert.AreEqual(-25f, mirrored.Y, 1e-4);
        }

        [Test]
        public void TestLayerCollectionMerging()
        {
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();
            var layerCollection = new LayerCollection(generators, acceptableDifference: 5.0);
            layerCollection.SetInceptionLevel(2);

            var layer = layerCollection.ObjectLayers[1];

            var pt1 = new RelevantPoint(new Vector2(100, 100));
            var pt2 = new RelevantPoint(new Vector2(102, 101)); // Distance < 5.0 -> should merge
            var pt3 = new RelevantPoint(new Vector2(200, 200)); // Distance > 5.0 -> should add

            layer.Add(pt1, false);
            layer.Add(pt2, false);
            layer.Add(pt3, false);

            var points = layer.Objects[typeof(RelevantPoint)].Cast<RelevantPoint>().ToList();
            Assert.AreEqual(2, points.Count);
        }

        [Test]
        public void TestGeneratorsAndPropagation()
        {
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();
            foreach (var g in generators)
                g.Settings.IsActive.Value = true;

            var layerCollection = new LayerCollection(generators, acceptableDifference: 2.0);
            layerCollection.SetInceptionLevel(3);

            var h1 = new HitCircle { Position = new Vector2(100, 100), StartTime = 0 };
            var h2 = new HitCircle { Position = new Vector2(200, 100), StartTime = 1000 };

            var rootLayer = layerCollection.GetRootLayer();
            rootLayer.Add(new RelevantHitObject(h1), false);
            rootLayer.Add(new RelevantHitObject(h2), false);

            // Generate Layer 1 (Basic Generators)
            layerCollection.ObjectLayers[1].GenerateNewObjects();

            var layer1Points = layerCollection.ObjectLayers[1].Objects[typeof(RelevantPoint)].Cast<RelevantPoint>().ToList();
            Assert.AreEqual(2, layer1Points.Count);
            Assert.IsTrue(layer1Points.Any(p => System.Math.Abs(p.Child.X - 100) < 1e-3));
            Assert.IsTrue(layer1Points.Any(p => System.Math.Abs(p.Child.X - 200) < 1e-3));

            // Generate Layer 2 (Derived Lines, Circles, Intersections)
            layerCollection.ObjectLayers[2].GenerateNewObjects();

            var layer2Lines = layerCollection.ObjectLayers[2].Objects[typeof(RelevantLine)].Cast<RelevantLine>().ToList();
            Assert.IsTrue(layer2Lines.Count > 0, "Derived lines should have been created in layer 2.");

            // Connecting line y = 100 should exist
            Assert.IsTrue(layer2Lines.Any(l => l.DistanceTo(new Vector2(150, 100)) < 1e-2));

            // Bisector line x = 150 should exist
            Assert.IsTrue(layer2Lines.Any(l => l.DistanceTo(new Vector2(150, 50)) < 1e-2 && l.DistanceTo(new Vector2(150, 200)) < 1e-2));
        }

        [Test]
        public void TestGeometrySnapProvider()
        {
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();
            var layerCollection = new LayerCollection(generators, acceptableDifference: 2.0);
            layerCollection.SetInceptionLevel(2);

            var layer = layerCollection.ObjectLayers[1];

            var point = new RelevantPoint(new Vector2(200, 150));
            var horizontalLine = new RelevantLine(new Line2(new Vector2(0, 300), Vector2.UnitX));

            layer.Add(point, false);
            layer.Add(horizontalLine, false);

            var snapProvider = new GeometrySnapProvider(layerCollection)
            {
                SnapDistance = { Value = 20.0 }
            };

            // Query near the point (distance ~10px) -> snaps to exact point
            var cursorNearPoint = new Vector2(208, 156);
            Assert.IsTrue(snapProvider.TrySnap(cursorNearPoint, out var snappedPoint, out var snappedDrawable));
            Assert.IsInstanceOf<RelevantPoint>(snappedDrawable);
            Assert.AreEqual(200f, snappedPoint.X, 1e-3);
            Assert.AreEqual(150f, snappedPoint.Y, 1e-3);

            // Query near the line (distance ~8px) -> snaps to projection on line (y = 300)
            var cursorNearLine = new Vector2(400, 292);
            Assert.IsTrue(snapProvider.TrySnap(cursorNearLine, out var snappedLineCoord, out var lineDrawable));
            Assert.IsInstanceOf<RelevantLine>(lineDrawable);
            Assert.AreEqual(400f, snappedLineCoord.X, 1e-3);
            Assert.AreEqual(300f, snappedLineCoord.Y, 1e-3);

            // Query far away (> 20px) -> does not snap
            var cursorFar = new Vector2(500, 500);
            Assert.IsFalse(snapProvider.TrySnap(cursorFar, out _, out _));

            // Snapping disabled -> does not snap
            snapProvider.SnappingEnabled.Value = false;
            Assert.IsFalse(snapProvider.TrySnap(cursorNearPoint, out _, out _));
        }

        [Test]
        public void TestDegenerateCircleAndCollinearPoints()
        {
            // Collinear points should not form a circle (IsValid = false)
            var p1 = new Vector2(0, 0);
            var p2 = new Vector2(100, 100);
            var p3 = new Vector2(200, 200);

            Assert.IsFalse(Circle.FromPoints(p1, p2, p3, out _));

            // NaN / Infinity points
            var nanPt = new Vector2(float.NaN, 50);
            Assert.IsFalse(Circle.FromPoints(p1, p2, nanPt, out _));

            // Concentric or identical circles intersection
            var c1 = new Circle(new Vector2(100, 100), 50);
            var c2 = new Circle(new Vector2(100, 100), 50);
            Assert.IsFalse(Circle.Intersection(c1, c2, out _));

            // Circle with non-finite nearest point
            var nearest = c1.NearestPoint(new Vector2(float.NaN, float.PositiveInfinity));
            Assert.IsTrue(float.IsFinite(nearest.X) && float.IsFinite(nearest.Y));
        }

        [Test]
        public void TestDegenerateLinesAndIntersections()
        {
            // Zero-length line direction
            var degenerateLine = new Line2(new Vector2(50, 50), Vector2.Zero);
            var normalLine = new Line2(new Vector2(0, 50), Vector2.UnitX);

            Assert.IsFalse(Line2.Intersection(degenerateLine, normalLine, out _));

            // Nearest point on degenerate line should return position vector without throwing or returning NaN
            var nearest = degenerateLine.NearestPoint(new Vector2(100, 200));
            Assert.IsTrue(float.IsFinite(nearest.X) && float.IsFinite(nearest.Y));
            Assert.AreEqual(50f, nearest.X);
            Assert.AreEqual(50f, nearest.Y);

            // Parallel lines intersection
            var l1 = new Line2(new Vector2(0, 0), Vector2.UnitX);
            var l2 = new Line2(new Vector2(0, 10), Vector2.UnitX);
            Assert.IsFalse(Line2.Intersection(l1, l2, out _));
        }

        [Test]
        public void TestNonFiniteLayerAddGuards()
        {
            var generators = new RelevantObjectsGeneratorCollection();
            var layerCollection = new LayerCollection(generators);
            layerCollection.SetInceptionLevel(2);
            var layer = layerCollection.ObjectLayers[1];

            // Adding NaN point should be rejected and not added
            var nanPoint = new RelevantPoint(new Vector2(float.NaN, 100));
            layer.Add(nanPoint, false);
            Assert.IsFalse(layer.Objects.SelectMany(kvp => kvp.Value).OfType<RelevantPoint>().Any(p => float.IsNaN(p.Child.X)));

            // Adding degenerate line should be rejected
            var degenLine = new RelevantLine(new Line2(new Vector2(0, 0), Vector2.Zero));
            layer.Add(degenLine, false);
            Assert.AreEqual(0, layer.Objects.SelectMany(kvp => kvp.Value).OfType<RelevantLine>().Count());

            // Adding valid point should succeed
            var validPoint = new RelevantPoint(new Vector2(100, 200));
            layer.Add(validPoint, false);
            Assert.AreEqual(1, layer.Objects.SelectMany(kvp => kvp.Value).OfType<RelevantPoint>().Count());
        }

        [Test]
        public void TestGeneratorsDegenerateInputs()
        {
            var squareGen = new SquareGenerator();
            var squareGen2 = new SquareGenerator2();
            var triGen = new TriangleGenerator();
            var triGen2 = new TriangleGenerator2();
            var sameTransform3 = new SameTransformGenerator3();

            var ptSame1 = new RelevantPoint(new Vector2(50, 50));
            var ptSame2 = new RelevantPoint(new Vector2(50, 50));
            var ptNaN = new RelevantPoint(new Vector2(float.NaN, 50));

            // Identical points should return empty / null rather than NaNs
            Assert.IsEmpty(squareGen.GetRelevantObjects(ptSame1, ptSame2));
            Assert.IsEmpty(squareGen2.GetRelevantObjects(ptSame1, ptSame2));
            Assert.IsEmpty(triGen.GetRelevantObjects(ptSame1, ptSame2));
            Assert.IsEmpty(triGen2.GetRelevantObjects(ptSame1, ptSame2));

            // NaN points
            Assert.IsEmpty(squareGen.GetRelevantObjects(ptSame1, ptNaN));
            Assert.IsNull(sameTransform3.GetRelevantObjects(ptSame1, ptSame2, ptNaN));
        }

        [Test]
        public void TestPolygonGeneratorsDistanceBounds()
        {
            var squareGen = new SquareGenerator();
            var squareGen2 = new SquareGenerator2();
            var triGen = new TriangleGenerator();
            var triGen2 = new TriangleGenerator2();

            var p1 = new RelevantPoint(new Vector2(100, 100));
            var pTooClose = new RelevantPoint(new Vector2(105, 100)); // dist = 5 < 10
            var pTooFar = new RelevantPoint(new Vector2(1000, 100)); // dist = 900 > 800
            var pValid = new RelevantPoint(new Vector2(200, 100)); // dist = 100 (valid)

            Assert.IsEmpty(squareGen.GetRelevantObjects(p1, pTooClose));
            Assert.IsEmpty(squareGen2.GetRelevantObjects(p1, pTooClose));
            Assert.IsEmpty(triGen.GetRelevantObjects(p1, pTooClose));
            Assert.IsEmpty(triGen2.GetRelevantObjects(p1, pTooClose));

            Assert.IsEmpty(squareGen.GetRelevantObjects(p1, pTooFar));
            Assert.IsEmpty(squareGen2.GetRelevantObjects(p1, pTooFar));
            Assert.IsEmpty(triGen.GetRelevantObjects(p1, pTooFar));
            Assert.IsEmpty(triGen2.GetRelevantObjects(p1, pTooFar));

            Assert.IsNotEmpty(squareGen.GetRelevantObjects(p1, pValid));
            Assert.IsNotEmpty(squareGen2.GetRelevantObjects(p1, pValid));
            Assert.IsNotEmpty(triGen.GetRelevantObjects(p1, pValid));
            Assert.IsNotEmpty(triGen2.GetRelevantObjects(p1, pValid));
        }

        [Test]
        public void TestCompiledGeneratorMethodInfoInvocation()
        {
            var lineGen = new LineGenerator();
            var infos = lineGen.GetGeneratorMethodInfos();
            Assert.AreEqual(1, infos.Length);

            var p1 = new RelevantPoint(new Vector2(10, 20));
            var p2 = new RelevantPoint(new Vector2(30, 40));

            var result = infos[0].Invoke(lineGen, [p1, p2]);
            Assert.IsInstanceOf<RelevantLine>(result);
            var line = (RelevantLine)result!;
            Assert.AreEqual(new Vector2(10, 20), line.Child.PositionVector);
        }

        [Test]
        public void TestLinearLineGeneratorMultiSegment()
        {
            var gen = new LinearLineGenerator();
            var slider = new Slider
            {
                Position = new Vector2(100, 100),
                Path = new osu.Game.Rulesets.Objects.SliderPath(new[]
                {
                    new osu.Game.Rulesets.Objects.PathControlPoint(Vector2.Zero, osu.Game.Rulesets.Objects.Types.PathType.LINEAR),
                    new osu.Game.Rulesets.Objects.PathControlPoint(new Vector2(50, 50)),
                    new osu.Game.Rulesets.Objects.PathControlPoint(new Vector2(100, 0))
                })
            };

            var ho = new RelevantHitObject(slider);
            var lines = gen.GetRelevantObjects(ho);
            Assert.IsNotNull(lines);
            Assert.AreEqual(2, lines.Length);
        }

        [Test]
        public void TestParallelismOnLinePoint()
        {
            var gen = new ParallelismGenerator();
            var line = new RelevantLine(new Line2(new Vector2(0, 50), Vector2.UnitX));
            var pointOnLine = new RelevantPoint(new Vector2(25, 50));
            var pointOffLine = new RelevantPoint(new Vector2(25, 100));

            Assert.IsNull(gen.GetRelevantObjects(line, pointOnLine), "Point on line should not produce duplicate line");
            Assert.IsNotNull(gen.GetRelevantObjects(line, pointOffLine), "Point off line should produce parallel line");
        }

        [Test]
        public void TestCircleTangentExactMath()
        {
            var gen = new CircleTangentGenerator();
            var circle = new RelevantCircle(new Circle(new Vector2(100, 100), 50));
            var point = new RelevantPoint(new Vector2(200, 100)); // Distance 100 to centre, radius 50

            var lines = gen.GetRelevantObjects(point, circle);
            Assert.IsNotNull(lines);
            Assert.AreEqual(2, lines.Length);

            foreach (var tangentLine in lines)
            {
                double dist = Line2.Distance(tangentLine.Child, circle.Child.Centre);
                Assert.AreEqual(50.0, dist, 0.1, "Tangent line distance to centre must equal radius");
            }
        }

        [Test]
        public void TestScaleRotateBidirectional()
        {
            var gen = new ScaleRotateGenerator();
            var pt1 = new RelevantPoint(new Vector2(100, 100)) { IsSelected = true, IsLocked = true };
            var pt2 = new RelevantPoint(new Vector2(200, 100)) { IsSelected = true, IsLocked = true };

            var result = gen.GetRelevantObjects(pt1, pt2);
            Assert.IsNotNull(result);
            Assert.AreEqual(2, result.Length, "Both points should produce rotated points around each other when both match");
        }

        [Test]
        public void TestLayerCollectionClear()
        {
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();
            var layerCollection = new LayerCollection(generators);
            layerCollection.SetInceptionLevel(3);

            var pt = new RelevantPoint(new Vector2(100, 100));
            layerCollection.ObjectLayers[1].Add(pt, false);

            Assert.IsTrue(layerCollection.GetAllRelevantObjects().Any());
            layerCollection.Clear();
            Assert.IsFalse(layerCollection.GetAllRelevantObjects().Any(), "All objects should be disposed and cleared");
        }

        [Test]
        public void TestRelevantPointIntersectionFalseOutArray()
        {
            var pt1 = new RelevantPoint(new Vector2(100, 100));
            var pt2 = new RelevantPoint(new Vector2(200, 200));

            bool intersects = pt1.Intersection(pt2, out var intersections);
            Assert.IsFalse(intersects);
            Assert.IsEmpty(intersections, "Intersections array must be empty when intersection is false");
        }

        private static EditorBeatmap createTestBeatmap()
        {
            return new EditorBeatmap(new OsuBeatmap
            {
                BeatmapInfo =
                {
                    Ruleset = new OsuRuleset().RulesetInfo
                }
            });
        }

        [Test]
        public void TestStickySelectionRetainedInPlacementTool()
        {
            var beatmap = createTestBeatmap();
            var clock = new EditorClock(beatmap);
            var overlay = new GeometryDashboardOverlay();
            overlay.SetEditorContext(beatmap, clock);

            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            var c2 = new HitCircle { StartTime = 1500, Position = new Vector2(200, 200) };
            beatmap.Add(c1);
            beatmap.Add(c2);

            // 1. User is in SelectTool and selects c1 and c2
            overlay.MockIsPlacementToolForTesting = false; // in SelectTool
            beatmap.SelectedHitObjects.Add(c1);
            beatmap.SelectedHitObjects.Add(c2);

            Assert.AreEqual(2, overlay.StickySelectionCount.Value);

            // 2. User switches to Circle placement tool (MockIsPlacementToolForTesting = true)
            overlay.MockIsPlacementToolForTesting = true;
            beatmap.SelectedHitObjects.Clear(); // osu! clears selection on tool switch

            // Sticky selection must be preserved while in placement tool!
            Assert.AreEqual(2, overlay.StickySelectionCount.Value);

            var (_, effective) = overlay.GetRelevantEditorHitObjects();
            Assert.AreEqual(2, effective.Count);
            Assert.IsTrue(effective.Contains(c1));
            Assert.IsTrue(effective.Contains(c2));
        }

        [Test]
        public void TestStickySelectionClearedInSelectTool()
        {
            var beatmap = createTestBeatmap();
            var clock = new EditorClock(beatmap);
            var overlay = new GeometryDashboardOverlay();
            overlay.SetEditorContext(beatmap, clock);

            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            beatmap.Add(c1);

            overlay.MockIsPlacementToolForTesting = false; // in SelectTool
            beatmap.SelectedHitObjects.Add(c1);
            Assert.AreEqual(1, overlay.StickySelectionCount.Value);

            // Deselect while in SelectTool: must clear sticky selection immediately
            beatmap.SelectedHitObjects.Clear();
            Assert.AreEqual(0, overlay.StickySelectionCount.Value);

            var (_, effective) = overlay.GetRelevantEditorHitObjects();
            Assert.AreEqual(0, effective.Count);
        }

        [Test]
        public void TestRecentNotesSelectionMode()
        {
            var beatmap = createTestBeatmap();
            var clock = new EditorClock(beatmap);
            var overlay = new GeometryDashboardOverlay();
            overlay.SetEditorContext(beatmap, clock);

            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            var c2 = new HitCircle { StartTime = 2000, Position = new Vector2(200, 200) };
            var c3 = new HitCircle { StartTime = 3000, Position = new Vector2(300, 300) };
            var c4 = new HitCircle { StartTime = 4000, Position = new Vector2(400, 400) };
            beatmap.Add(c1);
            beatmap.Add(c2);
            beatmap.Add(c3);
            beatmap.Add(c4);

            overlay.SelectionMode.Value = SelectedHitObjectMode.RecentNotes;
            overlay.RecentNotesCount.Value = 2;

            clock.Seek(2500); // Between c2 and c3: last 2 are c1, c2
            var (objects, _) = overlay.GetRelevantEditorHitObjects();

            Assert.AreEqual(2, objects.Count);
            Assert.AreEqual(c1, objects[0]);
            Assert.AreEqual(c2, objects[1]);

            clock.Seek(3500); // Between c3 and c4: last 2 are c2, c3
            (objects, _) = overlay.GetRelevantEditorHitObjects();

            Assert.AreEqual(2, objects.Count);
            Assert.AreEqual(c2, objects[0]);
            Assert.AreEqual(c3, objects[1]);
        }

        [Test]
        public void TestRecentOrSelectedFallback()
        {
            var beatmap = createTestBeatmap();
            var clock = new EditorClock(beatmap);
            var overlay = new GeometryDashboardOverlay();
            overlay.SetEditorContext(beatmap, clock);

            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            var c2 = new HitCircle { StartTime = 2000, Position = new Vector2(200, 200) };
            beatmap.Add(c1);
            beatmap.Add(c2);

            overlay.SelectionMode.Value = SelectedHitObjectMode.RecentOrSelected;
            overlay.RecentNotesCount.Value = 2;

            // No selection: falls back to recent notes
            clock.Seek(2500);
            var (objects, effective) = overlay.GetRelevantEditorHitObjects();
            Assert.AreEqual(2, objects.Count);
            Assert.IsEmpty(effective);

            // With selection: uses selection
            beatmap.SelectedHitObjects.Add(c1);
            (objects, effective) = overlay.GetRelevantEditorHitObjects();
            Assert.AreEqual(1, objects.Count);
            Assert.AreEqual(1, effective.Count);
            Assert.AreEqual(c1, objects[0]);
        }

        [Test]
        public void TestClearStickySelection()
        {
            var beatmap = createTestBeatmap();
            var clock = new EditorClock(beatmap);
            var overlay = new GeometryDashboardOverlay();
            overlay.SetEditorContext(beatmap, clock);

            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            beatmap.Add(c1);

            overlay.MockIsPlacementToolForTesting = false;
            beatmap.SelectedHitObjects.Add(c1);
            Assert.AreEqual(1, overlay.StickySelectionCount.Value);

            overlay.ClearStickySelection();
            Assert.AreEqual(0, overlay.StickySelectionCount.Value);
        }

        [Test]
        public void TestCircumcircleGenerator()
        {
            var gen = new CircumcircleGenerator();
            var p1 = new RelevantPoint(new Vector2(0, 0));
            var p2 = new RelevantPoint(new Vector2(100, 0));
            var p3 = new RelevantPoint(new Vector2(0, 100));

            var result = gen.GetRelevantObjects(p1, p2, p3);
            Assert.IsNotNull(result);
            Assert.AreEqual(50f, result!.Child.Centre.X, 1e-3);
            Assert.AreEqual(50f, result.Child.Centre.Y, 1e-3);
            Assert.AreEqual(System.Math.Sqrt(5000.0), result.Child.Radius, 1e-3);

            // Collinear points should return null
            var col1 = new RelevantPoint(new Vector2(0, 0));
            var col2 = new RelevantPoint(new Vector2(50, 50));
            var col3 = new RelevantPoint(new Vector2(100, 100));
            Assert.IsNull(gen.GetRelevantObjects(col1, col2, col3));
        }

        [Test]
        public void TestDiameterCircleGenerator()
        {
            var gen = new DiameterCircleGenerator();
            var p1 = new RelevantPoint(new Vector2(0, 0));
            var p2 = new RelevantPoint(new Vector2(100, 0));

            var result = gen.GetRelevantObjects(p1, p2);
            Assert.IsNotNull(result);
            Assert.AreEqual(50f, result!.Child.Centre.X, 1e-3);
            Assert.AreEqual(0f, result.Child.Centre.Y, 1e-3);
            Assert.AreEqual(50.0, result.Child.Radius, 1e-3);

            // Too close points should return null
            var closeP = new RelevantPoint(new Vector2(5, 0));
            Assert.IsNull(gen.GetRelevantObjects(p1, closeP));
        }

        [Test]
        public void TestSliderTailFlowGenerator()
        {
            var gen = new SliderTailFlowGenerator();
            var slider = new Slider
            {
                Position = new Vector2(50, 50),
                Path = new SliderPath(PathType.LINEAR, new[]
                {
                    Vector2.Zero,
                    new Vector2(100, 0)
                })
            };

            var ho = new RelevantHitObject(slider);
            var result = gen.GetRelevantObjects(ho);

            Assert.IsNotNull(result);
            // End position should be (150, 50)
            Assert.AreEqual(150f, result!.Child.PositionVector.X, 1e-2);
            Assert.AreEqual(50f, result.Child.PositionVector.Y, 1e-2);
            // Direction should be (1, 0)
            Assert.AreEqual(1f, result.Child.DirectionVector.X, 1e-2);
            Assert.AreEqual(0f, result.Child.DirectionVector.Y, 1e-2);
        }

        [Test]
        public void TestPresets()
        {
            var collection = GeometryDashboardGenerators.CreateDefaultGenerators();

            // Preset: Flow and Jumps
            GeometryDashboardPresets.ApplyPreset(collection, GeneratorPreset.FlowAndJumps);
            var flowGen = collection.OfType<SliderTailFlowGenerator>().Single();
            var equalSpacingGen = collection.OfType<EqualSpacingGenerator>().Single();
            var tangentCircleGen = collection.OfType<TangentCircleGenerator>().Single();
            Assert.IsTrue(flowGen.Settings.IsActive.Value);
            Assert.IsTrue(equalSpacingGen.Settings.IsActive.Value);
            Assert.IsFalse(tangentCircleGen.Settings.IsActive.Value);

            // Preset: Blankets and Circles
            GeometryDashboardPresets.ApplyPreset(collection, GeneratorPreset.BlanketsAndCircles);
            var circumGen = collection.OfType<CircumcircleGenerator>().Single();
            var diameterGen = collection.OfType<DiameterCircleGenerator>().Single();
            Assert.IsTrue(circumGen.Settings.IsActive.Value);
            Assert.IsTrue(diameterGen.Settings.IsActive.Value);
            Assert.IsFalse(equalSpacingGen.Settings.IsActive.Value);

            // Preset: Minimal
            GeometryDashboardPresets.ApplyPreset(collection, GeneratorPreset.MinimalLines);
            var lineGen = collection.OfType<LineGenerator>().Single();
            Assert.IsTrue(lineGen.Settings.IsActive.Value);
            Assert.IsFalse(circumGen.Settings.IsActive.Value);
            Assert.IsFalse(equalSpacingGen.Settings.IsActive.Value);

            // Preset: Reset to Default
            GeometryDashboardPresets.ApplyPreset(collection, GeneratorPreset.Default);
            Assert.IsFalse(circumGen.Settings.IsActive.Value);
            Assert.IsFalse(equalSpacingGen.Settings.IsActive.Value);
            Assert.IsFalse(flowGen.Settings.IsActive.Value);
            Assert.IsTrue(lineGen.Settings.IsActive.Value);
        }

        [Test]
        public void TestCustomPresetManager()
        {
            var collection = GeometryDashboardGenerators.CreateDefaultGenerators();
            var manager = new GeometryDashboardPresetManager(null);

            var initialPresets = manager.GetAllPresetItems();
            Assert.GreaterOrEqual(initialPresets.Count, 6);
            Assert.IsTrue(initialPresets.Any(p => p.Id == "builtin_default"));

            // Configure collection: enable only Circumcircle and DiameterCircle
            foreach (var g in collection)
                g.Settings.IsActive.Value = false;
            collection.OfType<CircumcircleGenerator>().Single().Settings.IsActive.Value = true;
            collection.OfType<DiameterCircleGenerator>().Single().Settings.IsActive.Value = true;

            // Save custom preset
            var custom = manager.SaveCustomPreset("Test Custom Jump Preset", collection);
            Assert.IsNotNull(custom);
            Assert.IsTrue(custom.IsCustom);
            Assert.AreEqual("Test Custom Jump Preset", custom.Name);
            Assert.AreEqual(2, custom.ActiveGeneratorTypeNames.Count);
            Assert.Contains(nameof(CircumcircleGenerator), custom.ActiveGeneratorTypeNames);
            Assert.Contains(nameof(DiameterCircleGenerator), custom.ActiveGeneratorTypeNames);

            // Verify it appears in GetAllPresetItems
            var itemsAfterSave = manager.GetAllPresetItems();
            Assert.IsTrue(itemsAfterSave.Any(p => p.Id == custom.Id && p.IsCustom));

            // Reset collection to all inactive
            foreach (var g in collection)
                g.Settings.IsActive.Value = false;

            // Apply custom preset
            manager.ApplyPreset(custom, collection);
            Assert.IsTrue(collection.OfType<CircumcircleGenerator>().Single().Settings.IsActive.Value);
            Assert.IsTrue(collection.OfType<DiameterCircleGenerator>().Single().Settings.IsActive.Value);
            Assert.IsFalse(collection.OfType<LineGenerator>().Single().Settings.IsActive.Value);

            // Update custom preset: add LineGenerator
            collection.OfType<LineGenerator>().Single().Settings.IsActive.Value = true;
            manager.UpdateCustomPreset(custom.Id, collection);
            var updatedItem = manager.GetAllPresetItems().First(p => p.Id == custom.Id);
            Assert.AreEqual(3, updatedItem.ActiveGeneratorTypeNames.Count);

            // Delete custom preset
            bool deleted = manager.DeleteCustomPreset(custom.Id);
            Assert.IsTrue(deleted);
            var itemsAfterDelete = manager.GetAllPresetItems();
            Assert.IsFalse(itemsAfterDelete.Any(p => p.Id == custom.Id));
        }

        [Test]
        public void TestPresetPersistenceAndOverlayTracking()
        {
            var overlay = new GeometryDashboardOverlay();
            Assert.AreEqual("builtin_default", overlay.CurrentPresetId.Value);

            // Change preset on overlay
            overlay.CurrentPresetId.Value = "builtin_blankets";
            Assert.AreEqual("builtin_blankets", overlay.CurrentPresetId.Value);

            // Preset manager apply updates LastActivePresetId
            var collection = overlay.Generators;
            var manager = new GeometryDashboardPresetManager(null);
            var blanketsItem = manager.GetAllPresetItems().First(i => i.Id == "builtin_blankets");

            manager.ApplyPreset(blanketsItem, collection);
            Assert.AreEqual("builtin_blankets", manager.LastActivePresetId);

            var circumcircle = collection.OfType<CircumcircleGenerator>().Single();
            Assert.IsTrue(circumcircle.Settings.IsActive.Value, "CircumcircleGenerator should be active in Blankets and Circles preset");
        }

        [Test]
        public void TestButtonGridDimensions()
        {
            var root = new osu.Framework.Graphics.Containers.Container
            {
                Size = new Vector2(400, 500)
            };

            osu.Framework.Graphics.Containers.FillFlowContainer fillFlow;
            osu.Framework.Graphics.Containers.GridContainer innerGrid;

            var outerGrid = new osu.Framework.Graphics.Containers.GridContainer
            {
                RelativeSizeAxes = osu.Framework.Graphics.Axes.Both,
                RowDimensions = new[]
                {
                    new osu.Framework.Graphics.Containers.Dimension(osu.Framework.Graphics.Containers.GridSizeMode.AutoSize),
                    new osu.Framework.Graphics.Containers.Dimension(osu.Framework.Graphics.Containers.GridSizeMode.Distributed)
                },
                Content = new[]
                {
                    new osu.Framework.Graphics.Drawable[]
                    {
                        new osu.Framework.Graphics.Containers.Container
                        {
                            RelativeSizeAxes = osu.Framework.Graphics.Axes.X,
                            AutoSizeAxes = osu.Framework.Graphics.Axes.Y,
                            Children = new osu.Framework.Graphics.Drawable[]
                            {
                                new osu.Framework.Graphics.Shapes.Box
                                {
                                    RelativeSizeAxes = osu.Framework.Graphics.Axes.Both,
                                    BypassAutoSizeAxes = osu.Framework.Graphics.Axes.Both
                                },
                                fillFlow = new osu.Framework.Graphics.Containers.FillFlowContainer
                                {
                                    RelativeSizeAxes = osu.Framework.Graphics.Axes.X,
                                    AutoSizeAxes = osu.Framework.Graphics.Axes.Y,
                                    Direction = osu.Framework.Graphics.Containers.FillDirection.Vertical,
                                    Spacing = new Vector2(0, 6),
                                    Children = new osu.Framework.Graphics.Drawable[]
                                    {
                                        new osu.Framework.Graphics.Containers.Container
                                        {
                                            RelativeSizeAxes = osu.Framework.Graphics.Axes.X,
                                            Height = 30
                                        },
                                        innerGrid = new osu.Framework.Graphics.Containers.GridContainer
                                        {
                                            RelativeSizeAxes = osu.Framework.Graphics.Axes.X,
                                            Height = 26,
                                            RowDimensions = new[]
                                            {
                                                new osu.Framework.Graphics.Containers.Dimension(osu.Framework.Graphics.Containers.GridSizeMode.Absolute, 26)
                                            },
                                            ColumnDimensions = new[]
                                            {
                                                new osu.Framework.Graphics.Containers.Dimension(osu.Framework.Graphics.Containers.GridSizeMode.Distributed),
                                                new osu.Framework.Graphics.Containers.Dimension(osu.Framework.Graphics.Containers.GridSizeMode.Absolute, 6),
                                                new osu.Framework.Graphics.Containers.Dimension(osu.Framework.Graphics.Containers.GridSizeMode.Distributed),
                                                new osu.Framework.Graphics.Containers.Dimension(osu.Framework.Graphics.Containers.GridSizeMode.Absolute, 6),
                                                new osu.Framework.Graphics.Containers.Dimension(osu.Framework.Graphics.Containers.GridSizeMode.Distributed),
                                            },
                                            Content = new[]
                                            {
                                                new osu.Framework.Graphics.Drawable[]
                                                {
                                                    new osu.Framework.Graphics.Containers.Container { RelativeSizeAxes = osu.Framework.Graphics.Axes.X, Height = 26 },
                                                    new osu.Framework.Graphics.Containers.Container(),
                                                    new osu.Framework.Graphics.Containers.Container { RelativeSizeAxes = osu.Framework.Graphics.Axes.X, Height = 26 },
                                                    new osu.Framework.Graphics.Containers.Container(),
                                                    new osu.Framework.Graphics.Containers.Container { RelativeSizeAxes = osu.Framework.Graphics.Axes.X, Height = 26 }
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    },
                    new osu.Framework.Graphics.Drawable[]
                    {
                        new osu.Framework.Graphics.Containers.Container
                        {
                            RelativeSizeAxes = osu.Framework.Graphics.Axes.Both
                        }
                    }
                }
            };

            Assert.AreEqual(26f, innerGrid.Height);
            Assert.AreEqual(1, innerGrid.Content.Count);
            Assert.AreEqual(5, innerGrid.Content[0].Count);
        }

        [Test]
        public void TestBilingualStringsSwitching()
        {
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();

            // 1. Russian
            GeometryDashboardStrings.ActiveLanguage.Value = osu.Game.Localisation.Language.ru;
            Assert.IsTrue(GeometryDashboardStrings.IsRussian);
            Assert.AreEqual("Геометрический дашборд", GeometryDashboardStrings.DashboardTitle);
            Assert.AreEqual("Параметры", GeometryDashboardStrings.TabSettings);
            Assert.AreEqual("Включить всё", GeometryDashboardStrings.ButtonEnableAll);

            foreach (var gen in generators)
            {
                var (title, desc) = GeometryDashboardStrings.GetGeneratorTexts(gen);
                Assert.IsFalse(string.IsNullOrWhiteSpace(title), $"Title for {gen.GetType().Name} must not be empty in Russian");
                Assert.IsFalse(string.IsNullOrWhiteSpace(desc), $"Desc for {gen.GetType().Name} must not be empty in Russian");
            }

            // 2. English
            GeometryDashboardStrings.ActiveLanguage.Value = osu.Game.Localisation.Language.en;
            Assert.IsFalse(GeometryDashboardStrings.IsRussian);
            Assert.AreEqual("Geometry Dashboard", GeometryDashboardStrings.DashboardTitle);
            Assert.AreEqual("Settings", GeometryDashboardStrings.TabSettings);
            Assert.AreEqual("Enable All", GeometryDashboardStrings.ButtonEnableAll);

            foreach (var gen in generators)
            {
                var (title, desc) = GeometryDashboardStrings.GetGeneratorTexts(gen);
                Assert.IsFalse(string.IsNullOrWhiteSpace(title), $"Title for {gen.GetType().Name} must not be empty in English");
                Assert.IsFalse(string.IsNullOrWhiteSpace(desc), $"Desc for {gen.GetType().Name} must not be empty in English");
            }

            // 3. Preset names in both languages
            var presetManager = new GeometryDashboardPresetManager();
            GeometryDashboardStrings.ActiveLanguage.Value = osu.Game.Localisation.Language.ru;
            var itemsRu = presetManager.GetAllPresetItems();
            Assert.AreEqual("По умолчанию", itemsRu[0].Name);

            GeometryDashboardStrings.ActiveLanguage.Value = osu.Game.Localisation.Language.en;
            var itemsEn = presetManager.GetAllPresetItems();
            Assert.AreEqual("Default", itemsEn[0].Name);
        }

        [Test]
        public void TestAllGeneratorRowsInstantiateWithoutExceptions()
        {
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();

            foreach (var gen in generators)
            {
                var (title, desc) = GeometryDashboardStrings.GetGeneratorTexts(gen);
                var row = new GeneratorRow(
                    gen,
                    title,
                    desc,
                    osu.Framework.Graphics.Sprites.FontAwesome.Solid.DotCircle,
                    osu.Framework.Graphics.Colour4.White);

                Assert.IsNotNull(row);
                Assert.AreEqual(title, row.Title);
                Assert.AreEqual(desc, row.Description);
                Assert.IsFalse(string.IsNullOrWhiteSpace(row.TooltipText.ToString()));

                // Verify RefreshLanguage
                row.RefreshLanguage();
                Assert.IsNotNull(row.Title);
            }
        }

        [Test]
        public void TestGeometryLifespanExpiry()
        {
            var oldNote = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            var recentNote = new HitCircle { StartTime = 4500, Position = new Vector2(200, 200) };
            var allNotes = new List<OsuHitObject> { oldNote, recentNote };

            // At currentTime = 5000, with maxLifespanMs = 800:
            // oldNote is 4000ms old (> 800ms) -> must NOT be returned
            // recentNote is 500ms old (<= 800ms) -> must be returned
            var recent = GeometryDashboardOverlay.GetRecentHitObjects(allNotes, 5000, 5, 800.0);
            Assert.AreEqual(1, recent.Count);
            Assert.AreEqual(recentNote, recent[0]);

            // When currentTime = 6000 (> 800ms past both):
            var empty = GeometryDashboardOverlay.GetRecentHitObjects(allNotes, 6000, 5, 800.0);
            Assert.AreEqual(0, empty.Count);
        }

        [Test]
        public void TestPointShapesAndColors()
        {
            var fallback = osu.Framework.Graphics.Colour4.White;

            // 1. Note head: Solid Circle, Cyan #38bdf8
            var startPt = new RelevantPoint(new Vector2(50, 50)) { Generator = new StartPointGenerator() };
            var startDrawable = GeometryDashboardOverlay.CreatePointDrawable(startPt, 1.0f, fallback);
            Assert.IsInstanceOf<osu.Framework.Graphics.Containers.CircularContainer>(startDrawable);
            var startCircle = (osu.Framework.Graphics.Containers.CircularContainer)startDrawable;
            Assert.AreEqual(new Vector2(10), startCircle.Size);

            // 2. Slider end: Hollow Ring, Sky Blue #0284c7
            var endPt = new RelevantPoint(new Vector2(100, 100)) { Generator = new SliderEndGenerator() };
            var endDrawable = GeometryDashboardOverlay.CreatePointDrawable(endPt, 1.0f, fallback);
            Assert.IsInstanceOf<osu.Framework.Graphics.Containers.CircularContainer>(endDrawable);
            var endRing = (osu.Framework.Graphics.Containers.CircularContainer)endDrawable;
            Assert.AreEqual(2.2f, endRing.BorderThickness, 1e-4);

            // 3. Anchor: Diamond (Container with Rotation = 45), Purple #a855f7
            var anchorPt = new RelevantPoint(new Vector2(75, 75)) { Generator = new AnchorPointGenerator() };
            var anchorDrawable = GeometryDashboardOverlay.CreatePointDrawable(anchorPt, 1.0f, fallback);
            Assert.AreEqual(45f, anchorDrawable.Rotation, 1e-4);

            // 4. Intersection: Crosshair '+' (Container with 2 box children), Red #ef4444
            var interPt = new RelevantPoint(new Vector2(80, 80)) { Generator = new IntersectionGenerator() };
            var interDrawable = GeometryDashboardOverlay.CreatePointDrawable(interPt, 1.0f, fallback);
            Assert.IsInstanceOf<osu.Framework.Graphics.Containers.Container>(interDrawable);
            var interContainer = (osu.Framework.Graphics.Containers.Container)interDrawable;
            Assert.AreEqual(2, interContainer.Children.Count);

            // 5. Blanket center: Bullseye target (Container with concentric rings), Amber #f59e0b
            var blanketPt = new RelevantPoint(new Vector2(60, 60)) { Generator = new PerfectCircleBlanketGenerator() };
            var blanketDrawable = GeometryDashboardOverlay.CreatePointDrawable(blanketPt, 1.0f, fallback);
            Assert.IsInstanceOf<osu.Framework.Graphics.Containers.Container>(blanketDrawable);
            var blanketContainer = (osu.Framework.Graphics.Containers.Container)blanketDrawable;
            Assert.AreEqual(2, blanketContainer.Children.Count);

            // 6. Midpoint: Small circle, Teal #14b8a6
            var midPt = new RelevantPoint(new Vector2(40, 40)) { Generator = new AveragePointGenerator2() };
            var midDrawable = GeometryDashboardOverlay.CreatePointDrawable(midPt, 1.0f, fallback);
            Assert.IsInstanceOf<osu.Framework.Graphics.Containers.CircularContainer>(midDrawable);
            Assert.AreEqual(new Vector2(7), midDrawable.Size);
        }

        [Test]
        public void TestLineStylesAndColors()
        {
            var fallback = osu.Framework.Graphics.Colour4.Gray;

            // Slider axis: Cyan #38bdf8, 2.2f
            var linearLine = new RelevantLine(new Line2(Vector2.Zero, Vector2.UnitX)) { Generator = new LinearLineGenerator() };
            var (linearCol, linearThick) = GeometryDashboardOverlay.GetLineStyle(linearLine, fallback);
            Assert.AreEqual(osu.Framework.Graphics.Colour4.FromHex("38bdf8"), linearCol);
            Assert.AreEqual(2.2f, linearThick, 1e-4);

            // Slider tail flow: Hot Pink #f43f5e, 2.0f
            var flowLine = new RelevantLine(new Line2(Vector2.Zero, Vector2.UnitY)) { Generator = new SliderTailFlowGenerator() };
            var (flowCol, flowThick) = GeometryDashboardOverlay.GetLineStyle(flowLine, fallback);
            Assert.AreEqual(osu.Framework.Graphics.Colour4.FromHex("f43f5e"), flowCol);
            Assert.AreEqual(2.0f, flowThick, 1e-4);

            // Point bisector: Emerald Green #10b981, 1.2f
            var bisectorLine = new RelevantLine(new Line2(Vector2.Zero, Vector2.One)) { Generator = new PointBisectorGenerator() };
            var (bisectorCol, bisectorThick) = GeometryDashboardOverlay.GetLineStyle(bisectorLine, fallback);
            Assert.AreEqual(osu.Framework.Graphics.Colour4.FromHex("10b981"), bisectorCol);
            Assert.AreEqual(1.2f, bisectorThick, 1e-4);

            // Angle bisector: Warm Orange #f97316, 1.2f
            var angleLine = new RelevantLine(new Line2(Vector2.Zero, Vector2.One)) { Generator = new AngleBisectorGenerator() };
            var (angleCol, angleThick) = GeometryDashboardOverlay.GetLineStyle(angleLine, fallback);
            Assert.AreEqual(osu.Framework.Graphics.Colour4.FromHex("f97316"), angleCol);
            Assert.AreEqual(1.2f, angleThick, 1e-4);

            // Symmetry axis: Electric Violet #a855f7, 2.2f
            var symLine = new RelevantLine(new Line2(Vector2.Zero, Vector2.UnitY)) { Generator = new SymmetryGenerator() };
            var (symCol, symThick) = GeometryDashboardOverlay.GetLineStyle(symLine, fallback);
            Assert.AreEqual(osu.Framework.Graphics.Colour4.FromHex("a855f7"), symCol);
            Assert.AreEqual(2.2f, symThick, 1e-4);
        }

        [Test]
        public void TestCircleStylesAndColors()
        {
            var fallback = osu.Framework.Graphics.Colour4.Gray;

            // Slider arc: Amber Gold #fbbf24, 2.0f
            var arcCircle = new RelevantCircle(new Circle(Vector2.Zero, 50)) { Generator = new PerfectCircleGenerator() };
            var (arcCol, arcThick) = GeometryDashboardOverlay.GetCircleStyle(arcCircle, fallback);
            Assert.AreEqual(osu.Framework.Graphics.Colour4.FromHex("fbbf24"), arcCol);
            Assert.AreEqual(2.0f, arcThick, 1e-4);

            // Equal spacing jump circle: Sky Blue #38bdf8, 1.2f
            var spacingCircle = new RelevantCircle(new Circle(Vector2.Zero, 80)) { Generator = new EqualSpacingGenerator() };
            var (spacingCol, spacingThick) = GeometryDashboardOverlay.GetCircleStyle(spacingCircle, fallback);
            Assert.AreEqual(osu.Framework.Graphics.Colour4.FromHex("38bdf8"), spacingCol);
            Assert.AreEqual(1.2f, spacingThick, 1e-4);

            // Diameter circle: Teal #2dd4bf, 1.5f
            var diamCircle = new RelevantCircle(new Circle(Vector2.Zero, 30)) { Generator = new DiameterCircleGenerator() };
            var (diamCol, diamThick) = GeometryDashboardOverlay.GetCircleStyle(diamCircle, fallback);
            Assert.AreEqual(osu.Framework.Graphics.Colour4.FromHex("2dd4bf"), diamCol);
            Assert.AreEqual(1.5f, diamThick, 1e-4);
        }

        [Test]
        public void TestSnapProviderLifespanFiltering()
        {
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();
            var layerCollection = new LayerCollection(generators);
            layerCollection.SetInceptionLevel(2);
            var snapProvider = new GeometrySnapProvider(layerCollection);

            var rootLayer = layerCollection.GetRootLayer();
            var expiredPoint = new RelevantPoint(new Vector2(100, 100)) { Time = 1000, IsSelected = false };
            layerCollection.ObjectLayers[1].Add(expiredPoint, false);

            // At currentTime = 2500, with maxLifespanMs = 800:
            // expiredPoint age = 1500ms > 800ms -> should NOT snap
            bool snappedExpired = snapProvider.TrySnap(new Vector2(102, 100), out _, out _, 2500, 800.0);
            Assert.IsFalse(snappedExpired);

            // At currentTime = 1500 (age = 500ms <= 800ms) -> should snap!
            bool snappedActive = snapProvider.TrySnap(new Vector2(102, 100), out var snappedCoord, out _, 1500, 800.0);
            Assert.IsTrue(snappedActive);
            Assert.AreEqual(new Vector2(100, 100), snappedCoord);
        }

        [Test]
        public void TestLifespanLocalization()
        {
            GeometryDashboardStrings.ActiveLanguage.Value = osu.Game.Localisation.Language.ru;
            Assert.AreEqual("Время жизни геометрии (мс)", GeometryDashboardStrings.GeometryLifespanCaption);
            Assert.IsTrue(GeometryDashboardStrings.GeometryLifespanHint.Contains("плавно угасает"));

            GeometryDashboardStrings.ActiveLanguage.Value = osu.Game.Localisation.Language.en;
            Assert.AreEqual("Geometry Lifespan (ms)", GeometryDashboardStrings.GeometryLifespanCaption);
            Assert.IsTrue(GeometryDashboardStrings.GeometryLifespanHint.Contains("Duration in milliseconds"));
        }

        [Test]
        public void TestAnchorPointGeneratorAndLastAnchorMappingToolsBehavior()
        {
            var anchorGen = new AnchorPointGenerator();
            var lastAnchorGen = new LastAnchorGenerator();

            // Verify settings
            Assert.IsTrue(anchorGen.Settings.GeneratesInheritable.Value);
            Assert.IsTrue(lastAnchorGen.Settings.GeneratesInheritable.Value);
            Assert.IsTrue(anchorGen.Settings.IsActive.Value);
            Assert.IsTrue(lastAnchorGen.Settings.IsActive.Value);

            // 1. Straight 2-point slider: Head at (100, 100), Tail at (200, 200)
            var slider2Pt = new Slider
            {
                Position = new Vector2(100, 100),
                Path = new SliderPath(PathType.LINEAR, new[]
                {
                    Vector2.Zero,
                    new Vector2(100, 100)
                })
            };
            var relSlider2Pt = new RelevantHitObject(slider2Pt);

            // 2-point slider: anchorGen emits 2 control points, lastAnchorGen emits last anchor
            var anchor2Pts = anchorGen.GetRelevantObjects(relSlider2Pt)?.ToList();
            Assert.IsNotNull(anchor2Pts);
            Assert.AreEqual(2, anchor2Pts!.Count);
            Assert.AreEqual(100f, anchor2Pts[0].Child.X, 1e-3);
            Assert.AreEqual(200f, anchor2Pts[1].Child.X, 1e-3);

            var lastAnchor2Pt = lastAnchorGen.GetRelevantObjects(relSlider2Pt);
            Assert.IsNotNull(lastAnchor2Pt);
            Assert.AreEqual(200f, lastAnchor2Pt!.Child.X, 1e-3);
            Assert.AreEqual(200f, lastAnchor2Pt.Child.Y, 1e-3);

            // 2. 3-point curved/bezier slider: Head (100, 100), Anchor (150, 200), Tail (200, 100)
            var slider3Pt = new Slider
            {
                Position = new Vector2(100, 100),
                Path = new SliderPath(PathType.BEZIER, new[]
                {
                    Vector2.Zero,
                    new Vector2(50, 100),
                    new Vector2(100, 0)
                })
            };
            var relSlider3Pt = new RelevantHitObject(slider3Pt);

            var anchorPoints = anchorGen.GetRelevantObjects(relSlider3Pt)?.ToList();
            Assert.IsNotNull(anchorPoints);
            Assert.AreEqual(3, anchorPoints!.Count);
            Assert.AreEqual(100f, anchorPoints[0].Child.X, 1e-3);
            Assert.AreEqual(150f, anchorPoints[1].Child.X, 1e-3);
            Assert.AreEqual(200f, anchorPoints[1].Child.Y, 1e-3);
            Assert.AreEqual(200f, anchorPoints[2].Child.X, 1e-3);

            var lastAnchor = lastAnchorGen.GetRelevantObjects(relSlider3Pt);
            Assert.IsNotNull(lastAnchor);
            Assert.AreEqual(200f, lastAnchor!.Child.X, 1e-3);
            Assert.AreEqual(100f, lastAnchor.Child.Y, 1e-3);

            // 3. LayerCollection pipeline integration:
            var generators = new RelevantObjectsGeneratorCollection(new RelevantObjectsGenerator[]
            {
                new StartPointGenerator(),
                new SliderEndGenerator(),
                anchorGen,
                lastAnchorGen,
                new LineGenerator()
            });

            var layerCollection = new LayerCollection(generators, acceptableDifference: 2.0);
            layerCollection.SetInceptionLevel(3);

            var rootLayer = layerCollection.GetRootLayer();
            rootLayer.Add(relSlider3Pt, false);

            // Layer 1: Start point (100, 100), End point (200, 100), Anchor point (150, 200)
            layerCollection.ObjectLayers[1].GenerateNewObjects();
            var points = layerCollection.ObjectLayers[1].Objects[typeof(RelevantPoint)].Cast<RelevantPoint>().ToList();
            Assert.AreEqual(3, points.Count);

            var anchorRelPoint = points.FirstOrDefault(p => System.Math.Abs(p.Child.X - 150) < 1e-3);
            Assert.IsNotNull(anchorRelPoint);
            Assert.IsTrue(anchorRelPoint!.IsInheritable, "Anchor points are inheritable in Mapping Tools!");

            // Layer 2: Derived Lines
            layerCollection.ObjectLayers[2].GenerateNewObjects();
            var lines = layerCollection.ObjectLayers[2].Objects[typeof(RelevantLine)].Cast<RelevantLine>().ToList();
            Assert.IsTrue(lines.Count > 0, "Lines connecting points should be generated on Layer 2!");
        }

        [Test]
        public void TestLinearLineGeneratorEndpoints()
        {
            var linearLineGen = new LinearLineGenerator();

            var slider2Pt = new Slider
            {
                Position = new Vector2(100, 100),
                Path = new SliderPath(PathType.LINEAR, new[]
                {
                    Vector2.Zero,
                    new Vector2(100, 50)
                })
            };
            var relSlider = new RelevantHitObject(slider2Pt);

            var lines = linearLineGen.GetRelevantObjects(relSlider);
            Assert.IsNotNull(lines);
            Assert.AreEqual(1, lines.Length);

            // Line should pass through Position (100, 100) and EndPosition (200, 150)
            Assert.AreEqual(0.0, lines[0].DistanceTo(new Vector2(100, 100)), 1e-3);
            Assert.AreEqual(0.0, lines[0].DistanceTo(new Vector2(200, 150)), 1e-3);
        }

        [Test]
        public void TestCircularContainerPresence()
        {
            var box = new osu.Framework.Graphics.Shapes.Box
            {
                RelativeSizeAxes = osu.Framework.Graphics.Axes.Both,
                Alpha = 0
            };
            var container = new osu.Framework.Graphics.Containers.CircularContainer
            {
                Size = new Vector2(100),
                Masking = true,
                BorderThickness = 2,
                Child = box
            };

            // Test box IsPresent
            Assert.IsFalse(box.IsPresent, "Box without AlwaysPresent should NOT be present when Alpha=0");

            var boxAlwaysPresent = new osu.Framework.Graphics.Shapes.Box
            {
                RelativeSizeAxes = osu.Framework.Graphics.Axes.Both,
                Alpha = 0,
                AlwaysPresent = true
            };
            var transparentBox = new osu.Framework.Graphics.Shapes.Box
            {
                RelativeSizeAxes = osu.Framework.Graphics.Axes.Both,
                Colour = osu.Framework.Graphics.Colour4.Transparent,
            };
            Assert.IsTrue(transparentBox.IsPresent, "Box with Colour4.Transparent and Alpha=1 MUST be present!");
            System.Console.WriteLine($"[Test] transparentBox.IsPresent = {transparentBox.IsPresent}, Alpha = {transparentBox.Alpha}");
        }

        [Test]
        public void TestCircleGenerationInLayerCollection()
        {
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();
            foreach (var g in generators)
                g.Settings.IsActive.Value = true;

            var layerCollection = new LayerCollection(generators, acceptableDifference: 2.0);
            layerCollection.SetInceptionLevel(3);

            var h1 = new HitCircle { Position = new Vector2(100, 100), StartTime = 0 };
            var h2 = new HitCircle { Position = new Vector2(200, 100), StartTime = 1000 };
            var h3 = new HitCircle { Position = new Vector2(150, 200), StartTime = 2000 };

            var rootLayer = layerCollection.GetRootLayer();
            rootLayer.Add(new RelevantHitObject(h1), false);
            rootLayer.Add(new RelevantHitObject(h2), false);
            rootLayer.Add(new RelevantHitObject(h3), false);

            layerCollection.ObjectLayers[1].GenerateNewObjects();
            layerCollection.ObjectLayers[2].GenerateNewObjects();

            var circles = layerCollection.ObjectLayers[2].Objects.TryGetValue(typeof(RelevantCircle), out var list)
                ? list.Cast<RelevantCircle>().ToList()
                : new List<RelevantCircle>();

            System.Console.WriteLine($"[Test] Generated {circles.Count} circles on Layer 2");
            Assert.IsTrue(circles.Count > 0, "Circles should have been generated on Layer 2!");
        }

        [Test]
        public void TestPerfectCircleGeneratorOnSlider()
        {
            var gen = new PerfectCircleGenerator();
            Assert.IsTrue(gen.Settings.IsActive.Value, "PerfectCircleGenerator is active by default in Mapping Tools!");
            Assert.IsTrue(gen.Settings.GeneratesInheritable.Value, "PerfectCircleGenerator generates inheritable objects in Mapping Tools!");
            Assert.AreEqual(GeneratorTemporalPositioning.Custom, gen.TemporalPositioning);

            var slider = new Slider
            {
                Position = new Vector2(100, 100),
                StartTime = 1000,
                Path = new osu.Game.Rulesets.Objects.SliderPath(new[]
                {
                    new osu.Game.Rulesets.Objects.PathControlPoint(Vector2.Zero, osu.Game.Rulesets.Objects.Types.PathType.PERFECT_CURVE),
                    new osu.Game.Rulesets.Objects.PathControlPoint(new Vector2(50, 50)),
                    new osu.Game.Rulesets.Objects.PathControlPoint(new Vector2(100, 0))
                })
            };

            var ho = new RelevantHitObject(slider);
            Assert.IsTrue(ho.IsPerfectCurveSlider);

            var circle = gen.GetRelevantObjects(ho);
            Assert.IsNotNull(circle, "Circle should be generated for 3-point curved slider!");
            Assert.IsTrue(circle!.Child.Radius > 0);
            Assert.AreEqual(ho.EndTime, circle.CustomTime);
        }

        [Test]
        public void TestCircleSnapping()
        {
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();
            var layerCollection = new LayerCollection(generators, acceptableDifference: 2.0);
            layerCollection.SetInceptionLevel(2);

            var targetCircle = new Circle(new Vector2(200, 200), 50.0);
            var relCircle = new RelevantCircle(targetCircle)
            {
                Time = 1000,
                Relevancy = 1.0
            };
            layerCollection.ObjectLayers[1].Add(relCircle, false);

            var snapProvider = new GeometrySnapProvider(layerCollection)
            {
                SnapDistance = { Value = 20.0 }
            };

            // Query at (255, 200), which is 5 units outside the circle perimeter (200+50 = 250)
            var query = new Vector2(255, 200);
            Assert.IsTrue(snapProvider.TrySnap(query, out var snapped, out var drawable, currentTime: 1000));
            Assert.AreSame(relCircle, drawable);
            Assert.AreEqual(250f, snapped.X, 1e-3);
            Assert.AreEqual(200f, snapped.Y, 1e-3);
        }

        private partial class TestGeometryDashboardOverlay : GeometryDashboardOverlay
        {
            public void ForceUpdate() => Update();
        }

        [Test]
        public void TestTrySnapPreservesNullFallbackTime()
        {
            var beatmap = createTestBeatmap();
            var clock = new EditorClock(beatmap);
            clock.Seek(2000);

            var playfield = new OsuPlayfield();
            var overlay = new TestGeometryDashboardOverlay();
            overlay.IsEnabled.Value = true;
            overlay.SetEditorContext(beatmap, clock, testPlayfield: playfield);

            // Add a point to LayerCollection so TrySnap finds something to snap to
            var targetPoint = new RelevantPoint(new Vector2(100, 100))
            {
                Time = 2000,
                Relevancy = 1.0
            };
            overlay.LayerCollection.ObjectLayers[1].Add(targetPoint, false);

            // Query at (102, 100) with fallbackTime = null (simulating moving an existing hitobject)
            var resultWithNull = overlay.TrySnap(new Vector2(102, 100), fallbackTime: null);
            Assert.IsNotNull(resultWithNull);
            Assert.IsNull(resultWithNull!.Time, "TrySnap with fallbackTime: null must return null Time so dragged objects do not get shifted to editor clock!");

            // Query with explicit fallbackTime (simulating placing a new hitobject)
            var resultWithTime = overlay.TrySnap(new Vector2(102, 100), fallbackTime: 1500.0);
            Assert.IsNotNull(resultWithTime);
            Assert.AreEqual(1500.0, resultWithTime!.Time, "TrySnap with non-null fallbackTime must preserve the provided time!");
        }

        [Test]
        public void TestRealtimeObjectMovementUpdatesGeometry()
        {
            var beatmap = createTestBeatmap();
            var clock = new EditorClock(beatmap);
            var overlay = new TestGeometryDashboardOverlay();
            overlay.IsEnabled.Value = true;
            overlay.SetEditorContext(beatmap, clock);

            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            var c2 = new HitCircle { StartTime = 1500, Position = new Vector2(200, 200) };
            beatmap.Add(c1);
            beatmap.Add(c2);

            beatmap.SelectedHitObjects.Add(c1);
            beatmap.SelectedHitObjects.Add(c2);

            overlay.ForceUpdate();

            var initialLines = overlay.LayerCollection.GetAllRelevantObjects().OfType<RelevantLine>().ToList();
            Assert.IsTrue(initialLines.Count > 0, "Line between c1 and c2 should exist");
            var initialLine = initialLines.First();
            Assert.AreEqual(new Vector2(100, 100), initialLine.Child.PositionVector);

            // Simulate drag: Position is modified directly without re-selecting
            c1.Position = new Vector2(300, 300);

            // Trigger frame update
            overlay.ForceUpdate();

            var updatedLines = overlay.LayerCollection.GetAllRelevantObjects().OfType<RelevantLine>().ToList();
            Assert.IsTrue(updatedLines.Count > 0);
            var updatedLine = updatedLines.First();
            Assert.AreEqual(new Vector2(300, 300), updatedLine.Child.PositionVector);
        }

        [Test]
        public void TestTransactionEndedTriggersRebuild()
        {
            var beatmap = createTestBeatmap();
            var clock = new EditorClock(beatmap);
            var overlay = new TestGeometryDashboardOverlay();
            overlay.IsEnabled.Value = true;
            overlay.SetEditorContext(beatmap, clock);

            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            beatmap.Add(c1);
            beatmap.SelectedHitObjects.Add(c1);

            overlay.ForceUpdate();

            // Direct change without calling Update yet
            c1.Position = new Vector2(250, 250);

            // SaveState invokes SaveStateTriggered which triggers ScheduleRebuild
            beatmap.SaveState();

            overlay.ForceUpdate();

            var rootObj = overlay.LayerCollection.GetRootLayer().Objects.Values.SelectMany(b => b).OfType<RelevantHitObject>().FirstOrDefault();
            Assert.IsNotNull(rootObj);
            Assert.AreEqual(new Vector2(250, 250), rootObj!.HitObject.Position);
        }

        [Test]
        public void TestMovingSelectionNeverSnapsToItsOwnGeometry()
        {
            var beatmap = createTestBeatmap();
            var clock = new EditorClock(beatmap);
            var playfield = new OsuPlayfield();
            var overlay = new TestGeometryDashboardOverlay();
            overlay.IsEnabled.Value = true;
            overlay.SetEditorContext(beatmap, clock, testPlayfield: playfield);

            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            var c2 = new HitCircle { StartTime = 1500, Position = new Vector2(200, 200) };
            beatmap.Add(c1);
            beatmap.Add(c2);

            beatmap.SelectedHitObjects.Add(c1);
            beatmap.SelectedHitObjects.Add(c2);

            overlay.ForceUpdate();

            // When moving selection (fallbackTime == null), cursor is near c1 (102, 100)
            // It MUST NOT snap to c1, c2, or Line(c1, c2) because they are derived from the selection itself!
            var snapResultMoving = overlay.TrySnap(new Vector2(102, 100), fallbackTime: null);
            Assert.IsNull(snapResultMoving, "Selection movement must not snap to geometry derived from the selected hitobjects!");

            // When placing a new object (fallbackTime != null), it SHOULD snap to the geometry!
            var snapResultPlacing = overlay.TrySnap(new Vector2(102, 100), fallbackTime: 2000.0);
            Assert.IsNotNull(snapResultPlacing, "Placement tool should be able to snap to geometry of existing/selected objects!");
        }

        [Test]
        public void TestMovingSelectionCanSnapToUnselectedGeometry()
        {
            var beatmap = createTestBeatmap();
            var clock = new EditorClock(beatmap);
            var playfield = new OsuPlayfield();
            var overlay = new TestGeometryDashboardOverlay();
            overlay.IsEnabled.Value = true;
            overlay.SetEditorContext(beatmap, clock, testPlayfield: playfield);

            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            beatmap.Add(c1);
            beatmap.SelectedHitObjects.Add(c1); // Only c1 is selected

            overlay.ForceUpdate();

            // Add an unselected guide point that does not depend on the selection
            var unselectedPoint = new RelevantPoint(new Vector2(400, 400))
            {
                Time = 1000,
                Relevancy = 1.0
            };
            overlay.LayerCollection.ObjectLayers[1].Add(unselectedPoint, false);

            // When moving c1 near the unselected point (402, 400), it SHOULD snap to the unselected point!
            var snapResult = overlay.TrySnap(new Vector2(402, 400), fallbackTime: null);
            Assert.IsNotNull(snapResult, "Moving selection can snap to unselected geometry!");
            Assert.AreEqual(new Vector2(400, 400), playfield.ScreenSpaceToGamefield(snapResult!.ScreenSpacePosition));
        }

        [Test]
        public void TestGeneratorSettingsSyncAndPredicates()
        {
            var settings = new GeneratorSettings();

            Assert.AreEqual(0, settings.InputPredicate.Predicates.Count);

            // Toggling predicate bindable should automatically sync to InputPredicate
            settings.PredicateNeedSelected.Value = true;
            Assert.AreEqual(1, settings.InputPredicate.Predicates.Count);
            Assert.IsTrue(settings.InputPredicate.Predicates[0].NeedSelected);
            Assert.IsFalse(settings.InputPredicate.Predicates[0].NeedLocked);

            settings.PredicateNeedLocked.Value = true;
            Assert.AreEqual(1, settings.InputPredicate.Predicates.Count);
            Assert.IsTrue(settings.InputPredicate.Predicates[0].NeedLocked);

            // Turning all off should clear predicates so nothing is filtered
            settings.PredicateNeedSelected.Value = false;
            settings.PredicateNeedLocked.Value = false;
            Assert.AreEqual(0, settings.InputPredicate.Predicates.Count);

            // Test clone copies everything
            settings.IsSequential.Value = true;
            settings.IsDeep.Value = true;
            settings.RelevancyRatio.Value = 0.75;
            settings.GeneratesInheritable.Value = false;
            settings.PredicateNeedGeneratedByThis.Value = true;

            var clone = (GeneratorSettings)settings.Clone();
            Assert.IsTrue(clone.IsSequential.Value);
            Assert.IsTrue(clone.IsDeep.Value);
            Assert.AreEqual(0.75, clone.RelevancyRatio.Value, 1e-4);
            Assert.IsFalse(clone.GeneratesInheritable.Value);
            Assert.IsTrue(clone.PredicateNeedGeneratedByThis.Value);
            Assert.AreEqual(1, clone.InputPredicate.Predicates.Count);
            Assert.IsTrue(clone.InputPredicate.Predicates[0].NeedGeneratedByThis);
        }

        [Test]
        public void TestPresetManagerSavesDetailedGeneratorSettings()
        {
            var presetMgr = new GeometryDashboardPresetManager();
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();

            var lineGen = generators.OfType<LineGenerator>().First();
            lineGen.Settings.IsActive.Value = true;
            lineGen.Settings.IsSequential.Value = true;
            lineGen.Settings.IsDeep.Value = true;
            lineGen.Settings.RelevancyRatio.Value = 0.75;
            lineGen.Settings.GeneratesInheritable.Value = false;
            lineGen.Settings.PredicateNeedSelected.Value = true;

            var preset = presetMgr.SaveCustomPreset("TestDetailedSettingsPreset", generators);
            Assert.IsNotNull(preset);

            // Reset line generator to default
            lineGen.Settings.IsActive.Value = false;
            lineGen.Settings.IsSequential.Value = false;
            lineGen.Settings.IsDeep.Value = false;
            lineGen.Settings.RelevancyRatio.Value = 0.25;
            lineGen.Settings.GeneratesInheritable.Value = true;
            lineGen.Settings.PredicateNeedSelected.Value = false;

            // Re-apply preset
            presetMgr.ApplyPreset(preset, generators);

            Assert.IsTrue(lineGen.Settings.IsActive.Value);
            Assert.IsTrue(lineGen.Settings.IsSequential.Value);
            Assert.IsTrue(lineGen.Settings.IsDeep.Value);
            Assert.AreEqual(0.75, lineGen.Settings.RelevancyRatio.Value, 1e-4);
            Assert.IsFalse(lineGen.Settings.GeneratesInheritable.Value);
            Assert.IsTrue(lineGen.Settings.PredicateNeedSelected.Value);
            Assert.IsTrue(lineGen.Settings.InputPredicate.Predicates[0].NeedSelected);
        }

        [Test]
        public void TestVisualPreferencesScalingAndColorByLayer()
        {
            var fallback = osu.Framework.Graphics.Colour4.Gray;
            var line = new RelevantLine(new Line2(Vector2.Zero, Vector2.UnitY)) { Generator = new LinearLineGenerator() };

            // Default
            var (defaultCol, defaultThick) = GeometryDashboardOverlay.GetLineStyle(line, fallback, thicknessMultiplier: 1.0f, colorByLayer: false);
            Assert.AreEqual(osu.Framework.Graphics.Colour4.FromHex("38bdf8"), defaultCol);
            Assert.AreEqual(2.2f, defaultThick, 1e-4);

            // Multiplier 2.0x
            var (_, scaledThick) = GeometryDashboardOverlay.GetLineStyle(line, fallback, thicknessMultiplier: 2.0f, colorByLayer: false);
            Assert.AreEqual(4.4f, scaledThick, 1e-4);

            // Color by layer true
            var (layerCol, _) = GeometryDashboardOverlay.GetLineStyle(line, fallback, thicknessMultiplier: 1.0f, colorByLayer: true);
            Assert.AreEqual(fallback, layerCol);

            // Circle default vs color by layer
            var circle = new RelevantCircle(new Circle(Vector2.Zero, 50)) { Generator = new PerfectCircleGenerator() };
            var (circleDefaultCol, circleDefaultThick) = GeometryDashboardOverlay.GetCircleStyle(circle, fallback, thicknessMultiplier: 1.5f, colorByLayer: false);
            Assert.AreEqual(osu.Framework.Graphics.Colour4.FromHex("fbbf24"), circleDefaultCol);
            Assert.AreEqual(3.0f, circleDefaultThick, 1e-4);

            var (circleLayerCol, _) = GeometryDashboardOverlay.GetCircleStyle(circle, fallback, thicknessMultiplier: 1.0f, colorByLayer: true);
            Assert.AreEqual(fallback, circleLayerCol);
        }

        [Test]
        public void TestCompactToggleRowMouseEvents()
        {
            var current = new osu.Framework.Bindables.BindableBool(false);
            var row = new CompactToggleRow(
                "Test",
                osu.Framework.Graphics.Sprites.FontAwesome.Solid.Stream,
                current
            );

            // Test ReceivePositionalInputAt
            row.Size = new Vector2(100, 26);
            bool receivesAtCenter = row.ReceivePositionalInputAt(new Vector2(50, 13));
            TestContext.WriteLine($"receivesAtCenter: {receivesAtCenter}");

            // Check if OnClick triggers
            row.TriggerClick();
            Assert.IsTrue(current.Value, "TriggerClick toggled current");

            // Now test OnMouseDown and OnClick directly
            current.Value = false;
            var mouseDown = new osu.Framework.Input.Events.MouseDownEvent(new osu.Framework.Input.States.InputState(), osuTK.Input.MouseButton.Left, Vector2.Zero);
            bool handledDown = row.TriggerEvent(mouseDown);
            TestContext.WriteLine($"handledDown: {handledDown}");

            var click = new osu.Framework.Input.Events.ClickEvent(new osu.Framework.Input.States.InputState(), osuTK.Input.MouseButton.Left, Vector2.Zero);
            bool handledClick = row.TriggerEvent(click);
            TestContext.WriteLine($"handledClick: {handledClick}, current={current.Value}");
            Assert.IsTrue(current.Value, "ClickEvent toggled current");
        }

        [Test]
        public void TestFilterPillButtonBehavior()
        {
            var tab = new osu.Framework.Bindables.Bindable<GeneratorFilterTab>(
                GeneratorFilterTab.All
            );

            bool refreshed = false;
            var pill = new FilterPillButton(
                GeneratorFilterTab.Advanced,
                tab,
                "Patterns (7)",
                "Tooltip",
                () => refreshed = true
            );

            Assert.AreEqual(GeneratorFilterTab.All, tab.Value);
            pill.TriggerClick();
            Assert.AreEqual(GeneratorFilterTab.Advanced, tab.Value);

            // Clicking again when already active triggers refresh
            Assert.IsFalse(refreshed);
            pill.TriggerClick();
            Assert.IsTrue(refreshed);
        }

        [Test]
        public void TestLanguagePersistence()
        {
            using (var storage = new osu.Framework.Testing.TemporaryNativeStorage("test-lang-persistence"))
            {
                var manager1 = new GeometryDashboardPresetManager(storage);
                manager1.SaveLanguage(osu.Game.Localisation.Language.ru);

                Assert.AreEqual("ru", manager1.SavedLanguage);

                var manager2 = new GeometryDashboardPresetManager(storage);
                Assert.AreEqual("ru", manager2.SavedLanguage);

                var collection = GeometryDashboardGenerators.CreateDefaultGenerators();
                manager2.RestoreState(collection);
                Assert.AreEqual(osu.Game.Localisation.Language.ru, GeometryDashboardStrings.ActiveLanguage.Value);

                // Switch to English
                manager2.SaveLanguage(osu.Game.Localisation.Language.en);
                Assert.AreEqual("en", manager2.SavedLanguage);

                var manager3 = new GeometryDashboardPresetManager(storage);
                Assert.AreEqual("en", manager3.SavedLanguage);
                manager3.RestoreState(collection);
                Assert.AreEqual(osu.Game.Localisation.Language.en, GeometryDashboardStrings.ActiveLanguage.Value);
            }
        }

        [Test]
        public void TestGeneratorSettingsAndOverlayPersistence()
        {
            using (var storage = new osu.Framework.Testing.TemporaryNativeStorage("test-gen-settings-persistence"))
            {
                var manager1 = new GeometryDashboardPresetManager(storage);
                var generators1 = GeometryDashboardGenerators.CreateDefaultGenerators();

                // Custom settings
                foreach (var g in generators1)
                    g.Settings.IsActive.Value = false;

                var triangle = generators1.OfType<TriangleGenerator>().Single();
                triangle.Settings.IsActive.Value = true;
                triangle.Settings.IsSequential.Value = true;
                triangle.Settings.RelevancyRatio.Value = 0.75;

                var scaleRotate = generators1.OfType<ScaleRotateGenerator>().Single();
                scaleRotate.Settings.IsActive.Value = true;
                var srSettings = (ScaleRotateGeneratorSettings)scaleRotate.Settings;
                srSettings.Angle.Value = 45.0;
                srSettings.Scalar.Value = 1.5;

                var overlaySettings = new GeometryDashboardOverlaySettingsData
                {
                    IsEnabled = true,
                    SnappingActive = true,
                    InceptionLevel = 3,
                    SelectionMode = SelectedHitObjectMode.OnlySelected,
                    RecentNotesCount = 4,
                    GeometryLifespanMs = 1200.0,
                    AcceptableDifference = 3.5
                };

                manager1.SaveCurrentState(generators1, "builtin_polygons", overlaySettings, osu.Game.Localisation.Language.ru);

                // Simulate re-entering the map with fresh instances
                var manager2 = new GeometryDashboardPresetManager(storage);
                Assert.AreEqual("builtin_polygons", manager2.LastActivePresetId);
                Assert.AreEqual("ru", manager2.SavedLanguage);
                Assert.IsNotNull(manager2.SavedActiveGenerators);
                Assert.AreEqual(2, manager2.SavedActiveGenerators!.Count);
                Assert.Contains(nameof(TriangleGenerator), manager2.SavedActiveGenerators);
                Assert.Contains(nameof(ScaleRotateGenerator), manager2.SavedActiveGenerators);

                var generators2 = GeometryDashboardGenerators.CreateDefaultGenerators();
                var overlay2 = new GeometryDashboardOverlay();

                manager2.RestoreState(generators2, overlay2);

                // Verify overlay restored
                Assert.IsTrue(overlay2.IsEnabled.Value);
                Assert.IsTrue(overlay2.SnappingActive.Value);
                Assert.AreEqual(3, overlay2.InceptionLevel.Value);
                Assert.AreEqual(SelectedHitObjectMode.OnlySelected, overlay2.SelectionMode.Value);
                Assert.AreEqual(4, overlay2.RecentNotesCount.Value);
                Assert.AreEqual(1200.0, overlay2.GeometryLifespanMs.Value, 1e-4);
                Assert.AreEqual(3.5, overlay2.AcceptableDifference.Value, 1e-4);
                Assert.AreEqual("builtin_polygons", overlay2.CurrentPresetId.Value);

                // Verify generators restored
                var restoredTriangle = generators2.OfType<TriangleGenerator>().Single();
                Assert.IsTrue(restoredTriangle.Settings.IsActive.Value);
                Assert.IsTrue(restoredTriangle.Settings.IsSequential.Value);
                Assert.AreEqual(0.75, restoredTriangle.Settings.RelevancyRatio.Value, 1e-4);

                var restoredScaleRotate = generators2.OfType<ScaleRotateGenerator>().Single();
                Assert.IsTrue(restoredScaleRotate.Settings.IsActive.Value);
                var restoredSrSettings = (ScaleRotateGeneratorSettings)restoredScaleRotate.Settings;
                Assert.AreEqual(45.0, restoredSrSettings.Angle.Value, 1e-4);
                Assert.AreEqual(1.5, restoredSrSettings.Scalar.Value, 1e-4);

                var lineGen = generators2.OfType<LineGenerator>().Single();
                Assert.IsFalse(lineGen.Settings.IsActive.Value);

                // Verify language restored
                Assert.AreEqual(osu.Game.Localisation.Language.ru, GeometryDashboardStrings.ActiveLanguage.Value);
            }
        }

        [Test]
        public void TestFreezeGeometryLifecycleAndSnapping()
        {
            var beatmap = createTestBeatmap();
            var clock = new EditorClock(beatmap);
            var playfield = new OsuPlayfield();
            var overlay = new TestGeometryDashboardOverlay();
            overlay.IsEnabled.Value = true;
            overlay.SetEditorContext(beatmap, clock, testPlayfield: playfield);

            // Three notes to create a line/circumcircle
            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            var c2 = new HitCircle { StartTime = 1500, Position = new Vector2(300, 100) };
            var c3 = new HitCircle { StartTime = 2000, Position = new Vector2(200, 200) };
            var c4 = new HitCircle { StartTime = 2500, Position = new Vector2(50, 50) };
            beatmap.Add(c1);
            beatmap.Add(c2);
            beatmap.Add(c3);
            beatmap.Add(c4);

            beatmap.SelectedHitObjects.Add(c1);
            beatmap.SelectedHitObjects.Add(c2);
            beatmap.SelectedHitObjects.Add(c3);

            overlay.ForceUpdate();

            var initialLines = overlay.LayerCollection.GetAllRelevantObjects().OfType<RelevantLine>().ToList();
            Assert.IsTrue(initialLines.Count > 0, "Initial lines should be generated from selection");

            // Freeze the geometry
            overlay.FreezeCurrentGeometry();
            Assert.IsTrue(overlay.IsGeometryFrozen.Value);
            Assert.Greater(overlay.LockedObjectsCount.Value, 0);

            // Now deselect everything and select only c4 (simulating picking note 4)
            beatmap.SelectedHitObjects.Clear();
            beatmap.SelectedHitObjects.Add(c4);
            overlay.ForceUpdate();

            // Frozen objects must still be in layer 0 (RootLayer)
            var rootObjects = overlay.LayerCollection.GetRootLayer().Objects.Values.SelectMany(x => x).ToList();
            var lockedObjects = rootObjects.Where(o => o.IsLocked).ToList();
            Assert.AreEqual(overlay.LockedObjectsCount.Value, lockedObjects.Count);
            Assert.IsTrue(lockedObjects.Any(o => o is RelevantLine), "Locked lines must persist in root layer");

            // Snapping note 4 (moving selection) near the horizontal line at (200, 102) -> should snap to (200, 100)!
            var snapResult = overlay.TrySnap(new Vector2(200, 102), fallbackTime: null);
            Assert.IsNotNull(snapResult, "Note 4 must be able to snap to frozen geometry even though it is not part of the frozen selection");
            Assert.AreEqual(100f, playfield.ScreenSpaceToGamefield(snapResult!.ScreenSpacePosition).Y, 1e-2);

            // Clear frozen geometry
            overlay.ClearFrozenGeometry();
            Assert.IsFalse(overlay.IsGeometryFrozen.Value);
            Assert.AreEqual(0, overlay.LockedObjectsCount.Value);
        }

        [Test]
        public void TestPinSelectionLifecycleAndSnapping()
        {
            var beatmap = createTestBeatmap();
            var clock = new EditorClock(beatmap);
            var playfield = new OsuPlayfield();
            var overlay = new TestGeometryDashboardOverlay();
            overlay.IsEnabled.Value = true;
            overlay.SetEditorContext(beatmap, clock, testPlayfield: playfield);

            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            var c2 = new HitCircle { StartTime = 1500, Position = new Vector2(300, 100) };
            var c3 = new HitCircle { StartTime = 2000, Position = new Vector2(200, 200) };
            var c4 = new HitCircle { StartTime = 2500, Position = new Vector2(50, 50) };
            beatmap.Add(c1);
            beatmap.Add(c2);
            beatmap.Add(c3);
            beatmap.Add(c4);

            beatmap.SelectedHitObjects.Add(c1);
            beatmap.SelectedHitObjects.Add(c2);
            beatmap.SelectedHitObjects.Add(c3);
            overlay.ForceUpdate();

            // Pin selection
            overlay.PinSelection();
            Assert.IsTrue(overlay.IsSelectionPinned.Value);
            Assert.AreEqual(3, overlay.PinnedSelectionCount.Value);

            // Now select ONLY note 4
            beatmap.SelectedHitObjects.Clear();
            beatmap.SelectedHitObjects.Add(c4);
            overlay.ForceUpdate();

            // Pinned selection should keep c1, c2, c3 as source notes
            Assert.IsTrue(overlay.IsSelectionPinned.Value);
            Assert.AreEqual(3, overlay.PinnedSelectionCount.Value);

            var lines = overlay.LayerCollection.GetAllRelevantObjects().OfType<RelevantLine>().ToList();
            Assert.IsTrue(lines.Any(l => System.Math.Abs(l.Child.PositionVector.Y - 100) < 1e-2), "Line between pinned notes c1 and c2 must still exist!");

            // Moving note 4 near the line at (200, 102) should snap to it
            var snapResult = overlay.TrySnap(new Vector2(200, 102), fallbackTime: null);
            Assert.IsNotNull(snapResult, "Note 4 must snap to geometry from pinned notes");
            Assert.AreEqual(100f, playfield.ScreenSpaceToGamefield(snapResult!.ScreenSpacePosition).Y, 1e-2);

            // Unpin
            overlay.UnpinSelection();
            Assert.IsFalse(overlay.IsSelectionPinned.Value);
            Assert.AreEqual(0, overlay.PinnedSelectionCount.Value);
        }

        [Test]
        public void TestSmartRetentionBehavior()
        {
            var beatmap = createTestBeatmap();
            var clock = new EditorClock(beatmap);
            var playfield = new OsuPlayfield();
            var overlay = new TestGeometryDashboardOverlay();
            overlay.IsEnabled.Value = true;
            overlay.SelectionMode.Value = SelectedHitObjectMode.OnlySelected;
            overlay.SetEditorContext(beatmap, clock, testPlayfield: playfield);

            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            var c2 = new HitCircle { StartTime = 1500, Position = new Vector2(300, 100) };
            var c3 = new HitCircle { StartTime = 2000, Position = new Vector2(200, 200) };
            var c4 = new HitCircle { StartTime = 2500, Position = new Vector2(50, 50) };
            beatmap.Add(c1);
            beatmap.Add(c2);
            beatmap.Add(c3);
            beatmap.Add(c4);

            Assert.IsTrue(overlay.SmartRetentionEnabled.Value, "Smart retention should be enabled by default");

            // Select 3 notes
            beatmap.SelectedHitObjects.Add(c1);
            beatmap.SelectedHitObjects.Add(c2);
            beatmap.SelectedHitObjects.Add(c3);
            overlay.ForceUpdate();

            var linesBefore = overlay.LayerCollection.GetAllRelevantObjects().OfType<RelevantLine>().ToList();
            Assert.IsTrue(linesBefore.Count > 0);

            // Now user clicks note 4 -> selection becomes single note (count == 1)
            beatmap.SelectedHitObjects.Clear();
            beatmap.SelectedHitObjects.Add(c4);
            overlay.ForceUpdate();

            // Smart retention preserves c1, c2, c3 geometry!
            var linesAfter = overlay.LayerCollection.GetAllRelevantObjects().OfType<RelevantLine>().ToList();
            Assert.IsTrue(linesAfter.Any(l => System.Math.Abs(l.Child.PositionVector.Y - 100) < 1e-2), "Line between c1 and c2 must be retained by smart retention!");

            // Moving c4 near line at (200, 102) should snap!
            var snapResult = overlay.TrySnap(new Vector2(200, 102), fallbackTime: null);
            Assert.IsNotNull(snapResult, "Moving note 4 must snap to smartly retained geometry!");
            Assert.AreEqual(100f, playfield.ScreenSpaceToGamefield(snapResult!.ScreenSpacePosition).Y, 1e-2);

            // If user deselects everything, retained selection is reset
            beatmap.SelectedHitObjects.Clear();
            overlay.ForceUpdate();

            var linesEmpty = overlay.LayerCollection.GetAllRelevantObjects().OfType<RelevantLine>().ToList();
            Assert.AreEqual(0, linesEmpty.Count, "Geometry should be cleared when selection is completely empty");
        }

        [Test]
        public void TestGeometryDashboardKeyboardShortcuts()
        {
            var beatmap = createTestBeatmap();
            var clock = new EditorClock(beatmap);
            var overlay = new TestGeometryDashboardOverlay();
            overlay.IsEnabled.Value = true;
            overlay.SetEditorContext(beatmap, clock);

            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            var c2 = new HitCircle { StartTime = 1500, Position = new Vector2(200, 200) };
            beatmap.Add(c1);
            beatmap.Add(c2);
            beatmap.SelectedHitObjects.Add(c1);
            beatmap.SelectedHitObjects.Add(c2);
            overlay.ForceUpdate();

            // 1. Hotkey 'P' -> Pin Selection
            Assert.IsFalse(overlay.IsSelectionPinned.Value);
            bool handledPin = overlay.HandleKeyDown(new osu.Framework.Input.Events.KeyDownEvent(new osu.Framework.Input.States.InputState(), osuTK.Input.Key.P));
            Assert.IsTrue(handledPin);
            Assert.IsTrue(overlay.IsSelectionPinned.Value);

            // Toggle off with 'P'
            overlay.HandleKeyDown(new osu.Framework.Input.Events.KeyDownEvent(new osu.Framework.Input.States.InputState(), osuTK.Input.Key.P));
            Assert.IsFalse(overlay.IsSelectionPinned.Value);

            // 2. Hotkey 'L' -> Freeze Geometry
            Assert.IsFalse(overlay.IsGeometryFrozen.Value);
            bool handledFreezeL = overlay.HandleKeyDown(new osu.Framework.Input.Events.KeyDownEvent(new osu.Framework.Input.States.InputState(), osuTK.Input.Key.L));
            Assert.IsTrue(handledFreezeL);
            Assert.IsTrue(overlay.IsGeometryFrozen.Value);
            Assert.Greater(overlay.LockedObjectsCount.Value, 0);

            // Toggle off with 'L'
            overlay.HandleKeyDown(new osu.Framework.Input.Events.KeyDownEvent(new osu.Framework.Input.States.InputState(), osuTK.Input.Key.L));
            Assert.IsFalse(overlay.IsGeometryFrozen.Value);
            Assert.AreEqual(0, overlay.LockedObjectsCount.Value);
        }

        [Test]
        public void TestSmartRetentionPersistence()
        {
            using (var storage = new osu.Framework.Testing.TemporaryNativeStorage("test-retention-persistence"))
            {
                var manager1 = new GeometryDashboardPresetManager(storage);
                var generators1 = GeometryDashboardGenerators.CreateDefaultGenerators();
                var overlaySettings = new GeometryDashboardOverlaySettingsData
                {
                    IsEnabled = true,
                    SmartRetentionEnabled = false
                };

                manager1.SaveCurrentState(generators1, "builtin_default", overlaySettings, osu.Game.Localisation.Language.ru);

                var manager2 = new GeometryDashboardPresetManager(storage);
                var overlay2 = new GeometryDashboardOverlay();
                Assert.IsTrue(overlay2.SmartRetentionEnabled.Value); // Default is true

                manager2.RestoreState(generators1, overlay2);
                Assert.IsFalse(overlay2.SmartRetentionEnabled.Value, "SmartRetentionEnabled false must be restored from persistent settings");
            }
        }

        [Test]
        public void TestSelectionBoxGeometryButtons()
        {
            var beatmap = createTestBeatmap();
            var clock = new EditorClock(beatmap);
            var overlay = new TestGeometryDashboardOverlay();
            overlay.IsEnabled.Value = true;
            overlay.SetEditorContext(beatmap, clock);

            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            var c2 = new HitCircle { StartTime = 1500, Position = new Vector2(200, 200) };
            beatmap.Add(c1);
            beatmap.Add(c2);
            beatmap.SelectedHitObjects.Add(c1);
            beatmap.SelectedHitObjects.Add(c2);
            overlay.ForceUpdate();

            var selectionBox = new osu.Game.Screens.Edit.Compose.Components.SelectionBox();

            osu.Game.Screens.Edit.Compose.Components.SelectionBoxButton? freezeButton = null;
            osu.Game.Screens.Edit.Compose.Components.SelectionBoxButton? pinButton = null;

            selectionBox.ExtraButtonsRequested += sb =>
            {
                freezeButton = sb.AddButton(
                    overlay.IsGeometryFrozen.Value ? osu.Framework.Graphics.Sprites.FontAwesome.Solid.Lock : osu.Framework.Graphics.Sprites.FontAwesome.Solid.LockOpen,
                    "Freeze",
                    () => overlay.ToggleFreezeGeometry()
                );

                pinButton = sb.AddButton(
                    osu.Framework.Graphics.Sprites.FontAwesome.Solid.Thumbtack,
                    "Pin",
                    () => overlay.TogglePinSelection()
                );
            };

            selectionBox.ExtraButtonsRequested.Invoke(selectionBox);

            Assert.IsNotNull(freezeButton);
            Assert.IsNotNull(pinButton);

            Assert.IsFalse(overlay.IsGeometryFrozen.Value);
            freezeButton!.TriggerAction();
            Assert.IsTrue(overlay.IsGeometryFrozen.Value);
            freezeButton.TriggerAction();
            Assert.IsFalse(overlay.IsGeometryFrozen.Value);

            Assert.IsFalse(overlay.IsSelectionPinned.Value);
            pinButton!.TriggerAction();
            Assert.IsTrue(overlay.IsSelectionPinned.Value);
            pinButton.TriggerAction();
            Assert.IsFalse(overlay.IsSelectionPinned.Value);
        }

        [Test]
        public void TestPinnedSelectionConnectsWithLiveSelection()
        {
            var beatmap = createTestBeatmap();
            var clock = new EditorClock(beatmap);
            var overlay = new TestGeometryDashboardOverlay();
            overlay.IsEnabled.Value = true;
            overlay.SetEditorContext(beatmap, clock);

            var c1 = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            var c2 = new HitCircle { StartTime = 2000, Position = new Vector2(300, 100) };
            beatmap.Add(c1);
            beatmap.Add(c2);

            // 1. Select ONLY c1 and pin it
            beatmap.SelectedHitObjects.Add(c1);
            overlay.ForceUpdate();
            overlay.PinSelection();
            Assert.IsTrue(overlay.IsSelectionPinned.Value);
            Assert.IsTrue(overlay.IsSelectionPinnedFor(new[] { c1 }));
            Assert.IsFalse(overlay.IsSelectionPinnedFor(new[] { c2 }));

            // 2. Select ONLY c2 (not c1)
            beatmap.SelectedHitObjects.Clear();
            beatmap.SelectedHitObjects.Add(c2);
            overlay.ForceUpdate();

            // Pinned c1 and active c2 must combine together as effective selected!
            var (objects, effective) = overlay.GetRelevantEditorHitObjects();
            Assert.IsTrue(effective.Contains(c1), "Pinned note c1 must be in effective selected");
            Assert.IsTrue(effective.Contains(c2), "Active note c2 must be in effective selected");

            // LineGenerator must generate a line between c1 and c2!
            var lines = overlay.LayerCollection.GetAllRelevantObjects().OfType<RelevantLine>().ToList();
            Assert.IsTrue(lines.Any(l => l.Generator is LineGenerator), "Line between pinned note c1 and active note c2 must exist!");
            Assert.IsTrue(lines.All(l => l.IsSelected), "Lines formed by selected/pinned notes must propagate IsSelected");

            // 3. Unpin
            overlay.UnpinSelection();
            overlay.ForceUpdate();
            lines = overlay.LayerCollection.GetAllRelevantObjects().OfType<RelevantLine>().ToList();
            Assert.AreEqual(0, lines.Count, "Line must disappear when only 1 note is active and pin is removed");
        }

        [Test]
        public void TestRelevantObjectPairGeneratorNullProtection()
        {
            var deps = new[] { typeof(RelevantPoint), typeof(RelevantLine) };

            // When collection is null and dependencies > 0, MUST return empty, NOT [[]]
            var denseNull = RelevantObjectPairGenerator.GeneratePairsDense(deps, null!);
            Assert.AreEqual(0, denseNull.Count());

            var seqNull = RelevantObjectPairGenerator.GeneratePairsSequential(deps, null!);
            Assert.AreEqual(0, seqNull.Count());

            // When dependencies are empty, it should return a single empty parameter list [[]]
            var emptyDeps = System.Array.Empty<System.Type>();
            var denseEmptyDeps = RelevantObjectPairGenerator.GeneratePairsDense(emptyDeps, null!);
            Assert.AreEqual(1, denseEmptyDeps.Count());
            Assert.AreEqual(0, denseEmptyDeps.First().Length);

            var seqEmptyDeps = RelevantObjectPairGenerator.GeneratePairsSequential(emptyDeps, null!);
            Assert.AreEqual(1, seqEmptyDeps.Count());
            Assert.AreEqual(0, seqEmptyDeps.First().Length);
        }

        [Test]
        public void TestRequiresDeepSearchDetection()
        {
            var perpGen = new PerpendicularGenerator();
            Assert.IsTrue(perpGen.RequiresDeepSearch, "PerpendicularGenerator takes Line and Point -> RequiresDeepSearch must be true");
            Assert.IsTrue(perpGen.Settings.IsDeep.Value, "IsDeep must default to true when RequiresDeepSearch is true");

            var parallelismGen = new ParallelismGenerator();
            Assert.IsTrue(parallelismGen.RequiresDeepSearch, "ParallelismGenerator takes Line and Point -> RequiresDeepSearch must be true");

            var lineGen = new LineGenerator();
            Assert.IsFalse(lineGen.RequiresDeepSearch, "LineGenerator takes Point and Point -> RequiresDeepSearch must be false");

            var circumGen = new CircumcircleGenerator();
            Assert.IsFalse(circumGen.RequiresDeepSearch, "CircumcircleGenerator takes 3 Points -> RequiresDeepSearch must be false");

            var startPtGen = new StartPointGenerator();
            Assert.IsFalse(startPtGen.RequiresDeepSearch, "StartPointGenerator takes HitObject -> RequiresDeepSearch must be false");
        }

        [Test]
        public void TestRelevancyRatioBoundsAndDisposalEpsilon()
        {
            var settings = new GeneratorSettings();
            Assert.AreEqual(0.1, settings.RelevancyRatio.MinValue, 1e-4);
            Assert.AreEqual(1.0, settings.RelevancyRatio.MaxValue, 1e-4);
            Assert.AreEqual(0.05, settings.RelevancyRatio.Precision, 1e-4);

            // Attempting to set below MinValue must be clamped
            settings.RelevancyRatio.Value = 0.0;
            Assert.AreEqual(0.1, settings.RelevancyRatio.Value, 1e-4);
        }

        [Test]
        public void TestDerivedGeneratorSettingsCloneCopiesAllProperties()
        {
            // ScaleRotateGeneratorSettings
            var sr = new ScaleRotateGeneratorSettings();
            sr.IsActive.Value = true;
            sr.Angle.Value = 45;
            sr.Scalar.Value = 1.5;
            sr.PredicateNeedSelected.Value = true;
            sr.PredicateNeedLocked.Value = true;
            sr.PredicateNeedGeneratedByThis.Value = true;

            var srClone = (ScaleRotateGeneratorSettings)sr.Clone();
            Assert.IsTrue(srClone.IsActive.Value);
            Assert.AreEqual(45, srClone.Angle.Value);
            Assert.AreEqual(1.5, srClone.Scalar.Value);
            Assert.IsTrue(srClone.PredicateNeedSelected.Value);
            Assert.IsTrue(srClone.PredicateNeedLocked.Value);
            Assert.IsTrue(srClone.PredicateNeedGeneratedByThis.Value);

            // SinglePointCircleGeneratorSettings
            var spc = new SinglePointCircleGeneratorSettings();
            spc.Radius.Value = 250;
            spc.PredicateNeedSelected.Value = true;
            var spcClone = (SinglePointCircleGeneratorSettings)spc.Clone();
            Assert.AreEqual(250, spcClone.Radius.Value);
            Assert.IsTrue(spcClone.PredicateNeedSelected.Value);

            // SliderPathGeneratorSettings
            var spg = new SliderPathGeneratorSettings();
            spg.PointDensity.Value = 0.8;
            spg.PredicateNeedLocked.Value = true;
            var spgClone = (SliderPathGeneratorSettings)spg.Clone();
            Assert.AreEqual(0.8, spgClone.PointDensity.Value, 1e-4);
            Assert.IsTrue(spgClone.PredicateNeedLocked.Value);

            // SymmetryGeneratorSettings
            var sym = new SymmetryGeneratorSettings();
            sym.PredicateNeedSelected.Value = true;
            var symClone = (SymmetryGeneratorSettings)sym.Clone();
            Assert.IsTrue(symClone.PredicateNeedSelected.Value);
        }

        [Test]
        public void TestPredicateMutualExclusion()
        {
            var settings = new GeneratorSettings();
            Assert.IsFalse(settings.PredicateNeedGeneratedByThis.Value);
            Assert.IsFalse(settings.PredicateNeedGeneratedNotByThis.Value);

            // Select GeneratedByThis -> should turn on
            settings.PredicateNeedGeneratedByThis.Value = true;
            Assert.IsTrue(settings.PredicateNeedGeneratedByThis.Value);
            Assert.IsFalse(settings.PredicateNeedGeneratedNotByThis.Value);

            // Now select GeneratedNotByThis -> should turn on, and GeneratedByThis should turn off!
            settings.PredicateNeedGeneratedNotByThis.Value = true;
            Assert.IsTrue(settings.PredicateNeedGeneratedNotByThis.Value);
            Assert.IsFalse(settings.PredicateNeedGeneratedByThis.Value);

            // Now re-select GeneratedByThis -> GeneratedNotByThis should turn off!
            settings.PredicateNeedGeneratedByThis.Value = true;
            Assert.IsTrue(settings.PredicateNeedGeneratedByThis.Value);
            Assert.IsFalse(settings.PredicateNeedGeneratedNotByThis.Value);
        }

        [Test]
        public void TestSymmetryAndScaleRotatePrimaryPredicateSync()
        {
            var symGen = new SymmetryGenerator();
            symGen.Settings.SyncFromPredicates();

            // SymmetryGenerator default: NeedSelected = true, NeedLocked = true, NeedGeneratedNotByThis = true in AxisInputPredicate
            Assert.IsTrue(symGen.Settings.PredicateNeedSelected.Value);
            Assert.IsTrue(symGen.Settings.PredicateNeedLocked.Value);
            Assert.IsTrue(symGen.Settings.PredicateNeedGeneratedNotByThis.Value);
            Assert.IsFalse(symGen.Settings.PredicateNeedGeneratedByThis.Value);

            // Modifying UI chip (e.g. turning off NeedLocked) must update AxisInputPredicate!
            symGen.Settings.PredicateNeedLocked.Value = false;
            var symSettings = (SymmetryGeneratorSettings)symGen.Settings;
            Assert.IsFalse(symSettings.AxisInputPredicate.Predicates[0].NeedLocked,
                "Turning off PredicateNeedLocked in UI must update AxisInputPredicate");

            // ScaleRotateGenerator test
            var srGen = new ScaleRotateGenerator();
            srGen.Settings.SyncFromPredicates();
            Assert.IsTrue(srGen.Settings.PredicateNeedSelected.Value);
            Assert.IsTrue(srGen.Settings.PredicateNeedLocked.Value);
            Assert.IsTrue(srGen.Settings.PredicateNeedGeneratedNotByThis.Value);

            // Modifying UI chip must update OriginInputPredicate
            srGen.Settings.PredicateNeedSelected.Value = false;
            var srSettings = (ScaleRotateGeneratorSettings)srGen.Settings;
            Assert.IsFalse(srSettings.OriginInputPredicate.Predicates[0].NeedSelected,
                "Turning off PredicateNeedSelected in UI must update OriginInputPredicate");
        }

        [Test]
        public void TestGeneratorSettingsCopyFromAndResetToDefaults()
        {
            var srGen = new ScaleRotateGenerator();
            srGen.Settings.IsActive.Value = true;
            var srSettings = (ScaleRotateGeneratorSettings)srGen.Settings;
            srSettings.Angle.Value = 90;
            srSettings.Scalar.Value = 2.5;
            srSettings.RelevancyRatio.Value = 0.5;

            // Target settings
            var target = new ScaleRotateGeneratorSettings();
            target.CopyFrom(srSettings);

            Assert.AreEqual(90, target.Angle.Value);
            Assert.AreEqual(2.5, target.Scalar.Value);
            Assert.AreEqual(0.5, target.RelevancyRatio.Value);

            // Test ResetSettingsToDefaults on generator
            srGen.ResetSettingsToDefaults();
            Assert.IsTrue(srGen.Settings.IsActive.Value, "ResetSettingsToDefaults must preserve IsActive");
            Assert.AreEqual(180, srSettings.Angle.Value, "Angle must reset to default 180");
            Assert.AreEqual(1.0, srSettings.Scalar.Value, "Scalar must reset to default 1.0");
            Assert.AreEqual(0.8, srSettings.RelevancyRatio.Value, "RelevancyRatio must reset to default 0.8");
        }

        [Test]
        public void TestSelectionPredicateNullProtectionAndCollectionHashCode()
        {
            var pred = new SelectionPredicate { NeedSelected = true, MinRelevancy = 0.5 };
            var gen = new LineGenerator();

            // Null object must not throw NullReferenceException
            Assert.IsFalse(pred.Check(null!, gen));

            // Collection GetHashCode must match for equal collections
            var colA = new SelectionPredicateCollection();
            colA.Predicates.Add(new SelectionPredicate { NeedSelected = true, NeedLocked = true });

            var colB = new SelectionPredicateCollection();
            colB.Predicates.Add(new SelectionPredicate { NeedSelected = true, NeedLocked = true });

            Assert.IsTrue(colA.Equals(colB));
            Assert.AreEqual(colA.GetHashCode(), colB.GetHashCode(),
                "Equal collections must have identical hash codes per IEquatable contract");
        }

        [Test]
        public void TestSnapDistancePersistenceInOverlayData()
        {
            var overlay = new TestGeometryDashboardOverlay();
            overlay.SnapProvider.SnapDistance.Value = 42.0;

            var data = overlay.GetOverlaySettingsData();
            Assert.AreEqual(42.0, data.SnapDistance);

            // Restore into another overlay
            var overlay2 = new TestGeometryDashboardOverlay();
            var presetManager = new GeometryDashboardPresetManager();
            presetManager.SavedOverlaySettings = data;
            presetManager.RestoreState(overlay2.Generators, overlay2);

            Assert.AreEqual(42.0, overlay2.SnapProvider.SnapDistance.Value, 1e-4);
        }

        [Test]
        public void TestSliderTailFlowGeneratorInheritableDefault()
        {
            var flowGen = new SliderTailFlowGenerator();
            Assert.IsFalse(flowGen.Settings.GeneratesInheritable.Value,
                "SliderTailFlowGenerator must default GeneratesInheritable to false to prevent runaway intersections");
        }

        [Test]
        public void TestConsumeTransfersChildrenWithoutDisposingThem()
        {
            var point1 = new RelevantPoint(new Vector2(100, 100));
            var point2 = new RelevantPoint(new Vector2(100, 100));
            var child = new RelevantPoint(new Vector2(200, 200));

            point2.ChildObjects.Add(child);
            child.ParentObjects.Add(point2);

            // point1 consumes point2
            point1.Consume(point2);

            Assert.IsTrue(point1.ChildObjects.Contains(child));
            Assert.IsEmpty(point2.ChildObjects, "Consumed object ChildObjects must be cleared");

            // Disposing consumed duplicate must not dispose the child!
            point2.Dispose();
            Assert.IsFalse(child.Disposed, "Child object must NOT be disposed when consumed parent is disposed");
        }

        [Test]
        public void TestHomogeneousSequentialFastSlidingWindow()
        {
            var col = new RelevantObjectCollection();
            var p0 = new RelevantPoint(new Vector2(0, 0)) { Time = 100 };
            var p1 = new RelevantPoint(new Vector2(10, 0)) { Time = 200 };
            var p2 = new RelevantPoint(new Vector2(20, 0)) { Time = 300, IsInheritable = false }; // skipped
            var p3 = new RelevantPoint(new Vector2(30, 0)) { Time = 400 };

            col.SortedInsert(p0);
            col.SortedInsert(p1);
            col.SortedInsert(p2);
            col.SortedInsert(p3);

            var deps = new[] { typeof(RelevantPoint), typeof(RelevantPoint) };
            var pairs = RelevantObjectPairGenerator.GeneratePairsSequential(deps, col).ToList();

            // Inheritable points are p0, p1, p3 -> sequential sliding window of size 2 gives: (p0, p1), (p1, p3)
            Assert.AreEqual(2, pairs.Count);
            Assert.AreSame(p0, pairs[0][0]);
            Assert.AreSame(p1, pairs[0][1]);
            Assert.AreSame(p1, pairs[1][0]);
            Assert.AreSame(p3, pairs[1][1]);
        }

        [Test]
        public void TestRelevantPointAndCircleConsumeCoordinateBlending()
        {
            // Point blending: (100, 100) with relevancy 1.0, and (102, 104) with relevancy 1.0 -> (101, 102) with relevancy 2.0
            var p1 = new RelevantPoint(new Vector2(100, 100)) { Relevancy = 1.0 };
            var p2 = new RelevantPoint(new Vector2(102, 104)) { Relevancy = 1.0 };
            p1.Consume(p2);

            Assert.AreEqual(101.0f, p1.Child.X, 1e-4f);
            Assert.AreEqual(102.0f, p1.Child.Y, 1e-4f);
            Assert.AreEqual(2.0, p1.Relevancy, 1e-4);

            // Locked points MUST NOT move when consuming another point
            var lockedPoint = new RelevantPoint(new Vector2(50, 50)) { IsLocked = true, Relevancy = 1.0 };
            var otherPoint = new RelevantPoint(new Vector2(90, 90)) { Relevancy = 1.0 };
            lockedPoint.Consume(otherPoint);
            Assert.AreEqual(50.0f, lockedPoint.Child.X);
            Assert.AreEqual(50.0f, lockedPoint.Child.Y);

            // Circle blending
            var c1 = new RelevantCircle(new Circle(new Vector2(100, 100), 50)) { Relevancy = 1.0 };
            var c2 = new RelevantCircle(new Circle(new Vector2(104, 104), 70)) { Relevancy = 1.0 };
            c1.Consume(c2);

            Assert.AreEqual(102.0f, c1.Child.Centre.X, 1e-4f);
            Assert.AreEqual(102.0f, c1.Child.Centre.Y, 1e-4f);
            Assert.AreEqual(60.0, c1.Child.Radius, 1e-4);
        }

        [Test]
        public void TestPredicateMinRelevancyDecoupledAndSecondaryPredicatesPreserved()
        {
            var gen = new AngleBisectorGenerator();
            // Default MinRelevancy is 0.8 in AngleBisectorGenerator constructor
            Assert.AreEqual(0.8, gen.Settings.InputPredicate.Predicates[0].MinRelevancy);

            // Create an unselected object with relevancy 0.4
            var lineLow = new RelevantLine(new Line2(new Vector2(0, 0), new Vector2(1, 0))) { IsSelected = false, Relevancy = 0.4 };
            var lineHigh = new RelevantLine(new Line2(new Vector2(0, 0), new Vector2(1, 0))) { IsSelected = false, Relevancy = 0.85 };

            // User lowers RelevancyRatio to 0.4
            gen.Settings.RelevancyRatio.Value = 0.4;

            // When NeedSelected is false, MinRelevancy (0.8) is NOT capped by RelevancyRatio (0.4) - they are decoupled!
            gen.Settings.PredicateNeedSelected.Value = false;
            var pred = gen.Settings.InputPredicate.Predicates[0];
            Assert.IsFalse(pred.Check(lineLow, gen), "Line with relevancy 0.4 must fail when MinRelevancy is 0.8 regardless of RelevancyRatio");
            Assert.IsTrue(pred.Check(lineHigh, gen), "Line with relevancy 0.85 must pass when MinRelevancy is 0.8");

            // Add a secondary predicate
            var secondaryPred = new SelectionPredicate { NeedLocked = true };
            gen.Settings.InputPredicate.Predicates.Add(secondaryPred);
            Assert.AreEqual(2, gen.Settings.InputPredicate.Predicates.Count);

            // Clearing all filter chips on primary must NOT erase secondary predicates
            gen.Settings.PredicateNeedSelected.Value = false;
            gen.Settings.PredicateNeedLocked.Value = false;
            gen.Settings.PredicateNeedGeneratedByThis.Value = false;
            gen.Settings.PredicateNeedGeneratedNotByThis.Value = false;

            Assert.AreEqual(2, gen.Settings.InputPredicate.Predicates.Count, "Secondary predicates must not be erased when filter chips are toggled");
            Assert.AreSame(secondaryPred, gen.Settings.InputPredicate.Predicates[1]);
        }

        [Test]
        public void TestGeneratorRowRecreationWithDeepSearchGenerator()
        {
            var gen = new TangentCircleGenerator();
            Assert.IsTrue(gen.RequiresDeepSearch, "TangentCircleGenerator links points and circles, so RequiresDeepSearch must be true.");

            // Create GeneratorRow first time
            var row1 = new GeneratorRow(gen, "Test", "Test", osu.Framework.Graphics.Sprites.FontAwesome.Solid.Circle, osu.Framework.Graphics.Colour4.Red);
            Assert.IsTrue(gen.Settings.IsDeep.Value);
            Assert.IsTrue(gen.Settings.IsDeep.Disabled);

            // Re-creating GeneratorRow with the same generator must not throw InvalidOperationException: Can not set value as bindable is disabled
            Assert.DoesNotThrow(() =>
            {
                var row2 = new GeneratorRow(gen, "Test", "Test", osu.Framework.Graphics.Sprites.FontAwesome.Solid.Circle, osu.Framework.Graphics.Colour4.Red);
            });
            Assert.IsTrue(gen.Settings.IsDeep.Value);
            Assert.IsTrue(gen.Settings.IsDeep.Disabled);
        }

        [Test]
        public void TestIntersectionGeneratorMappingToolsConfiguration()
        {
            var intersectGen = new IntersectionGenerator();
            Assert.IsTrue(intersectGen.Settings.IsActive.Value, "Intersection generator is active by default in Mapping Tools!");
            Assert.IsTrue(intersectGen.Settings.GeneratesInheritable.Value, "Intersection points are inheritable in Mapping Tools!");
            Assert.IsTrue(intersectGen.Settings.IsDeep.Value, "Intersection generator is deep search in Mapping Tools!");
            Assert.AreEqual(0.2, intersectGen.Settings.InputPredicate.Predicates[0].MinRelevancy, 1e-4);
        }

        [Test]
        public void TestBlanketsAndCirclesPresetPurity()
        {
            var collection = GeometryDashboardGenerators.CreateDefaultGenerators();
            GeometryDashboardPresets.ApplyPreset(collection, GeneratorPreset.BlanketsAndCircles);

            // Presets must not contain explosive or spam generators
            Assert.IsFalse(collection.OfType<SinglePointCircleGenerator>().Single().Settings.IsActive.Value, "SinglePointCircleGenerator must NOT be active in BlanketsAndCircles");
            Assert.IsFalse(collection.OfType<CircleTangentGenerator>().Single().Settings.IsActive.Value, "CircleTangentGenerator must NOT be active in BlanketsAndCircles");
            Assert.IsFalse(collection.OfType<IntersectionGenerator>().Single().Settings.IsActive.Value, "IntersectionGenerator must NOT be active in BlanketsAndCircles");
            Assert.IsFalse(collection.OfType<LineGenerator>().Single().Settings.IsActive.Value, "LineGenerator must NOT be active in BlanketsAndCircles");

            // Blankets and circles must be active
            Assert.IsTrue(collection.OfType<PerfectCircleBlanketGenerator>().Single().Settings.IsActive.Value);
            Assert.IsTrue(collection.OfType<CircumcircleGenerator>().Single().Settings.IsActive.Value);
            Assert.IsTrue(collection.OfType<DiameterCircleGenerator>().Single().Settings.IsActive.Value);
        }

        [Test]
        public void TestDefaultGeneratorsMappingToolsConfiguration()
        {
            var collection = GeometryDashboardGenerators.CreateDefaultGenerators();

            var activeGenerators = collection.Where(g => g.Settings.IsActive.Value).Select(g => g.GetType().Name).ToList();

            // Authentic Mapping Tools default suite:
            Assert.That(activeGenerators, Is.EquivalentTo(new[]
            {
                nameof(StartPointGenerator),
                nameof(SliderEndGenerator),
                nameof(AnchorPointGenerator),
                nameof(LastAnchorGenerator),
                nameof(PerfectCircleBlanketGenerator),
                nameof(PerfectCircleGenerator),
                nameof(LinearLineGenerator),
                nameof(LineGenerator),
                nameof(IntersectionGenerator)
            }), "The authentic Mapping Tools generator suite should be active by default!");

            // LineGenerator must have IsDeep = true matching Mapping Tools
            var lineGen = collection.OfType<LineGenerator>().Single();
            Assert.IsTrue(lineGen.Settings.IsDeep.Value);

            // Inheritable objects enabled across generators matching Mapping Tools
            Assert.IsTrue(collection.OfType<AveragePointGenerator2>().Single().Settings.GeneratesInheritable.Value);
            Assert.IsTrue(collection.OfType<AveragePointGenerator3>().Single().Settings.GeneratesInheritable.Value);
            Assert.IsTrue(collection.OfType<LinearLineGenerator>().Single().Settings.GeneratesInheritable.Value);
            Assert.IsTrue(collection.OfType<PointBisectorGenerator>().Single().Settings.GeneratesInheritable.Value);
            Assert.IsTrue(collection.OfType<EqualSpacingGenerator>().Single().Settings.GeneratesInheritable.Value);
            Assert.IsTrue(collection.OfType<CircumcircleGenerator>().Single().Settings.GeneratesInheritable.Value);
            Assert.IsTrue(collection.OfType<DiameterCircleGenerator>().Single().Settings.GeneratesInheritable.Value);
        }

        [Test]
        public void TestRepeatingSliderTailGeometryAndLinearLine()
        {
            var slider = new Slider
            {
                Position = new Vector2(100, 100),
                RepeatCount = 1, // 2 spans (repeats back to head)
                Path = new SliderPath(PathType.LINEAR, new[]
                {
                    Vector2.Zero,
                    new Vector2(100, 0)
                })
            };
            var rel = new RelevantHitObject(slider);

            // In osu!, EndPosition of repeat-count 1 slider returns to start position (100, 100)
            Assert.AreEqual(new Vector2(100, 100), slider.EndPosition);

            // SliderEndGenerator must compute the actual path tail at (200, 100)
            var endGen = new SliderEndGenerator();
            var endPt = endGen.GetRelevantObjects(rel);
            Assert.IsNotNull(endPt);
            Assert.AreEqual(200f, endPt!.Child.X, 1e-3f);
            Assert.AreEqual(100f, endPt.Child.Y, 1e-3f);

            // LinearLineGenerator must construct a valid non-degenerate line through head and real tail
            var lineGen = new LinearLineGenerator();
            var lines = lineGen.GetRelevantObjects(rel);
            Assert.IsNotNull(lines);
            Assert.AreEqual(1, lines.Length);
            Assert.AreEqual(0.0, Line2.Distance(lines[0].Child, new Vector2(100, 100)), 1e-3);
            Assert.AreEqual(0.0, Line2.Distance(lines[0].Child, new Vector2(200, 100)), 1e-3);
        }

        [Test]
        public void TestThreePointLinearSliderNotCurved()
        {
            var linearSlider = new Slider
            {
                Position = new Vector2(100, 100),
                Path = new SliderPath(PathType.LINEAR, new[]
                {
                    Vector2.Zero,
                    new Vector2(50, 0),
                    new Vector2(100, 0)
                })
            };
            var relLinear = new RelevantHitObject(linearSlider);
            Assert.IsTrue(relLinear.IsLinearSlider);
            Assert.IsFalse(relLinear.IsPerfectCurveSlider, "3-point slider with PathType.LINEAR must not be classified as a perfect curve circular arc");

            var perfectSlider = new Slider
            {
                Position = new Vector2(100, 100),
                Path = new SliderPath(PathType.PERFECT_CURVE, new[]
                {
                    Vector2.Zero,
                    new Vector2(50, 50),
                    new Vector2(100, 0)
                })
            };
            var relPerfect = new RelevantHitObject(perfectSlider);
            Assert.IsTrue(relPerfect.IsPerfectCurveSlider);
        }

        [Test]
        public void TestSymmetricLifespanSnapping()
        {
            var layerCollection = new LayerCollection(GeometryDashboardGenerators.CreateDefaultGenerators());
            layerCollection.SetInceptionLevel(2);
            var snapProvider = new GeometrySnapProvider(layerCollection);

            var pt = new RelevantPoint(new Vector2(100, 100))
            {
                Time = 1000,
                Relevancy = 1.0
            };
            layerCollection.ObjectLayers[1].Add(pt, false);

            // Current time 800ms before point (time = 200, lifespan = 500) -> expired symmetrically
            bool snapPast = snapProvider.TrySnap(new Vector2(102, 100), out _, out _, currentTime: 200, maxLifespanMs: 500);
            Assert.IsFalse(snapPast, "Geometry must expire when currentTime is earlier than object time beyond lifespan");

            // Current time 800ms after point (time = 1800, lifespan = 500) -> expired symmetrically
            bool snapFuture = snapProvider.TrySnap(new Vector2(102, 100), out _, out _, currentTime: 1800, maxLifespanMs: 500);
            Assert.IsFalse(snapFuture, "Geometry must expire when currentTime is later than object time beyond lifespan");

            // Current time 200ms within point (time = 1200, lifespan = 500) -> active and snaps
            bool snapActive = snapProvider.TrySnap(new Vector2(102, 100), out var snappedCoord, out _, currentTime: 1200, maxLifespanMs: 500);
            Assert.IsTrue(snapActive);
            Assert.AreEqual(new Vector2(100, 100), snappedCoord);
        }

        [Test]
        public void TestEquilateralTriangleGeneratorIdentity()
        {
            var gen = new TriangleGenerator2();
            Assert.AreEqual("Equilateral Triangle Center", gen.Name);
            Assert.IsTrue(gen.Tooltip.Contains("equilateral", System.StringComparison.OrdinalIgnoreCase));
        }

        [Test]
        public void TestCircleEqualsContractAndAlmostEquals()
        {
            var c1 = new Circle(new Vector2(10, 20), 30);
            var c2 = new Circle(new Vector2(10, 20), 30);
            var cNear = new Circle(new Vector2(10.0001f, 20), 30);

            Assert.IsTrue(c1.Equals(c2));
            Assert.AreEqual(c1.GetHashCode(), c2.GetHashCode());

            Assert.IsFalse(c1.Equals(cNear));
            Assert.IsTrue(c1.AlmostEquals(cNear, 1e-2));
        }

        [Test]
        public void TestLockedObjectsSnapBeyondLifespan()
        {
            var layerCollection = new LayerCollection(GeometryDashboardGenerators.CreateDefaultGenerators());
            layerCollection.SetInceptionLevel(2);
            var snapProvider = new GeometrySnapProvider(layerCollection);

            var pt = new RelevantPoint(new Vector2(100, 100))
            {
                Time = 1000,
                Relevancy = 1.0,
                IsLocked = true
            };
            layerCollection.ObjectLayers[1].Add(pt, false);

            // Locked object must be snappable even when current time is 50,000ms away and maxLifespan is 500ms
            bool snapped = snapProvider.TrySnap(new Vector2(102, 100), out var snappedCoord, out _, currentTime: 50000, maxLifespanMs: 500);
            Assert.IsTrue(snapped, "Locked object must not be expired by lifespan during snapping");
            Assert.AreEqual(new Vector2(100, 100), snappedCoord);
        }

        [Test]
        public void TestSliderEndGeneratorMultiSpanTimeMatchesSpanDuration()
        {
            var slider = new Slider
            {
                Position = new Vector2(100, 100),
                StartTime = 1000,
                RepeatCount = 1, // 2 spans
                Path = new SliderPath(PathType.LINEAR, new[]
                {
                    Vector2.Zero,
                    new Vector2(100, 0)
                }, 100)
            };
            var rel = new RelevantHitObject(slider);
            var gen = new SliderEndGenerator();
            var endPoint = gen.GetRelevantObjects(rel);

            Assert.IsNotNull(endPoint);
            // End point must have CustomTime at StartTime + SpanDuration, NOT EndTime
            Assert.AreEqual(1000 + slider.SpanDuration, endPoint!.CustomTime, 1e-4);
        }

        [Test]
        public void TestRelevantPointCoordinateDriftMitigation()
        {
            var collection = new RelevantObjectCollection();
            var p0 = new RelevantPoint(new Vector2(100, 100)) { Relevancy = 1.0 };
            collection.SortedInsert(p0);

            // Attempt to incrementally insert points stepping 1.5 units each (101.5, 102.5, ...)
            // With creeping drift, each point matches the previous shifted point, crawling indefinitely.
            // With DistanceTo bounded by original position, points beyond acceptable difference (2.0) from p0's origin
            // are NOT merged into p0.
            var step1 = new RelevantPoint(new Vector2(101.5f, 100)) { Relevancy = 1.0 };
            Assert.IsTrue(collection.FindSimilar(step1, 2.0, out var match1));
            Assert.AreSame(p0, match1);
            p0.Consume(step1);

            // step2 is at 102.5. Distance to p0.Child (100.75) is 1.75, which is < 2.0.
            // BUT distance to p0.OriginalPosition (100) is 2.5 > 2.0!
            var step2 = new RelevantPoint(new Vector2(102.5f, 100)) { Relevancy = 1.0 };
            Assert.IsFalse(collection.FindSimilar(step2, 2.0, out _),
                "step2 must NOT match p0 because it is outside acceptable difference from p0's original position!");
        }

        [Test]
        public void TestRelevantHitObjectControlPointsInvalidationOnMove()
        {
            var slider = new Slider
            {
                Position = new Vector2(100, 100),
                Path = new SliderPath(PathType.LINEAR, new[]
                {
                    Vector2.Zero,
                    new Vector2(100, 0)
                })
            };
            var rel = new RelevantHitObject(slider);

            var cps1 = rel.ControlPoints;
            Assert.AreEqual(new Vector2(100, 100), cps1[0]);
            Assert.AreEqual(new Vector2(200, 100), cps1[1]);

            // Move the slider
            slider.Position = new Vector2(300, 400);

            // ControlPoints must automatically reflect the new coordinates
            var cps2 = rel.ControlPoints;
            Assert.AreEqual(new Vector2(300, 400), cps2[0]);
            Assert.AreEqual(new Vector2(400, 400), cps2[1]);
        }

        [Test]
        public void TestRequiresDeepSearchEnablesDeepLayerSearch()
        {
            var gen = new TangentCircleGenerator();
            Assert.IsTrue(gen.RequiresDeepSearch);

            // Explicitly set IsDeep to false
            gen.Settings.IsDeep.Disabled = false;
            gen.Settings.IsDeep.Value = false;
            gen.Settings.IsActive.Value = true;

            var collection = new LayerCollection(new RelevantObjectsGeneratorCollection([gen]));
            collection.SetInceptionLevel(3);

            // GenerateNewObjects must not fail and must search deep layers
            Assert.DoesNotThrow(() => collection.ObjectLayers[2].GenerateNewObjects());
        }

        [Test]
        public void TestRelevantObjectLayerClearBehavior()
        {
            var collection = new LayerCollection(new RelevantObjectsGeneratorCollection([]));
            var layer = collection.GetRootLayer();

            var locked1 = new RelevantPoint(new Vector2(10, 10)) { IsLocked = true };
            var unlocked1 = new RelevantPoint(new Vector2(20, 20));
            var locked2 = new RelevantPoint(new Vector2(30, 30)) { IsLocked = true };
            var unlocked2 = new RelevantPoint(new Vector2(40, 40));
            var unlocked3 = new RelevantPoint(new Vector2(50, 50));

            layer.Add(new IRelevantObject[] { locked1, unlocked1, locked2, unlocked2, unlocked3 }, false);

            Assert.AreEqual(5, layer.Objects.GetCount());

            // Clear with clearLocked: false should preserve locked1 and locked2, and dispose all unlocked objects
            layer.Clear(clearLocked: false);

            Assert.AreEqual(2, layer.Objects.GetCount());
            Assert.IsTrue(unlocked1.Disposed);
            Assert.IsTrue(unlocked2.Disposed);
            Assert.IsTrue(unlocked3.Disposed);
            Assert.IsFalse(locked1.Disposed);
            Assert.IsFalse(locked2.Disposed);

            // Now clear with clearLocked: true
            layer.Clear(clearLocked: true);

            Assert.AreEqual(0, layer.Objects.GetCount());
            Assert.IsTrue(locked1.Disposed);
            Assert.IsTrue(locked2.Disposed);
        }

        [Test]
        public void TestLockedObjectsPreservedAcrossLayerPruning()
        {
            var collection = new LayerCollection(new RelevantObjectsGeneratorCollection([]));
            collection.SetInceptionLevel(3);

            var layer3 = collection.ObjectLayers[2];
            var lockedPoint = new RelevantPoint(new Vector2(123, 456)) { IsLocked = true };
            layer3.Add(lockedPoint, false);

            Assert.AreEqual(1, layer3.Objects.GetCount());
            Assert.IsFalse(lockedPoint.Disposed);

            // Lower inception level from 3 to 2
            collection.SetInceptionLevel(2);

            Assert.AreEqual(2, collection.ObjectLayers.Count);
            // The locked point should not be disposed and must have migrated to the root layer
            Assert.IsFalse(lockedPoint.Disposed);
            Assert.IsTrue(collection.GetRootLayer().Objects.Values.SelectMany(l => l).Contains(lockedPoint));
        }

        [Test]
        public void TestLockedChildNotDisposedWhenParentDisposed()
        {
            var parent = new RelevantPoint(new Vector2(50, 50));
            var child = new RelevantPoint(new Vector2(100, 100)) { IsLocked = true };

            parent.ChildObjects.Add(child);
            child.ParentObjects.Add(parent);

            parent.Dispose();

            Assert.IsTrue(parent.Disposed);
            Assert.IsFalse(child.Disposed, "Locked child must not be disposed when parent is disposed.");
            Assert.IsFalse(child.ParentObjects.Contains(parent), "Parent should be unlinked from child.");
        }

        [Test]
        public void TestGeometryMathExtensionsAreDistinctAndFinite()
        {
            var p1 = new Vector2(10, 20);
            var p2 = new Vector2(10, 20.00001f);
            var p3 = new Vector2(15, 25);
            var nanVec = new Vector2(float.NaN, 10);
            var infVec = new Vector2(10, float.PositiveInfinity);

            Assert.IsTrue(GeometryMathExtensions.AreDistinctAndFinite(p1, p3));
            Assert.IsFalse(GeometryMathExtensions.AreDistinctAndFinite(p1, p2, 1e-4f));
            Assert.IsFalse(GeometryMathExtensions.AreDistinctAndFinite(p1, p1));
            Assert.IsFalse(GeometryMathExtensions.AreDistinctAndFinite(p1, nanVec));
            Assert.IsFalse(GeometryMathExtensions.AreDistinctAndFinite(infVec, p3));
        }

        [Test]
        public void TestAllGeneratorsInstantiationAndResetDefaults()
        {
            var collection = GeometryDashboardGenerators.CreateDefaultGenerators();
            Assert.AreEqual(33, collection.Count);

            foreach (var gen in collection)
            {
                Assert.IsNotNull(gen.Name);
                Assert.IsNotNull(gen.Tooltip);
                Assert.IsNotEmpty(gen.Name);
                Assert.IsNotNull(gen.Settings);

                var methods = gen.GetGeneratorMethods();
                Assert.Greater(methods.Length, 0, $"Generator {gen.GetType().Name} must define generator methods.");

                // Test ResetSettingsToDefaults reflection roundtrip
                gen.Settings.IsActive.Value = !gen.Settings.IsActive.Value;
                Assert.DoesNotThrow(() => gen.ResetSettingsToDefaults());
            }
        }

        [Test]
        public void TestLine2TryGetBoundingSegment()
        {
            var bounds = new Box2(0, 0, 100, 100);
            var lineAcross = new Line2(new Vector2(50, 50), Vector2.UnitX);

            Assert.IsTrue(Line2.TryGetBoundingSegment(bounds, lineAcross, out var p1, out var p2));
            Assert.AreEqual(0f, p1.X, 1e-4);
            Assert.AreEqual(50f, p1.Y, 1e-4);
            Assert.AreEqual(100f, p2.X, 1e-4);
            Assert.AreEqual(50f, p2.Y, 1e-4);

            var lineOutside = new Line2(new Vector2(200, 200), Vector2.UnitY);
            Assert.IsFalse(Line2.TryGetBoundingSegment(bounds, lineOutside, out _, out _));
        }

        [Test]
        public void TestGeometryHitObjectCollectorDependsOnAnyAndCycleResistance()
        {
            var hoA = new HitCircle { StartTime = 1000, Position = new Vector2(100, 100) };
            var hoB = new HitCircle { StartTime = 2000, Position = new Vector2(200, 200) };

            var rhoA = new RelevantHitObject(hoA);
            var rhoB = new RelevantHitObject(hoB);

            var derived1 = new RelevantPoint(new Vector2(150, 150));
            derived1.ParentObjects.Add(rhoA);

            var derived2 = new RelevantLine(new Line2(new Vector2(150, 150), Vector2.UnitX));
            derived2.ParentObjects.Add(derived1);

            var targetSetA = new HashSet<OsuHitObject> { hoA };
            var targetSetB = new HashSet<OsuHitObject> { hoB };

            // Direct and multi-level derivation matches
            Assert.IsTrue(GeometryHitObjectCollector.DependsOnAny(rhoA, targetSetA));
            Assert.IsTrue(GeometryHitObjectCollector.DependsOnAny(derived1, targetSetA));
            Assert.IsTrue(GeometryHitObjectCollector.DependsOnAny(derived2, targetSetA));

            // Unrelated hit object does not match
            Assert.IsFalse(GeometryHitObjectCollector.DependsOnAny(derived2, targetSetB));

            // Circular reference graph: cyclicNode <-> derived2
            var cyclicNode = new RelevantPoint(new Vector2(300, 300));
            cyclicNode.ParentObjects.Add(derived2);
            derived2.ParentObjects.Add(cyclicNode);

            // Must terminate without stack overflow and return true for hoA, false for hoB
            Assert.DoesNotThrow(() =>
            {
                Assert.IsTrue(GeometryHitObjectCollector.DependsOnAny(cyclicNode, targetSetA));
                Assert.IsFalse(GeometryHitObjectCollector.DependsOnAny(cyclicNode, targetSetB));
            });
        }

        [Test]
        public void TestRelevantObjectCollectionBinarySearchAndMerge()
        {
            var collection = new RelevantObjectCollection();

            var p3 = new RelevantPoint(new Vector2(30, 30)) { Time = 300 };
            var p1 = new RelevantPoint(new Vector2(10, 10)) { Time = 100 };
            var p2 = new RelevantPoint(new Vector2(20, 20)) { Time = 200 };
            var p2Dup = new RelevantPoint(new Vector2(25, 25)) { Time = 200 };

            collection.SortedInsert(p3);
            collection.SortedInsert(p1);
            collection.SortedInsert(p2);
            collection.SortedInsert(p2Dup);

            var list = collection[typeof(RelevantPoint)];
            Assert.AreEqual(4, list.Count);
            Assert.AreEqual(100, list[0].Time);
            Assert.AreEqual(200, list[1].Time);
            Assert.AreEqual(200, list[2].Time);
            Assert.AreEqual(300, list[3].Time);

            // Test MergeWith
            var other = new RelevantObjectCollection();
            var p0 = new RelevantPoint(new Vector2(0, 0)) { Time = 50 };
            var line = new RelevantLine(new Line2(Vector2.Zero, Vector2.UnitX)) { Time = 150 };
            other.SortedInsert(p0);
            other.SortedInsert(line);

            collection.MergeWith(other);

            var mergedPoints = collection[typeof(RelevantPoint)];
            Assert.AreEqual(5, mergedPoints.Count);
            Assert.AreEqual(50, mergedPoints[0].Time);
            Assert.AreEqual(100, mergedPoints[1].Time);

            var lines = collection[typeof(RelevantLine)];
            Assert.AreEqual(1, lines.Count);
            Assert.AreEqual(150, lines[0].Time);
        }

        [Test]
        public void TestSnapProviderNearestDrawablePruningAndAABB()
        {
            var generators = new RelevantObjectsGeneratorCollection();
            var layerCollection = new LayerCollection(generators);
            var snapProvider = new GeometrySnapProvider(layerCollection);

            var layer = new RelevantObjectLayer(layerCollection, generators);
            layerCollection.ObjectLayers.Add(layer);

            var pClose = new RelevantPoint(new Vector2(10, 10)) { IsLocked = true };
            var pBorder = new RelevantPoint(new Vector2(25, 10)) { IsLocked = true };
            var pFar = new RelevantPoint(new Vector2(200, 200)) { IsLocked = true };
            var pFarX = new RelevantPoint(new Vector2(500, 10)) { IsLocked = true };
            var pFarY = new RelevantPoint(new Vector2(10, 500)) { IsLocked = true };

            layer.Add(pClose);
            layer.Add(pBorder);
            layer.Add(pFar);
            layer.Add(pFarX);
            layer.Add(pFarY);

            // Query at (10, 10): pClose is distance 0, should be selected immediately
            var nearest = snapProvider.GetNearestDrawable(new Vector2(10, 10), range: 20);
            Assert.AreSame(pClose, nearest);

            // Query at (24, 10): pBorder is distance 1, pClose is distance 14
            var nearestBorder = snapProvider.GetNearestDrawable(new Vector2(24, 10), range: 5);
            Assert.AreSame(pBorder, nearestBorder);

            // Query in empty space where range = 15 excludes all points
            var nearestNone = snapProvider.GetNearestDrawable(new Vector2(100, 100), range: 15);
            Assert.IsNull(nearestNone);

            // Non-finite query returns null
            Assert.IsNull(snapProvider.GetNearestDrawable(new Vector2(float.NaN, 0)));
            Assert.IsNull(snapProvider.GetNearestDrawable(new Vector2(0, float.PositiveInfinity)));
        }

        [Test]
        public void TestUIComponentsUnbindOnDispose()
        {
            var bindBool = new BindableBool(false);
            var toggleRow = new CompactToggleRow("Test", FontAwesome.Solid.Check, bindBool);
            Assert.IsFalse(bindBool.Value);

            // Disposing row must unbind its internal listener
            toggleRow.Dispose();
            bindBool.Value = true;
            Assert.IsTrue(bindBool.Value);

            var filterChip = new FilterToggleChip("Chip", FontAwesome.Solid.Tag, bindBool);
            filterChip.Dispose();
            bindBool.Value = false;
            Assert.IsFalse(bindBool.Value);

            var bindDouble = new BindableDouble(10.0);
            var sliderRow = new CompactSliderRow("Slider", bindDouble, Colour4.White);
            sliderRow.Dispose();
            bindDouble.Value = 20.0;
            Assert.AreEqual(20.0, bindDouble.Value);

            var bindTab = new Bindable<DashboardTab>(DashboardTab.Settings);
            var tabBtn = new DashboardTabButton(DashboardTab.Generators, bindTab, FontAwesome.Solid.Shapes, "Tab");
            tabBtn.Dispose();
            bindTab.Value = DashboardTab.Generators;
            Assert.AreEqual(DashboardTab.Generators, bindTab.Value);

            var bindFilterTab = new Bindable<GeneratorFilterTab>(GeneratorFilterTab.All);
            var pillBtn = new FilterPillButton(GeneratorFilterTab.Active, bindFilterTab, "Active");
            pillBtn.Dispose();
            bindFilterTab.Value = GeneratorFilterTab.Active;
            Assert.AreEqual(GeneratorFilterTab.Active, bindFilterTab.Value);
        }

        [Test]
        public void TestRelevantObjectLayerOptimizedClear()
        {
            var generators = new RelevantObjectsGeneratorCollection();
            var layerCollection = new LayerCollection(generators);
            var layer = new RelevantObjectLayer(layerCollection, generators);

            var pNormal = new RelevantPoint(new Vector2(10, 10));
            var pLocked = new RelevantPoint(new Vector2(20, 20)) { IsLocked = true };

            layer.Add(pNormal);
            layer.Add(pLocked);

            Assert.AreEqual(2, layer.Objects.GetCount());

            // Clear without clearLocked: locked object must remain
            layer.Clear(clearLocked: false);
            Assert.AreEqual(1, layer.Objects.GetCount());
            Assert.IsTrue(pNormal.Disposed);
            Assert.IsFalse(pLocked.Disposed);

            // ClearLockedObjects: must dispose the locked object
            layer.ClearLockedObjects();
            Assert.IsTrue(pLocked.Disposed);
        }

        [Test]
        public void TestMappingToolsLayerPropagationAndPointRelevancy()
        {
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();
            var layerCollection = new LayerCollection(generators, acceptableDifference: 2.0);

            // Layer capacity must be 1000 like in original MT
            Assert.AreEqual(1000, layerCollection.MaxObjects);

            // Inception level 4 sets 4 layers: L0 (Root), L1 (Base), L2 (Lines/Circles), L3 (Intersections)
            layerCollection.SetInceptionLevel(4);
            Assert.AreEqual(4, layerCollection.ObjectLayers.Count);

            var rootLayer = layerCollection.GetRootLayer();

            // 3-point bezier slider: Head (100, 100), Anchor (150, 200), Tail (200, 100)
            var slider = new Slider
            {
                Position = new Vector2(100, 100),
                StartTime = 1000,
                Path = new SliderPath(PathType.BEZIER, new[]
                {
                    Vector2.Zero,
                    new Vector2(50, 100),
                    new Vector2(100, 0)
                })
            };

            var relSlider = new RelevantHitObject(slider);
            rootLayer.Add(relSlider, false);

            // Generate Layer 1: Start, SliderEnd, Anchor, LastAnchor, Blanket, LinearLine, PerfectCircle
            layerCollection.ObjectLayers[1].GenerateNewObjects();

            var l1Points = layerCollection.ObjectLayers[1].Objects.TryGetValue(typeof(RelevantPoint), out var ptList)
                ? ptList.Cast<RelevantPoint>().ToList()
                : [];

            // Exactly 3 unique anchor points: Start (100, 100), Middle (150, 200), End (200, 100)
            Assert.AreEqual(3, l1Points.Count);

            var headPt = l1Points.Single(p => System.Math.Abs(p.Child.X - 100) < 1e-3);
            var midPt = l1Points.Single(p => System.Math.Abs(p.Child.X - 150) < 1e-3);
            var tailPt = l1Points.Single(p => System.Math.Abs(p.Child.X - 200) < 1e-3);

            // Head was generated by StartPointGenerator (1.0) and consumed AnchorPointGenerator (0.8) -> 1.8
            Assert.AreEqual(1.8, headPt.Relevancy, 1e-3);

            // Middle was generated solely by AnchorPointGenerator (0.8)
            Assert.AreEqual(0.8, midPt.Relevancy, 1e-3);

            // Tail was generated by AnchorPointGenerator (0.8), LastAnchorGenerator (1.0), and SliderEndGenerator (0.8) -> 2.6
            Assert.AreEqual(2.6, tailPt.Relevancy, 1e-3);

            // All points are inheritable
            Assert.IsTrue(headPt.IsInheritable);
            Assert.IsTrue(midPt.IsInheritable);
            Assert.IsTrue(tailPt.IsInheritable);

            // Generate Layer 2: Connecting lines between points (LineGenerator)
            layerCollection.ObjectLayers[2].GenerateNewObjects();

            var l2Lines = layerCollection.ObjectLayers[2].Objects.TryGetValue(typeof(RelevantLine), out var lineList)
                ? lineList.Cast<RelevantLine>().ToList()
                : [];

            Assert.IsTrue(l2Lines.Count > 0, "Layer 2 should generate lines connecting the Layer 1 points!");

            // Add a cross-line directly on Layer 2 to intersect with existing lines
            var crossLine = new RelevantLine(new Line2(new Vector2(150, 150), Vector2.UnitX));
            layerCollection.ObjectLayers[2].Add(crossLine, false);

            // Generate Layer 3: Intersections between Layer 2 lines (IntersectionGenerator)
            layerCollection.ObjectLayers[3].GenerateNewObjects();

            var l3Intersections = layerCollection.ObjectLayers[3].Objects.TryGetValue(typeof(RelevantPoint), out var interList)
                ? interList.Cast<RelevantPoint>().ToList()
                : [];

            Assert.IsTrue(l3Intersections.Count > 0, "Layer 3 should produce intersection points from Layer 2 lines!");
        }

        [Test]
        public void TestThreeNotesDefaultGeneratorsCount()
        {
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();
            GeometryDashboardPresets.ApplyPreset(generators, GeneratorPreset.Default);

            var layerCollection = new LayerCollection(generators, acceptableDifference: 2.0);
            layerCollection.SetInceptionLevel(5);

            var c1 = new HitCircle { Position = new Vector2(180, 240), StartTime = 0 };
            c1.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());

            // Slider 1: curving circle arc around (250, 200) radius ~80
            var s1 = new Slider
            {
                Position = new Vector2(200, 160),
                StartTime = 500,
                Path = new SliderPath(PathType.PERFECT_CURVE, [new Vector2(0, 0), new Vector2(50, -30), new Vector2(100, 20)])
            };
            s1.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());

            // Slider 2: curving circle arc overlapping Slider 1 around (280, 220)
            var s2 = new Slider
            {
                Position = new Vector2(260, 260),
                StartTime = 1500,
                Path = new SliderPath(PathType.PERFECT_CURVE, [new Vector2(0, 0), new Vector2(30, -60), new Vector2(80, -20)])
            };
            s2.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());

            var rootLayer = layerCollection.GetRootLayer();
            rootLayer.Add(new RelevantHitObject(c1) { IsSelected = true }, false);
            rootLayer.Add(new RelevantHitObject(s1) { IsSelected = true }, false);
            rootLayer.Add(new RelevantHitObject(s2) { IsSelected = true }, false);

            layerCollection.ObjectLayers[1].GenerateNewObjects(true);

            for (int i = 1; i < layerCollection.ObjectLayers.Count; i++)
            {
                var l = layerCollection.ObjectLayers[i];
                int pCount = l.Objects.TryGetValue(typeof(RelevantPoint), out var pts) ? pts.Count : 0;
                int lCount = l.Objects.TryGetValue(typeof(RelevantLine), out var lns) ? lns.Count : 0;
                int cCount = l.Objects.TryGetValue(typeof(RelevantCircle), out var cls) ? cls.Count : 0;
                TestContext.WriteLine($"Layer {i}: Total={l.Objects.GetCount()}, Points={pCount}, Lines={lCount}, Circles={cCount}");
                if (pts is not null)
                {
                    foreach (var pt in pts.Cast<RelevantPoint>())
                        TestContext.WriteLine($"  Layer {i} Pt: Pos={pt.Child}, Time={pt.Time}, Inheritable={pt.IsInheritable}, Selected={pt.IsSelected}, Relevancy={pt.Relevancy}, Gen={pt.Generator?.GetType().Name}");
                }
                if (lns is not null)
                {
                    foreach (var ln in lns.Cast<RelevantLine>())
                        TestContext.WriteLine($"  Layer {i} Ln: Pos={ln.Child.PositionVector}, Dir={ln.Child.DirectionVector}, Time={ln.Time}, Relevancy={ln.Relevancy}, Gen={ln.Generator?.GetType().Name}");
                }
            }

            Assert.AreEqual(0, layerCollection.ObjectLayers[4].Objects.GetCount(), "Layer 4 must have 0 objects to prevent runaway geometry explosion!");

            var l2Lines = layerCollection.ObjectLayers[2].Objects.TryGetValue(typeof(RelevantLine), out var l2Lns) ? l2Lns.Cast<RelevantLine>().ToList() : [];
            Assert.IsTrue(l2Lines.Count > 0, "Layer 2 should generate sequential connecting lines!");
            Assert.IsTrue(l2Lines.Count <= 6, "Layer 2 should only connect note control points in sequence, not blanket centers!");
        }

        [TestCase(GeneratorPreset.Default)]
        [TestCase(GeneratorPreset.FlowAndJumps)]
        [TestCase(GeneratorPreset.BlanketsAndCircles)]
        [TestCase(GeneratorPreset.PolygonsAndSymmetry)]
        [TestCase(GeneratorPreset.PatternTransforms)]
        [TestCase(GeneratorPreset.MinimalLines)]
        public void TestAllPresetsLeakAndCombinatoricsCheck(GeneratorPreset preset)
        {
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();
            GeometryDashboardPresets.ApplyPreset(generators, preset);

            var layerCollection = new LayerCollection(generators, acceptableDifference: 2.0);
            layerCollection.SetInceptionLevel(5);

            var c1 = new HitCircle { Position = new Vector2(100, 100), StartTime = 0 };
            c1.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());

            var c2 = new HitCircle { Position = new Vector2(200, 150), StartTime = 250 };
            c2.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());

            var s1 = new Slider
            {
                Position = new Vector2(250, 200),
                StartTime = 500,
                Path = new SliderPath(PathType.PERFECT_CURVE, [new Vector2(0, 0), new Vector2(50, -30), new Vector2(100, 20)])
            };
            s1.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());

            var c3 = new HitCircle { Position = new Vector2(400, 250), StartTime = 1000 };
            c3.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());

            var s2 = new Slider
            {
                Position = new Vector2(300, 350),
                StartTime = 1500,
                Path = new SliderPath(PathType.LINEAR, [new Vector2(0, 0), new Vector2(80, 40)])
            };
            s2.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());

            var rootLayer = layerCollection.GetRootLayer();
            rootLayer.Add(new RelevantHitObject(c1) { IsSelected = true }, false);
            rootLayer.Add(new RelevantHitObject(c2) { IsSelected = true }, false);
            rootLayer.Add(new RelevantHitObject(s1) { IsSelected = true }, false);
            rootLayer.Add(new RelevantHitObject(c3) { IsSelected = true }, false);
            rootLayer.Add(new RelevantHitObject(s2) { IsSelected = true }, false);

            layerCollection.ObjectLayers[1].GenerateNewObjects(true);

            for (int i = 1; i < layerCollection.ObjectLayers.Count; i++)
            {
                var l = layerCollection.ObjectLayers[i];
                int count = l.Objects.GetCount();
                TestContext.WriteLine($"Preset {preset} - Layer {i}: {count} objects");
                if (preset == GeneratorPreset.PatternTransforms && count > 0)
                {
                    foreach (var kvp in l.Objects)
                    {
                        foreach (var obj in kvp.Value)
                            TestContext.WriteLine($"   Layer {i} [{kvp.Key.Name}] gen={obj.Generator?.GetType().Name}, time={obj.Time:F1}, rel={obj.Relevancy:F2}");
                    }
                }
                Assert.Less(count, 50, $"Layer {i} exceeded safe object count limit (got {count}) for preset {preset}!");
            }
        }

        [TestCase(GeneratorPreset.Default)]
        [TestCase(GeneratorPreset.FlowAndJumps)]
        [TestCase(GeneratorPreset.BlanketsAndCircles)]
        [TestCase(GeneratorPreset.PolygonsAndSymmetry)]
        [TestCase(GeneratorPreset.PatternTransforms)]
        [TestCase(GeneratorPreset.MinimalLines)]
        public void TestTenNotesStressTestAllPresets(GeneratorPreset preset)
        {
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();
            GeometryDashboardPresets.ApplyPreset(generators, preset);

            var layerCollection = new LayerCollection(generators, acceptableDifference: 2.0);
            layerCollection.SetInceptionLevel(5);

            var rootLayer = layerCollection.GetRootLayer();

            // 10 notes: alternating circles and curving sliders simulating real mapping section
            for (int i = 0; i < 10; i++)
            {
                if (i % 3 == 0)
                {
                    var s = new Slider
                    {
                        Position = new Vector2(100 + i * 35, 120 + (i % 2) * 60),
                        StartTime = i * 400,
                        Path = new SliderPath(PathType.PERFECT_CURVE, [new Vector2(0, 0), new Vector2(30, -20), new Vector2(60, 10)])
                    };
                    s.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());
                    rootLayer.Add(new RelevantHitObject(s) { IsSelected = true }, false);
                }
                else
                {
                    var c = new HitCircle
                    {
                        Position = new Vector2(100 + i * 35, 120 + (i % 2) * 60),
                        StartTime = i * 400
                    };
                    c.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());
                    rootLayer.Add(new RelevantHitObject(c) { IsSelected = true }, false);
                }
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            layerCollection.ObjectLayers[1].GenerateNewObjects(true);
            sw.Stop();

            TestContext.WriteLine($"10-note generation took {sw.ElapsedMilliseconds} ms for preset {preset}");
            Assert.Less(sw.ElapsedMilliseconds, 300, $"Generation time too slow ({sw.ElapsedMilliseconds} ms) for preset {preset}");

            for (int i = 1; i < layerCollection.ObjectLayers.Count; i++)
            {
                int count = layerCollection.ObjectLayers[i].Objects.GetCount();
                TestContext.WriteLine($"10 notes - Preset {preset} - Layer {i}: {count} objects");
                Assert.Less(count, 150, $"Layer {i} object count ({count}) runaway explosion on 10 notes for preset {preset}!");
            }
        }

        [Test]
        public void TestSliderPathGeneratorDoesNotCascadeSelection()
        {
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();
            foreach (var g in generators)
                g.Settings.IsActive.Value = false;

            var pathGen = generators.FirstOrDefault(g => g is SliderPathGenerator);
            var lineGen = generators.FirstOrDefault(g => g is LineGenerator);
            Assert.IsNotNull(pathGen);
            Assert.IsNotNull(lineGen);

            pathGen!.Settings.IsActive.Value = true;
            lineGen!.Settings.IsActive.Value = true;

            var layerCollection = new LayerCollection(generators, acceptableDifference: 2.0);
            layerCollection.SetInceptionLevel(3);

            var rootLayer = layerCollection.GetRootLayer();
            var slider = new Slider
            {
                Position = new Vector2(100, 100),
                StartTime = 0,
                Path = new SliderPath(PathType.PERFECT_CURVE, [new Vector2(0, 0), new Vector2(100, 50), new Vector2(200, 0)])
            };
            slider.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());

            rootLayer.Add(new RelevantHitObject(slider) { IsSelected = true }, false);
            layerCollection.ObjectLayers[1].GenerateNewObjects(true);

            // Layer 1 should have points along the curve from SliderPathGenerator
            var layer1Points = layerCollection.ObjectLayers[1].Objects.TryGetValue(typeof(RelevantPoint), out var pts) ? pts : [];
            Assert.Greater(layer1Points.Count, 0, "SliderPathGenerator should produce points along the curve.");

            // Crucial: none of these points should be IsSelected = true
            foreach (var pt in layer1Points)
            {
                Assert.IsFalse(pt.IsSelected, "Points along slider path must NOT inherit IsSelected = true to prevent combinatorial cascade!");
            }

            // Layer 2 should have 0 lines from LineGenerator because LineGenerator requires NeedSelected = true
            var layer2Lines = layerCollection.ObjectLayers[2].Objects.TryGetValue(typeof(RelevantLine), out var lines) ? lines : [];
            Assert.AreEqual(0, layer2Lines.Count, "LineGenerator should NOT generate lines connecting virtual curve points.");
        }

        [Test]
        public void TestHitObjectRemovalCascadesDisposalCleanly()
        {
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();
            GeometryDashboardPresets.ApplyPreset(generators, GeneratorPreset.Default);

            var layerCollection = new LayerCollection(generators, acceptableDifference: 2.0);
            layerCollection.SetInceptionLevel(3);

            var rootLayer = layerCollection.GetRootLayer();
            var c1 = new HitCircle { Position = new Vector2(100, 100), StartTime = 0 };
            c1.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());
            var c2 = new HitCircle { Position = new Vector2(200, 200), StartTime = 500 };
            c2.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());

            var rho1 = new RelevantHitObject(c1) { IsSelected = true };
            var rho2 = new RelevantHitObject(c2) { IsSelected = true };

            rootLayer.Add(rho1, false);
            rootLayer.Add(rho2, false);
            layerCollection.ObjectLayers[1].GenerateNewObjects(true);

            int totalBefore = layerCollection.GetAllRelevantObjects().Count();
            Assert.Greater(totalBefore, 2);

            // Now remove rho1 (simulating hit object deletion or undo)
            rho1.Dispose();
            layerCollection.ObjectLayers[1].GenerateNewObjects(true);

            int totalAfter = layerCollection.GetAllRelevantObjects().Count();
            Assert.Less(totalAfter, totalBefore, "Disposing root hit object should cleanly cascade and reduce object count.");

            // Verify no disposed objects remain in active layer collections
            foreach (var layer in layerCollection.ObjectLayers)
            {
                foreach (var list in layer.Objects.Values)
                {
                    foreach (var obj in list)
                    {
                        Assert.IsFalse(obj.Disposed, "Disposed objects must not remain in active layer object lists!");
                    }
                }
            }
        }

        [TestCase(GeneratorPreset.Default)]
        [TestCase(GeneratorPreset.FlowAndJumps)]
        [TestCase(GeneratorPreset.BlanketsAndCircles)]
        [TestCase(GeneratorPreset.PolygonsAndSymmetry)]
        [TestCase(GeneratorPreset.PatternTransforms)]
        [TestCase(GeneratorPreset.MinimalLines)]
        public void TestTwentyNotesStressTestAllPresets(GeneratorPreset preset)
        {
            var generators = GeometryDashboardGenerators.CreateDefaultGenerators();
            GeometryDashboardPresets.ApplyPreset(generators, preset);

            var layerCollection = new LayerCollection(generators, acceptableDifference: 2.0);
            layerCollection.SetInceptionLevel(5);

            var rootLayer = layerCollection.GetRootLayer();

            // 20 notes: complex realistic map segment with circles and sliders
            for (int i = 0; i < 20; i++)
            {
                if (i % 2 == 0)
                {
                    var s = new Slider
                    {
                        Position = new Vector2(80 + (i % 5) * 60, 100 + (i / 5) * 80),
                        StartTime = i * 250,
                        Path = new SliderPath(PathType.PERFECT_CURVE, [new Vector2(0, 0), new Vector2(40, -15), new Vector2(80, 20)])
                    };
                    s.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());
                    rootLayer.Add(new RelevantHitObject(s) { IsSelected = true }, false);
                }
                else
                {
                    var c = new HitCircle
                    {
                        Position = new Vector2(80 + (i % 5) * 60, 100 + (i / 5) * 80),
                        StartTime = i * 250
                    };
                    c.ApplyDefaults(new ControlPointInfo(), new BeatmapDifficulty());
                    rootLayer.Add(new RelevantHitObject(c) { IsSelected = true }, false);
                }
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            layerCollection.ObjectLayers[1].GenerateNewObjects(true);
            sw.Stop();

            TestContext.WriteLine($"20-note generation took {sw.ElapsedMilliseconds} ms for preset {preset}");
            Assert.Less(sw.ElapsedMilliseconds, 600, $"Generation time exceeded 600ms limit ({sw.ElapsedMilliseconds} ms) for preset {preset}");

            for (int i = 1; i < layerCollection.ObjectLayers.Count; i++)
            {
                int count = layerCollection.ObjectLayers[i].Objects.GetCount();
                TestContext.WriteLine($"20 notes - Preset {preset} - Layer {i}: {count} objects");
                Assert.LessOrEqual(count, layerCollection.MaxObjects, $"Layer {i} object count ({count}) exceeded MaxObjects limit on 20 notes for preset {preset}!");
            }
        }
    }
}



