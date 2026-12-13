// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Layout;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osuTK;

namespace osu.Game.Screens.Select
{
    public partial class BeatmapMetadataWedge
    {
        private partial class TagsLine : FillFlowContainer
        {
            private readonly LayoutValue drawSizeLayout = new LayoutValue(Invalidation.DrawSize);

            private string[] tags = Array.Empty<string>();

            private readonly List<TagButton> tagButtons = new List<TagButton>();
            private TagsOverflowButton? overflowButton;
            private readonly Bindable<int> tagsShownCount = new Bindable<int>();

            private Action<string>? performTagSearchAction;

            public string[] Tags
            {
                get => tags;
                set
                {
                    if (tags == value || (tags.Length == 0 && value.Length == 0))
                        return;

                    if (tags.AsSpan().SequenceEqual(value))
                        return;

                    tags = value;
                    updateTags();
                }
            }

            public Action<string>? PerformSearch { get; set; }

            [Resolved]
            private OverlayColourProvider colourProvider { get; set; } = null!;

            public TagsLine()
            {
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;
                Direction = FillDirection.Horizontal;
                Spacing = new Vector2(4, 0);

                AddLayout(drawSizeLayout);
            }

            protected override void UpdateAfterChildren()
            {
                base.UpdateAfterChildren();

                if (!drawSizeLayout.IsValid)
                {
                    updateLayout();
                    drawSizeLayout.Validate();
                }
            }

            private void updateLayout()
            {
                if (tags.Length == 0)
                    return;

                Debug.Assert(overflowButton != null);

                float limit = DrawWidth - overflowButton.DrawWidth - 5;
                int totalTagsShown = 0;

                for (int i = 0; i < tags.Length; i++)
                {
                    var child = tagButtons[i];

                    if (child.X + child.DrawWidth < limit)
                    {
                        child.AlwaysPresent = true;
                        child.Show();
                        totalTagsShown += 1;
                    }
                    else
                    {
                        child.AlwaysPresent = false;
                        child.Hide();
                    }
                }

                tagsShownCount.Value = totalTagsShown;

                if (totalTagsShown < tags.Length)
                    overflowButton.Show();
                else
                    overflowButton.Hide();
            }

            private void updateTags()
            {
                if (tags.Length == 0)
                {
                    for (int i = 0; i < tagButtons.Count; i++)
                    {
                        tagButtons[i].AlwaysPresent = false;
                        tagButtons[i].Hide();
                    }

                    overflowButton?.Hide();
                    tagsShownCount.Value = 0;
                    drawSizeLayout.Invalidate();
                    return;
                }

                if (overflowButton == null)
                {
                    performTagSearchAction ??= performTagSearch;
                    overflowButton = new TagsOverflowButton(tags)
                    {
                        Alpha = 0f,
                        PerformSearch = performTagSearchAction,
                        TagsShownCount = { BindTarget = tagsShownCount },
                    };
                    Add(overflowButton);
                    SetLayoutPosition(overflowButton, float.MaxValue);
                }
                else
                {
                    overflowButton.Tags = tags;
                }

                performTagSearchAction ??= performTagSearch;

                for (int i = 0; i < tags.Length; i++)
                {
                    TagButton button;
                    if (i < tagButtons.Count)
                    {
                        button = tagButtons[i];
                    }
                    else
                    {
                        button = new TagButton
                        {
                            IdleColour = colourProvider.Light2,
                            OnTagClicked = performTagSearchAction,
                        };
                        tagButtons.Add(button);
                        Add(button);
                        SetLayoutPosition(button, i);
                    }

                    button.Tag = tags[i];
                    button.AlwaysPresent = true;
                    button.Alpha = 0f;
                }

                for (int i = tags.Length; i < tagButtons.Count; i++)
                {
                    tagButtons[i].AlwaysPresent = false;
                    tagButtons[i].Hide();
                }

                drawSizeLayout.Invalidate();
            }

