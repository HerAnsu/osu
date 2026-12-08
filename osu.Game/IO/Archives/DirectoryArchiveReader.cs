// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;

namespace osu.Game.IO.Archives
{
    /// <summary>
    /// Reads an archive directly from a directory on disk.
    /// </summary>
    public class DirectoryArchiveReader : ArchiveReader
    {
        private readonly string path;
        private string[]? cachedFilenames;

        public DirectoryArchiveReader(string path)
            : base(Path.GetFileName(path))
        {
            // re-get full path to standardise with Directory.GetFiles return values below.
            this.path = Path.GetFullPath(path);
        }

        public override Stream GetStream(string name) => File.OpenRead(GetFullPath(name));

        public string GetFullPath(string filename) => Path.Combine(path, filename);

        public override void Dispose()
        {
        }

        public override IEnumerable<string> Filenames => cachedFilenames ??= computeFilenames();

        private string[] computeFilenames()
        {
            string[] files = Directory.GetFiles(path, "*", SearchOption.AllDirectories);

            for (int i = 0; i < files.Length; i++)
            {
                string file = files[i];

                if (file.StartsWith(path, StringComparison.Ordinal))
                    files[i] = file.AsSpan(path.Length).Trim(Path.DirectorySeparatorChar).ToString();
                else
                    files[i] = file.Replace(path, string.Empty).Trim(Path.DirectorySeparatorChar);
            }

            return files;
        }
    }
}
