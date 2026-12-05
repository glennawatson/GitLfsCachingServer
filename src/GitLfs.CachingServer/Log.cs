// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace GitLfs.CachingServer;

/// <summary>Source-generated log messages for the caching server.</summary>
internal static partial class Log
{
    /// <summary>Logs an object served from the cache.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="oid">The object ID.</param>
    [LoggerMessage(1, LogLevel.Information, "Serving {Oid} from the cache")]
    internal static partial void CacheHit(ILogger logger, string oid);

    /// <summary>Logs an object fetched from the upstream host.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="oid">The object ID.</param>
    [LoggerMessage(2, LogLevel.Information, "Fetching {Oid} from the upstream host")]
    internal static partial void CacheMiss(ILogger logger, string oid);

    /// <summary>Logs an object stored in the cache.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="oid">The object ID.</param>
    /// <param name="size">The object size in bytes.</param>
    [LoggerMessage(3, LogLevel.Information, "Stored {Oid} ({Size} bytes) in the cache")]
    internal static partial void Stored(ILogger logger, string oid, long size);

    /// <summary>Logs contents that did not match their object ID or size.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="oid">The object ID.</param>
    [LoggerMessage(4, LogLevel.Warning, "The contents received for {Oid} do not match its hash or size, so they were not cached")]
    internal static partial void ContentMismatch(ILogger logger, string oid);

    /// <summary>Logs an object transfer that stopped before it finished.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="oid">The object ID.</param>
    [LoggerMessage(5, LogLevel.Information, "The transfer of {Oid} stopped before it finished")]
    internal static partial void TransferStopped(ILogger logger, string oid);

    /// <summary>Logs an upstream host that could not be reached.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    /// <param name="host">The upstream host name.</param>
    [LoggerMessage(6, LogLevel.Warning, "Could not reach the upstream host {Host}")]
    internal static partial void UpstreamUnreachable(ILogger logger, Exception exception, string host);
}
