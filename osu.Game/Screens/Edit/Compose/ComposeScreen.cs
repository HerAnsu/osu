// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Platform;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Extensions;
using osu.Game.IO.Serialization;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Screens.Edit.Compose.Components.Timeline;

namespace osu.Game.Screens.Edit.Compose
{
    public partial class ComposeScreen : EditorScreenWithTimeline, IGameplaySettings
    {
        [Resolved]
        private Clipboard hostClipboard { get; set; } = null!;

        [Resolved]
        private EditorClock clock { get; set; }

        [Resolved]
        private IGameplaySettings globalGameplaySettings { get; set; }

        [Resolved]
        private IBeatSnapProvider beatSnapProvider { get; set; }

        private Bindable<string> clipboard { get; set; }

        private HitObjectComposer composer;

        public ComposeScreen()
            : base(EditorScreenMode.Compose)
        {
        }

        private Ruleset ruleset;

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));

            ruleset = parent.Get<IBindable<WorkingBeatmap>>().Value.BeatmapInfo.Ruleset.CreateInstance();
            composer = ruleset?.CreateHitObjectComposer();

            // make the composer available to the timeline and other components in this screen.
            if (composer != null)
                dependencies.CacheAs(composer);

            return dependencies;
        }

        protected override Drawable CreateMainContent()
        {
            if (ruleset == null || composer == null)
                return new ScreenWhiteBox.UnderConstructionMessage(ruleset == null ? "This beatmap" : $"{ruleset.Description}'s composer");

            return wrapSkinnableContent(composer);
        }

        protected override Drawable CreateTimelineContent()
        {
            if (ruleset == null || composer == null)
                return base.CreateTimelineContent();

            TimelineBreakDisplay breakDisplay = new TimelineBreakDisplay
            {
                RelativeSizeAxes = Axes.Both,
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Height = 0.75f,
            };

            return wrapSkinnableContent(new Container
            {
                RelativeSizeAxes = Axes.Both,
                Children = new[]
                {
                    // We want to display this below hitobjects to better expose placement objects visually.
                    // It needs to be above the blueprint container to handle drags on breaks though.
                    breakDisplay.CreateProxy(),
                    new TimelineBlueprintContainer(composer),
                    breakDisplay
                }
            });
        }

        private Drawable wrapSkinnableContent(Drawable content)
        {
            Debug.Assert(ruleset != null);

            return new EditorSkinProvidingContainer(EditorBeatmap).WithChild(content);
        }

        [BackgroundDependencyLoader]
        private void load(EditorClipboard clipboard)
        {
            this.clipboard = clipboard.Content.GetBoundCopy();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // May be null in the case of a ruleset that doesn't have editor support, see CreateMainContent().
            if (composer == null)
                return;

            EditorBeatmap.SelectedHitObjects.CollectionChanged += onSelectedHitObjectsChanged;
            clipboard.BindValueChanged(_ => updateClipboardActionAvailability());
            composer.OnLoadComplete += _ => updateClipboardActionAvailability();
            updateClipboardActionAvailability();
        }

        private void onSelectedHitObjectsChanged(object sender, NotifyCollectionChangedEventArgs e) => updateClipboardActionAvailability();

        #region Clipboard operations

        public override void Cut()
        {
            if (!CanCut.Value)
                return;

            Copy();
            EditorBeatmap.RemoveRange(EditorBeatmap.SelectedHitObjects.ToArray());
        }

        public override void Copy()
        {
            // on stable, pressing Ctrl-C would copy the current timestamp to system clipboard
            // regardless of whether anything was even selected at all.
            // UX-wise this is generally strange and unexpected, but make it work anyways to preserve muscle memory.
            // note that this means that `getTimestamp()` must handle no-selection case, too.
            // additionally, note we're intentionally not using `OsuGame.CopyToClipboard()`
            // because we do not want toasts to pop up on every Ctrl-C press - it'd be disruptive to mappers.
            hostClipboard.SetText(getTimestamp());

            if (CanCopy.Value)
                clipboard.Value = new ClipboardContent(EditorBeatmap).Serialize();
        }

        public override void Paste()
        {
            if (!CanPaste.Value)
                return;

            IList<HitObject> objects;

            try
            {
                objects = clipboard.Value.Deserialize<ClipboardContent>()?.HitObjects;
            }
            catch
            {
                return;
            }

            if (objects == null || objects.Count == 0)
                return;

            double minStartTime = objects.Min(o => o.StartTime);
            if (!double.IsFinite(minStartTime) || !double.IsFinite(clock.CurrentTime))
                return;

            double targetTime = Math.Max(0, beatSnapProvider.SnapTime(clock.CurrentTime));
            double timeOffset = targetTime - minStartTime;
            if (!double.IsFinite(timeOffset))
                return;

            if (minStartTime + timeOffset < 0)
                timeOffset = -minStartTime;

            foreach (var h in objects)
                h.StartTime = Math.Max(0, h.StartTime + timeOffset);

            EditorBeatmap.BeginChange();
            try
            {
                EditorBeatmap.SelectedHitObjects.Clear();

                var toRemove = new List<HitObject>();
                var hitObjects = EditorBeatmap.HitObjects;
                for (int i = 0; i < hitObjects.Count; i++)
                {
                    var ho = hitObjects[i];
                    bool shouldRemove = false;

                    for (int j = 0; j < objects.Count; j++)
                    {
                        var so = objects[j];
                        if (composer?.ReplacesExistingObject(so, ho) ?? (Precision.AlmostEquals(so.StartTime, ho.StartTime, 2) && (!(so is IHasColumn newCol) || !(ho is IHasColumn existingCol) || newCol.Column == existingCol.Column)))
                        {
                            shouldRemove = true;
                            break;
                        }
                    }

                    if (shouldRemove)
                        toRemove.Add(ho);
                }

                for (int i = 0; i < toRemove.Count; i++)
                    EditorBeatmap.Remove(toRemove[i]);

                EditorBeatmap.AddRange(objects);
                EditorBeatmap.SelectedHitObjects.AddRange(objects);
            }
            finally
            {
                EditorBeatmap.EndChange();
            }
        }

        private void updateClipboardActionAvailability()
        {
            CanCut.Value = CanCopy.Value = EditorBeatmap.SelectedHitObjects.Count > 0;
            CanPaste.Value = composer != null && composer.IsLoaded && !string.IsNullOrEmpty(clipboard.Value);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (EditorBeatmap.IsNotNull())
                EditorBeatmap.SelectedHitObjects.CollectionChanged -= onSelectedHitObjectsChanged;

            clipboard?.UnbindAll();
        }

        private string getTimestamp()
        {
            if (composer == null)
                return string.Empty;

            double displayTime = EditorBeatmap.SelectedHitObjects.MinBy(h => h.StartTime)?.StartTime ?? clock.CurrentTime;
            if (!double.IsFinite(displayTime))
                displayTime = 0;

            string selectionAsString = composer.ConvertSelectionToString();

            return !string.IsNullOrEmpty(selectionAsString)
                ? $"{displayTime.ToEditorFormattedString()} ({selectionAsString}) - "
                : $"{displayTime.ToEditorFormattedString()} - ";
        }

        #endregion

        // Combo colour normalisation should not be applied in the editor.
        // Note this doesn't affect editor test mode.
        IBindable<float> IGameplaySettings.ComboColourNormalisationAmount => new Bindable<float>();

        // Arguable.
        IBindable<float> IGameplaySettings.PositionalHitsoundsLevel => globalGameplaySettings.PositionalHitsoundsLevel;
    }
}
