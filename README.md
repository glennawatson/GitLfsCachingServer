# GitLfsCachingServer

A caching proxy for Git LFS. It sits between your team and a Git host such as GitHub, and keeps a copy of every LFS object that passes through it. The second person to fetch a file gets it from the cache, so you use less bandwidth and less of your host's LFS quota.

The server is a small ASP.NET Core app built with minimal APIs. It runs on .NET 10 and .NET 11 on Linux, Windows and macOS, and the container image is a Native AOT build for .NET 11.

## Run the server

The container image listens on port 8080 and keeps its cache in `/data`. Name each Git host you want to reach through the cache.

```sh
docker build -t gitlfs-cachingserver .
docker run -d -p 8080:8080 -v lfs-cache:/data \
  -e CachingServer__Hosts__github__Url=https://github.com/ \
  gitlfs-cachingserver
```

`http://localhost:8080/healthz` returns `Healthy` once the server is ready.

To run from source instead:

```sh
cd src
dotnet run --project GitLfs.CachingServer -f net11.0
```

## Point Git at the cache

The first segment of every URL is a host name from the configuration. The rest is the repository path on that host.

To send only LFS traffic through the cache and keep Git itself talking to the host, set the LFS URL for the repository:

```sh
git config lfs.url http://cache.example.com:8080/github/owner/repo.git/info/lfs
```

To send everything through the cache, clone through it. The server passes Git's own requests to the host unchanged.

```sh
git clone http://cache.example.com:8080/github/owner/repo.git
```

Use the same credentials you use with the host. The server passes your `Authorization` header to the host and stores no credentials of its own.

## Configure hosts and the cache

Settings live in the `CachingServer` section of `appsettings.json`. Environment variables override them, using `__` between levels.

```json
{
  "CachingServer": {
    "CacheDirectory": "cache",
    "TransferLifetime": "01:00:00",
    "Hosts": {
      "github": { "Url": "https://github.com/" },
      "work": { "Url": "https://git.example.com/" }
    }
  }
}
```

| Setting | Default | Meaning |
|---|---|---|
| `Hosts:<name>:Url` | none | The base address of a Git host. Needs at least one. |
| `CacheDirectory` | `cache` | Where cached objects are kept. A relative path is relative to the app. |
| `TransferLifetime` | 1 hour | The longest time a download or upload link from the server stays valid. A shorter expiry from the host wins. |
| `PublicUrl` | the request address | The address clients use, when the server sits behind a reverse proxy. |
| `MaxProxyRequestBodySize` | 4 GiB | The largest request body passed through to a host, such as a Git push. |

The server checks the settings when it starts, and stops with a message if no host is configured or a host URL is not an absolute `http` or `https` address.

## How caching works

1. Git LFS sends a batch request to the server. The server always forwards it to the host, even when every object is already cached. The host decides who may read or write each object.
2. For each object the host approves, the server replaces the host's link with a link to itself and a token for that object. The host's own link and headers never reach the client.
3. When the client downloads an object, the server sends it from the cache if it has it. Otherwise it fetches it from the host and sends it to the client while it writes it to disk.
4. The server hashes every object as it arrives. An object is stored only when its SHA-256 hash and size match its object ID, so the cache never holds a partial or wrong file.
5. Uploads are checked the same way, sent to the host, and stored once the host accepts them. The next download of that object comes from the cache.

A token works only for the object, operation and repository it was issued for, and only until it expires.

## Git LFS API support

The server follows the [Git LFS API specification](https://github.com/git-lfs/git-lfs/tree/main/docs/api).

- **Batch API:** `download` and `upload` operations, the `ref` member, `hash_algo`, per-object errors, `authenticated`, and `expires_in` and `expires_at` on actions. Members the server does not use pass through unchanged.
- **Basic transfers:** downloads, uploads and `verify` actions. Verify requests go straight to the host. Downloads served from the cache support `Range` requests.
- **Hash algorithms:** SHA-256. Any other `hash_algo` gets `409 Conflict`, as the specification requires.
- **Errors:** host responses such as `401` with `LFS-Authenticate`, `403`, `404`, `422` and `429` with `Retry-After` reach the client as the host sent them. Errors from the server itself use the `application/vnd.git-lfs+json` error format.
- **File locking API:** `/locks`, `/locks/verify` and `/locks/{id}/unlock` pass through to the host.
- **Storage redirects:** download and upload links that redirect to a storage service are followed, and credentials are dropped on the redirect.

## Limits

- Only the `basic` transfer adapter is offered. A client that does not accept it gets `422`.
- SSH remotes are not proxied. Use HTTPS URLs with the server.
- Transfer tokens are held in memory, so run one server per cache folder. Tokens issued before a restart stop working, so run the Git LFS command again.
- The cache grows until you remove files. Objects are stored under `objects/` by object ID, and any of them can be deleted while the server runs.

## Build and test

Use the .NET 11 SDK with the .NET 10 runtime to build and test both target frameworks.

```sh
cd src
dotnet build GitLfsCachingServer.slnx -c Release
dotnet test --project tests/GitLfs.CachingServer.Tests/GitLfs.CachingServer.Tests.csproj -c Release
```

The tests run the server in memory in front of a fake Git host, so they need no network.

To build the Native AOT binary without a container:

```sh
dotnet publish src/GitLfs.CachingServer -c Release -f net11.0 -r linux-x64
```

To report a bug, request a feature or submit a pull request, see the [contributor guide](CONTRIBUTING.md).

## Licence

GitLfsCachingServer is [MIT licensed](https://github.com/glennawatson/GitLfsCachingServer/blob/main/LICENSE).

See [GitHub releases](https://github.com/glennawatson/GitLfsCachingServer/releases) for version notes and source commits.
