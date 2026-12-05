// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace GitLfs.CachingServer.Protocol;

/// <summary>Names and values from the Git LFS API specification.</summary>
internal static class LfsProtocol
{
    /// <summary>The media type of Git LFS API requests and responses.</summary>
    internal const string MediaType = "application/vnd.git-lfs+json";

    /// <summary>The media type of object contents.</summary>
    internal const string ObjectMediaType = "application/octet-stream";

    /// <summary>The batch operation that downloads objects.</summary>
    internal const string DownloadOperation = "download";

    /// <summary>The batch operation that uploads objects.</summary>
    internal const string UploadOperation = "upload";

    /// <summary>The only transfer adapter the server offers.</summary>
    internal const string BasicTransfer = "basic";

    /// <summary>The hash algorithm used for object IDs. The specification makes it the default.</summary>
    internal const string Sha256 = "sha256";

    /// <summary>The header carrying the token that ties an object transfer to an approved batch request.</summary>
    internal const string TransferTokenHeader = "X-Lfs-Cache-Token";

    /// <summary>The number of hexadecimal characters in a SHA-256 object ID.</summary>
    internal const int ObjectIdLength = 64;

    /// <summary>Checks that an object ID is a lower-case hexadecimal SHA-256 hash.</summary>
    /// <param name="oid">The object ID.</param>
    /// <returns><see langword="true"/> when the ID is valid.</returns>
    internal static bool IsValidObjectId(string? oid)
    {
        if (oid is null || oid.Length != ObjectIdLength)
        {
            return false;
        }

        foreach (var character in oid)
        {
            if (!char.IsAsciiHexDigitLower(character) && !char.IsAsciiDigit(character))
            {
                return false;
            }
        }

        return true;
    }
}
