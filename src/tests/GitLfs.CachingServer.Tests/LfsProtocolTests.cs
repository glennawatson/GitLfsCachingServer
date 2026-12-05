// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using GitLfs.CachingServer.Protocol;

namespace GitLfs.CachingServer.Tests;

/// <summary>Tests for <see cref="LfsProtocol"/>.</summary>
public class LfsProtocolTests
{
    /// <summary>Object IDs must be 64 lower-case hexadecimal characters.</summary>
    /// <param name="oid">The candidate ID.</param>
    /// <param name="expected">Whether the ID is valid.</param>
    /// <returns>A task that completes when the test is done.</returns>
    [Test]
    [Arguments("4d7a214614ab2935c943f9e0ff69d22eadbb8f32b1258daaa5e2ca24d17e2393", true)]
    [Arguments("4D7A214614AB2935C943F9E0FF69D22EADBB8F32B1258DAAA5E2CA24D17E2393", false)]
    [Arguments("4d7a214614ab2935c943f9e0ff69d22eadbb8f32b1258daaa5e2ca24d17e239", false)]
    [Arguments("../../../../../../../../../../../../../../../../../../etc/passwd", false)]
    [Arguments("", false)]
    [Arguments(null, false)]
    public async Task IsValidObjectId_AcceptsOnlySha256Hex(string? oid, bool expected) =>
        await Assert.That(LfsProtocol.IsValidObjectId(oid)).IsEqualTo(expected);
}
