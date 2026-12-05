// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using GitLfs.CachingServer.Protocol;
using GitLfs.CachingServer.Tests.Support;

namespace GitLfs.CachingServer.Tests;

/// <summary>Tests for object downloads and uploads through <see cref="LfsRequestHandler"/>.</summary>
public partial class LfsRequestHandlerTests
{
    /// <summary>The first download comes from the upstream host and the second from the cache, with the same contents.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Download_SecondRequest_IsServedFromCache(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);
        var contents = TestObjects.Contents(SampleText);
        var oid = host.Upstream.AddObject(contents);

        var first = await DownloadAsync(host, oid, contents.Length, cancellationToken);
        var second = await DownloadAsync(host, oid, contents.Length, cancellationToken);

        await Assert.That(first).IsEquivalentTo(contents);
        await Assert.That(second).IsEquivalentTo(contents);
        await Assert.That(host.Upstream.Downloads).IsEqualTo(1);
    }

    /// <summary>Contents that do not match their object ID are passed on but never cached.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Download_CorruptContents_AreNotCached(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);
        var contents = TestObjects.Contents(SampleText);
        var oid = host.Upstream.AddObject(contents);
        host.Upstream.CorruptDownloads = true;
        _ = await DownloadAsync(host, oid, contents.Length, cancellationToken);
        host.Upstream.CorruptDownloads = false;

        var repeat = await DownloadAsync(host, oid, contents.Length, cancellationToken);

        await Assert.That(repeat).IsEquivalentTo(contents);
        await Assert.That(host.Upstream.Downloads).IsEqualTo(TwoRequests);
    }

    /// <summary>A download without a token from a batch response is refused, even when the object is cached.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Download_WithoutToken_Returns404(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);
        var contents = TestObjects.Contents(SampleText);
        var oid = host.Upstream.AddObject(contents);
        _ = await DownloadAsync(host, oid, contents.Length, cancellationToken);

        using var response = await host.Client.GetAsync(new Uri($"{CachingServerTestHost.LfsBase}/objects/{oid}", UriKind.Relative), cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    /// <summary>An upload is checked, sent to the upstream host and cached, so the next download needs no upstream transfer.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Upload_ValidContents_AreSentUpstreamAndCached(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);
        var contents = TestObjects.Contents(SampleText);
        var oid = TestObjects.ObjectId(contents);
        var item = await host.BatchSingleAsync(LfsProtocol.UploadOperation, oid, contents.Length, cancellationToken);

        using (var upload = await host.FollowAsync(item.Actions![LfsProtocol.UploadOperation], HttpMethod.Put, contents, cancellationToken))
        {
            await Assert.That(upload.StatusCode).IsEqualTo(HttpStatusCode.OK);
        }

        var downloaded = await DownloadAsync(host, oid, contents.Length, cancellationToken);

        await Assert.That(host.Upstream.HasObject(oid)).IsTrue();
        await Assert.That(downloaded).IsEquivalentTo(contents);
        await Assert.That(host.Upstream.Downloads).IsEqualTo(0);
    }

    /// <summary>An upload whose contents do not match the object ID gets 422 and never reaches the upstream host.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Upload_WrongContents_Returns422(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);
        var contents = TestObjects.Contents(SampleText);
        var oid = TestObjects.ObjectId(contents);
        var item = await host.BatchSingleAsync(LfsProtocol.UploadOperation, oid, contents.Length, cancellationToken);

        using var upload = await host.FollowAsync(item.Actions![LfsProtocol.UploadOperation], HttpMethod.Put, TestObjects.Corrupt(contents), cancellationToken);

        await Assert.That(upload.StatusCode).IsEqualTo(HttpStatusCode.UnprocessableEntity);
        await Assert.That(host.Upstream.Uploads).IsEqualTo(0);
    }

    /// <summary>A token for one object cannot be used to download another.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    public async Task Download_TokenForAnotherObject_Returns404(CancellationToken cancellationToken)
    {
        await using var host = await CachingServerTestHost.StartAsync(cancellationToken);
        var contents = TestObjects.Contents(SampleText);
        var oid = host.Upstream.AddObject(contents);
        var other = host.Upstream.AddObject(TestObjects.Contents("Another file."));
        var item = await host.BatchSingleAsync(LfsProtocol.DownloadOperation, oid, contents.Length, cancellationToken);
        var action = item.Actions![LfsProtocol.DownloadOperation];
        var stolen = new BatchAction { Href = action.Href!.Replace(oid, other, StringComparison.Ordinal), Header = action.Header };

        using var response = await host.FollowAsync(stolen, HttpMethod.Get, null, cancellationToken);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    /// <summary>Requests a download through the batch API and downloads the object.</summary>
    /// <param name="host">The test host.</param>
    /// <param name="oid">The object ID.</param>
    /// <param name="size">The object size.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    /// <returns>The downloaded contents.</returns>
    private static async Task<byte[]> DownloadAsync(CachingServerTestHost host, string oid, long size, CancellationToken cancellationToken)
    {
        var item = await host.BatchSingleAsync(LfsProtocol.DownloadOperation, oid, size, cancellationToken);
        using var response = await host.FollowAsync(item.Actions![LfsProtocol.DownloadOperation], HttpMethod.Get, null, cancellationToken);
        _ = response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }
}
