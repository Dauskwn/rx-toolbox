using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

internal sealed class PersonalNote
{
    internal string Alias, Note, Status;
}

internal sealed class PersonalNotes
{
    internal const string FileName = "personal-notes.txt";
    const int MaxBytes = 4 * 1024 * 1024;
    const string Header = "RXNOTES1\t";
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    static readonly object Gate = new object();
    readonly string path;
    string snapshot;
    Dictionary<string, PersonalNote> items = new Dictionary<string, PersonalNote>();
    internal bool ReadFailed { get; private set; }
    internal string[] Keys { get { lock (Gate) return new List<string>(items.Keys).ToArray(); } }

    internal PersonalNotes(string root)
    {
        try
        {
            path = Path.GetFullPath(Path.Combine(root, FileName));
            snapshot = Read();
            if (snapshot != null) items = Parse(snapshot);
        }
        catch (Exception) { ReadFailed = true; }
    }

    string Read()
    {
        try
        {
            using (var file = File.OpenRead(path))
            using (var reader = new BinaryReader(file))
            {
                if (file.Length > MaxBytes) throw new InvalidDataException();
                return Utf8.GetString(reader.ReadBytes((int)file.Length));
            }
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    static string Hash(string value)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Utf8.GetBytes(value))).Replace("-", "");
    }

    internal static string Key(string tab, string group, string title, string command)
    {
        // 分段编码，不让字段中的分隔符改变四项边界。
        var parts = new[] { tab, group, title, command };
        return Hash(string.Join(":", Array.ConvertAll(parts, s => s == null ? "-" : Convert.ToBase64String(Utf8.GetBytes(s)))));
    }

    static bool IsKey(string key)
    {
        if (key == null || key.Length != 64) return false;
        foreach (char c in key)
            if (!(c >= '0' && c <= '9') && !(c >= 'A' && c <= 'F')) return false;
        return true;
    }

    static bool Clean(string value, int limit)
    {
        if (value.Length > limit) return false;
        foreach (char c in value)
            if (char.IsControl(c) || c == '\u2028' || c == '\u2029') return false;
        return true;
    }

    static bool Allowed(string alias, string note, string status)
    {
        return Clean(alias, 256) && Clean(note, 4096) && Clean(status, 64);
    }

    // 整份正文校验，截断恰好发生在行尾也不能当作正常文件。
    static Dictionary<string, PersonalNote> Parse(string text)
    {
        int split = text.IndexOf('\n');
        if (split != Header.Length + 64) throw new InvalidDataException();
        string body = text.Substring(split + 1);
        if (text.Substring(0, split) != Header + Hash(body)) throw new InvalidDataException();
        var result = new Dictionary<string, PersonalNote>();
        if (body.Length == 0) return result;
        foreach (string line in body.Split('\n'))
        {
            string[] f = line.Split('\t');
            if (f.Length != 4 || !IsKey(f[0]) || !Allowed(f[1], f[2], f[3]) ||
                (string.IsNullOrWhiteSpace(f[1]) && string.IsNullOrWhiteSpace(f[2]) && string.IsNullOrWhiteSpace(f[3])))
                throw new InvalidDataException();
            result.Add(f[0], new PersonalNote { Alias = f[1], Note = f[2], Status = f[3] });
        }
        return result;
    }

    internal static bool Valid(byte[] bytes)
    {
        if (bytes == null || bytes.Length > MaxBytes) return false;
        try { Parse(Utf8.GetString(bytes)); return true; }
        catch (Exception) { return false; }
    }

    internal PersonalNote Get(string key)
    {
        lock (Gate)
        {
            PersonalNote item;
            if (key == null || !items.TryGetValue(key, out item)) return null;
            return new PersonalNote { Alias = item.Alias, Note = item.Note, Status = item.Status };
        }
    }

    internal bool Save(string key, string alias, string note, string status, string moveFrom = null)
    {
        alias = alias ?? "";
        note = note ?? "";
        status = status ?? "";
        if (ReadFailed || !IsKey(key) || !Allowed(alias, note, status)) return false;
        lock (Gate)
        {
            try
            {
                var next = new Dictionary<string, PersonalNote>(items);
                if (moveFrom != null && (next.ContainsKey(key) || !next.Remove(moveFrom)
                    || string.IsNullOrWhiteSpace(alias + note + status))) return false;
                if (string.IsNullOrWhiteSpace(alias) && string.IsNullOrWhiteSpace(note) && string.IsNullOrWhiteSpace(status))
                    next.Remove(key);
                else next[key] = new PersonalNote { Alias = alias, Note = note, Status = status };

                var rows = new List<string>();
                foreach (var pair in next)
                {
                    var item = pair.Value;
                    rows.Add(string.Join("\t", pair.Key, item.Alias, item.Note, item.Status));
                }
                string body = string.Join("\n", rows);
                string text = Header + Hash(body) + "\n" + body;
                byte[] data = Utf8.GetBytes(text);
                // 还原或外部编辑后拒绝用旧快照覆盖，成功落盘才切换内存。
                if (data.Length > MaxBytes || Read() != snapshot) return false;
                if (!TextFile.AtomicWrite(path, stream => stream.Write(data, 0, data.Length))) return false;
                snapshot = text;
                items = next;
                return true;
            }
            catch (Exception) { return false; }
        }
    }
}
