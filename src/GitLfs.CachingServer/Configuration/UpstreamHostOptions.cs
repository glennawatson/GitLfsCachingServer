// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace GitLfs.CachingServer.Configuration;

/// <summary>A Git host the caching server forwards requests to.</summary>
[DebuggerDisplay("{Url}")]
public sealed class UpstreamHostOptions
{
    /// <summary>Gets or sets the base address of the host, for example <c>https://github.com/</c>.</summary>
    public Uri? Url { get; set; }
}
