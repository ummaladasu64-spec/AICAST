using System.Buffers.Binary;
using AICAST.Media.Exceptions;
using AICAST.Media.Models;
using AICAST.Media.Services;
using Xunit;

namespace AICAST.UnitTests;

public sealed class MediaMetadataProbeTests
{
    [Fact]
    public async Task ReadsPngDimensionsAndFormat()
    {
        using var file = new TemporaryFile(".png", CreatePngFixture(1920, 1080));
        var probe = new MediaMetadataProbe();

        var metadata = await probe.ReadAsync(file.Path, MediaKind.Image);

        Assert.Equal("PNG", metadata.Format);
        Assert.Equal(1920, metadata.Width);
        Assert.Equal(1080, metadata.Height);
        Assert.Null(metadata.Duration);
    }

    [Fact]
    public async Task RejectsCorruptImageHeader()
    {
        using var file = new TemporaryFile(".png", [0, 1, 2, 3]);
        var probe = new MediaMetadataProbe();

        await Assert.ThrowsAsync<MediaValidationException>(() =>
            probe.ReadAsync(file.Path, MediaKind.Image));
    }

    [Fact]
    public async Task RejectsTruncatedPngWithoutImageDataAndEndMarker()
    {
        using var file = new TemporaryFile(".png", CreatePngFixture(320, 180)[..24]);
        var probe = new MediaMetadataProbe();

        await Assert.ThrowsAsync<MediaValidationException>(() =>
            probe.ReadAsync(file.Path, MediaKind.Image));
    }

    [Fact]
    public async Task VideoWithoutFfprobeIsImportedWithClearMetadataWarning()
    {
        using var file = new TemporaryFile(".mp4", [0, 1, 2]);
        var probe = new MediaMetadataProbe(System.IO.Path.Combine(file.DirectoryPath, "ffprobe-not-installed"));

        var metadata = await probe.ReadAsync(file.Path, MediaKind.Video);

        Assert.Null(metadata.Duration);
        Assert.NotNull(metadata.Warning);
        Assert.Contains("ffprobe", metadata.Warning, StringComparison.OrdinalIgnoreCase);
    }

    private static byte[] CreatePngFixture(int width, int height)
    {
        var header = new byte[58];
        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }.CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8, 4), 13);
        "IHDR"u8.CopyTo(header.AsSpan(12, 4));
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(16, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(20, 4), height);
        header[24] = 8;
        header[25] = 6;
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(33, 4), 1);
        "IDAT"u8.CopyTo(header.AsSpan(37, 4));
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(46, 4), 0);
        "IEND"u8.CopyTo(header.AsSpan(50, 4));
        return header;
    }

    private sealed class TemporaryFile : IDisposable
    {
        public string DirectoryPath { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            $"aicast-probe-tests-{Guid.NewGuid():N}");

        public string Path { get; private set; } = string.Empty;

        public TemporaryFile(string extension, byte[] contents)
        {
            Directory.CreateDirectory(DirectoryPath);
            Path = System.IO.Path.Combine(DirectoryPath, $"fixture{extension}");
            File.WriteAllBytes(Path, contents);
        }

        public void Dispose()
        {
            if (Directory.Exists(DirectoryPath))
            {
                Directory.Delete(DirectoryPath, recursive: true);
            }
        }

    }
}
