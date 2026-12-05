// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using GitLfs.CachingServer.Configuration;
using GitLfs.CachingServer.Protocol;
using Microsoft.Extensions.Options;

namespace GitLfs.CachingServer.Storage;

/// <summary>
/// Stores object contents on disk by object ID. Objects are written to a temporary file first and moved into
/// place only after their hash and size are checked, so a reader never sees a partial or wrong object.
/// </summary>
internal sealed class ObjectStore
{
    /// <summary>The buffer size for object file reads and writes.</summary>
    internal const int BufferSize = 81_920;

    /// <summary>Where the first folder level ends in an object ID.</summary>
    private const int FirstFolderEnd = 2;

    /// <summary>Where the second folder level ends in an object ID.</summary>
    private const int SecondFolderEnd = 4;

    /// <summary>The folder that holds complete objects.</summary>
    private readonly string _objectsDirectory;

    /// <summary>The folder that holds objects while they are written.</summary>
    private readonly string _temporaryDirectory;

    /// <summary>Initializes a new instance of the <see cref="ObjectStore"/> class.</summary>
    /// <param name="options">The server settings.</param>
    /// <param name="environment">The host environment, used to resolve a relative cache folder.</param>
    public ObjectStore(IOptions<CachingServerOptions> options, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);

        var root = Path.GetFullPath(options.Value.CacheDirectory, environment.ContentRootPath);
        _objectsDirectory = Path.Combine(root, "objects");
        _temporaryDirectory = Path.Combine(root, "tmp");

        // Files left in the temporary folder belong to transfers that stopped when the server did.
        if (Directory.Exists(_temporaryDirectory))
        {
            Directory.Delete(_temporaryDirectory, recursive: true);
        }

        _ = Directory.CreateDirectory(_objectsDirectory);
        _ = Directory.CreateDirectory(_temporaryDirectory);
    }

    /// <summary>Deletes a temporary file that will not be stored.</summary>
    /// <param name="file">The temporary file.</param>
    internal static void Discard(TemporaryObjectFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        file.Stream.Dispose();
        File.Delete(file.Path);
    }

    /// <summary>Opens a cached object for reading.</summary>
    /// <param name="oid">The object ID.</param>
    /// <param name="size">The expected size of the object.</param>
    /// <returns>A stream over the object, or <see langword="null"/> when it is not cached.</returns>
    internal FileStream? OpenRead(string oid, long size)
    {
        var path = GetObjectPath(oid);
        try
        {
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, BufferSize, useAsync: true);
            if (stream.Length == size)
            {
                return stream;
            }

            stream.Dispose();
            return null;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Checks whether an object is cached with the expected size.</summary>
    /// <param name="oid">The object ID.</param>
    /// <param name="size">The expected size.</param>
    /// <returns><see langword="true"/> when the object is cached.</returns>
    internal bool Contains(string oid, long size)
    {
        var file = new FileInfo(GetObjectPath(oid));
        return file.Exists && file.Length == size;
    }

    /// <summary>Creates a temporary file for an object that is being written.</summary>
    /// <returns>The temporary file.</returns>
    internal TemporaryObjectFile CreateTemporaryFile()
    {
        var path = Path.Combine(_temporaryDirectory, Guid.NewGuid().ToString("N"));
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, BufferSize, useAsync: true);
        return new(path, stream);
    }

    /// <summary>Moves a checked temporary file into the store.</summary>
    /// <param name="file">The temporary file. It is closed by this call.</param>
    /// <param name="oid">The object ID the contents hash to.</param>
    internal void Commit(TemporaryObjectFile file, string oid)
    {
        ArgumentNullException.ThrowIfNull(file);

        file.Stream.Dispose();
        var path = GetObjectPath(oid);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            File.Move(file.Path, path, overwrite: false);
        }
        catch (IOException) when (File.Exists(path))
        {
            // Another transfer stored the same object first. Both copies have the same contents.
            File.Delete(file.Path);
        }
    }

    /// <summary>Gets the path of a stored object.</summary>
    /// <param name="oid">The object ID.</param>
    /// <returns>The path, split into two folder levels so no folder grows too large.</returns>
    /// <exception cref="ArgumentException">The object ID is not a lower-case SHA-256 hash.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private string GetObjectPath(string oid)
    {
        // Callers validate the ID, but the file name comes from a request, so check again before touching the disk.
        if (!LfsProtocol.IsValidObjectId(oid))
        {
            throw new ArgumentException("The object ID must be a lower-case SHA-256 hash.", nameof(oid));
        }

        var name = Path.GetFileName(oid);
        return Path.Combine(_objectsDirectory, name[..FirstFolderEnd], name[FirstFolderEnd..SecondFolderEnd], name);
    }
}
