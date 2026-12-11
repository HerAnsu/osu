// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using osu.Game.IO;
using osu.Game.Rulesets;

namespace osu.Game.Beatmaps.Formats
{
    public abstract class Decoder<TOutput> : Decoder
        where TOutput : new()
    {
        public TOutput Decode(LineBufferedReader primaryStream)
        {
            var output = CreateTemplateObject();
            ParseStreamInto(primaryStream, true, output);
            return output;
        }

        /// <summary>
        /// Create a decoded output, parsing the provided file streams into it.
        /// </summary>
        public TOutput Decode(LineBufferedReader primaryStream, params LineBufferedReader[] otherStreams)
        {
            var output = CreateTemplateObject();
            ParseStreamInto(primaryStream, true, output);

            if (otherStreams != null && otherStreams.Length > 0)
            {
                for (int i = 0; i < otherStreams.Length; i++)
                    ParseStreamInto(otherStreams[i], false, output);
            }

            return output;
        }

        /// <summary>
        /// Parse the provided file stream into the provided target.
        /// </summary>
        public void DecodeInto(LineBufferedReader stream, TOutput target)
            => ParseStreamInto(stream, true, target);

        internal void DecodeInto(ReadOnlySpan<byte> utf8Bytes, TOutput target)
        {
            if (!LineBufferedReader.TryStripUtf8OrRejectNonUtf8Bom(utf8Bytes, out ReadOnlySpan<byte> body))
            {
                using var memoryStream = new MemoryStream(utf8Bytes.ToArray(), writable: false);
                using var reader = new LineBufferedReader(memoryStream);
                ParseStreamInto(reader, true, target);
                return;
            }

            ParseBytesInto(body, true, target);
        }

        internal TOutput DecodeBytes(ReadOnlySpan<byte> utf8Bytes, LineBufferedReader? secondaryStream = null)
        {
            var output = CreateTemplateObject();
            ParseBytesInto(utf8Bytes, true, output);

            if (secondaryStream != null)
                ParseStreamInto(secondaryStream, false, output);

            return output;
        }

        /// <summary>
        /// Create an unpopulated template target ready to accept decoded output.
        /// </summary>
        public virtual TOutput CreateTemplateObject() => new TOutput();

        protected abstract void ParseStreamInto(LineBufferedReader stream, bool isPrimaryStream, TOutput output);

        protected virtual void ParseBytesInto(ReadOnlySpan<byte> utf8Bytes, bool isPrimaryStream, TOutput output)
        {
            using var memoryStream = new MemoryStream(utf8Bytes.ToArray(), writable: false);
            using var reader = new LineBufferedReader(memoryStream);
            ParseStreamInto(reader, isPrimaryStream, output);
        }
    }

    public abstract class Decoder
    {
        internal delegate Decoder SpanDecoderFactory(ReadOnlySpan<char> magicLine);

        private readonly record struct DecoderRegistration(Func<string, Decoder> StringFactory, SpanDecoderFactory? SpanFactory);

        private static readonly Dictionary<Type, Dictionary<string, DecoderRegistration>> decoders = new Dictionary<Type, Dictionary<string, DecoderRegistration>>();
        private static readonly Dictionary<Type, Func<Decoder>> fallback_decoders = new Dictionary<Type, Func<Decoder>>();

        static Decoder()
        {
            LegacyBeatmapDecoder.Register();
            JsonBeatmapDecoder.Register();
            LegacyStoryboardDecoder.Register();
        }

        /// <summary>
        /// Register dependencies for use with static decoder classes.
        /// </summary>
        /// <param name="rulesets">A store containing all available rulesets (used by <see cref="LegacyBeatmapDecoder"/>).</param>
        public static void RegisterDependencies(RulesetStore rulesets)
        {
            LegacyBeatmapDecoder.RulesetStore = rulesets ?? throw new ArgumentNullException(nameof(rulesets));
        }

        /// <summary>
        /// Decodes a <typeparamref name="T"/> directly from raw UTF-8 bytes without allocating intermediate stream wrappers.
        /// </summary>
        public static T Decode<T>(ReadOnlySpan<byte> utf8Bytes)
            where T : new()
            => Decode<T>(utf8Bytes, null);

        internal static T Decode<T>(ReadOnlySpan<byte> utf8Bytes, LineBufferedReader? secondaryStream)
            where T : new()
        {
            if (!LineBufferedReader.TryStripUtf8OrRejectNonUtf8Bom(utf8Bytes, out ReadOnlySpan<byte> body))
            {
                using var memoryStream = new MemoryStream(utf8Bytes.ToArray(), writable: false);
                using var reader = new LineBufferedReader(memoryStream);
                var fallbackDecoder = GetDecoder<T>(reader);
                return secondaryStream != null ? fallbackDecoder.Decode(reader, secondaryStream) : fallbackDecoder.Decode(reader);
            }

            if (!decoders.TryGetValue(typeof(T), out var typedDecoders))
                throw new IOException(@"Unknown decoder type");

            Span<char> scratch = stackalloc char[256];

            if (!tryPeekFirstNonEmptyTrimmedLine(body, scratch, out ReadOnlySpan<byte> remaining, out ReadOnlySpan<char> headerLine))
                throw new IOException("Unknown file format (no content)");

            var decoder = resolveDecoder<T>(typedDecoders, headerLine);
            return decoder.DecodeBytes(remaining, secondaryStream);
        }

