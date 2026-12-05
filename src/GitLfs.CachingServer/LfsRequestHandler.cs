// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Net.Http.Json;
using System.Text.Json;
using GitLfs.CachingServer.Configuration;
using GitLfs.CachingServer.Forwarding;
using GitLfs.CachingServer.Protocol;
using GitLfs.CachingServer.Storage;
using GitLfs.CachingServer.Transfers;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;

namespace GitLfs.CachingServer;

/// <summary>
/// Handles every request under <c>/{host}/</c>. Batch requests and object transfers go through the cache.
/// Everything else, including the locking API and Git itself, is passed to the upstream host unchanged.
/// </summary>
/// <param name="clientFactory">Creates the clients that talk to upstream hosts.</param>
/// <param name="store">The object cache.</param>
/// <param name="transfers">The transfers upstream hosts approved.</param>
/// <param name="options">The server settings.</param>
/// <param name="logger">The logger.</param>
internal sealed class LfsRequestHandler(
    IHttpClientFactory clientFactory,
    ObjectStore store,
    PendingTransferStore transfers,
    IOptions<CachingServerOptions> options,
    ILogger<LfsRequestHandler> logger)
{
    /// <summary>The path segment that starts the Git LFS API under a repository.</summary>
    private const string LfsSegment = "/info/lfs";

    /// <summary>The batch API path under the LFS API.</summary>
    private const string BatchPath = "/objects/batch";

    /// <summary>The object transfer path under the LFS API.</summary>
    private const string ObjectsPath = "/objects/";

    /// <summary>Handles a request.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when the response is written.</returns>
    internal async Task HandleAsync(HttpContext context)
    {
        var cancellationToken = context.RequestAborted;
        var path = context.Request.Path.Value ?? string.Empty;
        var hostEnd = path.IndexOf('/', 1);
        var hostName = hostEnd < 0 ? path.TrimStart('/') : path[1..hostEnd];
        if (!options.Value.Hosts.TryGetValue(hostName, out var host) || host.Url is null)
        {
            await LfsResponses.WriteErrorAsync(context, StatusCodes.Status404NotFound, $"No upstream host named '{hostName}' is configured.", cancellationToken);
            return;
        }

        var rest = hostEnd < 0 ? string.Empty : path[(hostEnd + 1)..];
        if (!IsSafePath(rest))
        {
            await LfsResponses.WriteErrorAsync(context, StatusCodes.Status400BadRequest, "The repository path is not valid.", cancellationToken);
            return;
        }

        var query = context.Request.QueryString.Value ?? string.Empty;
        var lfsIndex = FindLfsSegment(rest);
        if (lfsIndex < 0)
        {
            await ProxyAsync(context, hostName, new($"{host.Url.AbsoluteUri.TrimEnd('/')}/{rest}{query}", UriKind.Absolute), cancellationToken);
            return;
        }

        var repository = new RepositoryAddress(hostName, host.Url, rest[..lfsIndex]);
        await RouteLfsRequestAsync(context, repository, rest[(lfsIndex + LfsSegment.Length)..], query, cancellationToken);
    }

    /// <summary>Reads a batch request body.</summary>
    /// <param name="body">The request body.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The request, or <see langword="null"/> when the body is not valid JSON.</returns>
    private static async Task<BatchRequest?> ReadBatchRequestAsync(Stream body, CancellationToken cancellationToken)
    {
        try
        {
            return await JsonSerializer.DeserializeAsync(body, LfsJsonContext.Default.BatchRequest, cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Checks a batch request against the specification and what this server supports.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The error to return, or <see langword="null"/> when the request is valid.</returns>
    private static (int StatusCode, string Message)? ValidateBatchRequest(BatchRequest? request)
    {
        if (request?.Objects is null || request.Operation is not (LfsProtocol.DownloadOperation or LfsProtocol.UploadOperation))
        {
            return (StatusCodes.Status422UnprocessableEntity, "The request is not a valid batch request.");
        }

        if (request.HashAlgo is not null && request.HashAlgo != LfsProtocol.Sha256)
        {
            return (StatusCodes.Status409Conflict, $"The hash algorithm '{request.HashAlgo}' is not supported. Use sha256.");
        }

        if (!AcceptsBasicTransfer(request.Transfers))
        {
            return (StatusCodes.Status422UnprocessableEntity, "This server only supports the basic transfer adapter.");
        }

        return AreValidObjects(request.Objects)
            ? null
            : (StatusCodes.Status422UnprocessableEntity, "Each object needs a SHA-256 object ID and a size of zero or more.");
    }

    /// <summary>Gets the object ID from an object transfer path.</summary>
    /// <param name="lfsPath">The path under the LFS API.</param>
    /// <returns>The object ID, or <see langword="null"/> when the path is not an object transfer path.</returns>
    private static string? GetObjectId(string lfsPath)
    {
        if (!lfsPath.StartsWith(ObjectsPath, StringComparison.Ordinal))
        {
            return null;
        }

        var oid = lfsPath[ObjectsPath.Length..];
        return LfsProtocol.IsValidObjectId(oid) ? oid : null;
    }

    /// <summary>Finds where the LFS API starts in a repository path.</summary>
    /// <param name="path">The path after the host name.</param>
    /// <returns>The index of <c>/info/lfs</c>, or -1 when the request is not for the LFS API.</returns>
    private static int FindLfsSegment(string path)
    {
        var index = path.IndexOf(LfsSegment, StringComparison.Ordinal);
        while (index >= 0)
        {
            var end = index + LfsSegment.Length;
            if (index > 0 && (end == path.Length || path[end] == '/'))
            {
                return index;
            }

            index = path.IndexOf(LfsSegment, end, StringComparison.Ordinal);
        }

        return -1;
    }

    /// <summary>Checks that a path has no segments that would climb out of the repository.</summary>
    /// <param name="path">The path after the host name.</param>
    /// <returns><see langword="true"/> when the path is safe to forward.</returns>
    private static bool IsSafePath(string path)
    {
        foreach (var range in path.AsSpan().Split('/'))
        {
            var segment = path.AsSpan(range);
            if (segment is "." or ".." || segment.Contains('\\'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks whether a client accepts the basic transfer adapter.</summary>
    /// <param name="transfers">The adapters the client listed, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when basic transfers are allowed.</returns>
    private static bool AcceptsBasicTransfer(IReadOnlyList<string>? transfers)
    {
        if (transfers is null || transfers.Count == 0)
        {
            return true;
        }

        foreach (var transfer in transfers)
        {
            if (transfer == LfsProtocol.BasicTransfer)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks the objects in a batch request.</summary>
    /// <param name="objects">The objects.</param>
    /// <returns><see langword="true"/> when every object has a valid ID and size.</returns>
    private static bool AreValidObjects(IReadOnlyList<LfsObjectPointer> objects)
    {
        foreach (var pointer in objects)
        {
            if (!LfsProtocol.IsValidObjectId(pointer.Oid) || pointer.Size < 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Adds the headers an upstream action asked for to a request.</summary>
    /// <param name="message">The request.</param>
    /// <param name="header">The action headers.</param>
    private static void AddActionHeaders(HttpRequestMessage message, IReadOnlyDictionary<string, string> header)
    {
        foreach (var (name, value) in header)
        {
            if (message.Headers.TryAddWithoutValidation(name, value) || message.Content is null)
            {
                continue;
            }

            _ = message.Content.Headers.Remove(name);
            _ = message.Content.Headers.TryAddWithoutValidation(name, value);
        }
    }

    /// <summary>Sends a request under the LFS API to the right handler.</summary>
    /// <param name="context">The request.</param>
    /// <param name="repository">The repository.</param>
    /// <param name="lfsPath">The path under <c>/info/lfs</c>.</param>
    /// <param name="query">The query string, including the leading question mark, or empty.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the response is written.</returns>
    private Task RouteLfsRequestAsync(HttpContext context, RepositoryAddress repository, string lfsPath, string query, CancellationToken cancellationToken)
    {
        var method = context.Request.Method;
        if (lfsPath == BatchPath && HttpMethods.IsPost(method))
        {
            return HandleBatchAsync(context, repository, cancellationToken);
        }

        if (GetObjectId(lfsPath) is { } oid)
        {
            if (HttpMethods.IsGet(method))
            {
                return HandleDownloadAsync(context, repository, oid, cancellationToken);
            }

            if (HttpMethods.IsPut(method))
            {
                return HandleUploadAsync(context, repository, oid, cancellationToken);
            }
        }

        // The locking API and anything else under the LFS API go to the upstream host unchanged.
        return ProxyAsync(context, repository.HostName, repository.GetUpstreamUri($"{LfsSegment}{lfsPath}", query), cancellationToken);
    }

    /// <summary>
    /// Handles a batch request. The request always goes to the upstream host, even when every object is cached,
    /// so the upstream host decides who may read or write each object.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="repository">The repository.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the response is written.</returns>
    private async Task HandleBatchAsync(HttpContext context, RepositoryAddress repository, CancellationToken cancellationToken)
    {
        var request = await ReadBatchRequestAsync(context.Request.Body, cancellationToken);
        if (ValidateBatchRequest(request) is { } problem)
        {
            await LfsResponses.WriteErrorAsync(context, problem.StatusCode, problem.Message, cancellationToken);
            return;
        }

        var upstream = await RequestUpstreamBatchAsync(context, repository, request!, cancellationToken);
        if (upstream?.Objects is null)
        {
            return;
        }

        var objectBase = $"{GetPublicBase(context.Request)}/{repository.HostName}/{repository.Path}{LfsSegment}{ObjectsPath}";
        var objects = new List<BatchResponseObject>(upstream.Objects.Count);
        foreach (var item in upstream.Objects)
        {
            objects.Add(RewriteObject(item, request!.Operation!, repository, objectBase));
        }

        var rewritten = new BatchResponse { Transfer = LfsProtocol.BasicTransfer, Objects = objects, HashAlgo = upstream.HashAlgo, AdditionalProperties = upstream.AdditionalProperties };
        await LfsResponses.WriteBatchAsync(context, rewritten, cancellationToken);
    }

    /// <summary>Sends a batch request to the upstream host, asking only for basic transfers.</summary>
    /// <param name="context">The client request.</param>
    /// <param name="repository">The repository.</param>
    /// <param name="request">The client's batch request.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The upstream response, or <see langword="null"/> when a response was already written to the client.</returns>
    private async Task<BatchResponse?> RequestUpstreamBatchAsync(HttpContext context, RepositoryAddress repository, BatchRequest request, CancellationToken cancellationToken)
    {
        var upstreamRequest = new BatchRequest
        {
            Operation = request.Operation,
            Transfers = [LfsProtocol.BasicTransfer],
            Ref = request.Ref,
            Objects = request.Objects,
            HashAlgo = request.HashAlgo,
            AdditionalProperties = request.AdditionalProperties,
        };

        using var message = new HttpRequestMessage(HttpMethod.Post, repository.GetUpstreamUri($"{LfsSegment}{BatchPath}", string.Empty));
        message.Content = JsonContent.Create(upstreamRequest, LfsJsonContext.Default.BatchRequest, new(LfsProtocol.MediaType));
        HttpForwarding.CopyRequestHeaders(context.Request.Headers, message, includeContentHeaders: false);

        using var response = await SendAsync(context, HttpForwarding.ProxyClientName, message, HttpCompletionOption.ResponseContentRead, repository.HostName, cancellationToken);
        if (response is null)
        {
            return null;
        }

        if (!response.IsSuccessStatusCode)
        {
            // Errors such as 401 with LFS-Authenticate, 403 and 429 with Retry-After reach the client as sent.
            await HttpForwarding.CopyResponseAsync(context, response, cancellationToken);
            return null;
        }

        BatchResponse? upstream;
        try
        {
            upstream = await response.Content.ReadFromJsonAsync(LfsJsonContext.Default.BatchResponse, cancellationToken);
        }
        catch (JsonException)
        {
            upstream = null;
        }

        if (upstream?.Objects is not null && upstream.Transfer is null or LfsProtocol.BasicTransfer)
        {
            return upstream;
        }

        await LfsResponses.WriteErrorAsync(context, StatusCodes.Status502BadGateway, "The upstream host returned a batch response this server cannot use.", cancellationToken);
        return null;
    }

    /// <summary>Points the transfer action of one batch object at this server. Other actions, such as verify, still go upstream.</summary>
    /// <param name="item">The upstream batch object.</param>
    /// <param name="operation">The batch operation.</param>
    /// <param name="repository">The repository.</param>
    /// <param name="objectBase">The address of this server's object endpoint, ending with a slash.</param>
    /// <returns>The batch object to send to the client.</returns>
    private BatchResponseObject RewriteObject(BatchResponseObject item, string operation, RepositoryAddress repository, string objectBase)
    {
        if (item.Actions is null || item.Error is not null || !LfsProtocol.IsValidObjectId(item.Oid))
        {
            return item;
        }

        var oid = item.Oid!;
        var actions = new Dictionary<string, BatchAction>(item.Actions.Count, StringComparer.Ordinal);
        foreach (var (name, action) in item.Actions)
        {
            if (name != operation || !Uri.TryCreate(action.Href, UriKind.Absolute, out var href))
            {
                actions[name] = action;
                continue;
            }

            var expiresAt = transfers.GetExpiry(action.ExpiresIn, action.ExpiresAt, options.Value.TransferLifetime);
            var header = action.Header ?? ReadOnlyDictionary<string, string>.Empty;
            var token = transfers.Add(new(name, repository, oid, item.Size, href, header), expiresAt);
            actions[name] = new BatchAction
            {
                Href = $"{objectBase}{oid}",
                Header = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [LfsProtocol.TransferTokenHeader] = token },
                ExpiresAt = expiresAt,
                AdditionalProperties = action.AdditionalProperties,
            };
        }

        return new BatchResponseObject { Oid = item.Oid, Size = item.Size, Authenticated = item.Authenticated, Actions = actions, AdditionalProperties = item.AdditionalProperties };
    }

    /// <summary>Serves an object from the cache, or fetches it from upstream and caches it while the client receives it.</summary>
    /// <param name="context">The request.</param>
    /// <param name="repository">The repository.</param>
    /// <param name="oid">The object ID.</param>
    /// <param name="cancellationToken">Cancels the transfer.</param>
    /// <returns>A task that completes when the response is written.</returns>
    private async Task HandleDownloadAsync(HttpContext context, RepositoryAddress repository, string oid, CancellationToken cancellationToken)
    {
        var transfer = transfers.Find(context.Request.Headers[LfsProtocol.TransferTokenHeader], LfsProtocol.DownloadOperation, repository, oid);
        if (transfer is null)
        {
            await LfsResponses.WriteErrorAsync(context, StatusCodes.Status404NotFound, "Request this object through the batch API first. The download link may have expired.", cancellationToken);
            return;
        }

        var cached = store.OpenRead(oid, transfer.Size);
        if (cached is not null)
        {
            Log.CacheHit(logger, oid);
            await TypedResults.Stream(cached, LfsProtocol.ObjectMediaType, enableRangeProcessing: true).ExecuteAsync(context);
            return;
        }

        Log.CacheMiss(logger, oid);
        using var message = new HttpRequestMessage(HttpMethod.Get, transfer.Href);
        AddActionHeaders(message, transfer.Header);
        using var response = await SendAsync(context, HttpForwarding.TransferClientName, message, HttpCompletionOption.ResponseHeadersRead, repository.HostName, cancellationToken);
        if (response is null)
        {
            return;
        }

        if (!response.IsSuccessStatusCode)
        {
            await HttpForwarding.CopyResponseAsync(context, response, cancellationToken);
            return;
        }

        await StreamAndStoreAsync(context, response, transfer, cancellationToken);
    }

    /// <summary>Sends an upstream object to the client and, when its hash and size check out, stores it.</summary>
    /// <param name="context">The client request.</param>
    /// <param name="response">The successful upstream response.</param>
    /// <param name="transfer">The approved transfer.</param>
    /// <param name="cancellationToken">Cancels the transfer.</param>
    /// <returns>A task that completes when the object is sent.</returns>
    private async Task StreamAndStoreAsync(HttpContext context, HttpResponseMessage response, PendingTransfer transfer, CancellationToken cancellationToken)
    {
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = LfsProtocol.ObjectMediaType;
        context.Response.ContentLength = transfer.Size;

        var oid = transfer.Oid;
        var file = store.CreateTemporaryFile();
        var stored = false;
        try
        {
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
            if (await VerifiedCopy.CopyAsync(source, context.Response.Body, file.Stream, oid, transfer.Size, cancellationToken) is { } verifiedOid)
            {
                store.Commit(file, verifiedOid);
                stored = true;
                Log.Stored(logger, oid, transfer.Size);
            }
            else
            {
                Log.ContentMismatch(logger, oid);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Log.TransferStopped(logger, oid);
        }
        catch (IOException)
        {
            Log.TransferStopped(logger, oid);
        }
        finally
        {
            if (!stored)
            {
                ObjectStore.Discard(file);
            }
        }
    }

    /// <summary>Checks an uploaded object, sends it upstream and caches it once the upstream host accepts it.</summary>
    /// <param name="context">The request.</param>
    /// <param name="repository">The repository.</param>
    /// <param name="oid">The object ID.</param>
    /// <param name="cancellationToken">Cancels the transfer.</param>
    /// <returns>A task that completes when the response is written.</returns>
    private async Task HandleUploadAsync(HttpContext context, RepositoryAddress repository, string oid, CancellationToken cancellationToken)
    {
        var transfer = transfers.Find(context.Request.Headers[LfsProtocol.TransferTokenHeader], LfsProtocol.UploadOperation, repository, oid);
        if (transfer is null)
        {
            await LfsResponses.WriteErrorAsync(context, StatusCodes.Status404NotFound, "Request this upload through the batch API first. The upload link may have expired.", cancellationToken);
            return;
        }

        // Objects can be far larger than the default request limit. The batch request fixed the exact size.
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = transfer.Size;
        }

        var file = store.CreateTemporaryFile();
        var stored = false;
        try
        {
            string? verifiedOid;
            try
            {
                verifiedOid = await VerifiedCopy.CopyAsync(context.Request.Body, file.Stream, null, oid, transfer.Size, cancellationToken);
            }
            catch (BadHttpRequestException)
            {
                verifiedOid = null;
            }

            if (verifiedOid is null)
            {
                await LfsResponses.WriteErrorAsync(context, StatusCodes.Status422UnprocessableEntity, "The uploaded contents do not match the object ID and size.", cancellationToken);
                return;
            }

            file.Stream.Position = 0;
            using var message = new HttpRequestMessage(HttpMethod.Put, transfer.Href);
            message.Content = new StreamContent(file.Stream, ObjectStore.BufferSize);
            message.Content.Headers.ContentType = new(LfsProtocol.ObjectMediaType);
            message.Content.Headers.ContentLength = transfer.Size;
            AddActionHeaders(message, transfer.Header);

            using var response = await SendAsync(context, HttpForwarding.TransferClientName, message, HttpCompletionOption.ResponseContentRead, repository.HostName, cancellationToken);
            if (response is null)
            {
                return;
            }

            if (!response.IsSuccessStatusCode)
            {
                await HttpForwarding.CopyResponseAsync(context, response, cancellationToken);
                return;
            }

            store.Commit(file, verifiedOid);
            stored = true;
            Log.Stored(logger, verifiedOid, transfer.Size);
            context.Response.StatusCode = StatusCodes.Status200OK;
        }
        finally
        {
            if (!stored)
            {
                ObjectStore.Discard(file);
            }
        }
    }

    /// <summary>Passes a request to the upstream host and copies the response back.</summary>
    /// <param name="context">The request.</param>
    /// <param name="hostName">The configured host name.</param>
    /// <param name="target">The upstream address.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the response is written.</returns>
    private async Task ProxyAsync(HttpContext context, string hostName, Uri target, CancellationToken cancellationToken)
    {
        // Git pushes can be far larger than the default request limit, so proxied requests use their own.
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = options.Value.MaxProxyRequestBodySize;
        }

        using var message = HttpForwarding.CreateForwardedRequest(context, target);
        using var response = await SendAsync(context, HttpForwarding.ProxyClientName, message, HttpCompletionOption.ResponseHeadersRead, hostName, cancellationToken);
        if (response is not null)
        {
            await HttpForwarding.CopyResponseAsync(context, response, cancellationToken);
        }
    }

    /// <summary>Sends a request upstream, writing a 502 response when the host cannot be reached.</summary>
    /// <param name="context">The client request.</param>
    /// <param name="clientName">The named HTTP client to use.</param>
    /// <param name="message">The upstream request.</param>
    /// <param name="completion">When the send completes.</param>
    /// <param name="hostName">The configured host name, for logging.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response, or <see langword="null"/> when an error response was written.</returns>
    private async Task<HttpResponseMessage?> SendAsync(
        HttpContext context,
        string clientName,
        HttpRequestMessage message,
        HttpCompletionOption completion,
        string hostName,
        CancellationToken cancellationToken)
    {
        try
        {
            return await clientFactory.CreateClient(clientName).SendAsync(message, completion, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            Log.UpstreamUnreachable(logger, ex, hostName);
            await LfsResponses.WriteErrorAsync(context, StatusCodes.Status502BadGateway, "The upstream host could not be reached.", cancellationToken);
            return null;
        }
    }

    /// <summary>Gets the address clients use to reach this server.</summary>
    /// <param name="request">The client request.</param>
    /// <returns>The address, without a trailing slash.</returns>
    private string GetPublicBase(HttpRequest request) =>
        options.Value.PublicUrl is { } url
            ? url.AbsoluteUri.TrimEnd('/')
            : $"{request.Scheme}://{request.Host}{request.PathBase}";
}
