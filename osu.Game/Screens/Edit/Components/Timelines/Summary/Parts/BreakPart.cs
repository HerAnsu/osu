// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Pooling;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Game.Beatmaps.Timing;
using osu.Game.Extensions;
using osu.Game.Graphics;

namespace osu.Game.Screens.Edit.Components.Timelines.Summary.Parts
{
    /// <summary>
    /// The part of the timeline that displays breaks in the song.
    /// </summary>
    public partial class BreakPart : TimelinePart
    {
        private readonly BindableList<BreakPeriod> breaks = new BindableList<BreakPeriod>();

        private DrawablePool<BreakVisualisation> pool = null!;

        [BackgroundDependencyLoader]
        private void load()
        {
            AddInternal(pool = new DrawablePool<BreakVisualisation>(10));
        }

        protected override void LoadBeatmap(EditorBeatmap beatmap)
        {
            base.LoadBeatmap(beatmap);

            breaks.UnbindAll();
            breaks.BindTo(beatmap.Breaks);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            breaks.BindCollectionChanged((_, _) =>
            {
                Clear(disposeChildren: false);
                for (int i = 0; i < breaks.Count; i++)
                {
                    var v = pool.Get();
                    v.BreakPeriod = breaks[i];
                    Add(v);
                }
            }, true);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            breaks.UnbindAll();
        }

        private partial class BreakVisualisation : PoolableDrawable, IHasTooltip
        {
            private BreakPeriod breakPeriod = null!;

            public BreakPeriod BreakPeriod
            {
                set
                {
                    breakPeriod = value;
                    double startTime = double.IsFinite(value.StartTime) ? value.StartTime : 0;
                    double duration = double.IsFinite(value.Duration) ? Math.Max(0, value.Duration) : 0;
                    X = (float)startTime;
                    Width = (float)duration;
                }
            }

            [BackgroundDependencyLoader]
            private void load(OsuColour colours)
            {
                RelativePositionAxes = Axes.X;
                RelativeSizeAxes = Axes.Both;

                InternalChild = new Box { RelativeSizeAxes = Axes.Both };
                Colour = colours.Gray5;
                Alpha = 0.4f;
            }

            public LocalisableString TooltipText => $"{breakPeriod.StartTime.ToEditorFormattedString()} - {breakPeriod.EndTime.ToEditorFormattedString()} break time";
        }
    }
}
