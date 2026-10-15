// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using BenchmarkDotNet.Attributes;
using NUnit.Framework;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Skinning;
using osu.Game.Rulesets.Osu.Skinning.Argon;
using osu.Game.Rulesets.Osu.Skinning.Default;
using osu.Game.Rulesets.Osu.Skinning.Legacy;
using osuTK;

namespace osu.Game.Benchmarks
{
    public partial class BenchmarkSliderRendering : BenchmarkTest
    {
        private SliderPath bezierPath = null!;
        private SliderPath perfectCurvePath = null!;
        private SliderPath catmullPath = null!;
        private SliderPath densePath = null!;

        private BenchmarkManualSliderBody defaultBody = null!;
        private BenchmarkArgonSliderBody argonBody = null!;
        private BenchmarkLegacySliderBody legacyBody = null!;

        private readonly List<Vector2> progressBuffer = new List<Vector2>();

        [Params(100, 500, 1000)]
        public int PointCount { get; set; } = 500;

        public override void SetUp()
        {
            base.SetUp();

            // 1. Bezier curve with control points
            bezierPath = new SliderPath();
            bezierPath.ControlPoints.Add(new PathControlPoint(Vector2.Zero, PathType.BEZIER));
            for (int i = 1; i <= 20; i++)
            {
                float x = i * 25f;
                float y = (i % 2 == 0 ? 50f : -50f) + (i * 5f);
                bezierPath.ControlPoints.Add(new PathControlPoint(new Vector2(x, y)));
            }
            bezierPath.ExpectedDistance.Value = 600;

            // 2. Circular Arc (Perfect Curve)
            perfectCurvePath = new SliderPath();
            perfectCurvePath.ControlPoints.Add(new PathControlPoint(Vector2.Zero, PathType.PERFECT_CURVE));
            perfectCurvePath.ControlPoints.Add(new PathControlPoint(new Vector2(150, -80)));
            perfectCurvePath.ControlPoints.Add(new PathControlPoint(new Vector2(300, 0)));
            perfectCurvePath.ExpectedDistance.Value = 400;

            // 3. Catmull curve
            catmullPath = new SliderPath();
            catmullPath.ControlPoints.Add(new PathControlPoint(Vector2.Zero, PathType.CATMULL));
            for (int i = 1; i <= 15; i++)
            {
                float x = i * 30f;
                float y = (i % 3 == 0 ? 40f : -40f);
                catmullPath.ControlPoints.Add(new PathControlPoint(new Vector2(x, y)));
            }
            catmullPath.ExpectedDistance.Value = 500;

            // 4. Dense path for snaking and renderer benchmarks
            densePath = new SliderPath();
            densePath.ControlPoints.Add(new PathControlPoint(Vector2.Zero, PathType.BEZIER));
            for (int i = 1; i <= PointCount / 20; i++)
            {
                float x = i * 20f;
                float y = (i % 4 == 0 ? 60f : (i % 2 == 0 ? -60f : 0f));
                densePath.ControlPoints.Add(new PathControlPoint(new Vector2(x, y)));
            }
            densePath.ExpectedDistance.Value = PointCount * 2.5;

            // Warm up calculation caches
            _ = densePath.CalculatedPath;
            _ = bezierPath.CalculatedPath;
            _ = perfectCurvePath.CalculatedPath;
            _ = catmullPath.CalculatedPath;

            defaultBody = new BenchmarkManualSliderBody();
            argonBody = new BenchmarkArgonSliderBody();
            legacyBody = new BenchmarkLegacySliderBody();
        }

        [Benchmark]
        public int CalculatePath_Bezier()
        {
            var path = new SliderPath();
            path.ControlPoints.Add(new PathControlPoint(Vector2.Zero, PathType.BEZIER));
            for (int i = 1; i <= 15; i++)
                path.ControlPoints.Add(new PathControlPoint(new Vector2(i * 25f, (i % 2 == 0 ? 50f : -50f))));

            path.ExpectedDistance.Value = 500;
            return path.CalculatedPath.Count;
        }

