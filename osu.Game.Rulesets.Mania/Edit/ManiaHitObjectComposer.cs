// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterface;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Edit.Tools;
using osu.Game.Rulesets.Mania.Objects;
using osu.Game.Rulesets.Mania.UI;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.UI;
using osu.Game.Rulesets.UI.Scrolling;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Compose.Components;
using osuTK;

namespace osu.Game.Rulesets.Mania.Edit
{
    [Cached]
    public partial class ManiaHitObjectComposer : ScrollingHitObjectComposer<ManiaHitObject, ManiaAction>
    {
        public override Bindable<TernaryState>? SelectionNewComboState => null;

        private DrawableManiaEditorRuleset drawableRuleset = null!;

        [Resolved]
        private EditorScreenWithTimeline? screenWithTimeline { get; set; }

        public ManiaHitObjectComposer(Ruleset ruleset)
            : base(ruleset)
        {
        }

        private Bindable<bool> limitPlacementToCurrentTime = null!;

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            limitPlacementToCurrentTime = config.GetBindable<bool>(OsuSetting.EditorLimitedDistanceSnap);
        }

        public override SnapResult FindSnappedPositionAndTime(Vector2 screenSpacePosition)
        {
            if (limitPlacementToCurrentTime.Value
                && BlueprintContainer.CurrentHitObjectPlacement?.PlacementActive == PlacementBlueprint.PlacementState.Waiting)
            {
                if (PlayfieldAtScreenSpacePosition(screenSpacePosition) is ScrollingPlayfield playfield)
                {
                    if (double.IsFinite(EditorClock.CurrentTime))
                    {
                        double time = BeatSnapProvider.SnapTime(EditorClock.CurrentTime);
                        return base.FindSnappedPositionAndTime(playfield.ScreenSpacePositionAtTime(time));
                    }
                }
            }

            return base.FindSnappedPositionAndTime(screenSpacePosition);
        }

        public new ManiaPlayfield Playfield => drawableRuleset.Playfield;

        public IScrollingInfo ScrollingInfo => drawableRuleset.ScrollingInfo;

        protected override Playfield PlayfieldAtScreenSpacePosition(Vector2 screenSpacePosition) =>
            Playfield.GetColumnByPosition(screenSpacePosition);

        protected override DrawableRuleset<ManiaHitObject> CreateDrawableRuleset(Ruleset ruleset, IBeatmap beatmap, IReadOnlyList<Mod> mods) =>
            drawableRuleset = new DrawableManiaEditorRuleset(ruleset, beatmap, mods);

        protected override ComposeBlueprintContainer CreateBlueprintContainer()
            => new ManiaBlueprintContainer(this);

        protected override BeatSnapGrid CreateBeatSnapGrid() => new ManiaBeatSnapGrid();

        protected override IReadOnlyList<CompositionTool<ManiaAction>> CompositionTools => new CompositionTool<ManiaAction>[]
        {
            new NoteCompositionTool(),
            new HoldNoteCompositionTool()
        };

        public override string ConvertSelectionToString()
            => string.Join(',', EditorBeatmap.SelectedHitObjects.OfType<ManiaHitObject>().OrderBy(h => h.StartTime)
                                             .Select(h => FormattableString.Invariant($"{Math.Round(h.StartTime)}|{h.Column}")));

        // 123|0,456|1,789|2 ...
        private static readonly Regex selection_regex = new Regex(@"^\d+\|\d+(,\d+\|\d+)*$", RegexOptions.Compiled);

        public override void SelectFromTimestamp(double timestamp, string objectDescription)
        {
            if (!selection_regex.IsMatch(objectDescription))
                return;

            var allObjects = EditorBeatmap.HitObjects;
            int total = allObjects.Count;
            if (total == 0)
                return;

            int low = 0, high = total - 1, startIndex = total;
            while (low <= high)
            {
                int mid = low + ((high - low) >> 1);
                if (allObjects[mid].StartTime >= timestamp)
                {
                    startIndex = mid;
                    high = mid - 1;
                }
                else
                {
                    low = mid + 1;
                }
            }

            var remainingHitObjects = new List<ManiaHitObject>(total - startIndex);
            for (int i = startIndex; i < total; i++)
            {
                if (allObjects[i] is ManiaHitObject maniaObj)
                    remainingHitObjects.Add(maniaObj);
            }

            string[] objectDescriptions = objectDescription.Split(',');

            for (int i = 0; i < objectDescriptions.Length; i++)
            {
                string[] split = objectDescriptions[i].Split('|');
                if (split.Length != 2)
                    continue;

                if (!int.TryParse(split[0], out int time) || !int.TryParse(split[1], out int column))
                    continue;

                ManiaHitObject? current = null;
                for (int j = 0; j < remainingHitObjects.Count; j++)
                {
                    if (Precision.AlmostEquals(remainingHitObjects[j].StartTime, time, 0.5) && remainingHitObjects[j].Column == column)
                    {
                        current = remainingHitObjects[j];
                        break;
                    }
                }

                if (current == null)
                    continue;

                EditorBeatmap.SelectedHitObjects.Add(current);

                if (i < objectDescriptions.Length - 1)
                {
                    double curStart = current.StartTime;
                    remainingHitObjects.RemoveAll(h => h == current || h.StartTime < curStart);
                }
            }
        }

        protected override void Update()
        {
            base.Update();

            if (screenWithTimeline?.TimelineArea.Timeline != null)
            {
                double trackLength = EditorClock.TrackLength;
                double zoom = screenWithTimeline.TimelineArea.Timeline.CurrentZoom.Value;

                if (trackLength > 0 && double.IsFinite(trackLength) && zoom > 0 && double.IsFinite(zoom))
                    drawableRuleset.TimelineTimeRange = trackLength / zoom / 2;
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            limitPlacementToCurrentTime?.UnbindAll();
        }
    }
}
