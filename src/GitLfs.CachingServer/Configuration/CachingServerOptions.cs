// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace GitLfs.CachingServer.Configuration;

/// <summary>Settings for the caching server, read from the <c>CachingServer</c> configuration section.</summary>
[DebuggerDisplay("{CacheDirectory} {Hosts.Count} hosts")]
public sealed class CachingServerOptions
{
    /// <summary>The configuration section that holds these settings.</summary>
    internal const string SectionName = "CachingServer";

    /// <summary>The default limit for proxied request bodies: 4 GiB.</summary>
    private const long DefaultMaxProxyRequestBodySize = 4_294_967_296;

    /// <summary>Gets or sets the folder that holds cached objects. A relative path is relative to the content root.</summary>
    public string CacheDirectory { get; set; } = "cache";

    /// <summary>Gets or sets the address clients use to reach this server, when it differs from the address of the request.</summary>
    public Uri? PublicUrl { get; set; }

    /// <summary>Gets or sets the longest time a transfer the server hands out stays valid.</summary>
    public TimeSpan TransferLifetime { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Gets the Git hosts the server forwards to, keyed by the name used as the first segment of the URL.</summary>
    public Dictionary<string, UpstreamHostOptions> Hosts { get; } = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Gets or sets the largest request body, in bytes, passed through to an upstream host, such as a Git push.</summary>
    public long MaxProxyRequestBodySize { get; set; } = DefaultMaxProxyRequestBodySize;
}
