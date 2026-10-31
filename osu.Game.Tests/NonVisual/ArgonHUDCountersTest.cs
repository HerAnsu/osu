// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using NUnit.Framework.Legacy;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Screens.Play.HUD;
using osu.Game.Utils;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public partial class ArgonHUDCountersTest
    {
        private partial class TestArgonAccuracyCounter : ArgonAccuracyCounter
        {
            public LocalisableString TestFormatCount(double count) => FormatCount(count);
            public IHasText CreateTestText() => CreateText();
        }

        private partial class TestArgonComboCounter : ArgonComboCounter
        {
            public LocalisableString TestFormatCount(int count) => FormatCount(count);
            public void SetDisplayXSymbol(bool display) => displayX = display;
            private bool displayX = true;
            protected override bool DisplayXSymbol => displayX;
        }

        private partial class TestBPMCounter : BPMCounter
        {
            public LocalisableString TestFormatCount(double count) => FormatCount(count);
        }

        [TestCase(0, "0.00%")]
        [TestCase(0.01, "1.00%")]
        [TestCase(0.9899, "98.99%")]
        [TestCase(0.989999, "98.99%")]
        [TestCase(0.99, "99.00%")]
        [TestCase(0.9999, "99.99%")]
        [TestCase(0.999999, "99.99%")]
        [TestCase(1, "100.00%")]
        public void TestAccuracyFormattingMatchesFormatUtils(double input, string expectedOutput)
        {
            var counter = new TestArgonAccuracyCounter();
            LocalisableString formatted = counter.TestFormatCount(input);
            ClassicAssert.AreEqual(expectedOutput, formatted.ToString());
            ClassicAssert.AreEqual(input.FormatAccuracy().ToString(), formatted.ToString());
        }

        [Test]
        public void TestAccuracyFormattingEdgeCases()
        {
            var counter = new TestArgonAccuracyCounter();
            ClassicAssert.AreEqual("125.00%", counter.TestFormatCount(1.25).ToString());
            ClassicAssert.AreEqual("-5.00%", counter.TestFormatCount(-0.05).ToString());
        }

        [TestCase("100.00%", "100", ".00")]
        [TestCase("99.45%", "99", ".45")]
        [TestCase("0.00%", "0", ".00")]
        [TestCase("50%", "50", ".00")]
        [TestCase("12.3%", "12", ".30")]
        [TestCase("99,45%", "99", ".45")]
        [TestCase("99.45", "99", ".45")]
        [TestCase("", "", "")]
        [TestCase("abc.def", "abc", ".def")]
        public void TestAccuracyTextComponentParsing(string input, string expectedWhole, string expectedFraction)
        {
            var counter = new TestArgonAccuracyCounter();
            var textComponent = (ArgonAccuracyCounter.ArgonAccuracyTextComponent)counter.CreateTestText();
            textComponent.Text = input;

            ClassicAssert.AreEqual(expectedWhole, textComponent.WholePart.Text.ToString());
            ClassicAssert.AreEqual(expectedFraction, textComponent.FractionPart.Text.ToString());
        }

        [Test]
        public void TestWireframeCache()
        {
            ClassicAssert.AreEqual(string.Empty, ArgonCounterTextComponent.GetWireframe(0));
            ClassicAssert.AreEqual(string.Empty, ArgonCounterTextComponent.GetWireframe(-1));
            ClassicAssert.AreEqual("#", ArgonCounterTextComponent.GetWireframe(1));
            ClassicAssert.AreEqual("###", ArgonCounterTextComponent.GetWireframe(3));
            ClassicAssert.AreEqual("########", ArgonCounterTextComponent.GetWireframe(8));
            ClassicAssert.AreEqual(new string('#', 35), ArgonCounterTextComponent.GetWireframe(35));
        }

        [TestCase(0L, 1)]
        [TestCase(-10L, 1)]
        [TestCase(5L, 1)]
        [TestCase(9L, 1)]
        [TestCase(10L, 2)]
        [TestCase(99L, 2)]
        [TestCase(100L, 3)]
        [TestCase(999L, 3)]
        [TestCase(1000L, 4)]
        [TestCase(99999L, 5)]
        [TestCase(100000L, 6)]
        [TestCase(1000000L, 7)]
        [TestCase(10000000L, 8)]
        [TestCase(100000000L, 9)]
        [TestCase(1000000000L, 10)]
        [TestCase(12345678901L, 11)]
        public void TestDigitsRequired(long value, int expectedDigits)
        {
            ClassicAssert.AreEqual(expectedDigits, ArgonCounterTextComponent.GetDigitsRequired(value));
        }

        [TestCase(0, "0x")]
        [TestCase(1, "1x")]
        [TestCase(500, "500x")]
        [TestCase(2048, "2048x")]
        [TestCase(2500, "2500x")]
        public void TestComboFormatting(int count, string expectedOutput)
        {
            var counter = new TestArgonComboCounter();
            ClassicAssert.AreEqual(expectedOutput, counter.TestFormatCount(count).ToString());
        }

        [TestCase(0, "0")]
        [TestCase(100, "100")]
        [TestCase(2500, "2500")]
        public void TestComboFormattingWithoutX(int count, string expectedOutput)
        {
            var counter = new TestArgonComboCounter();
            counter.SetDisplayXSymbol(false);
            ClassicAssert.AreEqual(expectedOutput, counter.TestFormatCount(count).ToString());
        }

        [TestCase(0.0, "0")]
        [TestCase(120.0, "120")]
        [TestCase(120.4, "120")]
        [TestCase(120.6, "121")]
        [TestCase(1000.0, "1000")]
        [TestCase(1250.0, "1250")]
        public void TestBPMFormatting(double bpm, string expectedOutput)
        {
            var counter = new TestBPMCounter();
            ClassicAssert.AreEqual(expectedOutput, counter.TestFormatCount(bpm).ToString());
        }
    }
}
