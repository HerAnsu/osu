// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Overlays.Dialog;

namespace osu.Game.Screens.Edit
{
    public partial class DeleteSampleDialog : DeletionDialog
    {
        public DeleteSampleDialog(string sampleFilename, Action deleteAction)
        {
            BodyText = sampleFilename;
            DangerousAction = deleteAction;
        }
    }
}
