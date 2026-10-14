// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Testing;
using osu.Game.Graphics.Cursor;
using osu.Game.Overlays;
using osu.Game.Overlays.Dialog;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Components;
using osu.Game.Tests.Visual.UserInterface;

namespace osu.Game.Tests.Visual.Editing
{
    public partial class TestSceneFormSampleSet : ThemeComparisonTestScene
    {
        [Cached(typeof(IDialogOverlay))]
        private readonly DialogOverlay dialogOverlay = new DialogOverlay();

        public TestSceneFormSampleSet()
            : base(false)
        {
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Add(dialogOverlay);
        }

        protected override Drawable CreateContent() => new PopoverContainer
        {
            RelativeSizeAxes = Axes.Both,
            Child = new OsuContextMenuContainer
            {
                RelativeSizeAxes = Axes.Both,
                Child = new FormSampleSet
                {
                    Current =
                    {
                        Value = new EditorBeatmapSkin.SampleSet(3, "Custom set #3")
                        {
                            Filenames = ["normal-hitwhistle3.wav"]
                        }
                    },
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Width = 0.4f,
                }
            }
        };

        [Test]
        public void TestDeleteSampleShowsConfirmationDialog()
        {
            FormSampleSet formSampleSet = null!;
            string? removedSample = null;

            AddStep("create sample set", () =>
            {
                removedSample = null;
                ContentContainer.Clear();
                ContentContainer.Add(new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    CachedDependencies = [(typeof(OverlayColourProvider), new OverlayColourProvider(OverlayColourScheme.Aquamarine))],
                    Child = new PopoverContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Child = new OsuContextMenuContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            Child = formSampleSet = new FormSampleSet
                            {
                                Current =
                                {
                                    Value = new EditorBeatmapSkin.SampleSet(3, "Custom set #3")
                                    {
                                        Filenames = ["normal-hitwhistle3.wav"]
                                    }
                                },
                                SampleRemoveRequested = filename => removedSample = filename,
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Width = 0.4f,
                            }
                        }
                    }
                });
            });

            AddUntilStep("wait for load", () => formSampleSet.IsLoaded);
            AddStep("click delete context menu", () =>
            {
                var sampleButton = formSampleSet.ChildrenOfType<IHasContextMenu>().First(d => d.ContextMenuItems != null);
                var deleteItem = sampleButton.ContextMenuItems!.First();
                deleteItem.Action.Value?.Invoke();
            });

            AddUntilStep("dialog is shown", () => dialogOverlay.CurrentDialog is DeleteSampleDialog);
            AddAssert("correct filename in dialog", () => dialogOverlay.CurrentDialog?.BodyText.ToString() == "normal-hitwhistle3.wav");
            AddStep("confirm deletion", () => dialogOverlay.CurrentDialog!.PerformAction<PopupDialogDangerousButton>());
            AddAssert("sample removed", () => removedSample == "normal-hitwhistle3.wav");
            AddAssert("dialog dismissed", () => dialogOverlay.CurrentDialog == null);
        }
    }
}
