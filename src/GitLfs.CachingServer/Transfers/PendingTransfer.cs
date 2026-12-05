// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace GitLfs.CachingServer.Transfers;

/// <summary>A transfer the upstream host approved in a batch response, waiting for the client to start it.</summary>
/// <param name="Operation">The operation, <c>download</c> or <c>upload</c>.</param>
/// <param name="Repository">The repository the transfer belongs to.</param>
/// <param name="Oid">The object ID.</param>
/// <param name="Size">The object size in bytes.</param>
/// <param name="Href">The upstream address of the transfer.</param>
/// <param name="Header">The headers the upstream host asked for.</param>
internal sealed record PendingTransfer(
    string Operation,
    RepositoryAddress Repository,
    string Oid,
    long Size,
    Uri Href,
    IReadOnlyDictionary<string, string> Header);
