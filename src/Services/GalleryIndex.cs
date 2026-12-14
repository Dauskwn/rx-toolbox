using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

internal sealed class GalleryIndex
{
    const int MaxFile = 64 * 1024 * 1024;
    const int MaxPicture = 4 * 1024 * 1024;
    const string Marker = "<script id=\"models\" type=\"application/json\">";
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    struct Slice
    {
        internal int Offset, Count;
    }

    readonly Dictionary<string, Slice> images = new Dictionary<string, Slice>(StringComparer.Ordinal);
    readonly string file;
    readonly long length;
    readonly DateTime modified;
    internal bool SupportsLinks { get; private set; }

    GalleryIndex(string file, FileStream stream)
    {
        this.file = file;
        length = stream.Length;
        modified = File.GetLastWriteTimeUtc(file);
    }

    internal static string Key(string command)
    {
        if (string.IsNullOrEmpty(command) || command.Length > 1024) return "";
        string[] parts = command.Trim(' ', '\t').Split(new char[] { ' ', '\t' }, 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3 || !parts[0].Equals("!setmodel", StringComparison.OrdinalIgnoreCase) || parts[1] != "^") return "";
        return Normalize(parts[2]);
    }

    static string Normalize(string path)
    {
        if (path.Length > 1000) return "";
        path = path.Replace('\\', '/').ToLowerInvariant();
        if (!path.StartsWith("models/", StringComparison.Ordinal) || !path.EndsWith(".mdl", StringComparison.Ordinal)
            || path.EndsWith("/.mdl", StringComparison.Ordinal)) return "";
        foreach (char c in path)
            if (char.IsControl(c) || "\";:<>|?*".IndexOf(c) >= 0) return "";
        foreach (string part in path.Split('/'))
            if (part.Length == 0 || part == "." || part == "..") return "";
        return path;
    }

    internal static GalleryIndex Load(string file)
    {
        file = Path.GetFullPath(file);
        using (FileStream stream = File.OpenRead(file))
        {
            GalleryIndex index = new GalleryIndex(file, stream);
            if (index.length < Marker.Length || index.length > MaxFile) throw new InvalidDataException();
            // Scan UTF-8 bytes so offsets remain valid even after non-ASCII titles.
            byte[] data = ReadExactly(stream, (int)index.length);
            int pos = Encoding.ASCII.GetString(data, 0, Math.Min(data.Length, 256 * 1024)).IndexOf(Marker, StringComparison.Ordinal);
            if (pos < 0) throw new InvalidDataException();
            pos += Marker.Length;
            Expect(data, ref pos, '[');
            int rows = 0;
            do
            {
                if (++rows > 20000) throw new InvalidDataException();
                index.ReadRow(data, ref pos);
            } while (Take(data, ref pos, ','));
            Expect(data, ref pos, ']');
            foreach (char c in "</script>") Expect(data, ref pos, c);
            index.SupportsLinks = Encoding.ASCII.GetString(data, pos, Math.Min(65536, data.Length - pos)).Contains("function locateModel()");
            return index;
        }
    }

    // model_gallery.py emits flat objects of strings, with unescaped ASCII base64.
    void ReadRow(byte[] data, ref int pos)
    {
        Expect(data, ref pos, '{');
        string key = "";
        Slice pic = new Slice();
        int fields = 0;
        do
        {
            if (++fields > 32) throw new InvalidDataException();
            string name = Decode(data, ScanString(data, ref pos, 128));
            Expect(data, ref pos, ':');
            Slice value = ScanString(data, ref pos, name == "pic" ? MaxPicture : 65536);
            if (name == "path") key = Normalize(Decode(data, value));
            if (name == "pic") pic = value;
        } while (Take(data, ref pos, ','));
        Expect(data, ref pos, '}');
        if (key.Length != 0 && !images.ContainsKey(key) && WebP(data, pic) != null)
            images.Add(key, pic);
    }

    static bool Take(byte[] data, ref int pos, char token)
    {
        while (pos < data.Length && (data[pos] == ' ' || data[pos] == '\t' || data[pos] == '\r' || data[pos] == '\n')) pos++;
        if (pos >= data.Length || data[pos] != token) return false;
        pos++;
        return true;
    }

    static void Expect(byte[] data, ref int pos, char token)
    {
        if (!Take(data, ref pos, token)) throw new InvalidDataException();
    }

    static Slice ScanString(byte[] data, ref int pos, int limit)
    {
        Expect(data, ref pos, '"');
        int start = pos;
        while (pos < data.Length && pos - start <= limit)
        {
            byte b = data[pos++];
            if (b == '"') return new Slice { Offset = start, Count = pos - start - 1 };
            if (b < 32 || b == '<') break;
            if (b == '\\') pos++;
        }
        throw new InvalidDataException();
    }

    static string Decode(byte[] data, Slice s)
    {
        return (string)MiniJson.Parse(Utf8.GetString(data, s.Offset - 1, s.Count + 2));
    }

    static byte[] ReadExactly(Stream stream, int count)
    {
        byte[] result = new byte[count];
        int pos = 0;
        while (pos < count)
        {
            int n = stream.Read(result, pos, count - pos);
            if (n == 0) throw new EndOfStreamException();
            pos += n;
        }
        return result;
    }

    static byte[] WebP(byte[] data, Slice s)
    {
        if (s.Count < 28 || s.Count % 4 != 0) return null;
        byte[] bytes;
        try { bytes = Convert.FromBase64String(Encoding.ASCII.GetString(data, s.Offset, s.Count)); }
        catch (FormatException) { return null; }
        if (bytes.Length < 20 || BitConverter.ToUInt32(bytes, 4) != bytes.Length - 8
            || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" || Encoding.ASCII.GetString(bytes, 8, 7) != "WEBPVP8"
            || (bytes[15] != ' ' && bytes[15] != 'L' && bytes[15] != 'X')
            || BitConverter.ToUInt32(bytes, 16) > bytes.Length - 20) return null;
        return bytes;
    }

    internal bool HasImage(string command)
    {
        return images.ContainsKey(Key(command));
    }

    internal byte[] ReadImage(string command)
    {
        Slice pic;
        if (!images.TryGetValue(Key(command), out pic)) return null;
        try
        {
            using (FileStream stream = File.OpenRead(file))
            {
                if (stream.Length != length || File.GetLastWriteTimeUtc(file) != modified) return null;
                stream.Position = pic.Offset;
                return WebP(ReadExactly(stream, pic.Count), new Slice { Count = pic.Count });
            }
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}
