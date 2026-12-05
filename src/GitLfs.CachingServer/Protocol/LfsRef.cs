// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GitLfs.CachingServer.Protocol;

/// <summary>The Git reference a batch request applies to.</summary>
[DebuggerDisplay("{Name}")]
public sealed class LfsRef
{
    /// <summary>Gets the full reference name, for example <c>refs/heads/main</c>.</summary>
    public string? Name { get; init; }

    /// <summary>Gets or sets members the server does not use, so they reach the upstream host unchanged.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
}
