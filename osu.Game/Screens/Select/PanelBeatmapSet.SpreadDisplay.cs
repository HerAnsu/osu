// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets;
using osuTK;

namespace osu.Game.Screens.Select
{
    public partial class PanelBeatmapSet
    {
        public partial class SpreadDisplay : OsuAnimatedButton
        {
            public Bindable<BeatmapSetInfo?> BeatmapSet { get; } = new Bindable<BeatmapSetInfo?>();

            public IBindable<HashSet<BeatmapInfo>?> VisibleBeatmaps { get; } = new Bindable<HashSet<BeatmapInfo>?>();

            public BindableBool Expanded { get; } = new BindableBool();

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

            [Resolved]
            private RulesetStore rulesets { get; set; } = null!;

            private FillFlowContainer flow = null!;
            private readonly List<BeatmapInfo> beatmaps = new List<BeatmapInfo>();
            private readonly List<RulesetIcon> pooledRulesetIcons = new List<RulesetIcon>();
            private readonly List<Circle> pooledCircles = new List<Circle>();
            private readonly List<OsuSpriteText> pooledOverflowTexts = new List<OsuSpriteText>();
            private SpriteIcon icon = null!;
            private Action? updateBeatmapSetAction;
            private int updateRevision;

            private static readonly MarginPadding zero_margin = new MarginPadding();
            private static readonly MarginPadding ruleset_icon_separator_margin = new MarginPadding { Left = 9 };
            private static readonly MarginPadding visibility_switch_margin = new MarginPadding { Left = 1 };
            private static readonly Vector2 visible_circle_size = new Vector2(7, 12);
            private static readonly Vector2 hidden_circle_size = new Vector2(5, 10);

            public SpreadDisplay()
            {
                AutoSizeAxes = Axes.X;
                Height = 14;
                Content.CornerRadius = 5;
                Action = scopeToCurrentSet;
            }

            private void scopeToCurrentSet()
            {
                if (BeatmapSet.Value != null)
                    songSelect?.ScopeToBeatmapSet(BeatmapSet.Value);
            }

