// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using GitLfs.CachingServer.Protocol;
using Microsoft.Net.Http.Headers;

namespace GitLfs.CachingServer.Tests.Support;

/// <summary>
/// An in-memory Git host with an LFS server and separate object storage, standing in for a service such as GitHub.
/// Batch responses point at <c>https://storage.test/</c> and require the header the batch response hands out.
/// </summary>
internal sealed class FakeLfsHost : HttpMessageHandler
{
    /// <summary>The base address of the fake Git host.</summary>
    internal const string HostUrl = "https://upstream.test/";

    /// <summary>The authorization value storage requests must carry.</summary>
    internal const string StorageAuthorization = "Storage secret";

    /// <summary>The header Git LFS reads to learn how to authenticate.</summary>
    internal const string LfsAuthenticateHeader = "LFS-Authenticate";

    /// <summary>The LFS-Authenticate value sent with a 401 response.</summary>
    internal const string LfsAuthenticate = "Basic realm=\"Fake\"";

    /// <summary>The batch path suffix.</summary>
    private const string BatchSuffix = "/info/lfs/objects/batch";

    /// <summary>The host name of the fake storage service.</summary>
    private const string StorageHost = "storage.test";

    /// <summary>The number of seconds a storage action stays valid.</summary>
    private const int ActionLifetimeSeconds = 3600;

    /// <summary>The objects the host stores, by object ID.</summary>
    private readonly ConcurrentDictionary<string, byte[]> _objects = new(StringComparer.Ordinal);

    /// <summary>The number of batch requests received.</summary>
    private int _batchRequests;

    /// <summary>The number of object downloads served.</summary>
    private int _downloads;

    /// <summary>The number of object uploads received.</summary>
    private int _uploads;

    /// <summary>Gets the number of batch requests received.</summary>
    internal int BatchRequests => Volatile.Read(ref _batchRequests);

    /// <summary>Gets the number of object downloads served.</summary>
    internal int Downloads => Volatile.Read(ref _downloads);

    /// <summary>Gets the number of object uploads received.</summary>
    internal int Uploads => Volatile.Read(ref _uploads);

    /// <summary>Gets or sets a value indicating whether batch requests without an Authorization header get a 401.</summary>
    internal bool RequireAuthorization { get; set; }

    /// <summary>Gets or sets a value indicating whether downloads return the wrong contents.</summary>
    internal bool CorruptDownloads { get; set; }

    /// <summary>Gets the last request the host passed through as a plain Git or locking request.</summary>
    internal HttpRequestMessage? LastPassThroughRequest { get; private set; }

    /// <summary>Gets the last batch request.</summary>
    internal BatchRequest? LastBatchRequest { get; private set; }

    /// <summary>Stores an object on the host.</summary>
    /// <param name="contents">The object contents.</param>
    /// <returns>The object ID.</returns>
    internal string AddObject(byte[] contents)
    {
        var objectId = TestObjects.ObjectId(contents);
        _objects[objectId] = contents;
        return objectId;
    }

    /// <summary>Checks whether the host stores an object.</summary>
    /// <param name="objectId">The object ID.</param>
    /// <returns><see langword="true"/> when the host has the object.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool HasObject(string objectId) => _objects.ContainsKey(objectId);

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        if (uri.Host == StorageHost)
        {
            return await HandleStorageAsync(request, uri, cancellationToken);
        }

        if (request.Method == HttpMethod.Post && uri.AbsolutePath.EndsWith(BatchSuffix, StringComparison.Ordinal))
        {
            return await HandleBatchAsync(request, cancellationToken);
        }

