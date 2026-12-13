// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets;
using osuTK;

namespace osu.Game.Screens.Select
{
    public partial class PanelBeatmapStandalone
    {
        public partial class SpreadDisplay : OsuAnimatedButton
        {
            private static readonly string[] cached_plus_counts = new string[101];

            static SpreadDisplay()
            {
                for (int i = 0; i <= 100; i++)
                    cached_plus_counts[i] = $"+{i}";
            }

            internal static string FormatPlusCount(int count)
            {
                if ((uint)count < (uint)cached_plus_counts.Length)
                    return cached_plus_counts[count];

                return $"+{count}";
            }

            public Bindable<BeatmapInfo?> Beatmap { get; } = new Bindable<BeatmapInfo?>();
            public Bindable<StarDifficulty> StarDifficulty { get; } = new Bindable<StarDifficulty>();
            public BindableBool Selected { get; } = new BindableBool();

            protected override Colour4 DimColour => Colour4.White;

            private readonly IBindable<BeatmapSetInfo?> scopedBeatmapSet = new Bindable<BeatmapSetInfo?>();
            private readonly Bindable<bool> showConvertedBeatmaps = new Bindable<bool>();

            private const double transition_duration = 200;

            [Resolved]
            private ISongSelect? songSelect { get; set; }

            [Resolved]
            private Bindable<RulesetInfo> ruleset { get; set; } = null!;

            [Resolved]
            private OsuColour colours { get; set; } = null!;

            private FillFlowContainer preceding = null!;
            public Circle Current { get; private set; } = null!;
            private FillFlowContainer succeeding = null!;
            private Action? updateBeatmapAction;

            private OsuSpriteText countText = null!;
            private SpriteIcon icon = null!;
            private readonly List<double> otherStarDifficulties = new List<double>();

            public SpreadDisplay()
            {
                AutoSizeAxes = Axes.X;
                RelativeSizeAxes = Axes.Y;
                Content.CornerRadius = 5;

                Action = () =>
                {
                    if (Beatmap.Value != null)
                        songSelect?.ScopeToBeatmapSet(Beatmap.Value.BeatmapSet!);
                };
            }