            [BackgroundDependencyLoader]
            private void load(OsuConfigManager configManager)
            {
                Add(new FillFlowContainer
                {
                    AutoSizeAxes = Axes.X,
                    RelativeSizeAxes = Axes.Y,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(5),
                    Padding = new MarginPadding { Horizontal = 5 },
                    Children = new Drawable[]
                    {
                        flow = new FillFlowContainer
                        {
                            AutoSizeAxes = Axes.X,
                            RelativeSizeAxes = Axes.Y,
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(1),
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

                BeatmapSet.BindValueChanged(_ => scheduleUpdateBeatmapSet());
                VisibleBeatmaps.BindValueChanged(_ => scheduleUpdateBeatmapSet());
                showConvertedBeatmaps.BindValueChanged(_ => scheduleUpdateBeatmapSet());
                updateBeatmapSet();
                Expanded.BindValueChanged(_ => updateEnabled());
                scopedBeatmapSet.BindValueChanged(_ => updateEnabled(), true);
                scopedBeatmapSet.BindDisabledChanged(_ => updateEnabled(), true);
                Enabled.BindValueChanged(_ => updateAppearance(), true);
                FinishTransforms(true);
            }

            private void scheduleUpdateBeatmapSet() => Scheduler.AddOnce(updateBeatmapSetAction ??= updateBeatmapSet);

            private void updateBeatmapSet()
            {
                if (BeatmapSet.Value == null)
                {
                    if (Alpha != 0 || LatestTransformEndTime > Time.Current)
                        this.FadeOut(transition_duration, Easing.OutQuint);
                    return;
                }

                const int max_difficulties_before_collapsing = 12;

                var setBeatmaps = BeatmapSet.Value.Beatmaps;
                var currentRuleset = ruleset.Value;
                bool showConverted = showConvertedBeatmaps.Value;

                beatmaps.Clear();
                beatmaps.Capacity = Math.Max(beatmaps.Capacity, setBeatmaps.Count);
                for (int i = 0; i < setBeatmaps.Count; i++)
                {
                    var b = setBeatmaps[i];
                    if (b.AllowGameplayWithRuleset(currentRuleset, showConverted))
                        beatmaps.Add(b);
                }

                float targetPanelAlpha = beatmaps.Count > 0 ? 1 : 0;
                if (Alpha != targetPanelAlpha || LatestTransformEndTime > Time.Current)
                    this.FadeTo(targetPanelAlpha, transition_duration, Easing.OutQuint);

                int revision = ++updateRevision;

                if (beatmaps.Count == 0)
                {
                    hideUnusedDrawables(revision, 0, 0);
                    return;
                }

                var visibleBeatmaps = VisibleBeatmaps.Value;
                bool showVisible = visibleBeatmaps == null || visibleBeatmaps.Count <= max_difficulties_before_collapsing;
                bool showHidden = beatmaps.Count <= max_difficulties_before_collapsing;

                if (beatmaps.Count > 1)
                    CollectionsMarshal.AsSpan(beatmaps).Sort(default(BeatmapSpreadComparer));

                int bIdx = 0;
                int circleIdx = 0;
                int textIdx = 0;
                int layoutOrder = 1;

                while (bIdx < beatmaps.Count)
                {
                    int rulesetId = beatmaps[bIdx].Ruleset.OnlineID;
                    var desiredMargin = layoutOrder > 1 ? ruleset_icon_separator_margin : zero_margin;

                    var rulesetIcon = acquireRulesetIcon(rulesetId);
                    rulesetIcon.LastUsedRevision = revision;

                    if (rulesetIcon.LatestTransformEndTime > Time.Current)
                        rulesetIcon.ClearTransforms();

                    if (!rulesetIcon.Margin.Equals(desiredMargin))
                        rulesetIcon.Margin = desiredMargin;

                    if (rulesetIcon.Alpha != 1)
                        rulesetIcon.Alpha = 1;

                    setFlowPosition(rulesetIcon, layoutOrder++);

                    int overflowVisible = 0;
                    int overflowHidden = 0;
                    bool? lastBeatmapVisible = null;

                    while (bIdx < beatmaps.Count && beatmaps[bIdx].Ruleset.OnlineID == rulesetId)
                    {
                        var beatmap = beatmaps[bIdx];
                        bool visible = visibleBeatmaps?.Contains(beatmap) != false;

                        if ((visible && showVisible) || (!visible && showHidden))
                        {
                            var targetMargin = lastBeatmapVisible != null && lastBeatmapVisible != visible ? visibility_switch_margin : zero_margin;
                            var targetSize = visible ? visible_circle_size : hidden_circle_size;
                            float targetAlpha = visible ? 1 : 0.5f;
                            var targetColour = colours.ForStarDifficulty(beatmap.StarRating);

                            Circle circle = acquireCircle(ref circleIdx);
                            circle.Colour = targetColour;

                            if (!circle.Size.Equals(targetSize))
                                circle.Size = targetSize;

                            if (circle.Alpha != targetAlpha)
                                circle.Alpha = targetAlpha;

                            if (!circle.Margin.Equals(targetMargin))
                                circle.Margin = targetMargin;

                            setFlowPosition(circle, layoutOrder++);

                            lastBeatmapVisible = visible;
                        }
                        else
                        {
                            if (visible)
                                overflowVisible++;
                            else
                                overflowHidden++;
                        }

                        bIdx++;
                    }

                    if (overflowVisible > 0)
                    {
                        var spriteText = acquireOverflowText(ref textIdx);
                        spriteText.Text = PanelGroupFormatting.FormatCount(overflowVisible);
                        if (spriteText.Alpha != 1)
                            spriteText.Alpha = 1;

                        setFlowPosition(spriteText, layoutOrder++);
                    }

                    if (overflowHidden > 0)
                    {
                        var spriteText = acquireOverflowText(ref textIdx);
                        spriteText.Text = PanelBeatmapStandalone.SpreadDisplay.FormatPlusCount(overflowHidden);
                        if (spriteText.Alpha != 0.7f)
                            spriteText.Alpha = 0.7f;

                        setFlowPosition(spriteText, layoutOrder++);
                    }
                }

                hideUnusedDrawables(revision, circleIdx, textIdx);
                updateEnabled();
            }

            private void setFlowPosition(Drawable drawable, int order)
            {
                if (flow.GetLayoutPosition(drawable) != order)
                    flow.SetLayoutPosition(drawable, order);
            }

            private RulesetIcon acquireRulesetIcon(int rulesetId)
            {
                for (int i = 0; i < pooledRulesetIcons.Count; i++)
                {
                    var existing = pooledRulesetIcons[i];
                    if (existing.RulesetId == rulesetId)
                        return existing;
                }

                var iconDrawable = rulesets.GetRuleset(rulesetId)?.CreateIcon() ?? new SpriteIcon { Icon = FontAwesome.Regular.QuestionCircle };
                iconDrawable.Size = new Vector2(14);
                iconDrawable.Anchor = iconDrawable.Origin = Anchor.Centre;

                var rulesetIcon = new RulesetIcon
                {
                    RulesetId = rulesetId,
                    Child = iconDrawable,
                };

                pooledRulesetIcons.Add(rulesetIcon);
                flow.Add(rulesetIcon);
                return rulesetIcon;
            }

            private Circle acquireCircle(ref int circleIdx)
            {
                Circle circle;
                if (circleIdx < pooledCircles.Count)
                {
                    circle = pooledCircles[circleIdx];
                    if (circle.LatestTransformEndTime > Time.Current)
                        circle.ClearTransforms();
                }
                else
                {
                    circle = new Circle
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                    };
                    pooledCircles.Add(circle);
                    flow.Add(circle);
                }

                circleIdx++;
                return circle;
            }

            private OsuSpriteText acquireOverflowText(ref int textIdx)
            {
                OsuSpriteText spriteText;
                if (textIdx < pooledOverflowTexts.Count)
                {
                    spriteText = pooledOverflowTexts[textIdx];
                    if (spriteText.LatestTransformEndTime > Time.Current)
                        spriteText.ClearTransforms();
                }
                else
                {
                    spriteText = new OsuSpriteText
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Font = OsuFont.Style.Caption2,
                    };
                    pooledOverflowTexts.Add(spriteText);
                    flow.Add(spriteText);
                }

                textIdx++;
                return spriteText;
            }

            private void hideUnusedDrawables(int revision, int usedCircles, int usedTexts)
            {
                for (int i = 0; i < pooledRulesetIcons.Count; i++)
                {
                    var rulesetIcon = pooledRulesetIcons[i];
                    if (rulesetIcon.LastUsedRevision != revision && rulesetIcon.Alpha != 0)
                    {
                        if (rulesetIcon.LatestTransformEndTime > Time.Current)
                            rulesetIcon.ClearTransforms();
                        rulesetIcon.Alpha = 0;
                    }
                }

                const int max_cached_circles = 16;

                while (pooledCircles.Count > max_cached_circles && pooledCircles.Count > usedCircles)
                {
                    var excess = pooledCircles[^1];
                    pooledCircles.RemoveAt(pooledCircles.Count - 1);
                    flow.Remove(excess, true);
                }

                for (int i = usedCircles; i < pooledCircles.Count; i++)
                {
                    var circle = pooledCircles[i];
                    if (circle.Alpha != 0 || circle.LatestTransformEndTime > Time.Current)
                    {
                        if (circle.LatestTransformEndTime > Time.Current)
                            circle.ClearTransforms();
                        circle.Alpha = 0;
                    }
                }

                const int max_cached_texts = 6;

                while (pooledOverflowTexts.Count > max_cached_texts && pooledOverflowTexts.Count > usedTexts)
                {
                    var excess = pooledOverflowTexts[^1];
                    pooledOverflowTexts.RemoveAt(pooledOverflowTexts.Count - 1);
                    flow.Remove(excess, true);
                }

                for (int i = usedTexts; i < pooledOverflowTexts.Count; i++)
                {
                    var text = pooledOverflowTexts[i];
                    if (text.Alpha != 0 || text.LatestTransformEndTime > Time.Current)
                    {
                        if (text.LatestTransformEndTime > Time.Current)
                            text.ClearTransforms();
                        text.Alpha = 0;
                    }
                }
            }

            private void updateEnabled()
            {
                Enabled.Value = Expanded.Value && !scopedBeatmapSet.Disabled && scopedBeatmapSet.Value == null;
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

                // this is a crude workaround with an issue with `OsuAnimatedButton` that isn't easily fixable.
                // the issue is that when wanting to turn off the hover layer upon click, `HoverColour` can be set to a transparent colour,
                // *but* this has to happen *before* `base.OnClick()`.
                // this is because `base.OnClick()` uses `FlashColour()` to flash the button on click,
                // but that `FlashColour()` call implicitly copies `hoverColour` *at the point of call* into the transform that ends the flash.
                updateAppearance(false);
                return base.OnClick(e);
            }

            protected override bool OnHover(HoverEvent e)
            {
                updateAppearance();

                if (!Enabled.Value)
                    return false;

                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                updateAppearance();

                if (!Enabled.Value)
                    return;

                base.OnHoverLost(e);
            }

            private void updateAppearance(bool? isInteractable = null)
            {
                isInteractable ??= Enabled.Value && IsHovered;

                HoverColour = isInteractable.Value ? Colour4.White.Opacity(0.1f) : Colour4.Transparent;

                float targetAlpha = isInteractable.Value ? 1 : 0;
                if (icon.Alpha != targetAlpha || icon.LatestTransformEndTime > Time.Current)
                    icon.FadeTo(targetAlpha, transition_duration, Easing.OutQuint);
            }

            private readonly struct BeatmapSpreadComparer : IComparer<BeatmapInfo>
            {
                public int Compare(BeatmapInfo? a, BeatmapInfo? b)
                {
                    int rComp = a!.Ruleset.OnlineID.CompareTo(b!.Ruleset.OnlineID);
                    return rComp != 0 ? rComp : a.StarRating.CompareTo(b.StarRating);
                }
            }

            private partial class RulesetIcon : Container
            {
                public int RulesetId { get; set; }
                public int LastUsedRevision { get; set; }

                public RulesetIcon()
                {
                    Size = new Vector2(14);
                    Anchor = Origin = Anchor.CentreLeft;
                }
            }
        }
    }
}
