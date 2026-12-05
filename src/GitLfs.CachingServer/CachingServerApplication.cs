// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using GitLfs.CachingServer.Configuration;
using GitLfs.CachingServer.Forwarding;
using GitLfs.CachingServer.Storage;
using GitLfs.CachingServer.Transfers;

namespace GitLfs.CachingServer;

/// <summary>Builds the caching server.</summary>
internal static class CachingServerApplication
{
    /// <summary>The route that receives every request for a configured host.</summary>
    private const string HostRoute = "/{host}/{**rest}";

    /// <summary>Builds the server.</summary>
    /// <param name="args">The command line arguments.</param>
    /// <param name="configure">Changes the builder before the server is built, for example to use a test server.</param>
    /// <returns>The server, ready to run.</returns>
    internal static WebApplication Create(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateSlimBuilder(args);

        _ = builder.Services.AddOptions<CachingServerOptions>()
            .Bind(builder.Configuration.GetSection(CachingServerOptions.SectionName))
            .Validate(static options => options.Hosts.Count > 0, "Configure at least one host under CachingServer:Hosts.")
            .Validate(static options => AreValidHosts(options.Hosts), "Each host under CachingServer:Hosts needs an absolute http or https Url.")
            .ValidateOnStart();

        _ = builder.Services
            .AddMemoryCache()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<ObjectStore>()
            .AddSingleton<PendingTransferStore>()
            .AddSingleton<LfsRequestHandler>()
            .AddHealthChecks();

        // Git and API requests pass redirects and compressed bodies back to the client unchanged.
        _ = builder.Services.AddHttpClient(HttpForwarding.ProxyClientName)
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.None, UseCookies = false })
            .ConfigureHttpClient(static client => client.Timeout = Timeout.InfiniteTimeSpan);

        // Object transfers may be redirected to a storage service. The handler drops credentials on redirect.
        _ = builder.Services.AddHttpClient(HttpForwarding.TransferClientName)
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler { AllowAutoRedirect = true, AutomaticDecompression = DecompressionMethods.None, UseCookies = false })
            .ConfigureHttpClient(static client => client.Timeout = Timeout.InfiniteTimeSpan);

        configure?.Invoke(builder);

        var app = builder.Build();
        _ = app.MapHealthChecks("/healthz");
        _ = app.Map(HostRoute, static context => context.RequestServices.GetRequiredService<LfsRequestHandler>().HandleAsync(context));
        return app;
    }

    /// <summary>Checks that every configured host has an absolute web address.</summary>
    /// <param name="hosts">The configured hosts.</param>
    /// <returns><see langword="true"/> when every host is valid.</returns>
    private static bool AreValidHosts(Dictionary<string, UpstreamHostOptions> hosts)
    {
        foreach (var (_, host) in hosts)
        {
            if (host.Url is not { IsAbsoluteUri: true } url || (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
            {
                return false;
            }
        }

        return true;
    }
}
