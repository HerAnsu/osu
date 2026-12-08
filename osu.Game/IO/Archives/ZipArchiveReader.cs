// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Microsoft.Toolkit.HighPerformance;
using osu.Framework.Extensions;
using osu.Framework.IO.Stores;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;
using SixLabors.ImageSharp.Memory;
using SharpCompressZipArchive = SharpCompress.Archives.Zip.ZipArchive;
using SystemZipArchive = System.IO.Compression.ZipArchive;
using SystemZipArchiveEntry = System.IO.Compression.ZipArchiveEntry;

namespace osu.Game.IO.Archives
{
    public sealed class ZipArchiveReader : ArchiveReader
    {
        /// <summary>
        /// Archives created by osu!stable still write out as Shift-JIS.
        /// We want to force this fallback rather than leave it up to the library/system.
        /// In the future we may want to change exports to set the zip UTF-8 flag and use that instead.
        /// </summary>
        public static readonly ArchiveEncoding DEFAULT_ENCODING;

        private static readonly Encoding shift_jis_encoding;

        private readonly Stream archiveStream;
        private readonly long archiveStreamStartPosition;

        private SystemZipArchive nativeArchive;
        private Dictionary<string, SystemZipArchiveEntry> nativeEntryLookup;
        private HashSet<string> nativeDuplicateKeys;

        private IWritableArchive fallbackArchive;
        private Dictionary<string, IArchiveEntry> fallbackEntryLookup;
        private HashSet<string> fallbackDuplicateKeys;

        private string[] cachedFilenames;

        /// <summary>
        /// Specifies the maximum permitted size of files (in bytes) in the archive.
        /// If a ZIP archive specifies a file entry which exceeds this size,
        /// attempting to access this file via <see cref="GetStream"/> will fail with <see cref="InsufficientMemoryException"/>.
        /// </summary>
        public long MaximumEntrySize { get; set; } = 200 * 1024 * 1024; // bytes

        static ZipArchiveReader()
        {
            // Required to support rare code pages.
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            shift_jis_encoding = Encoding.GetEncoding(932);

            DEFAULT_ENCODING = new ArchiveEncoding
            {
                Default = shift_jis_encoding,
                Password = shift_jis_encoding,
            };
        }

        public ZipArchiveReader(Stream archiveStream, string name = null)
            : base(name)
        {
            this.archiveStream = archiveStream;
            archiveStreamStartPosition = archiveStream.CanSeek ? archiveStream.Position : 0;

            if (archiveStream.CanSeek)
            {
                try
                {
                    nativeArchive = new SystemZipArchive(archiveStream, ZipArchiveMode.Read, leaveOpen: true, entryNameEncoding: shift_jis_encoding);
                    return;
                }
                catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
                {
                    archiveStream.Position = archiveStreamStartPosition;
                }
            }

            fallbackArchive = SharpCompressZipArchive.OpenArchive(archiveStream, new ReaderOptions
            {
                ArchiveEncoding = DEFAULT_ENCODING
            });
        }

        private void switchToFallback()
        {
            nativeArchive?.Dispose();
            nativeArchive = null;
            nativeEntryLookup = null;
            nativeDuplicateKeys = null;
            cachedFilenames = null;

            archiveStream.Position = archiveStreamStartPosition;
            fallbackArchive = SharpCompressZipArchive.OpenArchive(archiveStream, new ReaderOptions
            {
                ArchiveEncoding = DEFAULT_ENCODING
            });
        }

        private static bool isDirectoryEntry(SystemZipArchiveEntry entry)
        {
            if (entry.Length != 0)
                return false;

            string fullName = entry.FullName;
            if (fullName.Length == 0)
                return true;

            char last = fullName[^1];
            return last == '/' || last == '\\' || (entry.ExternalAttributes & 0x10) != 0;
        }

        private void ensureNativeEntryLookup()
        {
            if (nativeEntryLookup != null)
                return;

            var entries = nativeArchive.Entries;
            nativeEntryLookup = new Dictionary<string, SystemZipArchiveEntry>(entries.Count);

            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                string key = e.FullName;
                if (key == null)
                    continue;

                if (!nativeEntryLookup.TryAdd(key, e))
                {
                    nativeDuplicateKeys ??= new HashSet<string>();
                    nativeDuplicateKeys.Add(key);
                }
            }
        }

        private void ensureFallbackEntryLookup()
        {
            if (fallbackEntryLookup != null)
                return;

            var entries = fallbackArchive.Entries;
            fallbackEntryLookup = entries is ICollection<IArchiveEntry> col
                ? new Dictionary<string, IArchiveEntry>(col.Count)
                : new Dictionary<string, IArchiveEntry>();

            foreach (var e in entries)
            {
                string key = e.Key;
                if (key == null)
                    continue;

                if (!fallbackEntryLookup.TryAdd(key, e))
                {
                    fallbackDuplicateKeys ??= new HashSet<string>();
                    fallbackDuplicateKeys.Add(key);
                }
            }
        }

