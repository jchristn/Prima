namespace Prima.Publisher.Channels
{
    using System;
    using System.Collections.Generic;
    using Prima.Publisher.Manifest;

    /// <summary>
    /// A distribution-channel driver. Each driver holds the testable packaging logic for one channel:
    /// given a <see cref="PublisherContext"/> and its <see cref="ChannelConfig"/>, it produces a
    /// <see cref="ChannelPlan"/> of files to write and commands to run. The driver never executes
    /// anything itself; the orchestrator runs the plan (or prints it under <c>--dry-run</c>).
    /// </summary>
    public interface IChannelDriver
    {
        /// <summary>The channel name this driver handles (matches the manifest key).</summary>
        string Name { get; }

        /// <summary>
        /// The operating system this channel's packaging and signing must run on. The orchestrator uses
        /// this to fail fast with a clear message when a channel is invoked on the wrong OS.
        /// </summary>
        TargetOs RequiredOs { get; }

        /// <summary>
        /// Whether the orchestrator must produce self-contained, single-file publishes (and archives)
        /// of the channel's artifact before planning. True for every channel that packages a native
        /// binary; false only for NuGet, which packs a framework-dependent .NET tool instead.
        /// </summary>
        bool NeedsSelfContainedPublish { get; }

        /// <summary>
        /// Plans the channel's work: rendered recipe files plus packaging/signing/publish commands.
        /// </summary>
        /// <param name="context">The publisher context.</param>
        /// <param name="config">The channel configuration from the manifest.</param>
        /// <returns>The channel plan.</returns>
        ChannelPlan Plan(PublisherContext context, ChannelConfig config);
    }
}
