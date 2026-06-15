using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;

namespace BaGetter.Core;

/// <summary>
/// Stores content on disk.
/// </summary>
public class FileStorageService : IStorageService
{
    private readonly string _storePath;
    private readonly int _copyBufferSize;

    public FileStorageService(
        IOptionsSnapshot<FileSystemStorageOptions> options,
        IOptionsSnapshot<StorageOptions> storageOptions)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(storageOptions);

        // Resolve relative path components ('.'/'..') and ensure there is a trailing slash.
        _storePath = Path.GetFullPath(options.Value.Path);
        if (!_storePath.EndsWith(Path.DirectorySeparatorChar.ToString()))
            _storePath += Path.DirectorySeparatorChar;

        _copyBufferSize = storageOptions.Value.CopyBufferSize > 0
            ? storageOptions.Value.CopyBufferSize
            : StreamExtensions.DefaultCopyBufferSize;
    }

    public Task<Stream> GetAsync(string path, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        path = GetFullPath(path);
        var content = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        return Task.FromResult<Stream>(content);
    }

    public Task<Uri> GetDownloadUriAsync(string path, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var result = new Uri(GetFullPath(path));

        return Task.FromResult(result);
    }

    public async Task<StoragePutResult> PutAsync(
        string path,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (string.IsNullOrEmpty(contentType)) throw new ArgumentException("Content type is required", nameof(contentType));

        cancellationToken.ThrowIfCancellationRequested();

        path = GetFullPath(path);

        // Ensure that the path exists.
        Directory.CreateDirectory(Path.GetDirectoryName(path));

        // Fast path: when the content is already buffered to a file (e.g. the
        // upload was streamed to a temporary file), rename it into place instead
        // of copying every byte a second time. This only works when the source
        // and destination are on the same volume and the OS allows renaming the
        // (still open) file; otherwise we transparently fall back to copying.
        if (content is FileStream sourceFile)
        {
            try
            {
                // Flush any buffered writes so the renamed file is complete.
                sourceFile.Flush();

                // File.Move without overwrite throws if the destination already
                // exists, matching the FileMode.CreateNew semantics below.
                File.Move(sourceFile.Name, path);
                return StoragePutResult.Success;
            }
            catch (IOException) when (File.Exists(path))
            {
                // The destination already exists: report conflict/already-exists
                // exactly like the copy path does.
                return CompareWithExisting(content, path);
            }
            catch (IOException)
            {
                // The rename was not possible (e.g. different volume, or the OS
                // forbids renaming the open file). Fall back to the copy path.
            }
            catch (UnauthorizedAccessException)
            {
                // Same as above: fall back to the copy path.
            }
        }

        try
        {
            using var fileStream = File.Open(path, FileMode.CreateNew);
            await content.CopyToAsync(fileStream, _copyBufferSize, cancellationToken);
            return StoragePutResult.Success;
        }
        catch (IOException) when (File.Exists(path))
        {
            return CompareWithExisting(content, path);
        }
    }

    private static StoragePutResult CompareWithExisting(Stream content, string path)
    {
        using var targetStream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        content.Position = 0;
        return content.Matches(targetStream)
            ? StoragePutResult.AlreadyExists
            : StoragePutResult.Conflict;
    }

    public Task DeleteAsync(string path, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            File.Delete(GetFullPath(path));
        }
        catch (DirectoryNotFoundException)
        {
        }

        return Task.CompletedTask;
    }

    private string GetFullPath(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            throw new ArgumentException("Path is required", nameof(path));
        }

        var fullPath = Path.GetFullPath(Path.Combine(_storePath, path));

        // Verify path is under the _storePath.
        if (!fullPath.StartsWith(_storePath, StringComparison.Ordinal) ||
            fullPath.Length == _storePath.Length)
        {
            throw new ArgumentException("Path resolves outside store path", nameof(path));
        }

        return fullPath;
    }
}
