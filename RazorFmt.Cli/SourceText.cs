using System.Text;

namespace RazorFmt.Cli;

/// <summary>A file decoded without losing its encoding or byte-order mark.</summary>
internal sealed record DecodedFile(string Text, byte[] Preamble, Encoding Encoding);

/// <summary>
/// Byte-level round-trip helpers. Rewriting a file must not change its encoding,
/// byte-order mark, or line-ending style as a side effect of formatting.
/// </summary>
internal static class SourceText
{
    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];
    private static readonly byte[] Utf16LeBom = [0xFF, 0xFE];
    private static readonly byte[] Utf16BeBom = [0xFE, 0xFF];
    private static readonly byte[] Utf32LeBom = [0xFF, 0xFE, 0x00, 0x00];
    private static readonly byte[] Utf32BeBom = [0x00, 0x00, 0xFE, 0xFF];

    /// <summary>
    /// Decodes <paramref name="bytes"/> using the BOM when present and UTF-8
    /// otherwise. Throws <see cref="DecoderFallbackException"/> instead of
    /// guessing when the bytes are not valid text in that encoding.
    /// </summary>
    public static DecodedFile Decode(byte[] bytes)
    {
        // UTF-32 LE starts with the UTF-16 LE BOM, so check it first.
        if (HasPrefix(bytes, Utf32LeBom)) return Decode(bytes, Utf32LeBom, new UTF32Encoding(bigEndian: false, byteOrderMark: false, throwOnInvalidCharacters: true));
        if (HasPrefix(bytes, Utf32BeBom)) return Decode(bytes, Utf32BeBom, new UTF32Encoding(bigEndian: true, byteOrderMark: false, throwOnInvalidCharacters: true));
        if (HasPrefix(bytes, Utf8Bom)) return Decode(bytes, Utf8Bom, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true));
        if (HasPrefix(bytes, Utf16LeBom)) return Decode(bytes, Utf16LeBom, new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true));
        if (HasPrefix(bytes, Utf16BeBom)) return Decode(bytes, Utf16BeBom, new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: true));

        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        return Decode(bytes, [], utf8);
    }

    /// <summary>Re-encodes the formatted text with the original preamble and encoding.</summary>
    public static byte[] Encode(string text, DecodedFile file)
    {
        byte[] body = file.Encoding.GetBytes(text);
        if (file.Preamble.Length == 0) return body;

        var result = new byte[file.Preamble.Length + body.Length];
        file.Preamble.CopyTo(result, 0);
        body.CopyTo(result, file.Preamble.Length);
        return result;
    }

    /// <summary>
    /// Returns the file's first line-ending sequence. When a file mixes styles
    /// the first one wins; LF is used for single-line files.
    /// </summary>
    public static string DetectNewLine(string text)
    {
        int i = text.IndexOfAny(['\r', '\n']);
        if (i < 0) return "\n";
        return text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? "\r\n" : text[i].ToString();
    }

    /// <summary>
    /// Writes bytes through a sibling temporary file and replaces the original
    /// only after the write and flush succeed. A failed write leaves the
    /// original file untouched.
    /// </summary>
    public static void WriteAtomic(string path, byte[] bytes)
    {
        string full = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(full)
            ?? throw new InvalidDataException("cannot determine the file's directory");
        string temp = Path.Combine(
            directory,
            "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N") + ".tmp");

        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            if (OperatingSystem.IsWindows())
            {
                try
                {
                    File.Replace(temp, full, destinationBackupFileName: null, ignoreMetadataErrors: true);
                }
                catch (IOException)
                {
                    // Some file systems cannot replace in place; a rename still
                    // keeps the original intact until the operation succeeds.
                    File.Move(temp, full, overwrite: true);
                }
            }
            else
            {
                File.SetUnixFileMode(temp, File.GetUnixFileMode(full));
                File.Move(temp, full, overwrite: true);
            }
        }
        finally
        {
            if (File.Exists(temp))
            {
                try { File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static DecodedFile Decode(byte[] bytes, byte[] preamble, Encoding encoding)
    {
        string text = encoding.GetString(bytes, preamble.Length, bytes.Length - preamble.Length);
        if (text.Contains('\0'))
            throw new InvalidDataException("unsupported text encoding (contains a NUL character); refusing to rewrite");
        return new DecodedFile(text, preamble, encoding);
    }

    private static bool HasPrefix(byte[] bytes, byte[] prefix) => bytes.AsSpan().StartsWith(prefix);
}
