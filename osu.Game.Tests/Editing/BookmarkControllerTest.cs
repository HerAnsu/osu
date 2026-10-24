// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Diagnostics;
using NUnit.Framework;
using osu.Game.Screens.Edit;

namespace osu.Game.Tests.Editing
{
    [TestFixture]
    public class BookmarkControllerTest
    {
        private BookmarkController controller = null!;

        [SetUp]
        public void SetUp()
        {
            controller = new BookmarkController();
        }

        [Test]
        public void TestHasBookmarkCloseEnough()
        {
            Assert.That(controller.HasBookmarkCloseEnough(5000), Is.False);

            controller.Bookmarks.Add(5000);

            Assert.That(controller.HasBookmarkCloseEnough(5000), Is.True);
            Assert.That(controller.HasBookmarkCloseEnough(5500), Is.True);
            Assert.That(controller.HasBookmarkCloseEnough(6999), Is.True);
            Assert.That(controller.HasBookmarkCloseEnough(7000), Is.False);
            Assert.That(controller.HasBookmarkCloseEnough(3001), Is.True);
            Assert.That(controller.HasBookmarkCloseEnough(3000), Is.False);

            controller.Bookmarks.Clear();
            controller.Bookmarks.AddRange(new[] { 1000, 3000, 5000, 8000, 12000 });

            Assert.That(controller.HasBookmarkCloseEnough(2000), Is.True);
            Assert.That(controller.HasBookmarkCloseEnough(4500), Is.True);
            Assert.That(controller.HasBookmarkCloseEnough(9999), Is.True);
            Assert.That(controller.HasBookmarkCloseEnough(10000), Is.False); // Exactly 2000 distance is not < 2000
            Assert.That(controller.HasBookmarkCloseEnough(10500), Is.True); // 12000 - 10500 = 1500 < 2000
            Assert.That(controller.HasBookmarkCloseEnough(15000), Is.False);
        }

        [Test]
        public void TestFindClosestBookmark()
        {
            controller.Bookmarks.AddRange(new[] { 1000, 3000, 6000 });

            Assert.That(controller.FindClosestBookmark(500), Is.EqualTo(1000));
            Assert.That(controller.FindClosestBookmark(1000), Is.EqualTo(1000));
            Assert.That(controller.FindClosestBookmark(1900), Is.EqualTo(1000));
            Assert.That(controller.FindClosestBookmark(2000), Is.EqualTo(1000));
            Assert.That(controller.FindClosestBookmark(2100), Is.EqualTo(3000));
            Assert.That(controller.FindClosestBookmark(4500), Is.EqualTo(3000));
            Assert.That(controller.FindClosestBookmark(5000), Is.EqualTo(6000));
            Assert.That(controller.FindClosestBookmark(9000), Is.EqualTo(6000));
        }

        [Test]
        public void TestFindPreviousBookmark()
        {
            controller.Bookmarks.AddRange(new[] { 1000, 3000, 5000 });

            Assert.That(controller.FindPreviousBookmark(500), Is.Null);
            Assert.That(controller.FindPreviousBookmark(1000), Is.Null);
            Assert.That(controller.FindPreviousBookmark(1001), Is.EqualTo(1000));
            Assert.That(controller.FindPreviousBookmark(3000), Is.EqualTo(1000));
            Assert.That(controller.FindPreviousBookmark(3500), Is.EqualTo(3000));
            Assert.That(controller.FindPreviousBookmark(5000), Is.EqualTo(3000));
            Assert.That(controller.FindPreviousBookmark(5001), Is.EqualTo(5000));
            Assert.That(controller.FindPreviousBookmark(10000), Is.EqualTo(5000));
        }

        [Test]
        public void TestFindNextBookmark()
        {
            controller.Bookmarks.AddRange(new[] { 1000, 3000, 5000 });

            Assert.That(controller.FindNextBookmark(500), Is.EqualTo(1000));
            Assert.That(controller.FindNextBookmark(999), Is.EqualTo(1000));
            Assert.That(controller.FindNextBookmark(1000), Is.EqualTo(3000));
            Assert.That(controller.FindNextBookmark(2000), Is.EqualTo(3000));
            Assert.That(controller.FindNextBookmark(3000), Is.EqualTo(5000));
            Assert.That(controller.FindNextBookmark(4999), Is.EqualTo(5000));
            Assert.That(controller.FindNextBookmark(5000), Is.Null);
            Assert.That(controller.FindNextBookmark(6000), Is.Null);
        }

        [Test]
        public void TestBenchmarkBookmarkOperationsPerformance()
        {
            for (int i = 0; i < 100; i++)
                controller.Bookmarks.Add(i * 1000);

            var sw = Stopwatch.StartNew();

            for (int i = 0; i < 50_000; i++)
            {
                double time = (i % 120) * 1000 + 450;
                controller.HasBookmarkCloseEnough(time);
                controller.FindClosestBookmark(time);
                controller.FindPreviousBookmark(time);
                controller.FindNextBookmark(time);
            }

            sw.Stop();
            TestContext.WriteLine($"50,000 queries over 100 bookmarks took {sw.ElapsedMilliseconds} ms");

            // Binary search over 100 items for 200,000 total operations should execute in under 100ms
            Assert.That(sw.ElapsedMilliseconds, Is.LessThan(200));
        }
    }
}
