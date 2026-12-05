// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GitLfs.CachingServer.Protocol;

/// <summary>A request to the batch API.</summary>
[DebuggerDisplay("{Operation} {Objects?.Count} objects")]
public sealed class BatchRequest
{
    /// <summary>Gets the operation, <c>download</c> or <c>upload</c>.</summary>
    public string? Operation { get; init; }

    /// <summary>Gets the transfer adapters the client supports. The specification treats a missing list as <c>basic</c>.</summary>
    public IReadOnlyList<string>? Transfers { get; init; }

    /// <summary>Gets the Git reference the objects belong to.</summary>
    public LfsRef? Ref { get; init; }

    /// <summary>Gets the objects to transfer.</summary>
    public IReadOnlyList<LfsObjectPointer>? Objects { get; init; }

    /// <summary>Gets the hash algorithm of the object IDs. A missing value means SHA-256.</summary>
    public string? HashAlgo { get; init; }

    /// <summary>Gets or sets members the server does not use, so they reach the upstream host unchanged.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
}
