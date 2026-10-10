// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Rulesets.Catch.Edit.Blueprints;
using osu.Game.Rulesets.Catch.Objects;
using osu.Game.Rulesets.Edit;
using osu.Game.Rulesets.Objects;
using osu.Game.Screens.Edit.Components.TernaryButtons;
using osu.Game.Screens.Edit.Compose.Components;
using osuTK;

namespace osu.Game.Rulesets.Catch.Edit
{
    public partial class CatchBlueprintContainer : ComposeBlueprintContainer
    {
        public new CatchHitObjectComposer Composer => (CatchHitObjectComposer)base.Composer;

        public CatchBlueprintContainer(CatchHitObjectComposer composer)
            : base(composer)
        {
        }

        protected override Drawable CreateNewComboButton() => new NewComboTernaryButton
        {
            Current = NewCombo,
            CreateIcon = () => new Container
            {
                Children = new Drawable[]
                {
                    new SpriteIcon
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        Icon = OsuIcon.EditorFruit,
                        Size = new Vector2(15),
                    },
                    new SpriteIcon
                    {
                        Icon = OsuIcon.EditorNewComboSparkles,
                        Size = new Vector2(20),
                    }
                },
            },
        };

        protected override SelectionHandler<HitObject> CreateSelectionHandler() => new CatchSelectionHandler();

        public override HitObjectSelectionBlueprint? CreateHitObjectBlueprintFor(HitObject hitObject)
        {
            switch (hitObject)
            {
                case Fruit fruit:
                    return new FruitSelectionBlueprint(fruit);

                case JuiceStream juiceStream:
                    return new JuiceStreamSelectionBlueprint(juiceStream);

                case BananaShower bananaShower:
                    return new BananaShowerSelectionBlueprint(bananaShower);
            }

            return base.CreateHitObjectBlueprintFor(hitObject);
        }

        protected sealed override DragBox CreateDragBox() => new ScrollingDragBox(Composer.Playfield);

        protected override bool TryMoveBlueprints(DragEvent e, IList<(SelectionBlueprint<HitObject> blueprint, Vector2[] originalSnapPositions)> blueprints)
        {
            if (blueprints.Count == 0 || blueprints[0].originalSnapPositions.Length == 0)
                return false;

            Vector2 distanceTravelled = e.ScreenSpaceMousePosition - e.ScreenSpaceMouseDownPosition;
            if (!float.IsFinite(distanceTravelled.X) || !float.IsFinite(distanceTravelled.Y))
                return false;

            // The final movement position, relative to movementBlueprintOriginalPosition.
            Vector2 movePosition = blueprints.First().originalSnapPositions.First() + distanceTravelled;
            if (!float.IsFinite(movePosition.X) || !float.IsFinite(movePosition.Y))
                return false;

            // Retrieve a snapped position.
            var gridSnapResult = Composer.FindSnappedPositionAndTime(movePosition);
            gridSnapResult.ScreenSpacePosition.X = movePosition.X;
            var distanceSnapResult = Composer.TryDistanceSnap(gridSnapResult.ScreenSpacePosition);

            var result = distanceSnapResult != null && Vector2.Distance(gridSnapResult.ScreenSpacePosition, distanceSnapResult.ScreenSpacePosition) < CatchHitObjectComposer.DISTANCE_SNAP_RADIUS
                ? distanceSnapResult
                : gridSnapResult;

            var referenceBlueprint = blueprints.First().blueprint;
            Vector2 delta = result.ScreenSpacePosition - referenceBlueprint.ScreenSpaceSelectionPoint;
            if (!float.IsFinite(delta.X) || !float.IsFinite(delta.Y))
                return false;

            bool moved = SelectionHandler.HandleMovement(new MoveSelectionEvent<HitObject>(referenceBlueprint, delta));
            if (moved)
                ApplySnapResultTime(result, referenceBlueprint.Item.StartTime);
            return moved;
        }
    }
}
