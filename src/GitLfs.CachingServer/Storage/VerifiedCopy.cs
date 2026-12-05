// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Security.Cryptography;

namespace GitLfs.CachingServer.Storage;

/// <summary>Copies object contents while checking them against the object ID and size.</summary>
internal static class VerifiedCopy
{
    /// <summary>
    /// Copies a stream to one or two destinations while hashing it. The copy stops as soon as more bytes
    /// arrive than the object size allows.
    /// </summary>
    /// <param name="source">The stream to read.</param>
    /// <param name="destination">The first destination.</param>
    /// <param name="secondDestination">An optional second destination.</param>
    /// <param name="oid">The expected SHA-256 object ID.</param>
    /// <param name="size">The expected size in bytes.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>
    /// The object ID computed from the contents when they match the expected ID and size, otherwise <see langword="null"/>.
    /// Callers store the object under this computed ID, never under a name taken from the request.
    /// </returns>
    internal static async Task<string?> CopyAsync(
        Stream source,
        Stream destination,
        Stream? secondDestination,
        string oid,
        long size,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(ObjectStore.BufferSize);
        try
        {
            long total = 0;
            int read;
            while ((read = await source.ReadAsync(buffer.AsMemory(0, ObjectStore.BufferSize), cancellationToken)) > 0)
            {
                total += read;
                if (total > size)
                {
                    return null;
                }

                var chunk = buffer.AsMemory(0, read);
                hash.AppendData(chunk.Span);
                await destination.WriteAsync(chunk, cancellationToken);
                if (secondDestination is not null)
                {
                    await secondDestination.WriteAsync(chunk, cancellationToken);
                }
            }

            var computed = Convert.ToHexStringLower(hash.GetHashAndReset());
            return total == size && string.Equals(computed, oid, StringComparison.Ordinal) ? computed : null;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
