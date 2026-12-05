// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using GitLfs.CachingServer.Protocol;

namespace GitLfs.CachingServer.Forwarding;

/// <summary>Copies requests to an upstream host and copies the responses back.</summary>
internal static class HttpForwarding
{
    /// <summary>The named client for API and Git requests, which passes redirects back to the client.</summary>
    internal const string ProxyClientName = "upstream-proxy";

    /// <summary>The named client for object transfers, which follows redirects to storage services.</summary>
    internal const string TransferClientName = "upstream-transfer";

    /// <summary>Checks whether a header is about one connection and must not be forwarded.</summary>
    /// <param name="name">The header name.</param>
    /// <returns><see langword="true"/> when the header must not be forwarded.</returns>
    internal static bool IsHopByHopHeader(string name) =>
        name.Equals("Connection", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Keep-Alive", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Proxy-Authenticate", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Proxy-Authorization", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Proxy-Connection", StringComparison.OrdinalIgnoreCase)
        || name.Equals("TE", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Trailer", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Upgrade", StringComparison.OrdinalIgnoreCase);

    /// <summary>Creates an upstream request with the client's headers and, when it has one, its body.</summary>
    /// <param name="context">The client request.</param>
    /// <param name="target">The upstream address.</param>
    /// <returns>The upstream request.</returns>
    internal static HttpRequestMessage CreateForwardedRequest(HttpContext context, Uri target)
    {
        ArgumentNullException.ThrowIfNull(context);

        var request = context.Request;
        var message = new HttpRequestMessage(HttpMethod.Parse(request.Method), target);
        if (request.ContentLength > 0 || request.Headers.TransferEncoding.Count > 0)
        {
            message.Content = new StreamContent(request.Body);
        }

        CopyRequestHeaders(request.Headers, message, includeContentHeaders: true);
        return message;
    }

    /// <summary>Copies the client's headers to an upstream request, leaving out headers that only apply to this server.</summary>
    /// <param name="headers">The client headers.</param>
    /// <param name="message">The upstream request.</param>
    /// <param name="includeContentHeaders">Whether to copy headers that describe the body, such as <c>Content-Type</c>.</param>
    internal static void CopyRequestHeaders(IHeaderDictionary headers, HttpRequestMessage message, bool includeContentHeaders)
    {
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(message);

        foreach (var (name, values) in headers)
        {
            if (IsHopByHopHeader(name)
                || name.Equals("Host", StringComparison.OrdinalIgnoreCase)
                || name.Equals(LfsProtocol.TransferTokenHeader, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var array = values.ToArray();
            if (!message.Headers.TryAddWithoutValidation(name, array) && includeContentHeaders)
            {
                _ = message.Content?.Headers.TryAddWithoutValidation(name, array);
            }
        }
    }

    /// <summary>Copies an upstream response, including its body, to the client.</summary>
    /// <param name="context">The client request.</param>
    /// <param name="response">The upstream response.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>A task that completes when the body is copied.</returns>
    internal static async Task CopyResponseAsync(HttpContext context, HttpResponseMessage response, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(response);

        context.Response.StatusCode = (int)response.StatusCode;
        CopyResponseHeaders(response.Headers, context.Response.Headers);
        CopyResponseHeaders(response.Content.Headers, context.Response.Headers);
        await response.Content.CopyToAsync(context.Response.Body, cancellationToken);
    }

    /// <summary>Copies upstream response headers to the client response.</summary>
    /// <param name="source">The upstream headers.</param>
    /// <param name="target">The client response headers.</param>
    private static void CopyResponseHeaders(System.Net.Http.Headers.HttpHeaders source, IHeaderDictionary target)
    {
        foreach (var (name, values) in source)
        {
            if (!IsHopByHopHeader(name))
            {
                target[name] = new([.. values]);
            }
        }
    }
}
