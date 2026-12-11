// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Buffers;
using System.IO;
using System.Text;
using System.Text.Unicode;

namespace osu.Game.IO
{
    /// <summary>
    /// A <see cref="StreamReader"/>-like decorator (with more limited API) for <see cref="Stream"/>s
    /// that allows lines to be peeked without consuming.
    /// </summary>
    public class LineBufferedReader : IDisposable
    {
        private StreamReader? streamReader;
        private readonly MemoryStream? rawMemoryStream;
        private byte[]? rawBuffer;
        private int rawBaseOffset;
        private int rawEnd;
        private int rawPos;
        private long lastStreamPosition = -1;
        private bool rawInitialized;
        private readonly bool leaveOpen;
        private readonly int bufferSize;

        private string? peekedLine;

        public const int DEFAULT_BUFFER_SIZE = 4096;

        public LineBufferedReader(Stream stream, bool leaveOpen = false, int bufferSize = DEFAULT_BUFFER_SIZE)
        {
            this.leaveOpen = leaveOpen;
            this.bufferSize = bufferSize;

            if (stream is MemoryStream ms && ms.CanRead && ms.TryGetBuffer(out ArraySegment<byte> segment))
            {
                rawMemoryStream = ms;

                // Defer snapshot when the MemoryStream is still empty (e.g. caller writes/seeks after constructing reader).
                if (segment.Count > 0)
                    initFromSegment(ms, segment);
            }
            else
            {
                streamReader = new StreamReader(stream, Encoding.UTF8, true, bufferSize, leaveOpen);
            }
        }

        private void initFromSegment(MemoryStream ms, ArraySegment<byte> segment)
        {
            rawInitialized = true;

            long currentStreamPos = ms.Position;
            int posInSegment = (int)currentStreamPos;
            int start = segment.Offset + posInSegment;
            int end = segment.Offset + segment.Count;
            ReadOnlySpan<byte> slice = start <= end ? segment.Array.AsSpan(start, end - start) : ReadOnlySpan<byte>.Empty;

            if (start <= end && (currentStreamPos > 0 || !hasNonUtf8Bom(slice, out _)))
            {
                int bomSkip = currentStreamPos == 0 && slice.Length >= 3 && slice[0] == 0xEF && slice[1] == 0xBB && slice[2] == 0xBF ? 3 : 0;

                rawBuffer = segment.Array;
                rawBaseOffset = segment.Offset;
                rawPos = start + bomSkip;
                rawEnd = end;
                if (bomSkip > 0)
                    ms.Position = posInSegment + bomSkip;
                lastStreamPosition = ms.Position;
                return;
            }

            rawBuffer = null;
            streamReader = new StreamReader(ms, Encoding.UTF8, true, bufferSize, leaveOpen);
        }

        private void syncFromMemoryStream()
        {
            if (rawMemoryStream == null || streamReader != null)
                return;

            if (rawInitialized && rawMemoryStream.Position == lastStreamPosition)
                return;

            peekedLine = null;

            if (rawMemoryStream.TryGetBuffer(out ArraySegment<byte> segment))
            {
                initFromSegment(rawMemoryStream, segment);
                return;
            }

            rawInitialized = true;
            rawBuffer = null;
            streamReader = new StreamReader(rawMemoryStream, Encoding.UTF8, true, bufferSize, leaveOpen);
        }

        private void commitRawPosition()
        {
            if (rawMemoryStream != null && rawMemoryStream.CanSeek)
            {
                long newPos = rawPos - rawBaseOffset;
                rawMemoryStream.Position = newPos;
                lastStreamPosition = newPos;
            }
        }

        internal static bool TryStripUtf8OrRejectNonUtf8Bom(ReadOnlySpan<byte> data, out ReadOnlySpan<byte> stripped)
        {
            if (hasNonUtf8Bom(data, out int utf8BomLength))
            {
                stripped = default;
                return false;
            }

            stripped = utf8BomLength > 0 ? data[utf8BomLength..] : data;
            return true;
        }

        private static bool hasNonUtf8Bom(ReadOnlySpan<byte> data, out int utf8BomLength)
        {
            utf8BomLength = 0;

            if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
            {
                utf8BomLength = 3;
                return false;
            }

            if (data.Length >= 2)
            {
                if ((data[0] == 0xFF && data[1] == 0xFE) || (data[0] == 0xFE && data[1] == 0xFF))
                    return true;

                if (data.Length >= 4 && data[0] == 0x00 && data[1] == 0x00 && data[2] == 0xFE && data[3] == 0xFF)
                    return true;
            }

            return false;
        }

        internal SpanLineReader CreateSpanLineReader() => new SpanLineReader(this);

        internal static SpanLineReader CreateSpanLineReader(ReadOnlySpan<byte> utf8Bytes)
            => new SpanLineReader(utf8Bytes);

