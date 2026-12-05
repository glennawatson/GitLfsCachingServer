// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GitLfs.CachingServer.Protocol;

/// <summary>The batch result for one object: the actions to take, or an error.</summary>
[DebuggerDisplay("{Oid} {Size}")]
public sealed class BatchResponseObject
{
    /// <summary>Gets the object ID.</summary>
    public string? Oid { get; init; }

    /// <summary>Gets the size of the object in bytes.</summary>
    public long Size { get; init; }

    /// <summary>Gets a value indicating whether the actions need no further credentials.</summary>
    public bool? Authenticated { get; init; }

    /// <summary>Gets the actions for the object, keyed by <c>download</c>, <c>upload</c> or <c>verify</c>.</summary>
    public IReadOnlyDictionary<string, BatchAction>? Actions { get; init; }

    /// <summary>Gets the error for the object, when it cannot be transferred.</summary>
    public BatchObjectError? Error { get; init; }

    /// <summary>Gets or sets members the server does not use, so they reach the client unchanged.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
}
