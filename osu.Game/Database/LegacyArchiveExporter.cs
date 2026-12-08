// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Extensions;
using osu.Game.IO.Archives;
using osu.Game.Overlays.Notifications;
using Realms;
using Logger = osu.Framework.Logging.Logger;

namespace osu.Game.Database
{
    /// <summary>
    /// Handles the common scenario of exporting a model to a zip-based archive, usually with a custom file extension.
    /// </summary>
    public abstract class LegacyArchiveExporter<TModel> : LegacyExporter<TModel>
        where TModel : RealmObject, IHasNamedFiles, IHasGuidPrimaryKey
    {
        /// <summary>
        /// Extensions that are already compressed; re-compressing them with Deflate wastes CPU and memory with negligible size reduction.
        /// </summary>
        private static readonly HashSet<string> incompressible_extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mp3", ".ogg", ".opus", ".m4a", ".aac", ".flac",
            ".jpg", ".jpeg", ".png", ".webp", ".gif",
            ".mp4", ".mkv", ".webm", ".flv", ".avi", ".mov",
            ".zip", ".osz", ".osk", ".osr", ".olz", ".7z", ".rar",
        };

        /// <summary>
        /// Whether to always use Shift-JIS encoding for archive filenames (like osu!stable did).
        /// </summary>
        protected virtual bool UseFixedEncoding => true;

        protected LegacyArchiveExporter(Storage storage)
            : base(storage)
        {
        }

        private static CompressionLevel getCompressionLevel(string filename)
        {
            string ext = Path.GetExtension(filename);
            return !string.IsNullOrEmpty(ext) && incompressible_extensions.Contains(ext)
                ? CompressionLevel.NoCompression
                : CompressionLevel.Optimal;
        }

        public override void ExportToStream(TModel model, Stream outputStream, ProgressNotification? notification, CancellationToken cancellationToken = default)
        {
            Encoding entryEncoding = UseFixedEncoding ? ZipArchiveReader.DEFAULT_ENCODING.Default : Encoding.UTF8;
            byte[] copyBuffer = ArrayPool<byte>.Shared.Rent(81920);

            try
            {
                using (var archive = new ZipArchive(outputStream, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: entryEncoding))
                {
                    int i = 0;
                    int fileCount = model.Files is ICollection<INamedFileUsage> fileCollection
                        ? fileCollection.Count
                        : model.Files.Count();
                    bool anyFileMissing = false;
                    var filesWritten = new HashSet<string>(fileCount);

                    foreach (var file in model.Files)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        if (filesWritten.Contains(file.Filename))
                            throw new InvalidOperationException($"Error when exporting {model.GetDisplayString()}: Multiple files specify filename of {file.Filename}");

                        using (var stream = GetFileContents(model, file))
                        {
                            if (stream == null)
                            {
                                Logger.Log($"File {file.Filename} is missing in local storage and will not be included in the export", LoggingTarget.Database);
                                anyFileMissing = true;
                                continue;
                            }

                            var entry = archive.CreateEntry(file.Filename, getCompressionLevel(file.Filename));

                            using (var entryStream = entry.Open())
                            {
                                if (stream is MemoryStream ms && ms.TryGetBuffer(out ArraySegment<byte> segment))
                                {
                                    int pos = (int)ms.Position;
                                    int len = (int)(ms.Length - pos);
                                    if (len > 0)
                                        entryStream.Write(segment.AsSpan(pos, len));
                                }
                                else
                                {
                                    int read;
                                    while ((read = stream.Read(copyBuffer, 0, copyBuffer.Length)) > 0)
                                        entryStream.Write(copyBuffer, 0, read);
                                }
                            }

                            filesWritten.Add(file.Filename);
                        }

                        i++;

                        if (notification != null)
                            notification.Progress = (float)i / fileCount;
                    }

                    if (anyFileMissing)
                    {
                        Logger.Log("Some files are missing in local storage and will not be included in the export", LoggingTarget.Database, LogLevel.Error);
                    }
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(copyBuffer);
            }
        }

        protected virtual Stream? GetFileContents(TModel model, INamedFileUsage file) => UserFileStorage.GetStream(file.File.GetStoragePath());
    }
}
