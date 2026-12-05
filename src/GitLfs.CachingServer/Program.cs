// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using GitLfs.CachingServer;

await using var app = CachingServerApplication.Create(args);

await app.RunAsync();
