// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.VelocityCurves;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Rulesets.Osu.Tests.MappingTools
{
    [TestFixture]
    public class SlideratorMathTests
    {
        [Test]
        public void TestBezierDistribution()
        {
            var path = new SliderPath(new[]
            {
                new PathControlPoint(new Vector2(0, 0), PathType.BEZIER),
                new PathControlPoint(new Vector2(20, 0)),
                new PathControlPoint(new Vector2(0, 0), PathType.BEZIER),
                new PathControlPoint(new Vector2(300, 0))
            });

            TestContext.WriteLine($"Quadratic White Anchor - Distance: {path.Distance}");
            TestContext.WriteLine($"Pos at 0.05: {path.PositionAt(0.05)}");
            TestContext.WriteLine($"Pos at 0.10: {path.PositionAt(0.10)}");
            TestContext.WriteLine($"Pos at 0.20: {path.PositionAt(0.20)}");
            TestContext.WriteLine($"Pos at 0.50: {path.PositionAt(0.50)}");
        }

        [Test]
        public void TestSlideratorMathNullOrShortSliderReturnsFailure()
        {
            var options = new VelocityCurveOptions(CurveType: CurveType.EaseInOut, StartVelocity: 0.5, EndVelocity: 2.0);

            var nullRes = SlideratorMath.Generate(null!, options);
            Assert.IsFalse(nullRes.IsSuccess);
            Assert.IsNotNull(nullRes.ErrorMessage);

            var shortSlider = new Slider
            {
                Position = new Vector2(100, 100),
                Path = new SliderPath(new[]
                {
                    new PathControlPoint(Vector2.Zero, PathType.LINEAR),
                    new PathControlPoint(new Vector2(2, 0), PathType.LINEAR)
                })
            };

            var shortRes = SlideratorMath.Generate(shortSlider, options);
            Assert.IsFalse(shortRes.IsSuccess);
        }

        [Test]
        public void TestSlideratorMathLinearSliderAccelerating()
        {
            var slider = new Slider
            {
                Position = new Vector2(100, 100),
                Path = new SliderPath(new[]
                {
                    new PathControlPoint(Vector2.Zero, PathType.LINEAR),
                    new PathControlPoint(new Vector2(300, 0), PathType.LINEAR)
                }),
                SliderVelocityMultiplier = 1.0
            };

            var options = new VelocityCurveOptions(
                CurveType: CurveType.EaseIn,
                StartVelocity: 0.5,
                EndVelocity: 2.0
            );

            var res = SlideratorMath.Generate(slider, options);

            Assert.IsTrue(res.IsSuccess);
            TestContext.WriteLine($"LinearSliderAccelerating Points Count: {res.ControlPoints.Count}");
            Assert.Greater(res.ControlPoints.Count, 8);
            Assert.Less(res.ControlPoints.Count, 45);
            Assert.AreEqual(Vector2.Zero, res.ControlPoints[0].Position);
            Assert.AreEqual(300f, res.ControlPoints[^1].Position.X, 1.0f);
            Assert.AreEqual(0f, res.ControlPoints[^1].Position.Y, 1.0f);

            // New expected distance must be greater than original visual distance to accommodate micro-folds
            Assert.Greater(res.NewExpectedDistance, 300.0);
            Assert.Greater(res.NewVelocityMultiplier, 1.0);
        }

        [Test]
        public void TestSlideratorMathDecelerationConcentratesDendritesAtEnd()
        {
            var slider = new Slider
            {
                Position = new Vector2(100, 100),
                Path = new SliderPath(new[]
                {
                    new PathControlPoint(Vector2.Zero, PathType.LINEAR),
                    new PathControlPoint(new Vector2(300, 0), PathType.LINEAR)
                }),
                SliderVelocityMultiplier = 1.0
            };

            var options = new VelocityCurveOptions(
                CurveType: CurveType.Linear,
                StartVelocity: 2.0,
                EndVelocity: 0.2
            );

            var res = SlideratorMath.Generate(slider, options);

            Assert.IsTrue(res.IsSuccess);
            TestContext.WriteLine($"DecelerationConcentratesDendrites Points Count: {res.ControlPoints.Count}");
            Assert.Less(res.ControlPoints.Count, 45);

            // In deceleration, early steps move fast (no/few dendrites), late steps move slow (many dendrites)
            int firstHalfDendrites = 0;
            int secondHalfDendrites = 0;

            for (int i = 1; i < res.ControlPoints.Count - 1; i++)
            {
                float x = res.ControlPoints[i].Position.X;
                bool isDendrite = Vector2.Distance(res.ControlPoints[i - 1].Position, res.ControlPoints[i + 1].Position) < 0.25f;

                if (isDendrite)
                {
                    if (x < 150f)
                        firstHalfDendrites++;
                    else
                        secondHalfDendrites++;
                }
            }

            Assert.Greater(secondHalfDendrites, firstHalfDendrites);
        }

        [Test]
        public void TestCleanDendritesStripsFolds()
        {
            var points = new List<PathControlPoint>
            {
                new PathControlPoint(new Vector2(0, 0), PathType.BEZIER),
                new PathControlPoint(new Vector2(0, 1.5f), PathType.BEZIER), // dendrite apex
                new PathControlPoint(new Vector2(0, 0), PathType.BEZIER),   // dendrite return
                new PathControlPoint(new Vector2(50, 0), PathType.BEZIER),
                new PathControlPoint(new Vector2(100, 0), PathType.BEZIER)
            };

            var clean = SlideratorMath.CleanDendrites(points);

            Assert.AreEqual(3, clean.Count);
            Assert.AreEqual(new Vector2(0, 0), clean[0].Position);
            Assert.AreEqual(new Vector2(50, 0), clean[1].Position);
            Assert.AreEqual(new Vector2(100, 0), clean[2].Position);
        }

        [Test]
        public void TestSlideratorMathRoundTripIdempotency()
        {
            var slider = new Slider
            {
                Position = new Vector2(100, 100),
                Path = new SliderPath(new[]
                {
                    new PathControlPoint(Vector2.Zero, PathType.LINEAR),
                    new PathControlPoint(new Vector2(300, 0), PathType.LINEAR)
                }),
                SliderVelocityMultiplier = 1.0
            };

            var options = new VelocityCurveOptions(
                CurveType: CurveType.EaseInOut,
                StartVelocity: 0.5,
                EndVelocity: 2.0
            );

            // First slideration
            var res1 = SlideratorMath.Generate(slider, options);
            Assert.IsTrue(res1.IsSuccess);
            int count1 = res1.ControlPoints.Count;
            Assert.Less(count1, 35);

            // Simulate updating slider with generated points
            slider.Path.ControlPoints.Clear();
            slider.Path.ControlPoints.AddRange(res1.ControlPoints);
            slider.SliderVelocityMultiplier = res1.NewVelocityMultiplier;

            // Second slideration (should clean up previous folds and regenerate cleanly)
            var res2 = SlideratorMath.Generate(slider, options);
            Assert.IsTrue(res2.IsSuccess);
            int count2 = res2.ControlPoints.Count;

            // Point counts should be identical, not compounded!
            Assert.AreEqual(count1, count2);
        }

        [Test]
        public void TestCurvedSliderPreservesRoundnessWithoutPolygonalCorners()
        {
            // 180-degree semicircular arc: center (100, 100), radius 100
            // Head at (0, 100), Middle at (100, 0), Tail at (200, 100)
            var slider = new Slider
            {
                Position = Vector2.Zero,
                Path = new SliderPath(new[]
                {
                    new PathControlPoint(new Vector2(0, 100), PathType.PERFECT_CURVE),
                    new PathControlPoint(new Vector2(100, 0)),
                    new PathControlPoint(new Vector2(200, 100))
                }),
                SliderVelocityMultiplier = 1.0
            };

            var options = new VelocityCurveOptions(
                CurveType: CurveType.EaseIn,
                StartVelocity: 0.5,
                EndVelocity: 2.0
            );

            var res = SlideratorMath.Generate(slider, options, baseVelocityMultiplier: 1.0);

            Assert.IsTrue(res.IsSuccess);
            TestContext.WriteLine($"Curved Slider Point Count: {res.ControlPoints.Count}");
            TestContext.WriteLine($"Curved Slider Velocity: {res.NewVelocityMultiplier:F2}x");

            // Point count must be strictly bounded (< 50)
            Assert.Less(res.ControlPoints.Count, 50);

            // Velocity multiplier must NOT hit 10x! It should be around 1.1x to 1.4x
            Assert.Less(res.NewVelocityMultiplier, 2.0);
            Assert.Greater(res.NewVelocityMultiplier, 1.0);

            // Verify geometric fidelity: sample 50 points along the generated path
            // Every point must have distance to circle center (100, 100) approximately equal to radius 100 (deviation < 1.0 px)
            var genPath = new SliderPath(res.ControlPoints.ToArray());
            Vector2 center = new Vector2(100, 100);
            const float radius = 100f;
            float maxRadialError = 0f;

            for (int i = 0; i <= 50; i++)
            {
                double u = i / 50.0;
                Vector2 pt = genPath.PositionAt(u);
                float distToCenter = Vector2.Distance(pt, center);
                float err = System.Math.Abs(distToCenter - radius);
                if (err > maxRadialError)
                    maxRadialError = err;
            }

            TestContext.WriteLine($"Max radial error from perfect circle: {maxRadialError:F3} px");
            // Must be less than 0.8 px (a flat polygon chord would have 2-3px error!)
            Assert.Less(maxRadialError, 0.8f);
        }

        [Test]
        public void TestVelocityMultiplierDoesNotCompound()
        {
            var slider = new Slider
            {
                Position = Vector2.Zero,
                Path = new SliderPath(new[]
                {
                    new PathControlPoint(Vector2.Zero, PathType.LINEAR),
                    new PathControlPoint(new Vector2(300, 0), PathType.LINEAR)
                }),
                SliderVelocityMultiplier = 1.0
            };

            var options = new VelocityCurveOptions(
                CurveType: CurveType.EaseInOut,
                StartVelocity: 0.5,
                EndVelocity: 2.0
            );

            // Simulate repeated live-update calls passing the snapshot's original velocity (1.0)
            var res1 = SlideratorMath.Generate(slider, options, baseVelocityMultiplier: 1.0);
            var res2 = SlideratorMath.Generate(slider, options, baseVelocityMultiplier: 1.0);
            var res3 = SlideratorMath.Generate(slider, options, baseVelocityMultiplier: 1.0);

            Assert.AreEqual(res1.NewVelocityMultiplier, res2.NewVelocityMultiplier, 1e-4);
            Assert.AreEqual(res1.NewVelocityMultiplier, res3.NewVelocityMultiplier, 1e-4);
            Assert.Less(res1.NewVelocityMultiplier, 2.0); // Never hits 10x!
        }
    }
}