        /// <summary>
        /// Retrieves a <see cref="Decoder"/> to parse a <see cref="Beatmap"/>.
        /// </summary>
        /// <param name="stream">A stream pointing to the <see cref="Beatmap"/>.</param>
        public static Decoder<T> GetDecoder<T>(LineBufferedReader stream)
            where T : new()
        {
            ArgumentNullException.ThrowIfNull(stream);

            if (!decoders.TryGetValue(typeof(T), out var typedDecoders))
                throw new IOException(@"Unknown decoder type");

            Span<char> scratch = stackalloc char[256];

            if (!stream.TryPeekNonEmptyTrimmedLine(scratch, out ReadOnlySpan<char> trimmedHeader))
                throw new IOException("Unknown file format (no content)");

            // it's important the magic does NOT get consumed here, since sometimes it's part of the structure
            // (see JsonBeatmapDecoder - the magic string is the opening brace)
            // decoder implementations should therefore not die on receiving their own magic
            return resolveDecoder<T>(typedDecoders, trimmedHeader);
        }

        private static Decoder<T> resolveDecoder<T>(Dictionary<string, DecoderRegistration> typedDecoders, ReadOnlySpan<char> trimmedHeader)
            where T : new()
        {
            foreach (var (key, registration) in typedDecoders)
            {
                if (trimmedHeader.StartsWith(key, StringComparison.Ordinal))
                {
                    if (registration.SpanFactory != null)
                        return (Decoder<T>)registration.SpanFactory(trimmedHeader);

                    return (Decoder<T>)registration.StringFactory(trimmedHeader.ToString());
                }
            }

            if (!fallback_decoders.TryGetValue(typeof(T), out var fallbackDecoder))
                throw new IOException($"Unknown file format ({trimmedHeader.ToString()})");

            return (Decoder<T>)fallbackDecoder.Invoke();
        }

        private static bool tryPeekFirstNonEmptyTrimmedLine(ReadOnlySpan<byte> data, Span<char> scratch, out ReadOnlySpan<byte> remaining, out ReadOnlySpan<char> headerLine)
        {
            remaining = data;

            while (!remaining.IsEmpty)
            {
                int newlineIdx = remaining.IndexOfAny((byte)'\r', (byte)'\n');
                ReadOnlySpan<byte> rawLine = newlineIdx >= 0 ? remaining[..newlineIdx] : remaining;
                ReadOnlySpan<byte> trimmedBytes = trimAsciiSpaceAndTab(rawLine);

                if (trimmedBytes.IsEmpty)
                {
                    int consumed = newlineIdx >= 0 ? newlineIdx + 1 : remaining.Length;
                    if (newlineIdx >= 0 && remaining[newlineIdx] == (byte)'\r' && consumed < remaining.Length && remaining[consumed] == (byte)'\n')
                        consumed++;

                    remaining = remaining[consumed..];
                    continue;
                }

                if (trimmedBytes.Length < scratch.Length && System.Text.Ascii.ToUtf16(trimmedBytes, scratch, out int charsWritten) == System.Buffers.OperationStatus.Done)
                {
                    headerLine = scratch[..charsWritten].Trim();
                }
                else
                {
                    headerLine = System.Text.Encoding.UTF8.GetString(trimmedBytes).AsSpan().Trim();
                }

                if (headerLine.IsEmpty)
                {
                    int consumed = newlineIdx >= 0 ? newlineIdx + 1 : remaining.Length;
                    if (newlineIdx >= 0 && remaining[newlineIdx] == (byte)'\r' && consumed < remaining.Length && remaining[consumed] == (byte)'\n')
                        consumed++;

                    remaining = remaining[consumed..];
                    continue;
                }

                return true;
            }

            headerLine = default;
            return false;
        }

        private static ReadOnlySpan<byte> trimAsciiSpaceAndTab(ReadOnlySpan<byte> span)
        {
            int start = 0;
            while (start < span.Length && (span[start] == (byte)' ' || span[start] == (byte)'\t'))
                start++;

            int end = span.Length - 1;
            while (end >= start && (span[end] == (byte)' ' || span[end] == (byte)'\t'))
                end--;

            return span.Slice(start, end - start + 1);
        }

        /// <summary>
        /// Registers an instantiation function for a <see cref="Decoder"/>.
        /// </summary>
        /// <param name="magic">A string in the file which triggers this decoder to be used.</param>
        /// <param name="constructor">A function which constructs the <see cref="Decoder"/> given <paramref name="magic"/>.</param>
        protected static void AddDecoder<T>(string magic, Func<string, Decoder> constructor)
            => AddDecoder<T>(magic, constructor, null);

        internal static void AddDecoder<T>(string magic, Func<string, Decoder> constructor, SpanDecoderFactory? spanConstructor)
        {
            if (!decoders.TryGetValue(typeof(T), out var typedDecoders))
                decoders.Add(typeof(T), typedDecoders = new Dictionary<string, DecoderRegistration>());

            typedDecoders[magic] = new DecoderRegistration(constructor, spanConstructor);
        }

        /// <summary>
        /// Registers a fallback decoder instantiation function.
        /// The fallback will be returned if the first non-empty line of the decoded stream does not match any known magic.
        /// Calling this method will overwrite any existing global fallback registration for type <typeparamref name="T"/> - use with caution.
        /// </summary>
        /// <typeparam name="T">Type of object being decoded.</typeparam>
        /// <param name="constructor">A function that constructs the fallback<see cref="Decoder"/>.</param>
        protected static void SetFallbackDecoder<T>(Func<Decoder> constructor)
        {
            fallback_decoders[typeof(T)] = constructor;
        }
    }
}
