// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using Microsoft.Extensions.Caching.Memory;

namespace GitLfs.CachingServer.Transfers;

/// <summary>
/// Holds the transfers that upstream hosts approved, keyed by a random token the client sends back.
/// The token is how the server knows the upstream host allowed this client to read or write the object,
/// so a cached object is never served without that approval.
/// </summary>
/// <param name="cache">The memory cache that holds the transfers until they expire.</param>
/// <param name="timeProvider">The clock used to work out expiry times.</param>
internal sealed class PendingTransferStore(IMemoryCache cache, TimeProvider timeProvider)
{
    /// <summary>The number of hexadecimal characters in a token.</summary>
    private const int TokenLength = 64;

    /// <summary>Stores a transfer.</summary>
    /// <param name="transfer">The transfer.</param>
    /// <param name="expiresAt">When the transfer stops being valid.</param>
    /// <returns>The token for the transfer.</returns>
    internal string Add(PendingTransfer transfer, DateTimeOffset expiresAt)
    {
        var token = RandomNumberGenerator.GetHexString(TokenLength, lowercase: true);
        _ = cache.Set(token, transfer, expiresAt);
        return token;
    }

    /// <summary>Finds the transfer for a token and checks that it matches the request.</summary>
    /// <param name="token">The token the client sent.</param>
    /// <param name="operation">The operation of the request.</param>
    /// <param name="repository">The repository of the request.</param>
    /// <param name="oid">The object ID of the request.</param>
    /// <returns>The transfer, or <see langword="null"/> when the token is unknown, expired or for another request.</returns>
    internal PendingTransfer? Find(string? token, string operation, RepositoryAddress repository, string oid)
    {
        if (string.IsNullOrEmpty(token) || !cache.TryGetValue(token, out PendingTransfer? transfer) || transfer is null)
        {
            return null;
        }

        return transfer.Operation == operation
            && transfer.Oid == oid
            && transfer.Repository.Path == repository.Path
            && string.Equals(transfer.Repository.HostName, repository.HostName, StringComparison.OrdinalIgnoreCase)
            ? transfer
            : null;
    }

    /// <summary>Works out when an approved action expires, never later than the server's own limit.</summary>
    /// <param name="expiresIn">The upstream <c>expires_in</c> value in seconds.</param>
    /// <param name="expiresAt">The upstream <c>expires_at</c> value.</param>
    /// <param name="limit">The longest time the server keeps a transfer.</param>
    /// <returns>The expiry time.</returns>
    internal DateTimeOffset GetExpiry(long? expiresIn, DateTimeOffset? expiresAt, TimeSpan limit)
    {
        var now = timeProvider.GetUtcNow();
        var expiry = now + limit;
        if (expiresIn is { } seconds && seconds > 0 && now.AddSeconds(seconds) < expiry)
        {
            expiry = now.AddSeconds(seconds);
        }

        if (expiresAt is { } at && at < expiry)
        {
            expiry = at;
        }

        return expiry;
    }
}
