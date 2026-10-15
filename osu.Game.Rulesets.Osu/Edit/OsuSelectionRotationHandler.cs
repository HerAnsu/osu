// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Utils;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Osu.Beatmaps;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Edit.Compose.Components;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit
{
    public partial class OsuSelectionRotationHandler : SelectionRotationHandler
    {
        [Resolved]
        private IEditorChangeHandler? changeHandler { get; set; }

        [Resolved]
        private EditorBeatmap? editorBeatmap { get; set; }

        private BindableList<HitObject> selectedItems { get; } = new BindableList<HitObject>();

        [BackgroundDependencyLoader]
        private void load(EditorBeatmap editorBeatmap)
        {
            this.editorBeatmap = editorBeatmap;
            selectedItems.BindTo(editorBeatmap.SelectedHitObjects);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            selectedItems.CollectionChanged += (_, _) => updateState();
            updateState();
        }

        private void updateState()
        {
            var quad = GeometryUtils.GetSurroundingQuad(selectedMovableObjects);
            CanRotateAroundSelectionOrigin.Value = quad.Width > 0 || quad.Height > 0;

            bool anyMovable = false;
            for (int i = 0; i < selectedItems.Count; i++)
            {
                if (selectedItems[i] is OsuHitObject and not Spinner)
                {
                    anyMovable = true;
                    break;
                }
            }
            CanRotateAroundPlayfieldOrigin.Value = anyMovable;
        }

        private OsuHitObject[]? objectsInRotation;

        private Dictionary<OsuHitObject, Vector2>? originalPositions;
        private Dictionary<IHasPath, Vector2[]>? originalPathControlPointPositions;

        public override void Begin()
        {
            if (OperationInProgress.Value)
                throw new InvalidOperationException($"Cannot {nameof(Begin)} a rotate operation while another is in progress!");

            base.Begin();

            changeHandler?.BeginChange();

            objectsInRotation = selectedMovableObjects.ToArray();
            DefaultOrigin = GeometryUtils.MinimumEnclosingCircle(objectsInRotation).Item1;
            originalPositions = objectsInRotation.ToDictionary(obj => obj, obj => obj.Position);

            originalPathControlPointPositions = new Dictionary<IHasPath, Vector2[]>();
            for (int i = 0; i < objectsInRotation.Length; i++)
            {
                if (objectsInRotation[i] is IHasPath pathObject)
                {
                    var cps = pathObject.Path.ControlPoints;
                    var positions = new Vector2[cps.Count];
                    for (int j = 0; j < cps.Count; j++)
                        positions[j] = cps[j].Position;
                    originalPathControlPointPositions[pathObject] = positions;
                }
            }
        }

        public override void Update(float rotation, Vector2? origin = null)
        {
            if (!OperationInProgress.Value)
                throw new InvalidOperationException($"Cannot {nameof(Update)} a rotate operation without calling {nameof(Begin)} first!");

            if (!float.IsFinite(rotation) || (origin.HasValue && (!float.IsFinite(origin.Value.X) || !float.IsFinite(origin.Value.Y))))
                return;

            Debug.Assert(objectsInRotation != null && originalPositions != null && originalPathControlPointPositions != null && DefaultOrigin != null);

            Vector2 actualOrigin = origin ?? DefaultOrigin.Value;

            foreach (var ho in objectsInRotation)
            {
                ho.Position = GeometryUtils.RotatePointAroundOrigin(originalPositions[ho], actualOrigin, rotation);

                if (ho is IHasPath withPath)
                {
                    var originalPath = originalPathControlPointPositions[withPath];

                    int count = Math.Min(withPath.Path.ControlPoints.Count, originalPath.Length);

                    for (int i = 0; i < count; ++i)
                        withPath.Path.ControlPoints[i].Position = GeometryUtils.RotatePointAroundOrigin(originalPath[i], Vector2.Zero, rotation);
                }
            }
        }

        public override void Commit()
        {
            if (!OperationInProgress.Value)
                return;

            try
            {
                if (objectsInRotation != null)
                {
                    moveSelectionInBounds();

                    foreach (var ho in objectsInRotation)
                        editorBeatmap?.Update(ho);

                    if (editorBeatmap != null)
                        Scheduler.AddOnce(OsuBeatmapProcessor.ApplyStacking, editorBeatmap);
                }
            }
            finally
            {
                changeHandler?.EndChange();

                base.Commit();

                objectsInRotation = null;
                originalPositions = null;
                originalPathControlPointPositions = null;
                DefaultOrigin = null;
            }
        }

        private void moveSelectionInBounds()
        {
            if (objectsInRotation == null || objectsInRotation.Length == 0)
                return;

            Quad quad = GeometryUtils.GetSurroundingQuad(objectsInRotation, true);

            Vector2 delta = Vector2.Zero;

            if (quad.TopLeft.X < 0)
                delta.X -= quad.TopLeft.X;
            if (quad.TopLeft.Y < 0)
                delta.Y -= quad.TopLeft.Y;

            if (quad.BottomRight.X > OsuPlayfield.BASE_SIZE.X)
                delta.X -= quad.BottomRight.X - OsuPlayfield.BASE_SIZE.X;
            if (quad.BottomRight.Y > OsuPlayfield.BASE_SIZE.Y)
                delta.Y -= quad.BottomRight.Y - OsuPlayfield.BASE_SIZE.Y;

            if (!float.IsFinite(delta.X) || !float.IsFinite(delta.Y) || Precision.AlmostEquals(delta, Vector2.Zero))
                return;

            foreach (var h in objectsInRotation)
                h.Position += delta;
        }

        private IEnumerable<OsuHitObject> selectedMovableObjects => selectedItems.OfType<OsuHitObject>()
                                                                                 .Where(h => h is not Spinner);

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (OperationInProgress.Value)
            {
                changeHandler?.EndChange();
                OperationInProgress.Value = false;
            }

            selectedItems.UnbindAll();
        }
    }
}
