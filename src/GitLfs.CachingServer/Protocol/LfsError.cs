// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace GitLfs.CachingServer.Protocol;

/// <summary>The body of a Git LFS API error response.</summary>
[DebuggerDisplay("{Message}")]
public sealed class LfsError
{
    /// <summary>Gets the error message shown to the user.</summary>
    public string? Message { get; init; }

    /// <summary>Gets a link to documentation about the error.</summary>
    public string? DocumentationUrl { get; init; }

    /// <summary>Gets an ID that identifies the request in the server logs.</summary>
    public string? RequestId { get; init; }
}
