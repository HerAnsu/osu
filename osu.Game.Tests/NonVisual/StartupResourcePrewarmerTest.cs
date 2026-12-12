// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Game.Graphics;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class StartupResourcePrewarmerTest
    {
        [Test]
        public async Task TestPrewarmsSamplesAndHandlesNullFonts()
        {
            var recordingStore = new RecordingSampleStore();

            await StartupResourcePrewarmer.PrewarmAsync(recordingStore, null, CancellationToken.None).ConfigureAwait(false);

            Assert.That(recordingStore.RequestedSamples, Does.Contain(@"UI/dialog-ok-hover"));
            Assert.That(recordingStore.RequestedSamples, Does.Contain(@"UI/dialog-cancel-select"));
            Assert.That(recordingStore.RequestedSamples, Does.Contain(@"UI/notification-default"));
        }

        [Test]
        public async Task TestHandlesCancellationCleanly()
        {
            using var cts = new CancellationTokenSource();
            await cts.CancelAsync().ConfigureAwait(false);

            await StartupResourcePrewarmer.PrewarmAsync(new RecordingSampleStore(), null, cts.Token).ConfigureAwait(false);
        }

        private sealed class RecordingSampleStore : ISampleStore
        {
            public readonly ConcurrentBag<string> RequestedSamples = new ConcurrentBag<string>();

            public int PlaybackConcurrency { get; set; }

            public BindableNumber<double> Volume { get; } = new BindableDouble(1);
            public BindableNumber<double> Balance { get; } = new BindableDouble();
            public BindableNumber<double> Frequency { get; } = new BindableDouble(1);
            public BindableNumber<double> Tempo { get; } = new BindableDouble(1);
            public IBindable<bool> IsPaused { get; } = new BindableBool();

            public IBindable<double> AggregateVolume => Volume;
            public IBindable<double> AggregateBalance => Balance;
            public IBindable<double> AggregateFrequency => Frequency;
            public IBindable<double> AggregateTempo => Tempo;

            public void BindAdjustments(IAggregateAudioAdjustment component)
            {
            }

            public void UnbindAdjustments(IAggregateAudioAdjustment component)
            {
            }

            public void AddAdjustment(AdjustableProperty type, IBindable<double> adjustBindable)
            {
            }

            public void RemoveAdjustment(AdjustableProperty type, IBindable<double> adjustBindable)
            {
            }

            public void RemoveAllAdjustments(AdjustableProperty type)
            {
            }

            public void AddExtension(string extension)
            {
            }

            public void Invalidate(string name)
            {
            }

            public Sample Get(string name)
            {
                RequestedSamples.Add(name);
                return null;
            }

            public Task<Sample> GetAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult(Get(name));

            public Stream GetStream(string name) => null;

            public IEnumerable<string> GetAvailableResources() => [];

            public void Dispose()
            {
            }
        }
    }
}
