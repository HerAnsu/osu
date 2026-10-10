// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators
{
    public class RelevantObjectsGeneratorCollection : List<RelevantObjectsGenerator>
    {
        public RelevantObjectsGeneratorCollection()
        {
        }

        public RelevantObjectsGeneratorCollection(IEnumerable<RelevantObjectsGenerator> collection)
            : base(collection)
        {
        }

        public List<RelevantObjectsGenerator> GetActiveGeneratorsList()
        {
            var active = new List<RelevantObjectsGenerator>(Count);
            for (int i = 0; i < Count; i++)
            {
                var gen = this[i];
                if (gen.Settings.IsActive.Value)
                    active.Add(gen);
            }
            return active;
        }

        public IEnumerable<RelevantObjectsGenerator> GetActiveGenerators() => GetActiveGeneratorsList();
    }
}