        internal ref struct SpanLineReader
        {
            private readonly LineBufferedReader? owner;
            private readonly ReadOnlySpan<byte> rawSpan;
            private int rawPos;
            private readonly bool isRawUtf8;

            private char[]? chunkBuffer;
            private int chunkPos;
            private int chunkLen;
            private char[]? lineBuffer;
            private bool skipLeadingLineFeed;
            private bool eof;

            public SpanLineReader(LineBufferedReader owner)
            {
                owner.syncFromMemoryStream();
                this.owner = owner;
                chunkBuffer = null;
                chunkPos = 0;
                chunkLen = 0;
                lineBuffer = null;
                skipLeadingLineFeed = false;
                eof = false;

                if (owner.rawBuffer != null)
                {
                    isRawUtf8 = true;
                    rawSpan = owner.rawBuffer.AsSpan(owner.rawPos, owner.rawEnd - owner.rawPos);
                    rawPos = 0;
                }
                else
                {
                    isRawUtf8 = false;
                    rawSpan = default;
                    rawPos = 0;
                }
            }

            public SpanLineReader(ReadOnlySpan<byte> utf8Bytes)
            {
                owner = null;
                rawSpan = utf8Bytes;
                rawPos = 0;
                isRawUtf8 = true;
                chunkBuffer = null;
                chunkPos = 0;
                chunkLen = 0;
                lineBuffer = null;
                skipLeadingLineFeed = false;
                eof = false;
            }

            public bool TryReadLine(out ReadOnlySpan<char> line)
            {
                if (owner?.peekedLine != null)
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
                        chunkLen = fillChunkBuffer();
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

            private int fillChunkBuffer()
            {
                if (!isRawUtf8)
                    return owner!.streamReader!.Read(chunkBuffer!, 0, chunkBuffer!.Length);

                if (rawPos >= rawSpan.Length)
                    return 0;

                ReadOnlySpan<byte> remaining = rawSpan[rawPos..];
                Utf8.ToUtf16(remaining, chunkBuffer!, out int bytesRead, out int charsWritten, replaceInvalidSequences: true);

                // Defensive progress guard in case chunkBuffer wasn't able to hold a single surrogate pair.
                if (bytesRead == 0)
                    return 0;

                rawPos += bytesRead;
                return charsWritten;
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
                if (owner != null && owner.rawBuffer != null)
                {
                    owner.rawPos += rawPos;
                    owner.commitRawPosition();
                }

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
        public long? Length => rawMemoryStream != null ? rawMemoryStream.Length : (streamReader!.BaseStream.CanSeek ? streamReader.BaseStream.Length : null);

        /// <summary>
        /// Peeks the first non-empty trimmed line without consuming it, using <paramref name="scratch"/> to avoid string allocation
        /// when backed by a raw UTF-8 buffer. Leading whitespace-only lines are consumed.
        /// Returns <c>false</c> at end of stream.
        /// </summary>
        internal bool TryPeekNonEmptyTrimmedLine(Span<char> scratch, out ReadOnlySpan<char> line)
        {
            syncFromMemoryStream();

            if (rawBuffer != null)
            {
                while (true)
                {
                    if (peekedLine != null)
                    {
                        ReadOnlySpan<char> peekSpan = peekedLine.AsSpan().Trim();
                        if (!peekSpan.IsEmpty)
                        {
                            line = peekSpan;
                            return true;
                        }

                        peekedLine = null;
                    }

                    if (rawPos >= rawEnd)
                    {
                        line = default;
                        return false;
                    }

                    ReadOnlySpan<byte> remaining = rawBuffer.AsSpan(rawPos, rawEnd - rawPos);
                    int newlineIdx = remaining.IndexOfAny((byte)'\r', (byte)'\n');
                    ReadOnlySpan<byte> rawLine = newlineIdx >= 0 ? remaining[..newlineIdx] : remaining;
                    ReadOnlySpan<byte> trimmedBytes = trimAsciiWhitespace(rawLine);

                    if (trimmedBytes.IsEmpty)
                    {
                        int consumed = newlineIdx >= 0 ? newlineIdx + 1 : remaining.Length;
                        if (newlineIdx >= 0 && remaining[newlineIdx] == (byte)'\r' && consumed < remaining.Length && remaining[consumed] == (byte)'\n')
                            consumed++;

                        rawPos += consumed;
                        commitRawPosition();
                        continue;
                    }

                    // If trimming left non-ASCII whitespace or line exceeds scratch buffer, fall back to string PeekLine.
                    if (trimmedBytes.Length < scratch.Length && Ascii.ToUtf16(trimmedBytes, scratch, out int charsWritten) == OperationStatus.Done)
                    {
                        line = scratch[..charsWritten].Trim();
                        if (line.IsEmpty)
                        {
                            int consumed = newlineIdx >= 0 ? newlineIdx + 1 : remaining.Length;
                            if (newlineIdx >= 0 && remaining[newlineIdx] == (byte)'\r' && consumed < remaining.Length && remaining[consumed] == (byte)'\n')
                                consumed++;

                            rawPos += consumed;
                            commitRawPosition();
                            continue;
                        }

                        return true;
                    }

                    string? peeked = PeekLine();
                    if (peeked == null)
                    {
                        line = default;
                        return false;
                    }

                    ReadOnlySpan<char> trimmedChars = peeked.AsSpan().Trim();
                    if (!trimmedChars.IsEmpty)
                    {
                        line = trimmedChars;
                        return true;
                    }

                    ReadLine();
                }
            }

            string? fallbackLine = PeekLine();

            while (fallbackLine != null && fallbackLine.AsSpan().Trim().IsEmpty)
            {
                ReadLine();
                fallbackLine = PeekLine();
            }

            if (fallbackLine == null)
            {
                line = default;
                return false;
            }

            line = fallbackLine.AsSpan().Trim();
            return true;
        }

        private static ReadOnlySpan<byte> trimAsciiWhitespace(ReadOnlySpan<byte> span)
        {
            int start = 0;
            while (start < span.Length && isAsciiSpaceOrTab(span[start]))
                start++;

            int end = span.Length - 1;
            while (end >= start && isAsciiSpaceOrTab(span[end]))
                end--;

            return span.Slice(start, end - start + 1);
        }

        private static bool isAsciiSpaceOrTab(byte b) => b == (byte)' ' || b == (byte)'\t';

        /// <summary>
        /// Reads the next line from the stream without consuming it.
        /// Subsequent calls to <see cref="PeekLine"/> without a <see cref="ReadLine"/> will return the same string.
        /// </summary>
        public string? PeekLine()
        {
            syncFromMemoryStream();
            return peekedLine ??= readRawLineString();
        }

        /// <summary>
        /// Reads the next line from the stream and consumes it.
        /// If a line was peeked, that same line will then be consumed and returned.
        /// </summary>
        public string? ReadLine()
        {
            syncFromMemoryStream();
            string? line = peekedLine ?? readRawLineString();

            peekedLine = null;
            return line;
        }

        private string? readRawLineString()
        {
            syncFromMemoryStream();

            if (rawBuffer == null)
                return streamReader!.ReadLine();

            if (rawPos >= rawEnd)
                return null;

            ReadOnlySpan<byte> remaining = rawBuffer.AsSpan(rawPos, rawEnd - rawPos);
            int newlineIdx = remaining.IndexOfAny((byte)'\r', (byte)'\n');
            ReadOnlySpan<byte> lineBytes;

            if (newlineIdx >= 0)
            {
                byte nl = remaining[newlineIdx];
                lineBytes = remaining[..newlineIdx];
                rawPos += newlineIdx + 1;

                if (nl == (byte)'\r' && rawPos < rawEnd && rawBuffer[rawPos] == (byte)'\n')
                    rawPos++;
            }
            else
            {
                lineBytes = remaining;
                rawPos = rawEnd;
            }

            commitRawPosition();
            return lineBytes.IsEmpty ? string.Empty : Encoding.UTF8.GetString(lineBytes);
        }

        /// <summary>
        /// Reads the stream to its end and returns the text read.
        /// This includes any peeked but unconsumed lines.
        /// </summary>
        public string ReadToEnd()
        {
            syncFromMemoryStream();
            string remainingText;

            if (rawBuffer != null)
            {
                int remainingCount = rawEnd - rawPos;
                remainingText = remainingCount > 0 ? Encoding.UTF8.GetString(rawBuffer, rawPos, remainingCount) : string.Empty;
                rawPos = rawEnd;
                commitRawPosition();
            }
            else
            {
                remainingText = streamReader!.ReadToEnd();
            }

            if (peekedLine == null)
                return remainingText;

            string peeked = peekedLine;
            peekedLine = null;

            var builder = new StringBuilder(peeked.Length + remainingText.Length + 2);

            // this might not be completely correct due to varying platform line endings
            builder.AppendLine(peeked);
            builder.Append(remainingText);

            return builder.ToString();
        }

        public void Dispose()
        {
            if (rawMemoryStream != null && streamReader == null)
            {
                if (leaveOpen)
                {
                    if (rawInitialized && rawMemoryStream.CanSeek)
                        rawMemoryStream.Position = rawPos - rawBaseOffset;
                }
                else
                {
                    rawMemoryStream.Dispose();
                }

                return;
            }

            streamReader?.Dispose();
        }
    }
}
