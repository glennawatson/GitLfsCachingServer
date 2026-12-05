// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GitLfs.CachingServer.Protocol;

/// <summary>A response from the batch API.</summary>
[DebuggerDisplay("{Transfer} {Objects?.Count} objects")]
public sealed class BatchResponse
{
    /// <summary>Gets the transfer adapter the server chose.</summary>
    public string? Transfer { get; init; }

    /// <summary>Gets the result for each requested object.</summary>
    public IReadOnlyList<BatchResponseObject>? Objects { get; init; }

    /// <summary>Gets the hash algorithm of the object IDs.</summary>
    public string? HashAlgo { get; init; }

    /// <summary>Gets or sets members the server does not use, so they reach the client unchanged.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
}
