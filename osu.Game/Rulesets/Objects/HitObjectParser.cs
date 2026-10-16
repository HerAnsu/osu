// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;

namespace osu.Game.Rulesets.Objects
{
    public abstract class HitObjectParser
    {
        public abstract HitObject? Parse(string text);

        public virtual HitObject? Parse(ReadOnlySpan<char> text) => Parse(text.ToString());
    }
}
