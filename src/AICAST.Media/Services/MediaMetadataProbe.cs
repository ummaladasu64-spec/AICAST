using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using AICAST.Media.Contracts;
using AICAST.Media.Exceptions;
using AICAST.Media.Models;

namespace AICAST.Media.Services;

public sealed class MediaMetadataProbe(string? ffprobePath = null) : IMediaMetadataProbe
{
    private const int ProbeTimeoutSeconds = 15;
    private readonly string _ffprobePath =
        ffprobePath ?? Environment.GetEnvironmentVariable("AICAST_FFPROBE_PATH") ?? "ffprobe";

    public Task<MediaMetadata> ReadAsync(
        string filePath,
        MediaKind kind,
        CancellationToken cancellationToken = default) =>
        kind == MediaKind.Image
            ? Task.FromResult(ReadImageMetadata(filePath))
            : ReadVideoMetadataAsync(filePath, cancellationToken);

    private static MediaMetadata ReadImageMetadata(string filePath)
    {
        var extension = Path.GetExtension(filePath);
        using var stream = File.OpenRead(filePath);
        var dimensions = extension.Equals(".png", StringComparison.OrdinalIgnoreCase)
            ? ReadPngDimensions(stream)
            : ReadJpegDimensions(stream);

        if (dimensions is null)
        {
            throw new MediaValidationException("The image file is corrupt or uses an unsupported encoding.");
        }

        return new MediaMetadata(
            extension.TrimStart('.').ToUpperInvariant(),
            null,
            dimensions.Value.Width,
            dimensions.Value.Height,
            null,
            null);
    }

