// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Buffers;
using System.IO;
using System.Text;

namespace osu.Game.IO
{
    /// <summary>
    /// A <see cref="StreamReader"/>-like decorator (with more limited API) for <see cref="Stream"/>s
    /// that allows lines to be peeked without consuming.
    /// </summary>
    public class LineBufferedReader : IDisposable
    {
        private readonly StreamReader streamReader;

        private string? peekedLine;

        public const int DEFAULT_BUFFER_SIZE = 4096;

        public LineBufferedReader(Stream stream, bool leaveOpen = false, int bufferSize = DEFAULT_BUFFER_SIZE)
        {
            streamReader = new StreamReader(stream, Encoding.UTF8, true, bufferSize, leaveOpen);
        }

        internal SpanLineReader CreateSpanLineReader() => new SpanLineReader(this);

        internal ref struct SpanLineReader
        {
            private readonly LineBufferedReader owner;
            private char[]? chunkBuffer;
            private int chunkPos;
            private int chunkLen;
            private char[]? lineBuffer;
            private bool skipLeadingLineFeed;
            private bool eof;

            public SpanLineReader(LineBufferedReader owner)
            {
                this.owner = owner;
                chunkBuffer = null;
                chunkPos = 0;
                chunkLen = 0;
                lineBuffer = null;
                skipLeadingLineFeed = false;
                eof = false;
            }

            public bool TryReadLine(out ReadOnlySpan<char> line)
            {
                if (owner.peekedLine != null)
                {
                    line = owner.peekedLine.AsSpan();
                    owner.peekedLine = null;
                    return true;
                }

                if (eof)
                {
                    line = default;
                    return false;
                }

                chunkBuffer ??= ArrayPool<char>.Shared.Rent(DEFAULT_BUFFER_SIZE);

                int lineLen = 0;

                while (true)
                {
                    if (chunkPos >= chunkLen)
                    {
                        chunkLen = owner.streamReader.Read(chunkBuffer, 0, chunkBuffer.Length);
                        chunkPos = 0;

                        if (chunkLen == 0)
                        {
                            eof = true;

                            if (lineLen > 0)
                            {
                                line = lineBuffer.AsSpan(0, lineLen);
                                return true;
                            }

                            line = default;
                            return false;
                        }
                    }

                    if (skipLeadingLineFeed)
                    {
                        skipLeadingLineFeed = false;

                        if (chunkBuffer[chunkPos] == '\n')
                        {
                            chunkPos++;
                            if (chunkPos >= chunkLen)
                                continue;
                        }
                    }

                    ReadOnlySpan<char> remaining = chunkBuffer.AsSpan(chunkPos, chunkLen - chunkPos);
                    int newlineIdx = remaining.IndexOfAny('\r', '\n');

                    if (newlineIdx >= 0)
                    {
                        char nl = remaining[newlineIdx];
                        int endPos = chunkPos + newlineIdx;

                        if (lineLen == 0)
                        {
                            line = chunkBuffer.AsSpan(chunkPos, newlineIdx);
                        }
                        else
                        {
                            ensureLineBufferCapacity(lineLen, lineLen + newlineIdx);
                            remaining[..newlineIdx].CopyTo(lineBuffer.AsSpan(lineLen));
                            lineLen += newlineIdx;
                            line = lineBuffer.AsSpan(0, lineLen);
                        }

                        chunkPos = endPos + 1;

                        if (nl == '\r')
                        {
                            if (chunkPos < chunkLen)
                            {
                                if (chunkBuffer[chunkPos] == '\n')
                                    chunkPos++;
                            }
                            else
                            {
                                skipLeadingLineFeed = true;
                            }
                        }

                        return true;
                    }

                    ensureLineBufferCapacity(lineLen, lineLen + remaining.Length);
                    remaining.CopyTo(lineBuffer.AsSpan(lineLen));
                    lineLen += remaining.Length;
                    chunkPos = chunkLen;
                }
            }

            private void ensureLineBufferCapacity(int existingLength, int required)
            {
                if (lineBuffer != null && lineBuffer.Length >= required)
                    return;

                int newSize = lineBuffer == null ? Math.Max(256, required) : Math.Max(lineBuffer.Length * 2, required);
                char[] next = ArrayPool<char>.Shared.Rent(newSize);

                if (lineBuffer != null)
                {
                    if (existingLength > 0)
                        lineBuffer.AsSpan(0, existingLength).CopyTo(next);
                    ArrayPool<char>.Shared.Return(lineBuffer);
                }

                lineBuffer = next;
            }

            public void Dispose()
            {
                if (chunkBuffer != null)
                {
                    ArrayPool<char>.Shared.Return(chunkBuffer);
                    chunkBuffer = null;
                }

                if (lineBuffer != null)
                {
                    ArrayPool<char>.Shared.Return(lineBuffer);
                    lineBuffer = null;
                }
            }
        }

        /// <summary>
        /// The length of the underlying stream in bytes, if seekable.
        /// </summary>
        public long? Length => streamReader.BaseStream.CanSeek ? streamReader.BaseStream.Length : null;

        /// <summary>
        /// Reads the next line from the stream without consuming it.
        /// Subsequent calls to <see cref="PeekLine"/> without a <see cref="ReadLine"/> will return the same string.
        /// </summary>
        public string? PeekLine() => peekedLine ??= streamReader.ReadLine();

        /// <summary>
        /// Reads the next line from the stream and consumes it.
        /// If a line was peeked, that same line will then be consumed and returned.
        /// </summary>
        public string? ReadLine()
        {
            string? line = peekedLine ?? streamReader.ReadLine();

            peekedLine = null;
            return line;
        }

        /// <summary>
        /// Reads the stream to its end and returns the text read.
        /// This includes any peeked but unconsumed lines.
        /// </summary>
        public string ReadToEnd()
        {
            string remainingText = streamReader.ReadToEnd();
            if (peekedLine == null)
                return remainingText;

            var builder = new StringBuilder();

            // this might not be completely correct due to varying platform line endings
            builder.AppendLine(peekedLine);
            builder.Append(remainingText);

            return builder.ToString();
        }

        public void Dispose()
        {
            streamReader.Dispose();
        }
    }
}
