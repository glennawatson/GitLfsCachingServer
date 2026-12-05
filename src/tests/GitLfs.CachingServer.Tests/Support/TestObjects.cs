// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace GitLfs.CachingServer.Tests.Support;

/// <summary>Creates object contents and IDs for tests.</summary>
internal static class TestObjects
{
    /// <summary>Creates object contents from text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The contents.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte[] Contents(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>Gets the object ID of some contents.</summary>
    /// <param name="contents">The contents.</param>
    /// <returns>The lower-case SHA-256 object ID.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string ObjectId(byte[] contents) => Convert.ToHexStringLower(SHA256.HashData(contents));

    /// <summary>Returns a copy of the contents with the first byte changed.</summary>
    /// <param name="contents">The contents.</param>
    /// <returns>Contents of the same size that no longer match the object ID.</returns>
    internal static byte[] Corrupt(byte[] contents)
    {
        var copy = (byte[])contents.Clone();
        copy[0] ^= byte.MaxValue;
        return copy;
    }
}
