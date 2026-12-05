// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace GitLfs.CachingServer.Protocol;

/// <summary>Writes Git LFS API responses.</summary>
internal static class LfsResponses
{
    /// <summary>Writes an error response in the Git LFS format.</summary>
    /// <param name="context">The request.</param>
    /// <param name="statusCode">The HTTP status code.</param>
    /// <param name="message">The message shown to the user.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes when the response is written.</returns>
    internal static async Task WriteErrorAsync(HttpContext context, int statusCode, string message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = LfsProtocol.MediaType;
        var error = new LfsError { Message = message, RequestId = context.TraceIdentifier };
        await JsonSerializer.SerializeAsync(context.Response.Body, error, LfsJsonContext.Default.LfsError, cancellationToken);
    }

    /// <summary>Writes a successful batch response.</summary>
    /// <param name="context">The request.</param>
    /// <param name="response">The batch response.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes when the response is written.</returns>
    internal static async Task WriteBatchAsync(HttpContext context, BatchResponse response, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = LfsProtocol.MediaType;
        await JsonSerializer.SerializeAsync(context.Response.Body, response, LfsJsonContext.Default.BatchResponse, cancellationToken);
    }
}
