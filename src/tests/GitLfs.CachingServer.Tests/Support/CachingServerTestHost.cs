// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net.Http.Json;
using GitLfs.CachingServer.Forwarding;
using GitLfs.CachingServer.Protocol;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace GitLfs.CachingServer.Tests.Support;

/// <summary>Runs the caching server in memory in front of a <see cref="FakeLfsHost"/>, with its own cache folder.</summary>
internal sealed class CachingServerTestHost : IAsyncDisposable
{
    /// <summary>The configured name of the fake host.</summary>
    internal const string HostName = "upstream";

    /// <summary>The repository path used by the tests.</summary>
    internal const string RepositoryPath = "owner/repo.git";

    /// <summary>The address of the repository's LFS API on the caching server.</summary>
    internal const string LfsBase = $"/{HostName}/{RepositoryPath}/info/lfs";

    /// <summary>The running server.</summary>
    private readonly WebApplication _app;

    /// <summary>The cache folder, deleted when the host is disposed.</summary>
    private readonly string _cacheDirectory;

    /// <summary>Initializes a new instance of the <see cref="CachingServerTestHost"/> class.</summary>
    /// <param name="app">The running server.</param>
    /// <param name="cacheDirectory">The cache folder.</param>
    /// <param name="upstream">The fake upstream host.</param>
    private CachingServerTestHost(WebApplication app, string cacheDirectory, FakeLfsHost upstream)
    {
        _app = app;
        _cacheDirectory = cacheDirectory;
        Upstream = upstream;
        Client = app.GetTestClient();
    }

    /// <summary>Gets the fake upstream host.</summary>
    internal FakeLfsHost Upstream { get; }

    /// <summary>Gets a client for the caching server.</summary>
    internal HttpClient Client { get; }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
        if (Directory.Exists(_cacheDirectory))
        {
            Directory.Delete(_cacheDirectory, recursive: true);
        }
    }

    /// <summary>Starts a caching server in front of a new fake host.</summary>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>The running host.</returns>
    internal static async Task<CachingServerTestHost> StartAsync(CancellationToken cancellationToken)
    {
        var upstream = new FakeLfsHost();
        var cacheDirectory = Path.Combine(Path.GetTempPath(), $"gitlfs-cache-tests-{Guid.NewGuid():N}");
        string[] args =
        [
            $"--CachingServer:CacheDirectory={cacheDirectory}",
            $"--CachingServer:Hosts:{HostName}:Url={FakeLfsHost.HostUrl}",
        ];

        var app = CachingServerApplication.Create(args, builder =>
        {
            _ = builder.WebHost.UseTestServer();
            _ = builder.Services.AddHttpClient(HttpForwarding.ProxyClientName).ConfigurePrimaryHttpMessageHandler(() => upstream);
            _ = builder.Services.AddHttpClient(HttpForwarding.TransferClientName).ConfigurePrimaryHttpMessageHandler(() => upstream);
        });

        await app.StartAsync(cancellationToken);
        return new(app, cacheDirectory, upstream);
    }

    /// <summary>Sends a batch request for objects.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="objects">The objects as ID and size pairs.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response.</returns>
    internal async Task<HttpResponseMessage> SendBatchAsync(string operation, IReadOnlyList<(string Oid, long Size)> objects, CancellationToken cancellationToken)
    {
        var pointers = new List<LfsObjectPointer>(objects.Count);
        foreach (var (oid, size) in objects)
        {
            pointers.Add(new() { Oid = oid, Size = size });
        }

        var request = new BatchRequest { Operation = operation, Transfers = ["basic"], Objects = pointers, Ref = new() { Name = "refs/heads/main" } };
        return await SendBatchAsync(request, cancellationToken);
    }

    /// <summary>Sends a batch request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response.</returns>
    internal async Task<HttpResponseMessage> SendBatchAsync(BatchRequest request, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, $"{LfsBase}/objects/batch");
        message.Content = JsonContent.Create(request, LfsJsonContext.Default.BatchRequest, new(LfsProtocol.MediaType));
        message.Headers.Accept.Add(new(LfsProtocol.MediaType));
        message.Headers.Authorization = new("Basic", "dXNlcjpwYXNz");
        return await Client.SendAsync(message, cancellationToken);
    }

    /// <summary>Sends a batch request and reads the single object in the response.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="oid">The object ID.</param>
    /// <param name="size">The object size.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The batch object.</returns>
    internal async Task<BatchResponseObject> BatchSingleAsync(string operation, string oid, long size, CancellationToken cancellationToken)
    {
        using var response = await SendBatchAsync(operation, [(oid, size)], cancellationToken);
        _ = response.EnsureSuccessStatusCode();
        var batch = await response.Content.ReadFromJsonAsync(LfsJsonContext.Default.BatchResponse, cancellationToken);
        return batch!.Objects![0];
    }

    /// <summary>Follows a transfer action from a batch response.</summary>
    /// <param name="action">The action.</param>
    /// <param name="method">The HTTP method.</param>
    /// <param name="body">The upload body, or <see langword="null"/> for a download.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response.</returns>
    internal async Task<HttpResponseMessage> FollowAsync(BatchAction action, HttpMethod method, byte[]? body, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(method, action.Href);
        if (body is not null)
        {
            message.Content = new ByteArrayContent(body);
        }

        foreach (var (name, value) in action.Header!)
        {
            _ = message.Headers.TryAddWithoutValidation(name, value);
        }

        return await Client.SendAsync(message, cancellationToken);
    }
}
