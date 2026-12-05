// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GitLfs.CachingServer.Protocol;

/// <summary>An object named in a batch request.</summary>
[DebuggerDisplay("{Oid} {Size}")]
public sealed class LfsObjectPointer
{
    /// <summary>Gets the object ID, the SHA-256 hash of the contents.</summary>
    public string? Oid { get; init; }

    /// <summary>Gets the size of the object in bytes.</summary>
    public long Size { get; init; }

    /// <summary>Gets or sets members the server does not use, so they reach the upstream host unchanged.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
}
