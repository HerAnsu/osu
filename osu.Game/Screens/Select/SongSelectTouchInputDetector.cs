// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Game.Configuration;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Utils;

namespace osu.Game.Screens.Select
{
    public partial class SongSelectTouchInputDetector : Component
    {
        [Resolved]
        private Bindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private Bindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        private IBindable<bool> touchActive = null!;

        [BackgroundDependencyLoader]
        private void load(SessionStatics statics)
        {
            touchActive = statics.GetBindable<bool>(Static.TouchInputActive);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            ruleset.BindValueChanged(_ => Scheduler.AddOnce(updateState));
            mods.BindValueChanged(_ => Scheduler.AddOnce(updateState));
            mods.BindDisabledChanged(_ => Scheduler.AddOnce(updateState));
            touchActive.BindValueChanged(_ => Scheduler.AddOnce(updateState));
            updateState();
        }

        private void updateState()
        {
            if (mods.Disabled)
                return;

            var touchDeviceMod = (ruleset.Value.GetCachedInstance() ?? ruleset.Value.CreateInstance()).GetTouchDeviceMod();

            if (touchDeviceMod == null)
                return;

            var currentMods = mods.Value;
            bool touchDeviceModEnabled = false;

            for (int i = 0; i < currentMods.Count; i++)
            {
                if (currentMods[i] is ModTouchDevice)
                {
                    touchDeviceModEnabled = true;
                    break;
                }
            }

            if (touchActive.Value && !touchDeviceModEnabled)
            {
                var candidateMods = new Mod[currentMods.Count + 1];
                for (int i = 0; i < currentMods.Count; i++)
                    candidateMods[i] = currentMods[i];
                candidateMods[currentMods.Count] = touchDeviceMod;

                if (!ModUtils.CheckCompatibleSet(candidateMods, out _))
                    return;

                mods.Value = candidateMods;
            }

            if (!touchActive.Value && touchDeviceModEnabled)
            {
                var nonTouchMods = new List<Mod>(currentMods.Count);
                for (int i = 0; i < currentMods.Count; i++)
                {
                    if (currentMods[i] is not ModTouchDevice)
                        nonTouchMods.Add(currentMods[i]);
                }

                mods.Value = nonTouchMods;
            }
        }
    }
}
