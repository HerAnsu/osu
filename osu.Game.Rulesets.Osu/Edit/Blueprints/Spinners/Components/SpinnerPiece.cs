// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Shapes;
using osu.Game.Graphics;
using osu.Game.Rulesets.Osu.Objects;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.Blueprints.Spinners.Components
{
    public partial class SpinnerPiece : BlueprintPiece<Spinner>
    {
        private readonly FastCircle circle;
        private readonly FastCircle ring;

        public SpinnerPiece()
        {
            Origin = Anchor.Centre;

            RelativeSizeAxes = Axes.Both;
            FillMode = FillMode.Fit;
            Size = new Vector2(1);

            InternalChildren = new Drawable[]
            {
                circle = new FastCircle
                {
                    RelativeSizeAxes = Axes.Both,
                    Alpha = 0.5f,
                },
                ring = new FastCircle
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(OsuHitObject.OBJECT_RADIUS),
                },
            };
        }

        [BackgroundDependencyLoader]
        private void load(OsuColour colours)
        {
            Colour = colours.Yellow;
        }

        public override void UpdateFrom(Spinner hitObject)
        {
            base.UpdateFrom(hitObject);

            float scale = hitObject.Scale;
            if (float.IsFinite(scale) && scale > 0 && ring.Scale.X != scale)
                ring.Scale = new Vector2(scale);
        }

        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos)
        {
            var localPos = ToLocalSpace(screenSpacePos) - DrawSize / 2;
            float radius = DrawWidth / 2;
            return localPos.LengthSquared <= radius * radius;
        }
    }
}
