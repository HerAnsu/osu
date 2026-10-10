// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.DataStructure;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Overlay
{
    /// <summary>
    /// Factory and styling service for rendering geometric objects (<see cref="RelevantPoint"/>,
    /// <see cref="RelevantLine"/>, <see cref="RelevantCircle"/>) with generator-distinct shapes,
    /// outlines, thicknesses, and layer colors.
    /// </summary>
    public static class GeometryVisualStyler
    {
        private static readonly Colour4 locked_colour = Colour4.FromHex("f59e0b");
        private static readonly Colour4 sky_blue = Colour4.FromHex("38bdf8");
        private static readonly Colour4 deep_sky_blue = Colour4.FromHex("0284c7");
        private static readonly Colour4 purple = Colour4.FromHex("a855f7");
        private static readonly Colour4 red = Colour4.FromHex("ef4444");
        private static readonly Colour4 amber = Colour4.FromHex("f59e0b");
        private static readonly Colour4 teal = Colour4.FromHex("14b8a6");
        private static readonly Colour4 yellow = Colour4.FromHex("eab308");
        private static readonly Colour4 lime = Colour4.FromHex("84cc16");
        private static readonly Colour4 indigo = Colour4.FromHex("6366f1");
        private static readonly Colour4 pink = Colour4.FromHex("ec4899");
        private static readonly Colour4 rose = Colour4.FromHex("f43f5e");
        private static readonly Colour4 ocean_blue = Colour4.FromHex("0ea5e9");
        private static readonly Colour4 emerald = Colour4.FromHex("10b981");
        private static readonly Colour4 orange = Colour4.FromHex("f97316");
        private static readonly Colour4 lavender = Colour4.FromHex("818cf8");
        private static readonly Colour4 light_pink = Colour4.FromHex("f472b6");
        private static readonly Colour4 warm_yellow = Colour4.FromHex("fbbf24");
        private static readonly Colour4 mint = Colour4.FromHex("34d399");
        private static readonly Colour4 light_teal = Colour4.FromHex("2dd4bf");
        private static readonly Colour4 violet = Colour4.FromHex("a78bfa");

        private static Colour4 resolveColor(RelevantPoint pt, Colour4 distinct, Colour4 fallbackColour, bool colorByLayer)
            => pt.IsLocked ? locked_colour : (colorByLayer ? fallbackColour : distinct);

        private static CircularContainer createCirclePoint(Vector2 pos, float size, float sizeMultiplier, float borderThickness, Colour4 fillColour, float alpha) => new CircularContainer
        {
            Origin = Anchor.Centre,
            Position = pos,
            Size = new Vector2(size * sizeMultiplier),
            Masking = true,
            BorderThickness = borderThickness * sizeMultiplier,
            BorderColour = Colour4.White.Opacity(alpha),
            Child = new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = fillColour.Opacity(alpha)
            }
        };

        private static Container createDiamond(Vector2 pos, float size, float sizeMultiplier, float rotation, Colour4 fillColour, float alpha) => new Container
        {
            Origin = Anchor.Centre,
            Position = pos,
            Size = new Vector2(size * sizeMultiplier),
            Rotation = rotation,
            Masking = true,
            BorderThickness = 1.5f * sizeMultiplier,
            BorderColour = Colour4.White.Opacity(alpha),
            Child = new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = fillColour.Opacity(alpha)
            }
        };

        public static Drawable CreatePointDrawable(
            RelevantPoint pt,
            float alpha,
            Colour4 fallbackColour,
            float sizeMultiplier = 1.0f,
            bool colorByLayer = false)
        {
            var generator = pt.Generator;
            Vector2 pos = pt.Child;

            switch (generator)
            {
                case StartPointGenerator:
                    return createCirclePoint(pos, 10f, sizeMultiplier, 2.0f, resolveColor(pt, sky_blue, fallbackColour, colorByLayer), alpha);

                case SliderEndGenerator:
                    return new CircularContainer
                    {
                        Origin = Anchor.Centre,
                        Position = pos,
                        Size = new Vector2(10 * sizeMultiplier),
                        Masking = true,
                        BorderThickness = 2.2f * sizeMultiplier,
                        BorderColour = resolveColor(pt, deep_sky_blue, fallbackColour, colorByLayer).Opacity(alpha),
                        Child = new Box { RelativeSizeAxes = Axes.Both, Alpha = 0 }
                    };

                case AnchorPointGenerator:
                case LastAnchorGenerator:
                    return createDiamond(pos, 8f, sizeMultiplier, 45f, resolveColor(pt, purple, fallbackColour, colorByLayer), alpha);

                case IntersectionGenerator:
                {
                    var col = resolveColor(pt, red, fallbackColour, colorByLayer).Opacity(alpha);
                    return new Container
                    {
                        Origin = Anchor.Centre,
                        Position = pos,
                        Size = new Vector2(10 * sizeMultiplier),
                        Children =
                        [
                            new Box
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Size = new Vector2(10 * sizeMultiplier, 2f * sizeMultiplier),
                                Colour = col
                            },
                            new Box
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Size = new Vector2(2f * sizeMultiplier, 10 * sizeMultiplier),
                                Colour = col
                            }
                        ]
                    };
                }

                case PerfectCircleBlanketGenerator:
                {
                    var col = resolveColor(pt, amber, fallbackColour, colorByLayer).Opacity(alpha);
                    return new Container
                    {
                        Origin = Anchor.Centre,
                        Position = pos,
                        Size = new Vector2(12 * sizeMultiplier),
                        Children =
                        [
                            new CircularContainer
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Size = new Vector2(12 * sizeMultiplier),
                                Masking = true,
                                BorderThickness = 1.5f * sizeMultiplier,
                                BorderColour = col,
                                Child = new Box { RelativeSizeAxes = Axes.Both, Alpha = 0 }
                            },
                            new CircularContainer
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Size = new Vector2(4 * sizeMultiplier),
                                Masking = true,
                                Child = new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = col
                                }
                            }
                        ]
                    };
                }

                case AveragePointGenerator2:
                case AveragePointGenerator3:
                    return createCirclePoint(pos, 7f, sizeMultiplier, 1.2f, resolveColor(pt, teal, fallbackColour, colorByLayer), alpha);

                case TriangleGenerator:
                case TriangleGenerator2:
                    return createDiamond(pos, 8f, sizeMultiplier, 45f, resolveColor(pt, lime, fallbackColour, colorByLayer), alpha);

                case SquareGenerator:
                case SquareGenerator2:
                    return createDiamond(pos, 7f, sizeMultiplier, 0f, resolveColor(pt, indigo, fallbackColour, colorByLayer), alpha);

                case ScaleRotateGenerator:
                case SameTransformGenerator2:
                case SameTransformGenerator3:
                case SameTransformGenerator3Reversed:
                case SameTransformGenerator4:
                    return createDiamond(pos, 8f, sizeMultiplier, 45f, resolveColor(pt, pink, fallbackColour, colorByLayer), alpha);

                default:
                    return new CircularContainer
                    {
                        Origin = Anchor.Centre,
                        Position = pos,
                        Size = new Vector2(8 * sizeMultiplier),
                        Masking = true,
                        BorderThickness = 1.5f * sizeMultiplier,
                        BorderColour = Colour4.White.Opacity(alpha),
                        Child = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = fallbackColour.Opacity(alpha)
                        }
                    };
            }
        }

        public static (Colour4 Colour, float Thickness) GetLineStyle(
            RelevantLine line,
            Colour4 fallbackColour,
            float thicknessMultiplier = 1.0f,
            bool colorByLayer = false)
        {
            if (line.IsLocked)
                return (locked_colour, System.Math.Max(2.0f, 2.0f * thicknessMultiplier));

            var (col, thick) = line.Generator switch
            {
                LinearLineGenerator => (sky_blue, 2.2f),
                SliderTailFlowGenerator => (rose, 2.0f),
                LineGenerator => (ocean_blue, 1.5f),
                PointBisectorGenerator => (emerald, 1.2f),
                AngleBisectorGenerator => (orange, 1.2f),
                PerpendicularGenerator => (teal, 1.2f),
                ParallelismGenerator => (lavender, 1.2f),
                CircleTangentGenerator => (rose, 1.2f),
                SymmetryGenerator => (purple, 2.2f),
                _ => (fallbackColour, 1.5f)
            };

            return (colorByLayer ? fallbackColour : col, thick * thicknessMultiplier);
        }

        public static (Colour4 Colour, float Thickness) GetCircleStyle(
            RelevantCircle circle,
            Colour4 fallbackColour,
            float thicknessMultiplier = 1.0f,
            bool colorByLayer = false)
        {
            if (circle.IsLocked)
                return (locked_colour, System.Math.Max(2.5f, 2.5f * thicknessMultiplier));

            var (col, thick) = circle.Generator switch
            {
                PerfectCircleGenerator => (warm_yellow, 2.0f),
                EqualSpacingGenerator => (sky_blue, 1.2f),
                SinglePointCircleGenerator => (mint, 1.2f),
                DiameterCircleGenerator => (light_teal, 1.5f),
                CircumcircleGenerator => (lavender, 1.5f),
                TangentCircleGenerator => (light_pink, 1.2f),
                _ => (fallbackColour, 1.5f)
            };

            return (colorByLayer ? fallbackColour : col, thick * thicknessMultiplier);
        }

        public static Colour4 GetLayerColour(int layerIndex)
        {
            return layerIndex switch
            {
                1 => sky_blue,
                2 => mint,
                3 => warm_yellow,
                4 => light_pink,
                _ => violet
            };
        }
    }
}
