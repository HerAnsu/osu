// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Textures;
using osuTK;

namespace osu.Game.Graphics.UserInterface
{
    public partial class SegmentedGraph<T> : Drawable
        where T : struct, IComparable<T>, IConvertible, IEquatable<T>
    {
        private bool graphNeedsUpdate;

        private T[]? values;
        private int[] tiers = Array.Empty<int>();
        private readonly SegmentManager segments;

        private int tierCount;

        public SegmentedGraph(int tierCount = 1)
        {
            this.tierCount = tierCount;
            tierColours = new[]
            {
                new Colour4(0, 0, 0, 0)
            };
            segments = new SegmentManager(tierCount);
        }

        public T[] Values
        {
            get => values ?? Array.Empty<T>();
            set
            {
                if (value == values) return;

                values = value;
                graphNeedsUpdate = true;
            }
        }

        private IReadOnlyList<Colour4> tierColours;

        public IReadOnlyList<Colour4> TierColours
        {
            get => tierColours;
            set
            {
                tierCount = value.Count;
                tierColours = value;

                graphNeedsUpdate = true;
            }
        }

        private Texture texture = null!;
        private IShader shader = null!;

        [BackgroundDependencyLoader]
        private void load(IRenderer renderer, ShaderManager shaders)
        {
            texture = renderer.WhitePixel;
            shader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, FragmentShaderDescriptor.TEXTURE);
        }

        protected override void Update()
        {
            base.Update();

            if (graphNeedsUpdate)
            {
                recalculateTiers(values);
                recalculateSegments();
                Invalidate(Invalidation.DrawNode);
                graphNeedsUpdate = false;
            }
        }

        private void recalculateTiers(T[]? arr)
        {
            if (arr == null || arr.Length == 0)
            {
                tiers = Array.Empty<int>();
                return;
            }

            int length = arr.Length;
            float[] floatValues = new float[length];
            float min = float.MaxValue;
            float max = float.MinValue;

            for (int i = 0; i < length; i++)
            {
                float val = Convert.ToSingle(arr[i]);
                floatValues[i] = val;
                if (val < min) min = val;
            }

            if (min < 0)
            {
                float absMin = Math.Abs(min);
                for (int i = 0; i < length; i++)
                {
                    floatValues[i] += absMin;
                    if (floatValues[i] > max) max = floatValues[i];
                }
            }
            else
            {
                for (int i = 0; i < length; i++)
                {
                    if (floatValues[i] > max) max = floatValues[i];
                }
            }

            if (max > 0)
            {
                float invMax = 1f / max;
                for (int i = 0; i < length; i++)
                    floatValues[i] *= invMax;
            }

            if (tiers.Length != length)
                tiers = new int[length];

            for (int i = 0; i < length; i++)
                tiers[i] = (int)Math.Floor(floatValues[i] * tierCount);
        }

        private void recalculateSegments()
        {
            segments.Clear();

            if (tiers.Length == 0)
            {
                segments.Add(0, 0, 1);
                return;
            }

            float invTiersLength = 1f / tiers.Length;

            for (int i = 0; i < tiers.Length; i++)
            {
                float progress = i * invTiersLength;

                for (int tier = 0; tier < tierCount; tier++)
                {
                    // One tier covers itself and all tiers above it.
                    // By layering multiple transparent boxes, higher tiers will be brighter.
                    // If using opaque colors, higher tiers will be on front, covering lower tiers.
                    if (tiers[i] >= tier)
                    {
                        if (!segments.IsTierStarted(tier))
                            segments.StartSegment(tier, progress);
                    }
                    else
                    {
                        if (segments.IsTierStarted(tier))
                            segments.EndSegment(tier, progress);
                    }
                }
            }

            segments.EndAllPendingSegments();
            segments.Sort();
        }

        protected override DrawNode CreateDrawNode() => new SegmentedGraphDrawNode(this);

        protected struct SegmentInfo
        {
            /// <summary>
            /// The tier this segment is at.
            /// </summary>
            public int Tier;

            /// <summary>
            /// The progress at which this segment starts.
            /// </summary>
            /// <remarks>
            /// The value is a normalized float (from 0 to 1).
            /// </remarks>
            public float Start;

            /// <summary>
            /// The progress at which this segment ends.
            /// </summary>
            /// <remarks>
            /// The value is a normalized float (from 0 to 1).
            /// </remarks>
            public float End;

            /// <summary>
            /// The length of this segment.
            /// </summary>
            /// <remarks>
            /// The value is a normalized float (from 0 to 1).
            /// </remarks>
            public float Length => End - Start;

            public override string ToString()
            {
                return $"({Tier}, {Start * 100}%, {End * 100}%)";
            }
        }

        private class SegmentedGraphDrawNode : DrawNode
        {
            public new SegmentedGraph<T> Source => (SegmentedGraph<T>)base.Source;

            private Texture texture = null!;
            private IShader shader = null!;
            private readonly List<SegmentInfo> segments = new List<SegmentInfo>();
            private Vector2 drawSize;
            private readonly List<Colour4> tierColours = new List<Colour4>();

            public SegmentedGraphDrawNode(SegmentedGraph<T> source)
                : base(source)
            {
            }