        [Benchmark]
        public int CalculatePath_PerfectCurve()
        {
            var path = new SliderPath();
            path.ControlPoints.Add(new PathControlPoint(Vector2.Zero, PathType.PERFECT_CURVE));
            path.ControlPoints.Add(new PathControlPoint(new Vector2(150, -80)));
            path.ControlPoints.Add(new PathControlPoint(new Vector2(300, 0)));
            path.ExpectedDistance.Value = 400;
            return path.CalculatedPath.Count;
        }

        [Benchmark]
        public int CalculatePath_Catmull()
        {
            var path = new SliderPath();
            path.ControlPoints.Add(new PathControlPoint(Vector2.Zero, PathType.CATMULL));
            for (int i = 1; i <= 10; i++)
                path.ControlPoints.Add(new PathControlPoint(new Vector2(i * 30f, (i % 2 == 0 ? 30f : -30f))));

            path.ExpectedDistance.Value = 350;
            return path.CalculatedPath.Count;
        }

        [Benchmark]
        public int Snaking_GetPathToProgress_50Frames()
        {
            int totalVertices = 0;
            for (int frame = 0; frame < 50; frame++)
            {
                double progress = frame / 50.0;
                densePath.GetPathToProgress(progressBuffer, 0, progress);
                totalVertices += progressBuffer.Count;
            }
            return totalVertices;
        }

        [Benchmark]
        public int Renderer_Default_UpdateVertices()
        {
            densePath.GetPathToProgress(progressBuffer, 0.1, 0.9);
            defaultBody.SetVertices(progressBuffer);
            return defaultBody.PathVerticesCount;
        }

        [Benchmark]
        public int Renderer_Argon_UpdateVertices()
        {
            densePath.GetPathToProgress(progressBuffer, 0.1, 0.9);
            argonBody.SetPathVertices(progressBuffer);
            return argonBody.PathVerticesCount;
        }

        [Benchmark]
        public int Renderer_Legacy_UpdateVertices()
        {
            densePath.GetPathToProgress(progressBuffer, 0.1, 0.9);
            legacyBody.SetPathVertices(progressBuffer);
            return legacyBody.PathVerticesCount;
        }

        [Test]
        public void TestCorrectness()
        {
            SetUp();

            int bezierCount = CalculatePath_Bezier();
            Assert.That(bezierCount, Is.GreaterThan(0));

            int arcCount = CalculatePath_PerfectCurve();
            Assert.That(arcCount, Is.GreaterThan(0));

            int catmullCount = CalculatePath_Catmull();
            Assert.That(catmullCount, Is.GreaterThan(0));

            int snakingTotal = Snaking_GetPathToProgress_50Frames();
            Assert.That(snakingTotal, Is.GreaterThan(0));

            int defaultCount = Renderer_Default_UpdateVertices();
            Assert.That(defaultCount, Is.GreaterThan(0));

            int argonCount = Renderer_Argon_UpdateVertices();
            Assert.That(argonCount, Is.GreaterThan(0));

            int legacyCount = Renderer_Legacy_UpdateVertices();
            Assert.That(legacyCount, Is.GreaterThan(0));

            Assert.That(defaultCount, Is.EqualTo(argonCount));
            Assert.That(argonCount, Is.EqualTo(legacyCount));
        }

        private partial class BenchmarkManualSliderBody : ManualSliderBody
        {
            public int PathVerticesCount => Path.Vertices.Count;
        }

        private partial class BenchmarkArgonSliderBody : ArgonSliderBody
        {
            public void SetPathVertices(IReadOnlyList<Vector2> vertices) => SetVertices(vertices);
            public int PathVerticesCount => Path.Vertices.Count;
        }

        private partial class BenchmarkLegacySliderBody : LegacySliderBody
        {
            public void SetPathVertices(IReadOnlyList<Vector2> vertices) => SetVertices(vertices);
            public int PathVerticesCount => Path.Vertices.Count;
        }
    }
}