            private void performTagSearch(string tag) => PerformSearch?.Invoke(tag);

            private partial class TagButton : OsuHoverContainer
            {
                private readonly OsuSpriteText text;
                private string tag = string.Empty;

                public Action<string>? OnTagClicked { get; init; }

                public string Tag
                {
                    get => tag;
                    set
                    {
                        if (tag == value)
                            return;

                        tag = value;
                        text.Text = value;
                    }
                }

                public TagButton()
                {
                    AutoSizeAxes = Axes.Both;
                    AlwaysPresent = true;
                    Alpha = 0f;
                    Action = () => OnTagClicked?.Invoke(tag);
                    Child = text = new OsuSpriteText
                    {
                        Font = OsuFont.Style.Caption1,
                    };
                }
            }

            private partial class TagsOverflowButton : CompositeDrawable, IHasPopover, IHasLineBaseHeight
            {
                public string[] Tags { get; set; }

                private Box box = null!;
                private OsuSpriteText text = null!;

                [Resolved]
                private OverlayColourProvider colourProvider { get; set; } = null!;

                public float LineBaseHeight => text.LineBaseHeight;

                public Action<string>? PerformSearch { get; init; }

                public readonly Bindable<int> TagsShownCount = new Bindable<int>();

                public TagsOverflowButton(string[] tags)
                {
                    Tags = tags;
                }

                [BackgroundDependencyLoader]
                private void load()
                {
                    Size = new Vector2(OsuFont.Style.Caption1.Size);
                    CornerRadius = 1.5f;
                    Masking = true;

                    InternalChildren = new Drawable[]
                    {
                        box = new Box
                        {
                            Colour = colourProvider.Light1,
                            RelativeSizeAxes = Axes.Both,
                        },
                        text = new OsuSpriteText
                        {
                            Y = -2,
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Text = "...",
                            Colour = colourProvider.Background4,
                            Font = OsuFont.Style.Caption1.With(weight: FontWeight.Bold),
                        },
                        new HoverClickSounds(),
                    };
                }

                protected override bool OnHover(HoverEvent e)
                {
                    box.FadeColour(colourProvider.Content2, 300, Easing.OutQuint);
                    return base.OnHover(e);
                }

                protected override void OnHoverLost(HoverLostEvent e)
                {
                    box.FadeColour(colourProvider.Light1, 300, Easing.OutQuint);
                    base.OnHoverLost(e);
                }

                protected override bool OnClick(ClickEvent e)
                {
                    box.FlashColour(colourProvider.Content1, 300, Easing.OutQuint);
                    this.ShowPopover();
                    return true;
                }

                public Popover GetPopover() => new TagsOverflowPopover(Tags, PerformSearch)
                {
                    TagsShownCount = { BindTarget = TagsShownCount },
                };
            }

            public partial class TagsOverflowPopover : OsuPopover
            {
                public readonly Bindable<int> TagsShownCount = new Bindable<int>();

                private readonly string[] tags;
                private readonly Action<string>? performSearch;

                private LinkFlowContainer textFlow = null!;

                public TagsOverflowPopover(string[] tags, Action<string>? performSearchAction)
                {
                    this.tags = tags;
                    performSearch = performSearchAction;
                }

                [BackgroundDependencyLoader]
                private void load()
                {
                    Child = textFlow = new LinkFlowContainer(t => t.Font = OsuFont.Style.Caption1)
                    {
                        Width = 200,
                        AutoSizeAxes = Axes.Y,
                    };

                    updateTags();
                }

                private void updateTags()
                {
                    textFlow.Clear();

                    for (int i = TagsShownCount.Value; i < tags.Length; i++)
                    {
                        string tag = tags[i];
                        textFlow.AddLink(tag, () => performSearch?.Invoke(tag));
                        textFlow.AddText(" ");
                    }
                }

                protected override void LoadComplete()
                {
                    base.LoadComplete();

                    TagsShownCount.BindValueChanged(_ => updateTags());
                }
            }
        }
    }
}