            public override void ApplyState()
            {
                base.ApplyState();

                texture = Source.texture;
                shader = Source.shader;
                drawSize = Source.DrawSize;

                segments.Clear();
                foreach (var s in Source.segments)
                {
                    if (s.Length * drawSize.X > 1)
                        segments.Add(s);
                }

                tierColours.Clear();
                tierColours.AddRange(Source.tierColours);
            }

            protected override void Draw(IRenderer renderer)
            {
                base.Draw(renderer);

                var segmentsSpan = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(segments);
                if (segmentsSpan.IsEmpty || drawSize.X <= 0 || drawSize.Y <= 0)
                    return;

                shader.Bind();

                var matrix = DrawInfo.Matrix;
                var baseColour = DrawColourInfo.Colour;
                bool singleColour = baseColour.HasSingleColour;

                Vector2 origin = new Vector2(matrix.Row2.X, matrix.Row2.Y);
                Vector2 xBasis = new Vector2(matrix.Row0.X * drawSize.X, matrix.Row0.Y * drawSize.X);
                Vector2 yBasis = new Vector2(matrix.Row1.X * drawSize.Y, matrix.Row1.Y * drawSize.Y);

                float prevEnd = float.NaN;
                Vector2 tPrevTR = Vector2.Zero;
                Vector2 tPrevBR = Vector2.Zero;

                for (int i = 0; i < segmentsSpan.Length; i++)
                {
                    ref readonly var segment = ref segmentsSpan[i];

                    Vector2 tTL;
                    Vector2 tBL;

                    if (segment.Start == prevEnd)
                    {
                        tTL = tPrevTR;
                        tBL = tPrevBR;
                    }
                    else
                    {
                        tTL = origin + xBasis * segment.Start;
                        tBL = tTL + yBasis;
                    }

                    Vector2 tTR = origin + xBasis * segment.End;
                    Vector2 tBR = tTR + yBasis;

                    tPrevTR = tTR;
                    tPrevBR = tBR;
                    prevEnd = segment.End;

                    renderer.DrawQuad(
                        texture,
                        new Quad(tTL, tTR, tBL, tBR),
                        getSegmentColour(in segment, in baseColour, singleColour));
                }

                shader.Unbind();
            }

            private ColourInfo getSegmentColour(ref readonly SegmentInfo segment, in ColourInfo baseColour, bool singleColour)
            {
                var segmentColour = singleColour
                    ? baseColour
                    : baseColour.Interpolate(new Quad(segment.Start, 0f, segment.End - segment.Start, 1f));

                var tierColour = (uint)segment.Tier < (uint)tierColours.Count ? tierColours[segment.Tier] : new Colour4(0, 0, 0, 0);
                segmentColour.ApplyChild(tierColour);

                return segmentColour;
            }
        }

        protected class SegmentManager : IEnumerable<SegmentInfo>
        {
            private readonly List<SegmentInfo> segments = new List<SegmentInfo>();

            private readonly SegmentInfo?[] pendingSegments;

            public SegmentManager(int tierCount)
            {
                pendingSegments = new SegmentInfo?[tierCount];
            }

            public void StartSegment(int tier, float start)
            {
                if (pendingSegments[tier] != null)
                    throw new InvalidOperationException($"Another {nameof(SegmentInfo)} of tier {tier.ToString()} has already been started.");

                pendingSegments[tier] = new SegmentInfo
                {
                    Tier = tier,
                    Start = Math.Clamp(start, 0, 1)
                };
            }

            public void EndSegment(int tier, float end)
            {
                SegmentInfo? pendingSegment = pendingSegments[tier];
                if (pendingSegment == null)
                    throw new InvalidOperationException($"Cannot end {nameof(SegmentInfo)} of tier {tier.ToString()} that has not been started.");

                SegmentInfo segment = pendingSegment.Value;
                segment.End = Math.Clamp(end, 0, 1);
                segments.Add(segment);
                pendingSegments[tier] = null;
            }

            public void EndAllPendingSegments()
            {
                foreach (SegmentInfo? pendingSegment in pendingSegments)
                {
                    if (pendingSegment == null)
                        continue;

                    SegmentInfo finalizedSegment = pendingSegment.Value;
                    finalizedSegment.End = 1;
                    segments.Add(finalizedSegment);
                }
            }

            public void Sort() =>
                segments.Sort((a, b) =>
                    a.Tier != b.Tier
                        ? a.Tier.CompareTo(b.Tier)
                        : a.Start.CompareTo(b.Start));

            public void Add(SegmentInfo segment) => segments.Add(segment);

            public void Clear()
            {
                segments.Clear();

                for (int i = 0; i < pendingSegments.Length; i++)
                    pendingSegments[i] = null;
            }

            public int Count => segments.Count;

            public void Add(int tier, float start, float end)
            {
                SegmentInfo segment = new SegmentInfo
                {
                    Tier = tier,
                    Start = Math.Clamp(start, 0, 1),
                    End = Math.Clamp(end, 0, 1)
                };

                if (segment.Start > segment.End)
                    throw new InvalidOperationException("Segment start cannot be after segment end.");

                Add(segment);
            }

            public bool IsTierStarted(int tier) => tier >= 0 && pendingSegments[tier].HasValue;

            public List<SegmentInfo>.Enumerator GetEnumerator() => segments.GetEnumerator();
            IEnumerator<SegmentInfo> IEnumerable<SegmentInfo>.GetEnumerator() => segments.GetEnumerator();
            IEnumerator IEnumerable.GetEnumerator() => segments.GetEnumerator();
        }
    }
}