        LastPassThroughRequest = request;
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        return new(HttpStatusCode.OK) { Content = new StringContent($"{request.Method} {uri.PathAndQuery} {body}") };
    }

    /// <summary>Creates a storage action.</summary>
    /// <param name="address">The action address.</param>
    /// <returns>The action.</returns>
    private static BatchAction CreateAction(string address) =>
        new() { Href = address, Header = new Dictionary<string, string> { [HeaderNames.Authorization] = StorageAuthorization }, ExpiresIn = ActionLifetimeSeconds };

    /// <summary>Answers a batch request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response.</returns>
    private async Task<HttpResponseMessage> HandleBatchAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _batchRequests);
        if (RequireAuthorization && request.Headers.Authorization is null)
        {
            var denied = new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("{\"message\":\"Credentials needed\"}", Encoding.UTF8, LfsProtocol.MediaType) };
            _ = denied.Headers.TryAddWithoutValidation(LfsAuthenticateHeader, LfsAuthenticate);
            return denied;
        }

        var batch = (await request.Content!.ReadFromJsonAsync(LfsJsonContext.Default.BatchRequest, cancellationToken))!;
        LastBatchRequest = batch;
        var download = batch.Operation == LfsProtocol.DownloadOperation;
        var results = new List<BatchResponseObject>(batch.Objects!.Count);
        foreach (var pointer in batch.Objects)
        {
            results.Add(download ? DescribeDownload(pointer.Oid!, pointer.Size) : DescribeUpload(pointer.Oid!, pointer.Size));
        }

        var response = new BatchResponse { Transfer = LfsProtocol.BasicTransfer, Objects = results, HashAlgo = LfsProtocol.Sha256 };
        return new(HttpStatusCode.OK) { Content = JsonContent.Create(response, LfsJsonContext.Default.BatchResponse, new(LfsProtocol.MediaType)) };
    }

    /// <summary>Describes one object in a download batch.</summary>
    /// <param name="objectId">The object ID.</param>
    /// <param name="length">The object size.</param>
    /// <returns>The batch object.</returns>
    private BatchResponseObject DescribeDownload(string objectId, long length) =>
        _objects.ContainsKey(objectId)
            ? new()
            {
                Oid = objectId,
                Size = length,
                Authenticated = true,
                Actions = new Dictionary<string, BatchAction> { [LfsProtocol.DownloadOperation] = CreateAction($"https://{StorageHost}/objects/{objectId}") },
            }
            : new() { Oid = objectId, Size = length, Error = new() { Code = (int)HttpStatusCode.NotFound, Message = "Object does not exist" } };

    /// <summary>Describes one object in an upload batch.</summary>
    /// <param name="objectId">The object ID.</param>
    /// <param name="length">The object size.</param>
    /// <returns>The batch object.</returns>
    private BatchResponseObject DescribeUpload(string objectId, long length) =>
        _objects.ContainsKey(objectId)
            ? new() { Oid = objectId, Size = length }
            : new()
            {
                Oid = objectId,
                Size = length,
                Actions = new Dictionary<string, BatchAction>
                {
                    [LfsProtocol.UploadOperation] = CreateAction($"https://{StorageHost}/upload/{objectId}"),
                    ["verify"] = CreateAction($"{HostUrl}owner/repo.git/info/lfs/verify"),
                },
            };

    /// <summary>Answers a storage request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="uri">The request address.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response.</returns>
    private async Task<HttpResponseMessage> HandleStorageAsync(HttpRequestMessage request, Uri uri, CancellationToken cancellationToken)
    {
        if (request.Headers.Authorization?.ToString() != StorageAuthorization)
        {
            return new(HttpStatusCode.Forbidden);
        }

        var objectId = uri.Segments[^1];
        if (request.Method == HttpMethod.Put)
        {
            _ = Interlocked.Increment(ref _uploads);
            _objects[objectId] = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
            return new(HttpStatusCode.OK);
        }

        if (!_objects.TryGetValue(objectId, out var contents))
        {
            return new(HttpStatusCode.NotFound);
        }

        _ = Interlocked.Increment(ref _downloads);
        var content = new ByteArrayContent(CorruptDownloads ? TestObjects.Corrupt(contents) : contents);
        content.Headers.ContentType = new(LfsProtocol.ObjectMediaType);
        return new(HttpStatusCode.OK) { Content = content };
    }
}
