// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace GitLfs.CachingServer.Transfers;

/// <summary>A repository on one of the configured upstream hosts.</summary>
/// <param name="HostName">The configured host name, the first segment of the request path.</param>
/// <param name="HostUrl">The base address of the upstream host.</param>
/// <param name="Path">The repository path on the host, for example <c>owner/repo.git</c>.</param>
internal sealed record RepositoryAddress(string HostName, Uri HostUrl, string Path)
{
    /// <summary>Builds the upstream address for a path under the repository.</summary>
    /// <param name="relativePath">The path under the repository, starting with a slash.</param>
    /// <param name="query">The query string, including the leading question mark, or empty.</param>
    /// <returns>The upstream address.</returns>
    internal Uri GetUpstreamUri(string relativePath, string query) =>
        new($"{HostUrl.AbsoluteUri.TrimEnd('/')}/{Path}{relativePath}{query}", UriKind.Absolute);
}
