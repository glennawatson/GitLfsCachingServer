// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Http.Json;
using GitLfs.CachingServer.Protocol;
using GitLfs.CachingServer.Tests.Support;

namespace GitLfs.CachingServer.Tests;

/// <summary>Tests for the batch API on <see cref="LfsRequestHandler"/>.</summary>
public partial class LfsRequestHandlerTests
{
    /// <summary>The text of the object most tests transfer.</summary>
    private const string SampleText = "A large file stored with Git LFS.";

    /// <summary>The request count when the same object is requested twice.</summary>
    private const int TwoRequests = 2;

    /// <summary>A download batch points the download action at the caching server, with a token in place of the upstream credentials.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Batch_Download_PointsActionAtCachingServer(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);
        var contents = TestObjects.Contents(SampleText);
        var oid = host.Upstream.AddObject(contents);

        var item = await host.BatchSingleAsync(LfsProtocol.DownloadOperation, oid, contents.Length, cancellationToken);

        var download = item.Actions![LfsProtocol.DownloadOperation];
        await Assert.That(download.Href).IsEqualTo($"http://localhost{CachingServerTestHost.LfsBase}/objects/{oid}");
        await Assert.That(download.Header!.ContainsKey(LfsProtocol.TransferTokenHeader)).IsTrue();
        await Assert.That(download.Header.ContainsKey("Authorization")).IsFalse();
        await Assert.That(download.ExpiresAt).IsNotNull();
    }

    /// <summary>The batch request reaches the upstream host with the client's credentials and only the basic transfer adapter.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Batch_ForwardsReferenceAndAsksForBasicTransfer(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);
        host.Upstream.RequireAuthorization = true;
        var contents = TestObjects.Contents(SampleText);
        var oid = host.Upstream.AddObject(contents);

        _ = await host.BatchSingleAsync(LfsProtocol.DownloadOperation, oid, contents.Length, cancellationToken);

        var sent = host.Upstream.LastBatchRequest!;
        await Assert.That(sent.Ref!.Name).IsEqualTo("refs/heads/main");
        await Assert.That(sent.Transfers!).IsEquivalentTo(["basic"]);
    }

    /// <summary>Every batch goes upstream, even for cached objects, so the upstream host still decides who can read them.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Batch_CachedObject_StillAsksUpstream(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);
        var contents = TestObjects.Contents(SampleText);
        var oid = host.Upstream.AddObject(contents);
        var first = await host.BatchSingleAsync(LfsProtocol.DownloadOperation, oid, contents.Length, cancellationToken);
        using (var download = await host.FollowAsync(first.Actions![LfsProtocol.DownloadOperation], HttpMethod.Get, null, cancellationToken))
        {
            _ = download.EnsureSuccessStatusCode();
        }

        _ = await host.BatchSingleAsync(LfsProtocol.DownloadOperation, oid, contents.Length, cancellationToken);

        await Assert.That(host.Upstream.BatchRequests).IsEqualTo(TwoRequests);
    }

    /// <summary>An upstream 401 reaches the client with its LFS-Authenticate header, so Git LFS asks for credentials.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Batch_UpstreamUnauthorized_PassesChallengeThrough(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);
        host.Upstream.RequireAuthorization = true;
        using var message = new HttpRequestMessage(HttpMethod.Post, $"{CachingServerTestHost.LfsBase}/objects/batch");
        message.Content = JsonContent.Create(new BatchRequest { Operation = LfsProtocol.DownloadOperation, Objects = [] }, LfsJsonContext.Default.BatchRequest);

        using var response = await host.Client.SendAsync(message, cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(response.Headers.GetValues(FakeLfsHost.LfsAuthenticateHeader)).Contains(FakeLfsHost.LfsAuthenticate);
    }

    /// <summary>An object the upstream host does not have keeps its per-object error.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Batch_MissingObject_KeepsUpstreamError(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);
        var oid = TestObjects.ObjectId(TestObjects.Contents(SampleText));

        var item = await host.BatchSingleAsync(LfsProtocol.DownloadOperation, oid, SampleText.Length, cancellationToken);

        await Assert.That(item.Actions).IsNull();
        await Assert.That(item.Error!.Code).IsEqualTo((int)HttpStatusCode.NotFound);
    }

    /// <summary>A hash algorithm other than SHA-256 gets 409 Conflict, as the specification requires.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Batch_UnsupportedHashAlgorithm_Returns409(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);
        var request = new BatchRequest { Operation = LfsProtocol.DownloadOperation, HashAlgo = "sha512", Objects = [] };

        using var response = await host.SendBatchAsync(request, cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Conflict);
        await Assert.That(response.Content.Headers.ContentType!.MediaType).IsEqualTo(LfsProtocol.MediaType);
        await Assert.That(host.Upstream.BatchRequests).IsEqualTo(0);
    }

    /// <summary>A client that does not accept basic transfers gets 422.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Batch_WithoutBasicTransfer_Returns422(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);
        var request = new BatchRequest { Operation = LfsProtocol.DownloadOperation, Transfers = ["ssh"], Objects = [] };

        using var response = await host.SendBatchAsync(request, cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.UnprocessableEntity);
    }

    /// <summary>An object ID that is not a SHA-256 hash gets 422 before anything reaches the upstream host.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Batch_InvalidObjectId_Returns422(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);

        using var response = await host.SendBatchAsync(LfsProtocol.DownloadOperation, [("../../etc/passwd", 1)], cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.UnprocessableEntity);
        await Assert.That(host.Upstream.BatchRequests).IsEqualTo(0);
    }

    /// <summary>An upload batch points the upload at the caching server and leaves the verify action with the upstream host.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Batch_Upload_KeepsVerifyActionUpstream(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);
        var contents = TestObjects.Contents(SampleText);

        var item = await host.BatchSingleAsync(LfsProtocol.UploadOperation, TestObjects.ObjectId(contents), contents.Length, cancellationToken);

        await Assert.That(item.Actions![LfsProtocol.UploadOperation].Href!).StartsWith("http://localhost/");
        await Assert.That(item.Actions["verify"].Href!).StartsWith(FakeLfsHost.HostUrl);
    }
}
