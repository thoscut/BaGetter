using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace BaGetter.Core;

public static class StreamExtensions
{
    /// <summary>
    /// The default buffer size used when copying streams. A larger buffer than
    /// the framework default (80 KB) reduces the number of read/write syscalls
    /// when buffering very large packages.
    /// </summary>
    public const int DefaultCopyBufferSize = 1024 * 1024;

    /// <summary>
    /// Copies a stream to a file, and returns that file as a stream. The underlying file will be
    /// deleted when the resulting stream is disposed.
    /// </summary>
    /// <param name="original">The stream to be copied, at its current position.</param>
    /// <param name="bufferSize">
    /// The buffer size, in bytes, used while copying. Values less than or equal to zero
    /// fall back to <see cref="DefaultCopyBufferSize"/>.
    /// </param>
    /// <param name="cancellationToken"></param>
    /// <returns>The copied stream, with its position reset to the beginning.</returns>
    public static async Task<FileStream> AsTemporaryFileStreamAsync(
        this Stream original,
        int bufferSize = DefaultCopyBufferSize,
        CancellationToken cancellationToken = default)
    {
        if (bufferSize <= 0)
        {
            bufferSize = DefaultCopyBufferSize;
        }

        // Allow the file to be shared for reading. When the temporary file is
        // later renamed into its final storage location (see FileStorageService),
        // this handle may still be open; FileShare.Read ensures the stored file
        // can be read by other handles instead of being exclusively locked.
        var result = new FileStream(
            Path.GetTempFileName(),
            FileMode.Create,
            FileAccess.ReadWrite,
            FileShare.Read,
            bufferSize,
            FileOptions.DeleteOnClose);

        try
        {
            await original.CopyToAsync(result, bufferSize, cancellationToken);
            result.Position = 0;
        }
        catch (Exception)
        {
            result.Dispose();
            throw;
        }

        return result;
    }

    public static bool Matches(this Stream content, Stream target)
    {
        using var sha256 = SHA256.Create();
        var contentHash = sha256.ComputeHash(content);
        var targetHash = sha256.ComputeHash(target);

        return contentHash.SequenceEqual(targetHash);
    }
}
