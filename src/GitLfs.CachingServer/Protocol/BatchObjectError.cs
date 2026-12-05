// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace GitLfs.CachingServer.Protocol;

/// <summary>The reason one object in a batch cannot be transferred.</summary>
[DebuggerDisplay("{Code} {Message}")]
public sealed class BatchObjectError
{
    /// <summary>Gets the HTTP status code that describes the error.</summary>
    public int Code { get; init; }

    /// <summary>Gets the error message.</summary>
    public string? Message { get; init; }
}
