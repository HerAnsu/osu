// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Beatmaps;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Edit.Checks.Components;
using osuTK;

namespace osu.Game.Screens.Edit.Verify
{
    [Cached]
    public partial class IssueList : CompositeDrawable
    {
        private IssueTable table;

        [Resolved]
        private IBindable<WorkingBeatmap> workingBeatmap { get; set; }

        [Resolved]
        private EditorBeatmap beatmap { get; set; }

        [Resolved]
        private VerifyScreen verify { get; set; }

        [Resolved]
        private BeatmapManager beatmapManager { get; set; }

        private IBeatmapVerifier rulesetVerifier;
        private BeatmapVerifier generalVerifier;
        private BeatmapVerifierContext context;

        private readonly Bindable<DifficultyRating> interpretedDifficulty = new Bindable<DifficultyRating>();
        private readonly Bindable<CheckScope> verifyChecksScope = new Bindable<CheckScope>();
        private readonly BindableList<IssueType> hiddenIssueTypes = new BindableList<IssueType>();

        [BackgroundDependencyLoader]
        private void load(OverlayColourProvider colours)
        {
            generalVerifier = new BeatmapVerifier();
            rulesetVerifier = beatmap.BeatmapInfo.Ruleset.CreateInstance().CreateBeatmapVerifier();

            interpretedDifficulty.BindTo(verify.InterpretedDifficulty);
            verifyChecksScope.BindTo(verify.VerifyChecksScope);
            hiddenIssueTypes.BindTo(verify.HiddenIssueTypes);

            context = BeatmapVerifierContext.Create(
                beatmap,
                workingBeatmap.Value,
                interpretedDifficulty.Value,
                beatmapManager
            );

            RelativeSizeAxes = Axes.Both;

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    Colour = colours.Background3,
                    RelativeSizeAxes = Axes.Both,
                },
                table = new IssueTable
                {
                    RelativeSizeAxes = Axes.Both,
                },
                new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Anchor = Anchor.BottomRight,
                    Origin = Anchor.BottomRight,
                    Margin = new MarginPadding(20),
                    Children = new Drawable[]
                    {
                        new RoundedButton
                        {
                            Text = "Refresh",
                            Action = Refresh,
                            Size = new Vector2(120, 40),
                            Anchor = Anchor.BottomRight,
                            Origin = Anchor.BottomRight,
                        },
                    }
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            interpretedDifficulty.BindValueChanged(difficulty =>
            {
                if (context != null)
                    context.InterpretedDifficulty = difficulty.NewValue;

                Refresh();
            });
            verifyChecksScope.BindValueChanged(_ => Refresh());
            hiddenIssueTypes.BindCollectionChanged((_, _) => Refresh());

            Refresh();
        }

        public void Refresh() => Scheduler.AddOnce(refreshIssues);

        private void refreshIssues()
        {
            context = BeatmapVerifierContext.Create(
                beatmap,
                workingBeatmap.Value,
                interpretedDifficulty.Value,
                beatmapManager
            );

            var filteredIssues = new List<Issue>();
            var scope = verifyChecksScope.Value;

            foreach (var issue in generalVerifier.Run(context))
            {
                if (issue.Check.Metadata.Scope == scope && !hiddenIssueTypes.Contains(issue.Template.Type))
                    filteredIssues.Add(issue);
            }

            if (rulesetVerifier != null)
            {
                foreach (var issue in rulesetVerifier.Run(context))
                {
                    if (issue.Check.Metadata.Scope == scope && !hiddenIssueTypes.Contains(issue.Template.Type))
                        filteredIssues.Add(issue);
                }
            }

            filteredIssues.Sort(static (a, b) =>
            {
                int typeComp = a.Template.Type.CompareTo(b.Template.Type);
                if (typeComp != 0)
                    return typeComp;

                return a.Check.Metadata.Category.CompareTo(b.Check.Metadata.Category);
            });

            table.Issues.Clear();
            table.Issues.AddRange(filteredIssues);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            interpretedDifficulty.UnbindAll();
            verifyChecksScope.UnbindAll();
            hiddenIssueTypes.UnbindAll();
        }
    }
}
