// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Game.Screens.Edit.Compose.Components;
using osuTK;

namespace osu.Game.Tests.Editing
{
    [TestFixture]
    public class PositionSnapGridTest
    {
        [Test]
        public void TestRectangularGridSnapping()
        {
            var grid = new RectangularPositionSnapGrid();
            grid.StartPosition.Value = new Vector2(100, 100);
            grid.Spacing.Value = new Vector2(20, 20);

            // Exactly on grid point
            Assert.That(grid.GetSnappedPosition(new Vector2(120, 120)), Is.EqualTo(new Vector2(120, 120)));

            // Snap forward
            Assert.That(grid.GetSnappedPosition(new Vector2(111, 112)), Is.EqualTo(new Vector2(120, 120)));

            // Snap backward
            Assert.That(grid.GetSnappedPosition(new Vector2(108, 105)), Is.EqualTo(new Vector2(100, 100)));
        }

        [Test]
        public void TestRectangularGridInvalidSpacingDoesNotCorrupt()
        {
            var grid = new RectangularPositionSnapGrid();
            grid.StartPosition.Value = new Vector2(50, 50);
            grid.Spacing.Value = new Vector2(0, -10);

            var result = grid.GetSnappedPosition(new Vector2(75, 75));
            Assert.That(float.IsFinite(result.X), Is.True);
            Assert.That(float.IsFinite(result.Y), Is.True);
        }

        [Test]
        public void TestCircularGridSnapping()
        {
            var grid = new CircularPositionSnapGrid();
            grid.StartPosition.Value = new Vector2(100, 100);
            grid.Spacing.Value = 25f;

            // Start position itself snaps to start position
            Assert.That(grid.GetSnappedPosition(new Vector2(100, 100)), Is.EqualTo(new Vector2(100, 100)));

            // Point at distance 24 from origin snaps to radius 25
            var snapped = grid.GetSnappedPosition(new Vector2(124, 100));
            Assert.That(snapped, Is.EqualTo(new Vector2(125, 100)));

            // Point at distance 38 snaps to radius 50
            var snapped2 = grid.GetSnappedPosition(new Vector2(100, 138));
            Assert.That(snapped2, Is.EqualTo(new Vector2(100, 150)));
        }

        [Test]
        public void TestCircularGridInvalidSpacingDoesNotCorrupt()
        {
            var grid = new CircularPositionSnapGrid();
            grid.StartPosition.Value = new Vector2(100, 100);
            grid.Spacing.Value = 0f; // Bound by MinValue = 1f or clamped

            var result = grid.GetSnappedPosition(new Vector2(130, 140));
            Assert.That(float.IsFinite(result.X), Is.True);
            Assert.That(float.IsFinite(result.Y), Is.True);
        }

        [Test]
        public void TestTriangularGridSnapping()
        {
            var grid = new TriangularPositionSnapGrid();
            grid.StartPosition.Value = new Vector2(100, 100);
            grid.Spacing.Value = 30f;

            var snapped = grid.GetSnappedPosition(new Vector2(100, 100));
            Assert.That(snapped, Is.EqualTo(new Vector2(100, 100)));

            var result = grid.GetSnappedPosition(new Vector2(115, 120));
            Assert.That(float.IsFinite(result.X), Is.True);
            Assert.That(float.IsFinite(result.Y), Is.True);
        }

        [Test]
        public void TestTriangularGridInvalidSpacingDoesNotCorrupt()
        {
            var grid = new TriangularPositionSnapGrid();
            grid.StartPosition.Value = new Vector2(100, 100);
            grid.Spacing.Value = 0f; // Clamped to at least 1f

            var result = grid.GetSnappedPosition(new Vector2(150, 160));
            Assert.That(float.IsFinite(result.X), Is.True);
            Assert.That(float.IsFinite(result.Y), Is.True);
        }
    }
}
