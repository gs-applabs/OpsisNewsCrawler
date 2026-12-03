using System.Text;
using System.Text.Json;

namespace OpsisNewsCrawler.Core;

/// <summary>Bound bytes actually read, not only a file length observed before opening.
/// A concurrently enlarged file cannot cause an unbounded allocation.</summary>
public static class BoundedLocalFile
{
    public static byte[]? Read(string path, int maxBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        return Read(stream, maxBytes);
    }

    public static string? ReadText(string path, int maxBytes)
    {
        var bytes = Read(path, maxBytes);
        if (bytes is null) return null;
        using var reader = new StreamReader(new MemoryStream(bytes, writable: false), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <summary>Same bound for persisted JSON, with UTF-8 and BOM-based legacy encoding support.
    /// Oversized input is an explicit load failure, never an empty/default successful read.</summary>
    public static T? ReadJson<T>(string path, int maxBytes, JsonSerializerOptions? options = null)
    {
        var bytes = Read(path, maxBytes) ?? throw new JsonException("local JSON exceeds its byte limit");
        ReadOnlySpan<byte> span = bytes;
        if (span.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) span = span[3..];
        else if (span.StartsWith(new byte[] { 0xFF, 0xFE }) || span.StartsWith(new byte[] { 0xFE, 0xFF }) ||
                 span.StartsWith(new byte[] { 0, 0, 0xFE, 0xFF }))
        {
            using var reader = new StreamReader(new MemoryStream(bytes, writable: false), Encoding.UTF8, true);
            return JsonSerializer.Deserialize<T>(reader.ReadToEnd(), options);
        }
        return JsonSerializer.Deserialize<T>(span, options);
    }

    internal static byte[]? Read(Stream stream, int maxBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        if (stream.CanSeek && stream.Length - stream.Position > maxBytes) return null;
        using var output = new MemoryStream();
        var buffer = new byte[Math.Min(8192, maxBytes)];
        while (output.Length < maxBytes)
        {
            var count = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, maxBytes - output.Length));
            if (count == 0) return output.ToArray();
            output.Write(buffer, 0, count);
        }
        return stream.ReadByte() == -1 ? output.ToArray() : null;
    }
}