            [BackgroundDependencyLoader]
            private void load(OsuConfigManager configManager)
            {
                Add(new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(5),
                    Padding = new MarginPadding { Horizontal = 5 },
                    Children = new Drawable[]
                    {
                        new FillFlowContainer
                        {
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(2),
                            Children = new Drawable[]
                            {
                                preceding = new FillFlowContainer
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    AutoSizeAxes = Axes.Both,
                                    Direction = FillDirection.Horizontal,
                                    Spacing = new Vector2(1),
                                    Alpha = 0.5f,
                                },
                                Current = new Circle
                                {
                                    Size = new Vector2(7, 12),
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                },
                                succeeding = new FillFlowContainer
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    AutoSizeAxes = Axes.Both,
                                    Direction = FillDirection.Horizontal,
                                    Spacing = new Vector2(1),
                                    Alpha = 0.5f,
                                }
                            }
                        },
                        countText = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Font = OsuFont.Style.Caption2,
                        },
                        icon = new SpriteIcon
                        {
                            Size = new Vector2(12),
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Icon = FontAwesome.Solid.Eye,
                            Alpha = 0,
                        }
                    }
                });

                if (songSelect != null)
                    scopedBeatmapSet.BindTo(songSelect.ScopedBeatmapSet);

                configManager.BindWith(OsuSetting.ShowConvertedBeatmaps, showConvertedBeatmaps);
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                Beatmap.BindValueChanged(_ => scheduleUpdateBeatmap());
                StarDifficulty.BindValueChanged(_ => scheduleUpdateBeatmap());
                showConvertedBeatmaps.BindValueChanged(_ => scheduleUpdateBeatmap());
                scopedBeatmapSet.BindValueChanged(_ => scheduleUpdateBeatmap());
                updateBeatmap();
                Selected.BindValueChanged(_ => updateEnabled());
                scopedBeatmapSet.BindDisabledChanged(_ => updateEnabled(), true);
                Enabled.BindValueChanged(_ => updateAppearance(), true);
                FinishTransforms(true);
            }

            private void scheduleUpdateBeatmap() => Scheduler.AddOnce(updateBeatmapAction ??= updateBeatmap);

            private void updateBeatmap()
            {
                if (Beatmap.Value == null || scopedBeatmapSet.Value != null)
                {
                    if (Alpha != 0 || LatestTransformEndTime > Time.Current)
                        this.FadeOut(transition_duration, Easing.OutQuint);
                    return;
                }

                var currentBeatmap = Beatmap.Value;
                var set = currentBeatmap.BeatmapSet;
                var currentRuleset = ruleset.Value;
                bool showConverted = showConvertedBeatmaps.Value;

                otherStarDifficulties.Clear();
                if (set != null)
                    otherStarDifficulties.Capacity = Math.Max(otherStarDifficulties.Capacity, set.Beatmaps.Count);

                if (set != null)
                {
                    var setBeatmaps = set.Beatmaps;
                    for (int i = 0; i < setBeatmaps.Count; i++)
                    {
                        var b = setBeatmaps[i];
                        if (!b.Equals(currentBeatmap) && b.AllowGameplayWithRuleset(currentRuleset, showConverted))
                            otherStarDifficulties.Add(b.StarRating);
                    }

                    if (otherStarDifficulties.Count > 1)
                        otherStarDifficulties.Sort();
                }

                float targetPanelAlpha = otherStarDifficulties.Count > 0 ? 1 : 0;
                if (Alpha != targetPanelAlpha || LatestTransformEndTime > Time.Current)
                    this.FadeTo(targetPanelAlpha, transition_duration, Easing.OutQuint);

                if (otherStarDifficulties.Count == 0)
                {
                    hideRemainingCircles(preceding, 0);
                    hideRemainingCircles(succeeding, 0);

                    if (countText.Alpha != 0)
                        countText.Alpha = 0;
                    return;
                }

                const int max_difficulties_total = 11;

                int startIndex;
                int endIndex;

                if (otherStarDifficulties.Count <= max_difficulties_total)
                {
                    startIndex = 0;
                    endIndex = otherStarDifficulties.Count - 1;
                }
                else
                {
                    startIndex = otherStarDifficulties.BinarySearch(StarDifficulty.Value.Stars);
                    if (startIndex < 0)
                        startIndex = ~startIndex - 1;

                    startIndex = Math.Clamp(startIndex - max_difficulties_total / 2, 0, otherStarDifficulties.Count - 1);
                    endIndex = Math.Clamp(startIndex + max_difficulties_total, 0, otherStarDifficulties.Count - 1);
                }

                int precedingIndex = 0;
                int succeedingIndex = 0;

                for (int i = startIndex; i <= endIndex; i++)
                {
                    double otherStarDifficulty = otherStarDifficulties[i];
                    bool isPreceding = otherStarDifficulty < StarDifficulty.Value.Stars;
                    var target = isPreceding ? preceding : succeeding;
                    ref int targetIndex = ref isPreceding ? ref precedingIndex : ref succeedingIndex;

                    Circle circle;
                    if (targetIndex < target.Count)
                    {
                        circle = (Circle)target[targetIndex];
                        if (circle.LatestTransformEndTime > Time.Current)
                            circle.ClearTransforms();
                        circle.Colour = colours.ForStarDifficulty(otherStarDifficulty);
                        if (circle.Alpha != 1)
                            circle.Alpha = 1;
                    }
                    else
                    {
                        circle = new Circle
                        {
                            Size = new Vector2(5, 10),
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Colour = colours.ForStarDifficulty(otherStarDifficulty)
                        };
                        target.Add(circle);
                    }

                    float layoutPos = (float)otherStarDifficulty;
                    if (target.GetLayoutPosition(circle) != layoutPos)
                        target.SetLayoutPosition(circle, layoutPos);
                    targetIndex++;
                }

                hideRemainingCircles(preceding, precedingIndex);
                hideRemainingCircles(succeeding, succeedingIndex);

                int countNotShown = otherStarDifficulties.Count - (precedingIndex + succeedingIndex);
                if (countNotShown > 0)
                {
                    if (countText.Alpha != 1)
                        countText.Alpha = 1;
                    countText.Text = FormatPlusCount(countNotShown);
                }
                else if (countText.Alpha != 0)
                {
                    countText.Alpha = 0;
                }

                if (startIndex > 0)
                {
                    for (int i = 0; i < precedingIndex; ++i)
                    {
                        var dot = preceding[i];
                        dot.Alpha = (1 + 4 * (float)(i + 1) / precedingIndex) / 5;
                    }
                }
                else
                {
                    for (int i = 0; i < precedingIndex; ++i)
                        preceding[i].Alpha = 1;
                }

                if (endIndex < otherStarDifficulties.Count - 1)
                {
                    for (int i = 0; i < succeedingIndex; ++i)
                    {
                        var dot = succeeding[i];
                        dot.Alpha = (1 + 4 * (float)(succeedingIndex - i) / succeedingIndex) / 5;
                    }
                }
                else
                {
                    for (int i = 0; i < succeedingIndex; ++i)
                        succeeding[i].Alpha = 1;
                }
            }

            protected override bool OnMouseDown(MouseDownEvent e)
            {
                if (!Enabled.Value)
                    return false;

                base.OnMouseDown(e);
                return true;
            }

            protected override bool OnClick(ClickEvent e)
            {
                if (!Enabled.Value)
                    return false;

                return base.OnClick(e);
            }

            protected override bool OnHover(HoverEvent e)
            {
                updateAppearance();
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                updateAppearance();
                base.OnHoverLost(e);
            }

            private void updateEnabled()
            {
                Enabled.Value = Selected.Value && !scopedBeatmapSet.Disabled;
            }

            private void hideRemainingCircles(FillFlowContainer container, int startIndex)
            {
                double currentTime = Time.Current;

                for (int i = startIndex; i < container.Count; i++)
                {
                    var child = container[i];
                    bool hasTransforms = child.LatestTransformEndTime > currentTime;
                    if (child.Alpha != 0 || hasTransforms)
                    {
                        if (hasTransforms)
                            child.ClearTransforms();
                        child.Alpha = 0;
                    }
                }
            }

            private void updateAppearance()
            {
                bool isInteractable = Enabled.Value && IsHovered;

                HoverColour = isInteractable ? Colour4.White.Opacity(0.1f) : Colour4.Transparent;

                float dotsTargetAlpha = isInteractable ? 1 : 0.5f;
                if (preceding.Alpha != dotsTargetAlpha || preceding.LatestTransformEndTime > Time.Current)
                    preceding.FadeTo(dotsTargetAlpha, transition_duration, Easing.OutQuint);
                if (succeeding.Alpha != dotsTargetAlpha || succeeding.LatestTransformEndTime > Time.Current)
                    succeeding.FadeTo(dotsTargetAlpha, transition_duration, Easing.OutQuint);

                float iconTargetAlpha = isInteractable ? 1 : 0;
                if (icon.Alpha != iconTargetAlpha || icon.LatestTransformEndTime > Time.Current)
                    icon.FadeTo(iconTargetAlpha, transition_duration, Easing.OutQuint);
            }
        }
    }
}
