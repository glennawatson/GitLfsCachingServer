// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Text;
using GitLfs.CachingServer.Protocol;
using GitLfs.CachingServer.Tests.Support;

namespace GitLfs.CachingServer.Tests;

/// <summary>Tests for requests <see cref="LfsRequestHandler"/> passes to the upstream host unchanged.</summary>
public partial class LfsRequestHandlerTests
{
    /// <summary>Locking API requests reach the upstream host with their body and credentials.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Locks_ArePassedToUpstream(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);
        using var message = new HttpRequestMessage(HttpMethod.Post, $"{CachingServerTestHost.LfsBase}/locks");
        message.Content = new StringContent("{\"path\":\"assets/logo.psd\"}", Encoding.UTF8, LfsProtocol.MediaType);
        message.Headers.Authorization = new("Basic", "dXNlcjpwYXNz");

        using var response = await host.Client.SendAsync(message, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        await Assert.That(body).IsEqualTo("POST /owner/repo.git/info/lfs/locks {\"path\":\"assets/logo.psd\"}");
        await Assert.That(host.Upstream.LastPassThroughRequest!.Headers.Authorization!.Scheme).IsEqualTo("Basic");
    }

    /// <summary>Git smart HTTP requests reach the upstream host with their query string.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task GitRequests_ArePassedToUpstream(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);

        var address = new Uri($"/{CachingServerTestHost.HostName}/{CachingServerTestHost.RepositoryPath}/info/refs?service=git-upload-pack", UriKind.Relative);

        var body = await host.Client.GetStringAsync(address, cancellationToken);

        await Assert.That(body).IsEqualTo("GET /owner/repo.git/info/refs?service=git-upload-pack ");
    }

    /// <summary>A host name that is not configured gets 404.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task UnknownHost_Returns404(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);

        using var response = await host.Client.GetAsync(new Uri("/elsewhere/owner/repo.git/info/refs", UriKind.Relative), cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    /// <summary>The health endpoint reports the server as healthy.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Health_ReportsHealthy(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);

        var body = await host.Client.GetStringAsync(new Uri("/healthz", UriKind.Relative), cancellationToken);

        await Assert.That(body).IsEqualTo("Healthy");
    }
}
