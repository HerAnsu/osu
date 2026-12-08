// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;

namespace osu.Game.IO
{
    /// <summary>
    /// Implemented by stream wrappers backed by a contiguous in-memory buffer,
    /// allowing callers (such as hashing and disk writes) to operate directly on the buffer without intermediate copies.
    /// </summary>
    internal interface IHasMemoryBuffer
    {
        ReadOnlyMemory<byte> Buffer { get; }
    }
}
