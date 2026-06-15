namespace BaGetter.Core;

public class StorageOptions
{
    public string Type { get; set; }

    /// <summary>
    /// The buffer size, in bytes, used when buffering uploads to a temporary file
    /// and when writing content into the final storage location. A larger buffer
    /// reduces the number of read/write syscalls for very large packages.
    /// Defaults to <see cref="StreamExtensions.DefaultCopyBufferSize"/> (1 MiB).
    /// </summary>
    public int CopyBufferSize { get; set; } = StreamExtensions.DefaultCopyBufferSize;
}
