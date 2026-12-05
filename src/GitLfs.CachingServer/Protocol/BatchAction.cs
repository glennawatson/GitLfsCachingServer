// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GitLfs.CachingServer.Protocol;

/// <summary>A request the client makes to transfer or verify an object.</summary>
[DebuggerDisplay("{Href}")]
public sealed class BatchAction
{
    /// <summary>Gets the address to send the request to.</summary>
    public string? Href { get; init; }

    /// <summary>Gets the headers to send with the request.</summary>
    public IReadOnlyDictionary<string, string>? Header { get; init; }

    /// <summary>Gets the number of seconds the action stays valid.</summary>
    public long? ExpiresIn { get; init; }

    /// <summary>Gets the time the action stops being valid.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>Gets or sets members the server does not use, so they reach the client unchanged.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
}
