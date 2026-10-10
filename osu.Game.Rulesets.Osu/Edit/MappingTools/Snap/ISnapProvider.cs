// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Bindables;
using osu.Game.Rulesets.Edit;
using osuTK;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Snap
{
    /// <summary>
    /// Common contract for spatial snap providers across mapping tools in the osu! editor.
    /// Interoperates directly with osu!'s editor snapping pipeline.
    /// </summary>
    public interface ISnapProvider
    {
        /// <summary>
        /// Whether snapping is currently active for this provider.
        /// </summary>
        BindableBool SnappingEnabled { get; }

        /// <summary>
        /// The search radius distance for snapping in gamefield coordinates.
        /// </summary>
        BindableDouble SnapDistance { get; }

        /// <summary>
        /// Attempts to snap the given gamefield coordinate to the nearest available anchor or geometric feature.
        /// </summary>
        /// <param name="gamefieldCoord">The raw coordinate in gamefield coordinates (512x384).</param>
        /// <param name="snappedCoord">The resolved snap position if successful, otherwise the input coordinate.</param>
        /// <returns>True if a valid snap target was within range, false otherwise.</returns>
        bool TrySnap(Vector2 gamefieldCoord, out Vector2 snappedCoord);

        /// <summary>
        /// Attempts to snap a screen-space position, returning an osu! <see cref="SnapResult"/> if successful.
        /// </summary>
        /// <param name="screenSpacePosition">Position in screen space coordinates.</param>
        /// <param name="fallbackTime">Optional fallback time for hit object placement or querying.</param>
        /// <returns>The resulting snap, or null if no snap occurred.</returns>
        SnapResult? TrySnap(Vector2 screenSpacePosition, double? fallbackTime = null) => null;
    }
}
