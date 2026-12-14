namespace OpsisNewsCrawler.Core;

/// <summary>Writes small settings/cache files so that a crash or power loss never leaves a half-written file behind.</summary>
public static class SafeFile
{
    private static long writeCount, bytesWritten;
    /// <summary>Logical file payload successfully committed via SafeFile; not physical SSD NAND writes.</summary>
    public static (long Writes, long Bytes) Diagnostics =>
        (Interlocked.Read(ref writeCount), Interlocked.Read(ref bytesWritten));

    public static void WriteAllText(string path, string text)
    {
        lock (WriteGate)
        {
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false), 4096, leaveOpen: true))
                        writer.Write(text);
                    stream.Flush(flushToDisk: true);
                }
                var bytes = new FileInfo(temp).Length;
                File.Move(temp, path, overwrite: true);
                Interlocked.Increment(ref writeCount);
                Interlocked.Add(ref bytesWritten, bytes);
            }
            finally
            {
                try { File.Delete(temp); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    /// <summary>
    /// Avoids repetitive SSD writes for unchanged quote history files. The first call compares
    /// with the persisted copy so even an app restart does not rewrite identical history.
    /// </summary>
    public static bool WriteAllTextIfChanged(string path, string text)
    {
        lock (WriteGate)
        {
            if (File.Exists(path) && TextEquals(path, text))
                return false;
            WriteAllText(path, text);
            return true;
        }
    }

    private static readonly object WriteGate = new();

    private static bool TextEquals(string path, string text)
    {
        using var reader = new StreamReader(path);
        Span<char> buffer = stackalloc char[4096];
        var offset = 0;
        while (offset < text.Length)
        {
            var n = reader.Read(buffer[..Math.Min(buffer.Length, text.Length - offset)]);
            if (n == 0 || !buffer[..n].SequenceEqual(text.AsSpan(offset, n))) return false;
            offset += n;
        }
        return reader.Read() == -1;
    }

    /// <summary>Moves unreadable data aside without replacing a previous recovery copy.</summary>
    public static void KeepAsBad(string path) => TryKeepAsBad(path);

    public static bool TryKeepAsBad(string path)
    {
        try
        {
            var bad = path + ".bad";
            if (File.Exists(bad)) bad += "." + Guid.NewGuid().ToString("N");
            File.Move(path, bad, overwrite: false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
