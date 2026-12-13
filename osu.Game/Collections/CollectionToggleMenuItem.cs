// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Threading.Tasks;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Graphics.UserInterface;

namespace osu.Game.Collections
{
    public class CollectionToggleMenuItem : ToggleMenuItem
    {
        public CollectionToggleMenuItem(Live<BeatmapCollection> collection, IBeatmapInfo beatmap)
            : this(collection, collection.PerformRead(c => c.Name), collection.PerformRead(c => c.BeatmapMD5Hashes.Contains(beatmap.MD5Hash)), beatmap)
        {
        }

        public CollectionToggleMenuItem(BeatmapCollection detachedCollection, RealmAccess realm, IBeatmapInfo beatmap)
            : this(detachedCollection.ToLive(realm), detachedCollection.Name, detachedCollection.BeatmapMD5Hashes.Contains(beatmap.MD5Hash), beatmap)
        {
        }

        private CollectionToggleMenuItem(Live<BeatmapCollection> collection, string name, bool isInCollection, IBeatmapInfo beatmap)
            : base(name, MenuItemType.Standard, state => Task.Run(() =>
            {
                collection.PerformWrite(c =>
                {
                    if (state)
                        c.BeatmapMD5Hashes.Add(beatmap.MD5Hash);
                    else
                        c.BeatmapMD5Hashes.Remove(beatmap.MD5Hash);
                });
            }))
        {
            State.Value = isInCollection;
        }
    }
}
