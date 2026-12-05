// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace GitLfs.CachingServer.Storage;

/// <summary>An object file that is still being written.</summary>
/// <param name="Path">The path of the file.</param>
/// <param name="Stream">The open stream over the file.</param>
internal sealed record TemporaryObjectFile(string Path, FileStream Stream);
