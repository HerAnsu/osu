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
            private SpriteIcon icon = null!;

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

                BeatmapSet.BindValueChanged(_ => Scheduler.AddOnce(updateBeatmapSet));
                VisibleBeatmaps.BindValueChanged(_ => Scheduler.AddOnce(updateBeatmapSet));
                showConvertedBeatmaps.BindValueChanged(_ => Scheduler.AddOnce(updateBeatmapSet));
                updateBeatmapSet();
                Expanded.BindValueChanged(_ => updateEnabled());
                scopedBeatmapSet.BindValueChanged(_ => updateEnabled(), true);
                scopedBeatmapSet.BindDisabledChanged(_ => updateEnabled(), true);
                Enabled.BindValueChanged(_ => updateAppearance(), true);
                FinishTransforms(true);
            }

            private void updateBeatmapSet()
            {
                if (BeatmapSet.Value == null)
                {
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

                this.FadeTo(beatmaps.Count > 0 ? 1 : 0, transition_duration, Easing.OutQuint);

                if (beatmaps.Count == 0)
                {
                    while (flow.Count > 0)
                        flow.Remove(flow[^1], true);
                    return;
                }

                bool showVisible = VisibleBeatmaps.Value == null || VisibleBeatmaps.Value?.Count <= max_difficulties_before_collapsing;
                bool showHidden = beatmaps.Count <= max_difficulties_before_collapsing;

                if (beatmaps.Count > 1)
                    CollectionsMarshal.AsSpan(beatmaps).Sort(default(BeatmapSpreadComparer));

                int bIdx = 0;
                int childIdx = 0;

                while (bIdx < beatmaps.Count)
                {
                    int rulesetId = beatmaps[bIdx].Ruleset.OnlineID;
                    var desiredMargin = new MarginPadding { Left = childIdx > 0 ? 9 : 0 };

                    if (childIdx < flow.Count && flow[childIdx] is RulesetIcon existingIcon && existingIcon.RulesetId == rulesetId)
                    {
                        existingIcon.Margin = desiredMargin;
                        existingIcon.ClearTransforms();
                        existingIcon.Alpha = 1;
                    }
                    else
                    {
                        var iconDrawable = rulesets.GetRuleset(rulesetId)?.CreateIcon() ?? new SpriteIcon { Icon = FontAwesome.Regular.QuestionCircle };
                        iconDrawable.Size = new Vector2(14);
                        iconDrawable.Anchor = iconDrawable.Origin = Anchor.Centre;

                        var rulesetIcon = new RulesetIcon
                        {
                            RulesetId = rulesetId,
                            Margin = desiredMargin,
                            Child = iconDrawable,
                        };

                        if (childIdx < flow.Count)
                        {
                            flow.Remove(flow[childIdx], true);
                            flow.Insert(childIdx, rulesetIcon);
                        }
                        else
                        {
                            flow.Add(rulesetIcon);
                        }
                    }
                    childIdx++;

                    int overflowVisible = 0;
                    int overflowHidden = 0;
                    bool? lastBeatmapVisible = null;

                    while (bIdx < beatmaps.Count && beatmaps[bIdx].Ruleset.OnlineID == rulesetId)
                    {
                        var beatmap = beatmaps[bIdx];
                        bool visible = VisibleBeatmaps.Value?.Contains(beatmap) != false;

                        if ((visible && showVisible) || (!visible && showHidden))
                        {
                            var targetMargin = new MarginPadding { Left = lastBeatmapVisible != null && lastBeatmapVisible != visible ? 1 : 0 };
                            var targetSize = visible ? new Vector2(7, 12) : new Vector2(5, 10);
                            float targetAlpha = visible ? 1 : 0.5f;
                            var targetColour = colours.ForStarDifficulty(beatmap.StarRating);

                            if (childIdx < flow.Count && flow[childIdx] is Circle existingCircle)
                            {
                                existingCircle.ClearTransforms();
                                existingCircle.Size = targetSize;
                                existingCircle.Alpha = targetAlpha;
                                existingCircle.Colour = targetColour;
                                existingCircle.Margin = targetMargin;
                            }
                            else
                            {
                                var circle = new Circle
                                {
                                    Size = targetSize,
                                    Alpha = targetAlpha,
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Colour = targetColour,
                                    Margin = targetMargin
                                };

                                if (childIdx < flow.Count)
                                {
                                    flow.Remove(flow[childIdx], true);
                                    flow.Insert(childIdx, circle);
                                }
                                else
                                {
                                    flow.Add(circle);
                                }
                            }
                            childIdx++;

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
                        string text = PanelGroupFormatting.FormatCount(overflowVisible);
                        if (childIdx < flow.Count && flow[childIdx] is OsuSpriteText existingText)
                        {
                            existingText.ClearTransforms();
                            existingText.Text = text;
                            existingText.Alpha = 1;
                        }
                        else
                        {
                            var spriteText = new OsuSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Font = OsuFont.Style.Caption2,
                                Text = text,
                            };

                            if (childIdx < flow.Count)
                            {
                                flow.Remove(flow[childIdx], true);
                                flow.Insert(childIdx, spriteText);
                            }
                            else
                            {
                                flow.Add(spriteText);
                            }
                        }
                        childIdx++;
                    }

                    if (overflowHidden > 0)
                    {
                        string text = PanelBeatmapStandalone.SpreadDisplay.FormatPlusCount(overflowHidden);
                        if (childIdx < flow.Count && flow[childIdx] is OsuSpriteText existingText)
                        {
                            existingText.ClearTransforms();
                            existingText.Text = text;
                            existingText.Alpha = 0.7f;
                        }
                        else
                        {
                            var spriteText = new OsuSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Font = OsuFont.Style.Caption2,
                                Text = text,
                                Alpha = 0.7f,
                            };

                            if (childIdx < flow.Count)
                            {
                                flow.Remove(flow[childIdx], true);
                                flow.Insert(childIdx, spriteText);
                            }
                            else
                            {
                                flow.Add(spriteText);
                            }
                        }
                        childIdx++;
                    }
                }

                const int max_cached_children = 16;

                while (flow.Count > max_cached_children && flow.Count > childIdx)
                    flow.Remove(flow[^1], true);

                for (int i = childIdx; i < flow.Count; i++)
                {
                    flow[i].ClearTransforms();
                    flow[i].Alpha = 0;
                }

                updateEnabled();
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
                icon.FadeTo(isInteractable.Value ? 1 : 0, transition_duration, Easing.OutQuint);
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

                public RulesetIcon()
                {
                    Size = new Vector2(14);
                    Anchor = Origin = Anchor.CentreLeft;
                }
            }
        }
    }
}