        public override Stream GetStream(string name)
        {
            if (name == null)
                return null;

            if (nativeArchive != null)
            {
                ensureNativeEntryLookup();

                if (nativeDuplicateKeys != null && nativeDuplicateKeys.Contains(name))
                    throw new InvalidOperationException("Sequence contains more than one matching element");

                if (!nativeEntryLookup.TryGetValue(name, out SystemZipArchiveEntry nativeEntry))
                    return null;

                if (nativeEntry.Length > MaximumEntrySize)
                    throw new InsufficientMemoryException($@"Size of file ""{name}"" exceeds allowable limit of {MaximumEntrySize} bytes");

                try
                {
                    using (Stream s = nativeEntry.Open())
                    {
                        if (nativeEntry.Length > 0)
                        {
                            var owner = MemoryAllocator.Default.Allocate<byte>((int)nativeEntry.Length);
                            try
                            {
                                s.ReadExactly(owner.Memory.Span);
                                return new MemoryOwnerMemoryStream(owner);
                            }
                            catch
                            {
                                owner.Dispose();
                                throw;
                            }
                        }

                        return new MemoryStream(s.ReadAllRemainingBytesToArray());
                    }
                }
                catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
                {
                    // Fall back to SharpCompress for legacy compression methods (e.g. Deflate64, LZMA) or quirky headers.
                    switchToFallback();
                }
            }

            return getStreamFromFallback(name);
        }

        private Stream getStreamFromFallback(string name)
        {
            ensureFallbackEntryLookup();

            if (fallbackDuplicateKeys != null && fallbackDuplicateKeys.Contains(name))
                throw new InvalidOperationException("Sequence contains more than one matching element");

            if (!fallbackEntryLookup.TryGetValue(name, out IArchiveEntry entry))
                return null;

            using (Stream s = entry.OpenEntryStream())
            {
                if (entry.Size > MaximumEntrySize)
                    throw new InsufficientMemoryException($@"Size of file ""{name}"" exceeds allowable limit of {MaximumEntrySize} bytes");

                if (entry.Size > 0)
                {
                    var owner = MemoryAllocator.Default.Allocate<byte>((int)entry.Size);
                    try
                    {
                        s.ReadExactly(owner.Memory.Span);
                        return new MemoryOwnerMemoryStream(owner);
                    }
                    catch
                    {
                        owner.Dispose();
                        throw;
                    }
                }

                // due to a sharpcompress bug (https://github.com/adamhathcock/sharpcompress/issues/88),
                // in rare instances the `ZipArchiveEntry` will not contain a correct `Size` but instead report 0.
                // this would lead to the block above reading nothing, and the game basically seeing an archive full of empty files.
                // since the bug is years old now, and this is a rather rare situation anyways (reported once in years),
                // work around this locally by falling back to reading as many bytes as possible and using a standard non-pooled memory stream.
                return new MemoryStream(s.ReadAllRemainingBytesToArray());
            }
        }

        public override void Dispose()
        {
            nativeArchive?.Dispose();
            fallbackArchive?.Dispose();
            archiveStream.Dispose();
        }

        public override IEnumerable<string> Filenames => cachedFilenames ??= computeFilenames();

        private string[] computeFilenames()
        {
            if (nativeArchive != null)
            {
                var entries = nativeArchive.Entries;
                var list = new List<string>(entries.Count);

                for (int i = 0; i < entries.Count; i++)
                {
                    var e = entries[i];
                    if (!isDirectoryEntry(e))
                        list.Add(e.FullName);
                }

                return list.ExcludeSystemFileNames().ToArray();
            }

            return fallbackArchive.Entries.Where(e => !e.IsDirectory).Select(e => e.Key).ExcludeSystemFileNames().ToArray();
        }

        private sealed class MemoryOwnerMemoryStream : Stream, IHasMemoryBuffer
        {
            private readonly IMemoryOwner<byte> owner;
            private readonly Stream stream;

            public ReadOnlyMemory<byte> Buffer => owner.Memory;

            public MemoryOwnerMemoryStream(IMemoryOwner<byte> owner)
            {
                this.owner = owner;

                stream = owner.Memory.AsStream();
            }

            protected override void Dispose(bool disposing)
            {
                owner?.Dispose();
                base.Dispose(disposing);
            }

            public override void Flush() => stream.Flush();

            public override int Read(byte[] buffer, int offset, int count) => stream.Read(buffer, offset, count);

            public override int Read(Span<byte> buffer) => stream.Read(buffer);

            public override void CopyTo(Stream destination, int bufferSize)
            {
                int pos = (int)stream.Position;
                var remaining = owner.Memory.Span[pos..];

                if (!remaining.IsEmpty)
                {
                    destination.Write(remaining);
                    stream.Position = owner.Memory.Length;
                }
            }

            public override long Seek(long offset, SeekOrigin origin) => stream.Seek(offset, origin);

            public override void SetLength(long value) => stream.SetLength(value);

            public override void Write(byte[] buffer, int offset, int count) => stream.Write(buffer, offset, count);

            public override bool CanRead => stream.CanRead;

            public override bool CanSeek => stream.CanSeek;

            public override bool CanWrite => stream.CanWrite;

            public override long Length => stream.Length;

            public override long Position
            {
                get => stream.Position;
                set => stream.Position = value;
            }
        }
    }
}
