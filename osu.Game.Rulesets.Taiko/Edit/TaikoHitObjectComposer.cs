// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Edit.Tools;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Taiko.Objects;
using osu.Game.Rulesets.Taiko.UI;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Edit.Compose.Components;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Rulesets.Taiko.Edit
{
    [Cached]
    public partial class TaikoHitObjectComposer : ScrollingHitObjectComposer<TaikoHitObject, TaikoAction>
    {
        public override Bindable<TernaryState>? SelectionNewComboState => null;

        public IBindable<TernaryState> SelectionRimState => selectionRimState;
        private readonly Bindable<TernaryState> selectionRimState = new Bindable<TernaryState>();

        public IBindable<TernaryState> SelectionStrongState => selectionStrongState;
        private readonly Bindable<TernaryState> selectionStrongState = new Bindable<TernaryState>();

        protected override bool ApplyHorizontalCentering => false;

        private Bindable<bool> limitPlacementToCurrentTime = null!;

        public TaikoHitObjectComposer(TaikoRuleset ruleset)
            : base(ruleset)
        {
        }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            limitPlacementToCurrentTime = config.GetBindable<bool>(OsuSetting.EditorLimitedDistanceSnap);
            setUpStateBindables();
        }

        public override SnapResult FindSnappedPositionAndTime(Vector2 screenSpacePosition)
        {
            if (limitPlacementToCurrentTime.Value
                && BlueprintContainer.CurrentHitObjectPlacement?.PlacementActive == PlacementBlueprint.PlacementState.Waiting)
            {
                var playfield = (TaikoPlayfield)Playfield;
                if (!double.IsFinite(EditorClock.CurrentTime))
                    return base.FindSnappedPositionAndTime(screenSpacePosition);

                double time = BeatSnapProvider.SnapTime(EditorClock.CurrentTime);
                return new SnapResult(playfield.ScreenSpacePositionAtTime(time), time, playfield);
            }

            return base.FindSnappedPositionAndTime(screenSpacePosition);
        }

        protected override IReadOnlyList<CompositionTool<TaikoAction>> CompositionTools => new CompositionTool<TaikoAction>[]
        {
            new HitCompositionTool(),
            new DrumRollCompositionTool(),
            new SwellCompositionTool()
        };

        protected override DrawableRuleset<TaikoHitObject> CreateDrawableRuleset(Ruleset ruleset, IBeatmap beatmap, IReadOnlyList<Mod> mods) =>
            new DrawableTaikoEditorRuleset(ruleset, beatmap, mods);

        protected override ComposeBlueprintContainer CreateBlueprintContainer()
            => new TaikoBlueprintContainer(this);

        protected override BeatSnapGrid CreateBeatSnapGrid() => new TaikoBeatSnapGrid();

        #region Selection handling

        protected override void UpdateTernaryStates()
        {
            base.UpdateTernaryStates();

            var selected = EditorBeatmap.SelectedHitObjects;
            int count = selected.Count;

            bool anyRim = false, allRim = true, hasHit = false;
            bool anyStrong = false, allStrong = true, hasStrongable = false;

            for (int i = 0; i < count; i++)
            {
                var h = selected[i];

                if (h is Hit taikoHit)
                {
                    hasHit = true;
                    if (taikoHit.Type == HitType.Rim)
                        anyRim = true;
                    else
                        allRim = false;
                }

                if (h is TaikoStrongableHitObject strongable)
                {
                    hasStrongable = true;
                    if (strongable.IsStrong)
                        anyStrong = true;
                    else
                        allStrong = false;
                }
            }

            selectionRimState.Value = hasHit && anyRim ? (allRim ? TernaryState.True : TernaryState.Indeterminate) : TernaryState.False;
            selectionStrongState.Value = hasStrongable && anyStrong ? (allStrong ? TernaryState.True : TernaryState.Indeterminate) : TernaryState.False;
        }

        private void setUpStateBindables()
        {
            selectionStrongState.ValueChanged += state =>
            {
                switch (state.NewValue)
                {
                    case TernaryState.False:
                        SetStrongState(false);
                        break;

                    case TernaryState.True:
                        SetStrongState(true);
                        break;
                }
            };

            selectionRimState.ValueChanged += state =>
            {
                switch (state.NewValue)
                {
                    case TernaryState.False:
                        SetRimState(false);
                        break;

                    case TernaryState.True:
                        SetRimState(true);
                        break;
                }
            };
        }

        public void SetStrongState(bool state)
        {
            var selected = EditorBeatmap.SelectedHitObjects;
            bool allAlreadyMatch = true;

            for (int i = 0; i < selected.Count; i++)
            {
                if (selected[i] is TaikoStrongableHitObject strongable && strongable.IsStrong != state)
                {
                    allAlreadyMatch = false;
                    break;
                }
            }

            if (allAlreadyMatch)
                return;

            EditorBeatmap.PerformOnSelection(h =>
            {
                if (h is not TaikoStrongableHitObject strongable) return;

                if (strongable.IsStrong != state)
                    strongable.IsStrong = state;
            });
        }

        public void SetRimState(bool state)
        {
            var targetType = state ? HitType.Rim : HitType.Centre;
            var selected = EditorBeatmap.SelectedHitObjects;
            bool allAlreadyMatch = true;

            for (int i = 0; i < selected.Count; i++)
            {
                if (selected[i] is Hit taikoHit && taikoHit.Type != targetType)
                {
                    allAlreadyMatch = false;
                    break;
                }
            }

            if (allAlreadyMatch)
                return;

            EditorBeatmap.PerformOnSelection(h =>
            {
                if (h is Hit taikoHit)
                    taikoHit.Type = targetType;
            });
        }

        #endregion

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            limitPlacementToCurrentTime?.UnbindAll();
        }
    }
}
