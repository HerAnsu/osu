// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Platform;
using osu.Framework.Threading;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osuTK;

namespace osu.Game.Graphics.UserInterface
{
    public partial class FPSCounterTooltip : CompositeDrawable, ITooltip
    {
        private GameThread[] threads = Array.Empty<GameThread>();
        private OsuSpriteText[] threadValueTexts = Array.Empty<OsuSpriteText>();
        private long[] lastFpsValues = Array.Empty<long>();
        private long[] lastFrameTimeCentis = Array.Empty<long>();
        private bool[] lastThrottling = Array.Empty<bool>();
        private double[] lastMaxHz = Array.Empty<double>();
        private string[] cachedMaxStrings = Array.Empty<string>();

        [Resolved]
        private GameHost gameHost { get; set; } = null!;

        [BackgroundDependencyLoader]
        private void load(OsuColour colours)
        {
            AutoSizeAxes = Axes.Both;

            CornerRadius = 15;
            Masking = true;

            int threadCount = 0;
            foreach (var _ in gameHost.Threads)
                threadCount++;

            threads = new GameThread[threadCount];
            threadValueTexts = new OsuSpriteText[threadCount];
            lastFpsValues = new long[threadCount];
            lastFrameTimeCentis = new long[threadCount];
            lastThrottling = new bool[threadCount];
            lastMaxHz = new double[threadCount];
            cachedMaxStrings = new string[threadCount];

            string[] threadNames = new string[threadCount];
            var valueFont = OsuFont.Default.With(fixedWidth: true, weight: FontWeight.Regular);

            int index = 0;
            foreach (var thread in gameHost.Threads)
            {
                threads[index] = thread;
                threadNames[index] = thread.Name;
                lastFpsValues[index] = long.MinValue;
                lastFrameTimeCentis[index] = long.MinValue;
                lastMaxHz[index] = double.NaN;
                cachedMaxStrings[index] = string.Empty;

                threadValueTexts[index] = new OsuSpriteText
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Font = valueFont,
                    Spacing = new Vector2(-1),
                };

                index++;
            }

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    Colour = colours.Gray1,
                    Alpha = 1,
                    RelativeSizeAxes = Axes.Both,
                },
                new OsuTextFlowContainer(cp =>
                {
                    cp.Font = OsuFont.Default.With(weight: FontWeight.SemiBold);
                })
                {
                    AutoSizeAxes = Axes.Both,
                    TextAnchor = Anchor.TopRight,
                    Margin = new MarginPadding { Left = 5, Vertical = 10 },
                    Text = string.Join('\n', threadNames),
                    ParagraphSpacing = 0,
                },
                new FillFlowContainer<OsuSpriteText>
                {
                    Direction = FillDirection.Vertical,
                    Width = 190,
                    Margin = new MarginPadding { Left = 35, Right = 10, Vertical = 10 },
                    AutoSizeAxes = Axes.Y,
                    Children = threadValueTexts,
                },
            };
        }

        private int lastUpdate = int.MinValue;

        protected override void Update()
        {
            int currentDecisecond = (int)(Clock.CurrentTime / 100);

            if (currentDecisecond != lastUpdate)
            {
                lastUpdate = currentDecisecond;

                for (int i = 0; i < threads.Length; i++)
                {
                    var clock = threads[i].Clock;
                    double fps = clock.FramesPerSecond;
                    double elapsed = clock.ElapsedFrameTime;
                    bool throttling = clock.Throttling;
                    double maxHz = clock.MaximumUpdateHz;

                    bool maxChanged = throttling != lastThrottling[i] || maxHz != lastMaxHz[i];
                    if (maxChanged)
                    {
                        lastThrottling[i] = throttling;
                        lastMaxHz[i] = maxHz;
                        cachedMaxStrings[i] = throttling
                            ? $"/{(maxHz > 0 && maxHz < 10000 ? maxHz.ToString("0") : "∞"),4}"
                            : string.Empty;
                    }

                    long fpsKey = fps >= 0 && fps <= 1_000_000_000 ? (long)Math.Round(fps, MidpointRounding.ToEven) : long.MinValue;
                    long elapsedKey = elapsed >= 0 && elapsed <= 1_000_000_000 ? (long)Math.Round(elapsed * 100, MidpointRounding.ToEven) : long.MinValue;

                    if (maxChanged || fpsKey != lastFpsValues[i] || elapsedKey != lastFrameTimeCentis[i] || fpsKey == long.MinValue || elapsedKey == long.MinValue)
                    {
                        lastFpsValues[i] = fpsKey;
                        lastFrameTimeCentis[i] = elapsedKey;
                        threadValueTexts[i].Text = $"{fps:0}{cachedMaxStrings[i]} fps ({elapsed:0.00} ms)";
                    }
                }
            }
        }

        public void SetContent(object content)
        {
        }

        public void Move(Vector2 pos)
        {
            Position = pos;
        }
    }
}