    private async Task<MediaMetadata> ReadVideoMetadataAsync(string filePath, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = _ffprobePath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("-v");
        startInfo.ArgumentList.Add("error");
        startInfo.ArgumentList.Add("-show_entries");
        startInfo.ArgumentList.Add("format=format_name,duration:stream=codec_type,width,height,avg_frame_rate");
        startInfo.ArgumentList.Add("-of");
        startInfo.ArgumentList.Add("json");
        startInfo.ArgumentList.Add(filePath);

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                return VideoMetadataUnavailable(filePath, "ffprobe could not be started.");
            }
        }
        catch (Win32Exception)
        {
            return VideoMetadataUnavailable(
                filePath,
                "ffprobe was not found. Install FFmpeg or set AICAST_FFPROBE_PATH to the ffprobe executable.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(ProbeTimeoutSeconds));

        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            var output = await outputTask.ConfigureAwait(false);
            var error = await errorTask.ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                return VideoMetadataUnavailable(filePath, string.IsNullOrWhiteSpace(error)
                    ? "ffprobe could not read this video."
                    : error.Trim());
            }

            return ParseVideoMetadata(filePath, output);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return VideoMetadataUnavailable(filePath, "ffprobe exceeded the 15-second metadata scan limit.");
        }
        finally
        {
            if (!process.HasExited)
            {
                TryStop(process);
            }
        }
    }

    private static MediaMetadata ParseVideoMetadata(string filePath, string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var format = root.TryGetProperty("format", out var formatElement)
                ? formatElement
                : default;
            var formatName = format.ValueKind == JsonValueKind.Object &&
                             format.TryGetProperty("format_name", out var formatNameElement)
                ? formatNameElement.GetString()?.Split(',')[0]
                : null;
            TimeSpan? duration = null;
            if (format.ValueKind == JsonValueKind.Object &&
                format.TryGetProperty("duration", out var durationElement) &&
                double.TryParse(durationElement.GetString(), CultureInfo.InvariantCulture, out var seconds) &&
                double.IsFinite(seconds) &&
                seconds >= 0 &&
                seconds <= TimeSpan.MaxValue.TotalSeconds)
            {
                duration = TimeSpan.FromSeconds(seconds);
            }

            JsonElement? videoStream = null;
            if (root.TryGetProperty("streams", out var streams) && streams.ValueKind == JsonValueKind.Array)
            {
                videoStream = streams.EnumerateArray()
                    .FirstOrDefault(stream =>
                        stream.TryGetProperty("codec_type", out var codecType) &&
                        codecType.GetString() == "video");
                if (videoStream.Value.ValueKind == JsonValueKind.Undefined)
                {
                    videoStream = null;
                }
            }

            var width = ReadPositiveInt(videoStream, "width");
            var height = ReadPositiveInt(videoStream, "height");
            var frameRate = ReadFrameRate(videoStream);
            var warning = videoStream is null
                ? "ffprobe found no video stream in this file."
                : null;

            return new MediaMetadata(
                string.IsNullOrWhiteSpace(formatName)
                    ? Path.GetExtension(filePath).TrimStart('.').ToUpperInvariant()
                    : formatName.ToUpperInvariant(),
                duration,
                width,
                height,
                frameRate,
                warning);
        }
        catch (JsonException)
        {
            return VideoMetadataUnavailable(filePath, "ffprobe returned invalid metadata.");
        }
    }

    private static MediaMetadata VideoMetadataUnavailable(string filePath, string warning) =>
        new(Path.GetExtension(filePath).TrimStart('.').ToUpperInvariant(), null, null, null, null, warning);

    private static int? ReadPositiveInt(JsonElement? element, string propertyName)
    {
        if (element is not { ValueKind: JsonValueKind.Object } value ||
            !value.TryGetProperty(propertyName, out var property) ||
            !property.TryGetInt32(out var result) ||
            result <= 0)
        {
            return null;
        }

        return result;
    }

    private static double? ReadFrameRate(JsonElement? element)
    {
        if (element is not { ValueKind: JsonValueKind.Object } value ||
            !value.TryGetProperty("avg_frame_rate", out var property))
        {
            return null;
        }

        var parts = property.GetString()?.Split('/');
        if (parts is not { Length: 2 } ||
            !double.TryParse(parts[0], CultureInfo.InvariantCulture, out var numerator) ||
            !double.TryParse(parts[1], CultureInfo.InvariantCulture, out var denominator) ||
            denominator <= 0)
        {
            return null;
        }

        var frameRate = numerator / denominator;
        return double.IsFinite(frameRate) && frameRate > 0 ? frameRate : null;
    }

    private static (int Width, int Height)? ReadPngDimensions(Stream stream)
    {
        Span<byte> header = stackalloc byte[24];
        if (stream.Length < 58 ||
            stream.Read(header) != header.Length ||
            !header[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
            BinaryPrimitives.ReadUInt32BigEndian(header[8..12]) != 13 ||
            !header[12..16].SequenceEqual("IHDR"u8))
        {
            return null;
        }

        var width = BinaryPrimitives.ReadInt32BigEndian(header[16..20]);
        var height = BinaryPrimitives.ReadInt32BigEndian(header[20..24]);
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        stream.Seek(33, SeekOrigin.Begin);
        var containsImageData = false;
        Span<byte> chunkHeader = stackalloc byte[8];
        while (stream.Position <= stream.Length - 12)
        {
            if (stream.Read(chunkHeader) != chunkHeader.Length)
            {
                return null;
            }

            var chunkLength = BinaryPrimitives.ReadUInt32BigEndian(chunkHeader[..4]);
            if (chunkLength > stream.Length - stream.Position - 4)
            {
                return null;
            }

            if (chunkHeader[4..8].SequenceEqual("IDAT"u8))
            {
                containsImageData |= chunkLength > 0;
            }
            else if (chunkHeader[4..8].SequenceEqual("IEND"u8))
            {
                return chunkLength == 0 && containsImageData && stream.Position + 4 == stream.Length
                    ? (width, height)
                    : null;
            }

            stream.Seek(chunkLength + 4, SeekOrigin.Current);
        }

        return null;
    }

    private static (int Width, int Height)? ReadJpegDimensions(Stream stream)
    {
        if (stream.Length < 4)
        {
            return null;
        }

        stream.Seek(-2, SeekOrigin.End);
        if (stream.ReadByte() != 0xFF || stream.ReadByte() != 0xD9)
        {
            return null;
        }

        stream.Seek(0, SeekOrigin.Begin);
        if (stream.ReadByte() != 0xFF || stream.ReadByte() != 0xD8)
        {
            return null;
        }

        Span<byte> lengthBytes = stackalloc byte[2];
        Span<byte> frameHeader = stackalloc byte[5];
        while (stream.Position < stream.Length)
        {
            if (stream.ReadByte() != 0xFF)
            {
                continue;
            }

            int marker;
            do
            {
                marker = stream.ReadByte();
            } while (marker == 0xFF);

            if (marker < 0 || marker is 0xD8 or 0xD9 or 0x01 || marker is >= 0xD0 and <= 0xD7)
            {
                continue;
            }

            if (stream.Read(lengthBytes) != lengthBytes.Length)
            {
                return null;
            }

            var segmentLength = BinaryPrimitives.ReadUInt16BigEndian(lengthBytes);
            if (segmentLength < 2)
            {
                return null;
            }

            if (marker is 0xC0 or 0xC1 or 0xC2 or 0xC3 or 0xC5 or 0xC6 or 0xC7 or 0xC9 or 0xCA or 0xCB or 0xCD or 0xCE or 0xCF)
            {
                if (stream.Read(frameHeader) != frameHeader.Length)
                {
                    return null;
                }

                var height = BinaryPrimitives.ReadUInt16BigEndian(frameHeader[1..3]);
                var width = BinaryPrimitives.ReadUInt16BigEndian(frameHeader[3..5]);
                return width > 0 && height > 0 ? (width, height) : null;
            }

            stream.Seek(segmentLength - 2, SeekOrigin.Current);
        }

        return null;
    }

    private static void TryStop(Process process)
    {
        if (process.HasExited)
        {
            return;
        }

        process.Kill(entireProcessTree: true);
    }
}
