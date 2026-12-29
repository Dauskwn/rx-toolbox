using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

public partial class MainForm
{
    static readonly string[] BackupFileNames = new string[]
    {
        "phrases.json", "data-custom.txt", "custom.txt", "servers.txt", "settings.ini", "pins.txt", PersonalNotes.FileName
    };


    public static bool TabListEquals(IList<string> cur, string[] baseArr)
    {
        int nCur = (cur == null) ? 0 : cur.Count;
        int nBase = (baseArr == null) ? 0 : baseArr.Length;
        if (nCur != nBase) return false;
        for (int i = 0; i < nCur; i++)
        {
            if (!string.Equals(cur[i] ?? "", baseArr[i] ?? "", StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    static string TabDiffItemKey(string raw, Dictionary<string, int> seen, ref string curMajor, ref string curSub, out string titleOut, out string joinedOut)
    {
        string t, m, a, u, n;
        DevSplitItem(raw ?? "", out t, out m, out a, out u, out n);
        titleOut = t;
        joinedOut = DevJoinItem(t, m, a, u, n);
        string scopeKey;
        if (m.Length == 0)
        {
            if (t.StartsWith("▓")) { curMajor = t.Substring(1).Trim(); curSub = ""; }
            else curSub = t;
            scopeKey = "H|" + curMajor + "|" + t;
        }
        else
        {
            scopeKey = "I|" + curMajor + "|" + curSub + "|" + t;
        }
        int c0;
        seen.TryGetValue(scopeKey, out c0);
        seen[scopeKey] = c0 + 1;
        return scopeKey + "#" + c0;
    }

    public static void ComputeTabDiff(
        IList<string> curItems, IList<string> newItems,
        out int add, out int chg, out int del,
        List<string> addedTitles, List<string> changedTitles, List<string> removedTitles)
    {
        var before = new Dictionary<string, string>();
        var beforeTitles = new Dictionary<string, string>();
        var seen = new Dictionary<string, int>();
        string curMajor = "", curSub = "";
        if (curItems != null)
        {
            for (int i = 0; i < curItems.Count; i++)
            {
                string t, joined;
                string key = TabDiffItemKey(curItems[i], seen, ref curMajor, ref curSub, out t, out joined);
                before[key] = joined;
                beforeTitles[key] = t;
            }
        }

        add = 0; chg = 0; del = 0;
        var after = new Dictionary<string, string>();
        var seen2 = new Dictionary<string, int>();
        curMajor = ""; curSub = "";
        if (newItems != null)
        {
            for (int i = 0; i < newItems.Count; i++)
            {
                string t, joined;
                string key = TabDiffItemKey(newItems[i], seen2, ref curMajor, ref curSub, out t, out joined);
                after[key] = joined;
                string oldCmd;
                if (!before.TryGetValue(key, out oldCmd))
                {
                    add++;
                    if (addedTitles != null) addedTitles.Add(t);
                }
                else if (oldCmd != joined)
                {
                    chg++;
                    if (changedTitles != null) changedTitles.Add(t);
                }
            }
        }
        foreach (var b in before)
        {
            if (!after.ContainsKey(b.Key))
            {
                del++;
                if (removedTitles != null) removedTitles.Add(beforeTitles[b.Key]);
            }
        }
    }

    public static string[] LoadOverrideTabNames(string overridePath)
    {
        var list = new List<string>();
        try
        {
            if (string.IsNullOrEmpty(overridePath) || !File.Exists(overridePath)) return new string[0];
            foreach (string raw in File.ReadAllLines(overridePath, Encoding.UTF8))
            {
                string line = raw ?? "";
                if (line.StartsWith("###", StringComparison.Ordinal))
                {
                    string name = line.Substring(3).Trim();
                    if (name.Length > 0 && !list.Contains(name)) list.Add(name);
                }
            }
        }
        catch { }
        return list.ToArray();
    }

    static bool AtomicWriteBytes(string path, byte[] bytes)
    {
        return TextFile.AtomicWrite(path, delegate(Stream stream)
        {
            if (bytes != null) stream.Write(bytes, 0, bytes.Length);
        });
    }

    static byte[] RedactHubKeyFromSettings(byte[] raw)
    {
        if (raw == null || raw.Length == 0) return raw;
        try
        {
            string text = Encoding.UTF8.GetString(raw);
            string[] lines = text.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var kept = new List<string>(lines.Length);
            bool changed = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                int eq = line.IndexOf('=');
                string sk = eq > 0 ? line.Substring(0, eq).Trim() : "";
                if (string.Equals(sk, "HubKey", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(sk, "HubKeyEnc", StringComparison.OrdinalIgnoreCase))
                {
                    changed = true;
                    continue;
                }
                kept.Add(line);
            }
            if (!changed) return raw;
            return new UTF8Encoding(false).GetBytes(string.Join("\r\n", kept.ToArray()));
        }
        catch (Exception ex) { throw new InvalidDataException("备份设置脱敏失败", ex); }
    }

    internal static byte[] SanitizeRestoredSettingsBytes(byte[] raw)
    {
        if (raw == null || raw.Length == 0) return raw;
        try
        {
            string text = Encoding.UTF8.GetString(raw);
            string[] lines = text.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var kept = new List<string>(lines.Length);
            bool changed = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                int eq = line.IndexOf('=');
                string sk = eq > 0 ? line.Substring(0, eq).Trim() : "";
                if (string.Equals(sk, "UpdateUrl", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(sk, "HubUrl", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(sk, "HubKey", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(sk, "HubKeyEnc", StringComparison.OrdinalIgnoreCase))
                {
                    changed = true;
                    continue;
                }
                kept.Add(line);
            }
            if (!changed) return raw;
            return new UTF8Encoding(false).GetBytes(string.Join("\r\n", kept.ToArray()));
        }
        catch (Exception ex) { throw new InvalidDataException("还原设置过滤失败", ex); }
    }

    internal static byte[] RedactDeleteTokensFromCustomBytes(byte[] raw)
    {
        if (raw == null || raw.Length == 0) return raw;
        try
        {
            string text = Encoding.UTF8.GetString(raw);
            if (text.IndexOf(CustomBody.CUSTOM_IMG_DEL_META_PREFIX, StringComparison.Ordinal) < 0) return raw;

            string[] recs = text.Split('\u0002');
            var sb = new StringBuilder(text.Length);
            bool changed = false;
            for (int i = 0; i < recs.Length; i++)
            {
                string rec = recs[i];
                if (rec.Length == 0) continue;
                int p = rec.IndexOf('\u0001');
                if (p < 0)
                {
                    sb.Append(rec).Append('\u0002');
                    continue;
                }
                string title = rec.Substring(0, p);
                string body = rec.Substring(p + 1);
                if (body.IndexOf(CustomBody.CUSTOM_IMG_DEL_META_PREFIX, StringComparison.Ordinal) >= 0)
                {
                    string[] blines = body.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                    var kept = new List<string>(blines.Length);
                    for (int li = 0; li < blines.Length; li++)
                    {
                        if (blines[li].Trim().StartsWith(CustomBody.CUSTOM_IMG_DEL_META_PREFIX, StringComparison.Ordinal))
                        {
                            changed = true;
                            continue;
                        }
                        kept.Add(blines[li]);
                    }
                    body = string.Join("\n", kept.ToArray());
                }
                sb.Append(title).Append('\u0001').Append(body).Append('\u0002');
            }
            if (!changed) return raw;
            return new UTF8Encoding(false).GetBytes(sb.ToString());
        }
        catch (Exception ex) { throw new InvalidDataException("备份卡片脱敏失败", ex); }
    }

    // 只处理卡片直接引用的本地图片。备份内的键不作为磁盘路径使用。
    static byte[] MapCardImages(byte[] custom, Func<string, string> map)
    {
        string[] records = Encoding.UTF8.GetString(custom).Split('\u0002');
        for (int i = 0; i < records.Length; i++)
        {
            int sep = records[i].IndexOf('\u0001');
            int kind;
            string src;
            if (sep < 0 || !CustomBody.ParseCustomBody(records[i].Substring(sep + 1), out kind, out src) || kind != 1) continue;
            string next = map(src);
            if (next != null) records[i] = records[i].Substring(0, sep + 1) +
                (next.Length == 0 ? "[备份时原图缺失，请重新添加图片]" : CustomBody.BuildLocalImageBody(next));
        }
        return Encoding.UTF8.GetBytes(string.Join("\u0002", records));
    }

    static byte[] PackCardImages(string dataDir, byte[] custom, Action<string, byte[]> write, List<string> missing)
    {
        var seen = new HashSet<string>();
        long size = 0;
        return MapCardImages(custom, delegate(string src)
        {
            string path = AppPaths.ResolveLocalImagePathUnder(dataDir, src);
            string root = Path.GetFullPath(Path.Combine(dataDir, "custom-images"));
            if (string.IsNullOrEmpty(path) || !string.Equals(Path.GetDirectoryName(path), root, StringComparison.OrdinalIgnoreCase)
                || Path.GetFileName(path).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || Array.IndexOf(src.Split('\\', '/'), "..") >= 0)
                throw new IOException("卡片原图路径异常，请修复后再导出");
            try
            {
                if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0 ||
                    (File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                    throw new IOException("卡片原图路径为链接或目录，请修复后再导出");
            }
            catch (FileNotFoundException) { missing.Add(Path.GetFileName(path)); return ""; }
            catch (DirectoryNotFoundException) { missing.Add(Path.GetFileName(path)); return ""; }
            byte[] bytes = ImageService.ReadLocalImage(path);
            string hash = Sha256Bytes(bytes);
            if (seen.Add(hash))
            {
                using (var stream = new MemoryStream(bytes))
                using (var image = ImageService.OpenCardImage(stream)) { }
                size += bytes.Length;
                if (size > 64 * 1024 * 1024) throw new IOException("备份引用的图片超过 64 MB，请先精简图片");
                write("image/" + hash, bytes);
            }
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (!System.Text.RegularExpressions.Regex.IsMatch(ext, @"^\.(jpg|jpeg|png|bmp|gif)$")) ext = ".png";
            return "custom-images\\bak_" + hash + ext;
        });
    }

    static byte[] UnpackCardImages(string dataDir, Dictionary<string, byte[]> files)
    {
        var restored = new Dictionary<string, string>();
        return MapCardImages(files["custom.txt"], delegate(string src)
        {
            var m = System.Text.RegularExpressions.Regex.Match(src, @"^custom-images\\bak_([a-fA-F0-9]{64})(\.(?:jpg|jpeg|png|bmp|gif))$");
            if (!m.Success) return null; // 旧备份中的相对路径原样保留
            string hash = m.Groups[1].Value;
            string rel;
            if (restored.TryGetValue(hash, out rel)) return rel;
            byte[] bytes;
            if (!files.TryGetValue("image/" + hash, out bytes) || bytes.Length > ImageService.LocalImageLimit || Sha256Bytes(bytes) != hash)
                throw new InvalidDataException("备份中的卡片图片缺失或校验失败");
            using (var stream = new MemoryStream(bytes))
            using (var image = ImageService.OpenCardImage(stream)) { }
            string root = Path.Combine(dataDir, "custom-images");
            Directory.CreateDirectory(root);
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) throw new IOException("不能写入链接目录");
            rel = Path.Combine("custom-images", "restored_" + hash + m.Groups[2].Value);
            string dest = Path.Combine(dataDir, rel);
            if (File.Exists(dest))
            {
                if ((File.GetAttributes(dest) & FileAttributes.ReparsePoint) != 0 || Sha256File(dest) != hash)
                    throw new IOException("还原图片与现有文件冲突");
            }
            else if (!AtomicWriteBytes(dest, bytes)) throw new IOException("写入卡片图片失败");
            restored.Add(hash, rel);
            return rel;
        });
    }

    const string SoundAsset = "sound/";

    // 仅处理两个实际使用的哈希；包内键绝不拼入磁盘路径。
    static byte[] MapJoinSounds(byte[] settings, Func<string, string> map)
    {
        string[] lines = Encoding.UTF8.GetString(settings).TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var seen = new HashSet<string>();
        for (int i = 0; i < lines.Length; i++)
        {
            int eq = lines[i].IndexOf('=');
            if (eq < 1) continue;
            string key = lines[i].Substring(0, eq).Trim();
            if (key != "JoinConnectSound" && key != "JoinRoundSound") continue;
            if (!seen.Add(key)) throw new InvalidDataException("提示音设置重复。");
            string id = JoinAlerts.SoundKey(lines[i].Substring(eq + 1).Trim());
            lines[i] = key + "=" + (id.Length == 64 ? map(id) : id);
        }
        return seen.Count == 0 ? settings : Encoding.UTF8.GetBytes(string.Join("\r\n", lines));
    }

    static byte[] PackJoinSounds(string root, byte[] settings, Action<string, byte[]> write, bool automatic, ref string note)
    {
        var packed = new Dictionary<string, string>();
        byte[] result = MapJoinSounds(settings, delegate(string id)
        {
            string value;
            if (packed.TryGetValue(id, out value)) return value;
            byte[] wave;
            try { wave = JoinAlerts.StoredWave(root, id); }
            catch (Exception ex)
            {
                if (!automatic) throw new IOException("自定义提示音缺失或损坏，请重新选择提示音后再备份。", ex);
                return packed[id] = "system";
            }
            write(SoundAsset + id, wave);
            return packed[id] = id;
        });
        if (packed.ContainsValue("system")) note = "【无效提示音已改用系统音】" + note;
        return result;
    }

    static byte[] UnpackJoinSounds(string root, Dictionary<string, byte[]> files, byte[] settings)
    {
        var waves = new Dictionary<string, byte[]>();
        byte[] result = MapJoinSounds(settings, delegate(string id)
        {
            if (waves.ContainsKey(id)) return id;
            byte[] wave;
            if (!files.TryGetValue(SoundAsset + id, out wave) || wave == null || wave.Length > 4 * 1024 * 1024 || Sha256Bytes(wave) != id)
                throw new InvalidDataException("备份中的提示音缺失或校验失败。");
            JoinAlerts.ValidateWave(wave);
            waves.Add(id, wave);
            return id;
        });
        foreach (byte[] wave in waves.Values) JoinAlerts.StoreWave(root, wave);
        return result;
    }

    const string CrossAsset = "crosshair/";

    // 只替换路径字段，其余方案字段（包括旧格式及未知扩展）原样保留。
    static byte[] MapCrossImages(byte[] settings, Func<string, string> map)
    {
        string[] lines = Encoding.UTF8.GetString(settings).TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        int refs = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            int eq = lines[i].IndexOf('=');
            if (eq < 1) continue;
            string key = lines[i].Substring(0, eq).Trim();
            if (key != "CrossImg" && key != "CrossPresets") continue;
            string value = lines[i].Substring(eq + 1).Trim();
            if (value.Length == 0) continue;
            if (key == "CrossImg")
            {
                if (++refs > CrosshairPreset.Limit + 1) throw new InvalidDataException("准星图片引用过多");
                lines[i] = "CrossImg=" + map(value);
                continue;
            }
            string[] items = value.Split(';');
            for (int j = 0; j < items.Length; j++)
            {
                string[] fields = items[j].Split(',');
                if (fields.Length < 12 || fields[11].Length == 0) continue;
                if (++refs > CrosshairPreset.Limit + 1) throw new InvalidDataException("准星图片引用过多");
                fields[11] = Uri.EscapeDataString(map(Uri.UnescapeDataString(fields[11])));
                items[j] = string.Join(",", fields);
            }
            lines[i] = "CrossPresets=" + string.Join(";", items);
        }
        return refs == 0 ? settings : Encoding.UTF8.GetBytes(string.Join("\r\n", lines));
    }

    static byte[] PackCrossImages(byte[] settings, Action<string, byte[]> write, bool automatic, List<string> skipped)
    {
        var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>();
        return MapCrossImages(settings, delegate(string path)
        {
            string key;
            if (paths.TryGetValue(path, out key)) return key;
            byte[] png;
            try
            {
                png = CrosshairImages.Snapshot(path);
            }
            catch (Exception ex)
            {
                if (!automatic) throw new IOException("准星图片无法备份，请检查原图或移除失效方案：" + ex.Message, ex);
                // 自动保护不能因旧图片丢失而阻止用户还原。保留原引用，不伪造替代图。
                skipped.Add(path);
                paths.Add(path, path);
                return path;
            }
            key = CrossAsset + Sha256Bytes(png);
            if (seen.Add(key)) write(key, png);
            paths.Add(path, key);
            return key;
        });
    }

    static byte[] UnpackCrossImages(string dataDir, Dictionary<string, byte[]> files, byte[] settings)
    {
        var restored = new Dictionary<string, string>();
        return MapCrossImages(settings, delegate(string key)
        {
            if (!key.StartsWith(CrossAsset, StringComparison.Ordinal)) return key;
            string path;
            if (restored.TryGetValue(key, out path)) return path;
            byte[] png;
            if (!files.TryGetValue(key, out png) || png == null || png.Length > 512 * 1024
                || key != CrossAsset + Sha256Bytes(png)) throw new InvalidDataException("备份中的准星图片缺失或校验失败");
            path = CrosshairImages.Store(dataDir, png);
            restored.Add(key, path);
            return path;
        });
    }

    public static bool CreateBackupArchiveToFile(
        string destPath, string dataDir, string exeDir, string customCrossPath,
        string kind, string note, out string err, Func<string, bool> confirmMissing = null)
    {
        err = "";
        try
        {
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"format\": \"rxtoolbox-backup-1\",\n");
            sb.Append("  \"created\": \"").Append(MiniJson.JsonEsc(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"))).Append("\",\n");
            sb.Append("  \"version\": \"").Append(MiniJson.JsonEsc(AppInfo.APP_VERSION_NUM)).Append("\",\n");
            sb.Append("  \"kind\": \"").Append(MiniJson.JsonEsc(string.IsNullOrEmpty(kind) ? "manual" : kind)).Append("\",\n");
            sb.Append("  \"files\": {\n");

            bool first = true;
            Action<string, byte[]> writeEntry = delegate(string key, byte[] raw)
            {
                if (!first) sb.Append(",\n");
                first = false;
                sb.Append("    \"").Append(MiniJson.JsonEsc(key)).Append("\": \"")
                  .Append(Convert.ToBase64String(raw ?? new byte[0])).Append("\"");
            };

            bool hasCrossSettings = false;
            for (int i = 0; i < BackupFileNames.Length; i++)
            {
                string fn = BackupFileNames[i];
                string src = string.IsNullOrEmpty(dataDir) ? "" : Path.Combine(dataDir, fn);
                if ((!File.Exists(src)) && fn == "phrases.json" && !string.IsNullOrEmpty(exeDir))
                    src = Path.Combine(exeDir, fn);
                if (!string.IsNullOrEmpty(src) && File.Exists(src))
                {
                    if (fn == PersonalNotes.FileName && ((File.GetAttributes(src) & FileAttributes.ReparsePoint) != 0 || new FileInfo(src).Length > 4 * 1024 * 1024))
                        throw new InvalidDataException("个人备注文件异常，无法备份");
                    byte[] rawBytes = File.ReadAllBytes(src);
                    if (fn == PersonalNotes.FileName && !PersonalNotes.Valid(rawBytes))
                    {
                        if (kind != "auto") throw new InvalidDataException("个人备注校验失败，请检查文件或从备份还原");
                        note = "【个人备注损坏，已跳过】" + note;
                        continue;
                    }
                    if (fn == "settings.ini")
                    {
                        rawBytes = RedactHubKeyFromSettings(rawBytes);
                        rawBytes = PackJoinSounds(dataDir, rawBytes, writeEntry, kind == "auto", ref note);
                        hasCrossSettings = System.Text.RegularExpressions.Regex.IsMatch(Encoding.UTF8.GetString(rawBytes).TrimStart('\uFEFF'), @"(?m)^\s*(CrossPresets|CrossImg)\s*=");
                        var skipped = new List<string>();
                        rawBytes = PackCrossImages(rawBytes, writeEntry, kind == "auto", skipped);
                        if (skipped.Count > 0) note = "【" + skipped.Count + " 张准星图只保留路径】" + note;
                    }
                    else if (fn == "custom.txt")
                    {
                        byte[] original = rawBytes;
                        rawBytes = RedactDeleteTokensFromCustomBytes(rawBytes);
                        // 自动保护快照只回退配置，原图仍在原目录；避免体积上限阻塞程序更新。
                        if (kind != "auto")
                        {
                            var missing = new List<string>();
                            rawBytes = PackCardImages(dataDir, rawBytes, writeEntry, missing);
                            if (missing.Count > 0)
                            {
                                string summary = missing.Count + " 张卡片原图缺失";
                                string details = summary + "：\r\n" + string.Join("\r\n", missing.GetRange(0, Math.Min(8, missing.Count)).ToArray())
                                    + (missing.Count > 8 ? "\r\n…" : "");
                                if (confirmMissing == null) { err = details; return false; }
                                if (!confirmMissing(details)) { err = null; return false; }
                                note = "【" + summary + "，已用文字占位】" + note;
                            }
                        }
                        string meta = CustomStore.BackupMetadata(dataDir, original, rawBytes);
                        if (meta != null) writeEntry(CustomStore.MetaName, Encoding.UTF8.GetBytes(meta));
                    }
                    writeEntry(fn, rawBytes);
                }
            }

            if (!hasCrossSettings)
            {
                string crossSrc = customCrossPath;
                if (string.IsNullOrEmpty(crossSrc) && !string.IsNullOrEmpty(dataDir)) crossSrc = Path.Combine(dataDir, "crosshair.png");
                if (File.Exists(crossSrc))
                {
                    CrosshairImages.CheckPath(crossSrc);
                    writeEntry("crosshair.png.b64", ImageService.ReadLocalImage(crossSrc));
                }
            }

            if (first) throw new IOException("没有可备份的数据");
            sb.Append("\n  },\n  \"note\": \"").Append(MiniJson.JsonEsc(note ?? "")).Append("\"\n}\n");
            if (sb.Length > 127 * 1024 * 1024) throw new IOException("备份包过大，无法安全还原");
            if (!TextFile.AtomicWriteText(destPath, sb.ToString()))
            {
                err = "写入备份文件失败";
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            err = ex.Message;
            return false;
        }
    }

    static Dictionary<string, object> ParseBackupEnvelope(
        string path, out string created, out string version, out string kind, out string note,
        out Dictionary<string, object> rawMap, out string err)
    {
        created = ""; version = ""; kind = ""; note = "";
        rawMap = null;
        err = "";
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            err = "备份文件不存在";
            return null;
        }
        if (new FileInfo(path).Length > 128L * 1024 * 1024) throw new IOException("备份文件超过 128 MB");
        string raw = File.ReadAllText(path, Encoding.UTF8);
        var root = MiniJson.Parse(raw) as Dictionary<string, object>;
        if (root == null)
        {
            err = "备份文件 JSON 格式无效";
            return null;
        }
        object fObj;
        if (!root.TryGetValue("format", out fObj) || Convert.ToString(fObj) != "rxtoolbox-backup-1")
        {
            err = "不支持的备份文件格式";
            return null;
        }
        object o;
        if (root.TryGetValue("created", out o) && o != null) created = Convert.ToString(o);
        if (root.TryGetValue("version", out o) && o != null) version = Convert.ToString(o);
        if (root.TryGetValue("kind", out o) && o != null) kind = Convert.ToString(o);
        if (root.TryGetValue("note", out o) && o != null) note = Convert.ToString(o);

        object filesObj;
        if (!root.TryGetValue("files", out filesObj))
        {
            err = "备份文件中缺少内容清单";
            return null;
        }
        rawMap = filesObj as Dictionary<string, object>;
        if (rawMap == null)
        {
            err = "备份文件内容清单格式错误";
            return null;
        }
        return root;
    }

    public static bool ParseBackupSummary(
        string path, out string created, out string version, out string kind, out string note,
        out List<string> fileKeys, out string err)
    {
        created = ""; version = ""; kind = ""; note = "";
        fileKeys = new List<string>();
        err = "";
        try
        {
            Dictionary<string, object> rawMap;
            if (ParseBackupEnvelope(path, out created, out version, out kind, out note, out rawMap, out err) == null)
                return false;
            foreach (var kv in rawMap) fileKeys.Add(kv.Key);
            if (fileKeys.Count == 0)
            {
                err = "备份文件中不包含任何可还原数据";
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            err = ex.Message;
            return false;
        }
    }

    public static bool ParseBackupArchive(
        string path, out string created, out string version, out string kind, out string note,
        out Dictionary<string, byte[]> files, out string err)
    {
        created = ""; version = ""; kind = ""; note = "";
        files = new Dictionary<string, byte[]>();
        err = "";
        try
        {
            Dictionary<string, object> map;
            if (ParseBackupEnvelope(path, out created, out version, out kind, out note, out map, out err) == null)
                return false;
            foreach (var kv in map)
            {
                string b64 = kv.Value == null ? "" : Convert.ToString(kv.Value);
                byte[] decoded = Convert.FromBase64String(b64);
                files[kv.Key] = decoded;
            }
            if (files.Count == 0)
            {
                err = "备份文件中不包含任何可还原数据";
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            err = ex.Message;
            return false;
        }
    }

    static bool HasAutoBackupHeader(string path)
    {
        // 只读本程序写出的固定头，手工重命名的备份不占用轮转名额。
        try
        {
            var header = new char[512];
            using (var reader = new StreamReader(path, Encoding.UTF8, true))
            {
                int count = reader.ReadBlock(header, 0, header.Length);
                string text = new string(header, 0, count);
                int files = text.IndexOf("\"files\"", StringComparison.Ordinal);
                return files > 0 && text.Substring(0, files).Contains("\"kind\": \"auto\"");
            }
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public static int PruneAutoBackups(string backupDir, int keepMax)
    {
        int removed = 0;
        if (string.IsNullOrEmpty(backupDir) || !Directory.Exists(backupDir) || keepMax < 0) return 0;
        try
        {
            var autoFiles = new List<string>();
            foreach (string path in Directory.GetFiles(backupDir, "*_auto.rxbak"))
            {
                string name = Path.GetFileName(path);
                if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[0-9]{8}-[0-9]{6}(?:_[1-9][0-9]?)?_auto\.rxbak\z")) continue;
                DateTime stamp;
                if (DateTime.TryParseExact(name.Substring(0,15), "yyyyMMdd-HHmmss",
                    System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out stamp) && HasAutoBackupHeader(path))
                    autoFiles.Add(path);
            }
            autoFiles.Sort(delegate(string a, string b) {
                int order = string.CompareOrdinal(Path.GetFileName(b).Substring(0,15), Path.GetFileName(a).Substring(0,15));
                if (order != 0) return order;
                order = b.Length.CompareTo(a.Length);
                return order != 0 ? order : string.CompareOrdinal(b, a);
            });
            for (int i = keepMax; i < autoFiles.Count; i++)
            {
                string created, version, kind, note, error;
                List<string> keys;
                if (!ParseBackupSummary(autoFiles[i], out created, out version, out kind, out note, out keys, out error)
                    || kind != "auto") continue;
                try { File.Delete(autoFiles[i]); removed++; } catch { }
            }
        }
        catch { }
        return removed;
    }

    public static bool RestoreBackupFiles(
        string dataDir, Dictionary<string, byte[]> files,
        bool restoreCustom, bool restoreOverrides, bool restorePhrases,
        bool restoreSettings, bool restoreServers, bool restoreCrossImg,
        out string err, bool restorePins = false, bool restoreNotes = false)
    {
        err = "";
        if (string.IsNullOrEmpty(dataDir) || files == null)
        {
            err = "无效的目标目录或备份内容";
            return false;
        }
        // 只回退本次还原涉及的配置。按内容寻址的共享图片和声音不删除。
        var undo = new Stack<Action>();
        Action<string> remember = delegate(string path)
        {
            byte[] previous = null;
            try { previous = File.ReadAllBytes(path); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            undo.Push(delegate
            {
                if (previous==null) File.Delete(path);
                else if (!AtomicWriteBytes(path,previous)) throw new IOException(Path.GetFileName(path));
            });
        };
        Func<string,byte[],bool> writeFile = delegate(string path,byte[] content)
        {
            remember(path);
            if (AtomicWriteBytes(path,content)) return true;
            undo.Pop(); // 原子替换未提交
            return false;
        };
        try
        {
            byte[] sanitizedSettings = null;
            if (restorePhrases && files.ContainsKey("phrases.json") && ReadReplacementTables(files["phrases.json"]) == null)
                throw new InvalidDataException("备份中的指令底表无效或为空，请取消勾选底表后还原其他内容");
            byte[] notesBytes = null;
            if (restoreNotes && files.TryGetValue(PersonalNotes.FileName, out notesBytes) && !PersonalNotes.Valid(notesBytes))
                throw new InvalidDataException("备份中的个人备注格式无效，未还原");
            if (restoreSettings && files.ContainsKey("settings.ini"))
            {
                sanitizedSettings = UnpackJoinSounds(dataDir, files, SanitizeRestoredSettingsBytes(files["settings.ini"]));
                sanitizedSettings = UnpackCrossImages(dataDir, files, sanitizedSettings);
            }
            if (restoreCustom && files.ContainsKey("custom.txt"))
            {
                byte[] cards = UnpackCardImages(dataDir, files), metadata;
                files.TryGetValue(CustomStore.MetaName, out metadata);
                string meta = CustomStore.RebindMetadata(files["custom.txt"], cards, metadata);
                remember(Path.Combine(dataDir,CustomStore.MetaName));
                remember(Path.Combine(dataDir,CustomStore.MetaName+".previous"));
                if (!CustomStore.SavePair(dataDir, meta, delegate { return writeFile(Path.Combine(dataDir, "custom.txt"), cards); }))
                    throw new Exception("写入卡片或分组信息失败");
            }

            if (restorePins && files.ContainsKey("pins.txt") && !writeFile(Path.Combine(dataDir, "pins.txt"), files["pins.txt"]))
                throw new IOException("写入 pins.txt 失败");

            if (restoreOverrides && files.ContainsKey("data-custom.txt"))
                if (!writeFile(Path.Combine(dataDir, "data-custom.txt"), files["data-custom.txt"]))
                    throw new Exception("写入 data-custom.txt 失败");

            if (restorePhrases && files.ContainsKey("phrases.json"))
                if (!writeFile(Path.Combine(dataDir, "phrases.json"), files["phrases.json"]))
                    throw new Exception("写入 phrases.json 失败");

            if (restoreServers && files.ContainsKey("servers.txt"))
                if (!writeFile(Path.Combine(dataDir, "servers.txt"), files["servers.txt"]))
                    throw new Exception("写入 servers.txt 失败");

            if (restoreCrossImg && files.ContainsKey("crosshair.png.b64"))
                if (!writeFile(Path.Combine(dataDir, "crosshair.png"), files["crosshair.png.b64"]))
                    throw new Exception("写入 crosshair.png 失败");

            // 设置最后提交，避免其他项失败后，退出时仍用内存中的旧配置覆盖已还原文件。
            if (notesBytes != null && !writeFile(Path.Combine(dataDir, PersonalNotes.FileName), notesBytes))
                throw new IOException("写入个人备注失败");
            if (sanitizedSettings != null)
            {
                string settingsContent = Encoding.UTF8.GetString(sanitizedSettings).TrimStart('\uFEFF');
                if (restoreCrossImg && files.ContainsKey("crosshair.png.b64"))
                {
                    string targetImg = Path.Combine(dataDir, "crosshair.png");
                    var lines = new List<string>(settingsContent.Replace("\r\n", "\n").Split('\n'));
                    string oldPath = "";
                    bool hasPresets = false;
                    for (int i = 0; i < lines.Count; i++)
                    {
                        string line = lines[i].TrimStart();
                        if (line.StartsWith("CrossImg=", StringComparison.Ordinal)) oldPath = line.Substring(9).Trim();
                        if (line.StartsWith("CrossPresets=", StringComparison.Ordinal)) hasPresets = true;
                    }
                    if (oldPath.Length > 0)
                        sanitizedSettings = MapCrossImages(sanitizedSettings, delegate(string path) {
                            return string.Equals(path, oldPath, StringComparison.OrdinalIgnoreCase) ? targetImg : path;
                        });
                    else if (!hasPresets) sanitizedSettings = Encoding.UTF8.GetBytes(settingsContent + "\r\nCrossImg=" + targetImg + "\r\n");
                }
                // 备份不携带凭据。只沿用目标机器已有的密文，不接受备份中的密钥或地址。
                string localSettings = Path.Combine(dataDir, "settings.ini");
                string localCipher = "", localHub = "";
                try
                {
                    foreach (var entry in SettingsStore.Read(localSettings))
                    {
                        if (entry.Key == "HubKeyEnc" && entry.Value.StartsWith("dpapi:", StringComparison.Ordinal))
                            localCipher = entry.Value;
                        if (entry.Key == "HubUrl" && ValidHub(entry.Value, Program.IsDev)) localHub = entry.Value;
                    }
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                if (localCipher.Length > 0 || localHub.Length > 0)
                {
                    string text = Encoding.UTF8.GetString(sanitizedSettings).TrimStart('\uFEFF');
                    if (localHub.Length > 0) text += "\r\nHubUrl=" + localHub;
                    if (localCipher.Length > 0) text += "\r\nHubKeyEnc=" + localCipher;
                    sanitizedSettings = Encoding.UTF8.GetBytes(text + "\r\n");
                }
                if (!writeFile(localSettings, sanitizedSettings))
                    throw new Exception("写入 settings.ini 失败");
            }
            return true;
        }
        catch (Exception ex)
        {
            err = ex.Message;
            while (undo.Count>0)
            {
                try { undo.Pop()(); }
                catch (Exception failure) { err+=" 回退失败："+failure.Message; }
            }
            return false;
        }
    }

    static Dictionary<string, string[]> ReadReplacementTables(byte[] raw)
    {
        if (raw == null || raw.Length == 0) return null;
        try
        {
            var tables = Data.ParseTables(new UTF8Encoding(false, true).GetString(raw), true);
            if (tables != null) foreach (var pair in tables)
                if (pair.Key != "杂项" && pair.Value.Length > 0) return tables;
        }
        catch (DecoderFallbackException) { }
        return null;
    }

    public static bool StagePendingDataFile(string srcVerifiedFile, string pendingPath, out string err)
    {
        err = "";
        try
        {
            if (string.IsNullOrEmpty(srcVerifiedFile) || !File.Exists(srcVerifiedFile))
            {
                err = "找不到待暂存的新版数据文件";
                return false;
            }
            byte[] raw = File.ReadAllBytes(srcVerifiedFile);
            if (ReadReplacementTables(raw) == null)
            {
                err = "新版数据文件格式校验失败";
                return false;
            }
            if (!AtomicWriteBytes(pendingPath, raw)) throw new IOException("保存新版暂存失败，原暂存已保留");
            if (!string.Equals(Path.GetFullPath(srcVerifiedFile), Path.GetFullPath(pendingPath), StringComparison.OrdinalIgnoreCase)) TryDeleteFile(srcVerifiedFile, 2);
            return true;
        }
        catch (Exception ex)
        {
            err = ex.Message;
            return false;
        }
    }

    public static bool ApplyPendingDataToDisk(
        string pendingPath, string targetPhrasesPath, string overridePath,
        bool clearAllOverrides, ICollection<string> tabsToClearOverride, out string err)
    {
        err = "";
        try
        {
            if (string.IsNullOrEmpty(pendingPath) || !File.Exists(pendingPath))
            {
                err = "待应用的数据文件不存在";
                return false;
            }
            byte[] raw = File.ReadAllBytes(pendingPath);
            if (ReadReplacementTables(raw) == null)
            {
                err = "待应用数据文件格式无效";
                return false;
            }
            if (!AtomicWriteBytes(targetPhrasesPath, raw))
            {
                err = "写入 phrases.json 失败";
                return false;
            }

            if (clearAllOverrides)
            {
                if (!string.IsNullOrEmpty(overridePath) && !TextFile.AtomicWriteText(overridePath, ""))
                    throw new IOException("新版指令表已写入，但清空本地修改失败。请检查文件权限后重试。");
            }
            else if (tabsToClearOverride != null && tabsToClearOverride.Count > 0 && !string.IsNullOrEmpty(overridePath) && File.Exists(overridePath))
            {
                var lines = File.ReadAllLines(overridePath, Encoding.UTF8);
                var sb = new StringBuilder();
                string cur = null;
                bool keepCur = true;
                var clearSet = new HashSet<string>(tabsToClearOverride, StringComparer.Ordinal);
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i] ?? "";
                    if (ln.StartsWith("###", StringComparison.Ordinal))
                    {
                        cur = ln.Substring(3).Trim();
                        keepCur = !clearSet.Contains(cur);
                        if (keepCur) sb.Append(ln).Append("\r\n");
                        continue;
                    }
                    if (cur != null && keepCur) sb.Append(ln).Append("\r\n");
                }
                if (!TextFile.AtomicWriteText(overridePath, sb.ToString()))
                    throw new IOException("新版指令表已写入，但保存本地修改失败。请检查文件权限后重试。");
            }

            TryDeleteFile(pendingPath, 2);
            return true;
        }
        catch (Exception ex)
        {
            err = ex.Message;
            return false;
        }
    }

    bool ConfirmMissingImages(string details)
    {
        return MessageBox.Show(Form.ActiveForm ?? this, details +
            "\r\n\r\n是否继续备份？\r\n是：仅在备份中将缺图卡片改为文字占位，保留标题和分组。\r\n否：取消备份，补齐图片后重试。",
            "卡片原图缺失", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    bool PrepareSettingsForBackup()
    {
        if (!settingsReloadFailed) return TrySaveSettings();
        // 读取失败后，禁止用默认值覆盖原文件。锁已解除时，直接备份磁盘内容。
        try
        {
            using (File.OpenRead(paths.Settings)) { return true; }
        }
        catch (FileNotFoundException) { return true; }
        catch (Exception ex) { Native.LogWarn("settings backup", ex); return false; }
    }

    bool CreateBackupSnapshot(string kind, string note, out string createdFile)
    {
        createdFile = "";
        string dir = paths.Backups;
        if (string.IsNullOrEmpty(dir)) return false;
        if (!PrepareSettingsForBackup()) { createdFile = "无法备份当前设置，请解除文件占用后重试。"; return false; }
        string tag = (kind == "auto") ? "auto" : "manual";
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        string path = Path.Combine(dir, stamp + "_" + tag + ".rxbak");
        for (int n = 1; File.Exists(path); n++)
        {
            if (n >= 100) { createdFile = "同一秒内备份重名过多，请重试"; return false; }
            path = Path.Combine(dir, stamp + "_" + n + "_" + tag + ".rxbak");
        }

        string crossImg = (overlay != null) ? overlay.CustomImagePath : "";
        string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
        string err;
        if (!CreateBackupArchiveToFile(path, paths.Root, exeDir, crossImg, tag, note, out err, ConfirmMissingImages))
        {
            createdFile = err;
            if (err == null) return false;
            Native.Log("backup fail (" + tag + "): " + err);
            return false;
        }
        createdFile = path;
        if (tag == "auto") PruneAutoBackups(dir, 10);
        Native.Log("backup ok (" + tag + "): " + Path.GetFileName(path) + " | " + note);
        return true;
    }

    bool ProtectBeforeChange(IWin32Window owner, string reason)
    {
        string path;
        if (CreateBackupSnapshot("auto", reason, out path)) return true;
        MessageBox.Show(owner, "无法备份当前数据，操作已停止。请检查磁盘空间和日志。", "备份失败");
        return false;
    }

    void QuickManualBackup()
    {
        string note = PromptText("一键备份本地数据", "备份备注（可选，方便日后辨认）：", "手动备份");
        if (note == null) return;
        string path;
        if (CreateBackupSnapshot("manual", note.Length == 0 ? "手动备份" : note, out path))
        {
            if (toast != null) toast.ShowText("已备份至 backups\\" + Path.GetFileName(path));
        }
        else
        {
            if (path != null) MessageBox.Show(this, "备份失败：" + path, "备份失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    void UpdatePendingDataStateUi()
    {
        if (lblPendingDataState == null) return;
        bool hasPend = !string.IsNullOrEmpty(paths.PendingData) && File.Exists(paths.PendingData);
        if (hasPend)
        {
            lblPendingDataState.Text = "有新版数据待确认，请点击左侧「数据对比与备份管理」";
            SetDynamicLabelColor(lblPendingDataState, Color.FromArgb(184, 88, 44));
        }
        else
        {
            lblPendingDataState.Text = "可按需恢复设置、卡片或指令表";
            SetDynamicLabelColor(lblPendingDataState, Color.FromArgb(110, 122, 140));
        }
    }

    void CheckPendingDataOnStartup()
    {
        try
        {
            string pend = paths.PendingData;
            if (string.IsNullOrEmpty(pend) || !File.Exists(pend))
            {
                UpdatePendingDataStateUi();
                return;
            }
            string cur = File.Exists(paths.Phrases) ? paths.Phrases : Data.SourcePath;
            if (!string.IsNullOrEmpty(cur) && File.Exists(cur))
            {
                if (string.Equals(Sha256File(pend), Sha256File(cur), StringComparison.OrdinalIgnoreCase))
                {
                    TryDeleteFile(pend, 1);
                    UpdatePendingDataStateUi();
                    return;
                }
            }
            UpdatePendingDataStateUi();
            if (toast != null)
                toast.ShowText("本地有待查看的新版指令表（phrases.new.json），可在「设置 → 数据对比与备份管理」中决定是否替换");
        }
        catch { }
    }

    bool DecideDataUpdateForSelfUpdate(bool dataChanged, string newVer, out bool replaceDataNow, out bool keepEditedTabs)
    {
        replaceDataNow = true;
        keepEditedTabs = true;

        if (!dataChanged)
        {
            return MessageBox.Show(this,
                "更新到 v" + newVer + "？\r\n\r\n" +
                "程序会自动下载、校验、原地替换并重启，你的设置和自定义数据都会保留。",
                "自动更新", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
        }

        if (dataUpdateMode == 1)
        {
            return MessageBox.Show(this,
                "更新到 v" + newVer + "（含数据表更新）？\r\n\r\n" +
                "将先自动备份旧数据，再更新未修改的官方页签；你在本地编辑过的页签、自定义复制与设置都会保留。",
                "自动更新", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
        }

        if (dataUpdateMode == 2)
        {
            replaceDataNow = false;
            return MessageBox.Show(this,
                "更新到 v" + newVer + "？\r\n\r\n" +
                "按你的设置，新版指令表将先下载保存为 phrases.new.json，不自动替换当前指令表。",
                "自动更新", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
        }

        var overrides = LoadDataOverrides();
        if (overridesReadFailed)
        {
            MessageBox.Show(this,"读取自定义表失败，已停止更新。解除文件占用后请重启。");
            return false;
        }
        return PromptDataUpdateDialog(newVer, overrides, out replaceDataNow, out keepEditedTabs);
    }

    bool PromptDataUpdateDialog(string newVer, Dictionary<string, List<string>> overrides, out bool replaceNow, out bool keepEditedTabs)
    {
        replaceNow = true;
        keepEditedTabs = true;

        using (var dlg = new Form())
        {
            dlg.Text = "确认更新到 v" + newVer;
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.MinimizeBox = false;
            dlg.MaximizeBox = false;
            bool hasOv = (overrides != null && overrides.Count > 0);
            dlg.ClientSize = new Size(560, hasOv ? 344 : 308);
            dlg.Font = TrackFont("Microsoft YaHei UI", 9.5f, FontStyle.Regular);

            int y = 16;
            var lblHead = new Label();
            lblHead.Text = "新版 v" + newVer + " 同时包含「指令/物品等数据表（phrases.json）」更新。";
            lblHead.Font = TrackFont("Microsoft YaHei UI", 10f, FontStyle.Bold);
            lblHead.ForeColor = Color.FromArgb(26, 58, 104);
            lblHead.SetBounds(16, y, 528, 24);
            dlg.Controls.Add(lblHead);
            y += 28;

            var lblDesc = new Label();
            if (hasOv)
            {
                var names = new List<string>(overrides.Keys);
                lblDesc.Text = "检测到你曾在本机编辑过：" + string.Join("、", names.ToArray()) +
                               "\r\n（你的“自定义”页文案、设置、服务器收藏无论怎么选都会完整保留）";
                lblDesc.Height = 40;
            }
            else
            {
                lblDesc.Text = "新版指令表会先完整下载并校验到你本地，请选择本次更新后的处理方式\r\n（你的“自定义”页文案、设置、服务器收藏无论怎么选都会完整保留）：";
                lblDesc.Height = 40;
            }
            lblDesc.ForeColor = Color.FromArgb(75, 85, 102);
            lblDesc.SetBounds(16, y, 528, 40);
            dlg.Controls.Add(lblDesc);
            y += 48;

            var rbReplace = new RadioButton();
            rbReplace.Text = "下载并启用新版数据表（替换前自动备份配置和数据表）";
            rbReplace.Font = TrackFont("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            rbReplace.SetBounds(16, y, 528, 24);
            rbReplace.Checked = true;
            dlg.Controls.Add(rbReplace);
            y += 28;

            var chkKeepOv = new CheckBox();
            chkKeepOv.Text = "保留我在本机编辑过的上述页签（仅更新未改过的页；不勾则全部采用新版）";
            chkKeepOv.SetBounds(36, y, 504, 24);
            chkKeepOv.Checked = true;
            chkKeepOv.Visible = hasOv;
            dlg.Controls.Add(chkKeepOv);
            if (hasOv) y += 30;

            var rbStage = new RadioButton();
            rbStage.Text = "先下载新版指令表到本地（存为 phrases.new.json），暂不替换当前列表";
            rbStage.Font = TrackFont("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            rbStage.SetBounds(16, y, 528, 24);
            dlg.Controls.Add(rbStage);
            y += 26;

            var lblStageTip = new Label();
            lblStageTip.Text = "更新重启后当前表保持原样，可随时到「关于 → 数据对比与备份管理」\r\n查看差异并手动应用。";
            lblStageTip.ForeColor = Color.FromArgb(110, 122, 140);
            lblStageTip.SetBounds(36, y, 504, 42);
            dlg.Controls.Add(lblStageTip);
            y += 48;

            rbReplace.CheckedChanged += delegate { chkKeepOv.Enabled = rbReplace.Checked; };

            var bOk = new Button();
            bOk.Text = "开始更新";
            bOk.DialogResult = DialogResult.OK;
            bOk.SetBounds(348, dlg.ClientSize.Height - 46, 96, 32);
            dlg.Controls.Add(bOk);

            var bCancel = new Button();
            bCancel.Text = "取消";
            bCancel.DialogResult = DialogResult.Cancel;
            bCancel.SetBounds(452, dlg.ClientSize.Height - 46, 92, 32);
            dlg.Controls.Add(bCancel);

            dlg.AcceptButton = bOk;
            dlg.CancelButton = bCancel;
            ThemeDialog(dlg);

            if (dlg.ShowDialog(this) != DialogResult.OK) return false;
            replaceNow = rbReplace.Checked;
            keepEditedTabs = chkKeepOv.Checked;
            return true;
        }
    }

    bool PromptRestoreChecklistDialog(
        IWin32Window owner, string title, string created, string note, Dictionary<string, byte[]> files,
        out bool rCustom, out bool rOverrides, out bool rPhrases,
        out bool rSettings, out bool rServers, out bool rCrossImg, out bool rPins, out bool rNotes)
    {
        rCustom = rOverrides = rPhrases = rSettings = rServers = rCrossImg = rPins = rNotes = false;
        using (var dlg = new Form())
        {
            dlg.Text = title;
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.MinimizeBox = false;
            dlg.MaximizeBox = false;
            dlg.Font = TrackFont("Microsoft YaHei UI", 9.5f, FontStyle.Regular);

            var lblMeta = new Label();
            lblMeta.Text = "备份时间：" + (string.IsNullOrEmpty(created) ? "未知" : created)
                         + (string.IsNullOrEmpty(note) ? "" : ("　·　" + note));
            lblMeta.ForeColor = Color.FromArgb(40, 74, 120);
            lblMeta.SetBounds(16, 14, 448, 22);
            dlg.Controls.Add(lblMeta);

            var lblWarn = new Label();
            lblWarn.Text = "还原前会自动保存保护快照。\r\n快照不含卡片原图和密钥，无法完整回滚。";
            lblWarn.ForeColor = Color.FromArgb(110, 120, 136);
            lblWarn.SetBounds(16, 40, 448, 42);
            dlg.Controls.Add(lblWarn);

            int y = 84;
            Func<string, string, CheckBox> addChk = delegate(string key, string label)
            {
                if (!files.ContainsKey(key)) return null;
                var cb = new CheckBox();
                cb.Text = label;
                cb.Checked = true;
                cb.SetBounds(20, y, 440, 24);
                dlg.Controls.Add(cb);
                y += 28;
                return cb;
            };

            CheckBox cCustom = addChk("custom.txt", "自定义复制（含本地图片、分组、星标和卡片快捷键）");
            CheckBox cPins = addChk("pins.txt", "常用收藏（星标）");
            CheckBox cNotes = addChk(PersonalNotes.FileName, "个人备注和验证状态（替换全部个人备注）");
            CheckBox cOv = addChk("data-custom.txt", "用户编辑过的指令表修改 (data-custom.txt)");
            CheckBox cPhr = addChk("phrases.json", "官方基准指令/物品数据表 (phrases.json)");
            if (cPhr != null && ReadReplacementTables(files["phrases.json"]) == null)
            {
                cPhr.Checked = cPhr.Enabled = false;
                cPhr.Visible = false;
                dlg.Controls.Add(new Label { Text = "指令底表为空或损坏，已跳过。其他内容仍可还原。", Bounds = cPhr.Bounds });
            }
            bool hasAssets = new List<string>(files.Keys).Exists(delegate(string key) { return key.StartsWith(CrossAsset, StringComparison.Ordinal); });
            CheckBox cSet = addChk("settings.ini", hasAssets ? "软件设置、热键、倒计时和准星方案（含图片）" : "软件设置、热键、倒计时和准星方案");
            if (cSet != null && new List<string>(files.Keys).Exists(delegate(string key) { return key.StartsWith(SoundAsset, StringComparison.Ordinal); }))
                cSet.Text += "、自定义提示音";
            CheckBox cSrv = addChk("servers.txt", "服务器收藏夹 (servers.txt)");
            CheckBox cImg = addChk("crosshair.png.b64", "自定义准星图片 (crosshair.png)");

            dlg.AutoScaleMode = AutoScaleMode.None;
            var runtimeHint = new Label { Left = 16, Top = y + 4, Width = 448, Height = 40 };
            dlg.Controls.Add(runtimeHint);
            y += 40;
            dlg.ClientSize = new Size(480, y + 60);

            var bOk = new Button();
            bOk.Text = "确定还原";
            bOk.DialogResult = DialogResult.OK;
            bOk.SetBounds(268, y + 14, 96, 32);
            dlg.Controls.Add(bOk);

            var bCancel = new Button();
            bCancel.Text = "取消";
            bCancel.DialogResult = DialogResult.Cancel;
            bCancel.SetBounds(372, y + 14, 92, 32);
            dlg.Controls.Add(bCancel);

            Action updateSelection = delegate {
                bool any = false;
                foreach (Control item in dlg.Controls) if (item is CheckBox && ((CheckBox)item).Checked) any = true;
                bOk.Enabled = any;
                bool settings = cSet != null && cSet.Checked;
                runtimeHint.Text = !any ? "请选择至少一项可还原内容。" : settings ? "还原设置会停止当前进服任务、手动倒计时和运行中的按键规则。"
                    : cSrv != null && cSrv.Checked && joinSession.Active ? "还原服务器列表会停止当前进服任务。" : "仅替换勾选的内容。";
            };
            foreach (Control item in dlg.Controls) if (item is CheckBox) ((CheckBox)item).CheckedChanged += delegate { updateSelection(); };
            updateSelection();
            dlg.AcceptButton = bOk;
            dlg.CancelButton = bCancel;
            ThemeDialog(dlg);

            if (dlg.ShowDialog(owner) != DialogResult.OK) return false;
            rCustom = (cCustom != null && cCustom.Checked);
            rOverrides = (cOv != null && cOv.Checked);
            rPhrases = (cPhr != null && cPhr.Checked);
            rSettings = (cSet != null && cSet.Checked);
            rServers = (cSrv != null && cSrv.Checked);
            rCrossImg = (cImg != null && cImg.Checked);
            rPins = cPins != null && cPins.Checked;
            rNotes = cNotes != null && cNotes.Checked;
            return rCustom || rOverrides || rPhrases || rSettings || rServers || rCrossImg || rPins || rNotes;
        }
    }

    bool HotReloadRestoredState(bool customChanged, bool dataChanged, bool settingsChanged, bool serversChanged, bool crossImgChanged)
    {
        try
        {
            if (settingsChanged) settingsReloadFailed = true;
            if ((settingsChanged || serversChanged) && joinSession.Active) StopActiveJoin(null, "stop: restore");
            if (settingsChanged)
            {
                ReleaseAllActiveMacros("restore");
                countdown.Stop();
                timerFlashDim = false;
                timerPulseAlpha = 1.0f;
            }
            if (customChanged || settingsChanged) heldCardKeys.Clear();
            if (customChanged)
            {
                cardStore.Load();
                if (cardStore.ReadFailed) throw new IOException("卡片读取失败");
                RebuildCustomPage();
            }

            if (dataChanged)
            {
                string phrasesFile = (!string.IsNullOrEmpty(paths.Phrases) && File.Exists(paths.Phrases))
                    ? paths.Phrases : Data.SourcePath;
                if (!string.IsNullOrEmpty(phrasesFile) && !Data.Load(phrasesFile)) throw new IOException("指令表读取失败");
                overridesReadFailed = false;
                var overrides = LoadDataOverrides();
                if (overridesReadFailed) throw new IOException("自定义表读取失败");
                for (int i = 0; i < dataTabLabels.Length; i++)
                {
                    string lbl = dataTabLabels[i];
                    string[] baseData = GetLoadedDataArrayForTab(lbl);
                    dataTabBase[i] = baseData;
                    List<string> ovList;
                    if (overrides.TryGetValue(lbl, out ovList))
                        dataTabLists[i] = new List<string>(ovList);
                    else
                        dataTabLists[i] = new List<string>(baseData);
                    RebuildDataPage(i, false);
                }
            }

            if (serversChanged)
            {
                ResetTimerFollow("");
                favList = new string[0];
                favCount = new int[0];
                favName = new string[0];
                favMax = new int[0];
                LoadFavs();
                if (favoritesReadFailed) throw new IOException("服务器收藏读取失败");
                FillSrvList();
                ApplyModeUi();
            }

            if (settingsChanged)
            {
                crossImgToLoad = "";
                if (!LoadSettings()) throw new IOException("设置读取失败");
                navRail.SetCollapsed(navRailCollapsed);
                RenderBulletins();
                UpdateTrayIconVisibility();
                ApplyDevToolsTab(devToolsOn);
                ApplyTheme();
                FillSrvList();
                ApplyModeUi();
                UpdateHotkeyLabels();
                if (!hotkeysOff) ApplyHotkeys();
                if (overlay.CustomImage != null) overlay.CustomImage.Dispose();
                overlay.CustomImage = null;
                overlay.CustomImagePath = "";
                if (!string.IsNullOrEmpty(crossImgToLoad)) LoadCrosshairImage(crossImgToLoad, true);
                overlay.CenterAndRedraw();
                ReconcileCrossPreset();
                SyncSettingsPageUi();
                settingsReloadFailed = false;
            }
            else if (crossImgChanged && File.Exists(Path.Combine(paths.Root, "crosshair.png")))
            {
                LoadCrosshairImage(Path.Combine(paths.Root, "crosshair.png"), true);
                ReconcileCrossPreset();
            }

            if ((settingsChanged || serversChanged) && timerAutoSync) SyncTimerFromServerStatus(true);
            UpdatePendingDataStateUi();
            SyncSettingsPageUi();
            RefreshUi(true);
            return true;
        }
        catch (Exception ex)
        {
            Native.Log("hot reload restore EX: " + ex.Message);
            return false;
        }
    }

    static string[] GetLoadedDataArrayForTab(string label)
    {
        if (label == "指令表") return Data.Command ?? new string[0];
        if (label == "技能表") return Data.Ability ?? new string[0];
        if (label == "物品表") return Data.Weapon ?? new string[0];
        if (label == "模型表") return Data.Model ?? new string[0];
        if (label == "角色表") return Data.Job ?? new string[0];
        if (label == "SCP角色") return Data.Scp ?? new string[0];
        return new string[0];
    }

    static Dictionary<string, int> IndexDiffRows(IList<string> rows, List<string> keys)
    {
        var index = new Dictionary<string, int>();
        var seen = new Dictionary<string, int>();
        string major = "", sub = "";
        for (int i = 0; rows != null && i < rows.Count; i++)
        {
            string name, joined;
            string key = TabDiffItemKey(rows[i], seen, ref major, ref sub, out name, out joined);
            keys.Add(key);
            index[key] = i;
        }
        return index;
    }

    static string[] DiffRowFields(string raw)
    {
        string name, main, alt, ulx, note;
        DevSplitItem(raw, out name, out main, out alt, out ulx, out note);
        return new string[] { name, main, alt, ulx, note };
    }

    static void AppendDiffRow(StringBuilder text, IList<string> before, int oldIndex, IList<string> after, int newIndex)
    {
        string[] oldFields = DiffRowFields(oldIndex < 0 ? null : before[oldIndex]);
        string[] newFields = DiffRowFields(newIndex < 0 ? null : after[newIndex]);
        if (oldIndex >= 0 && newIndex >= 0 &&
            DevJoinItem(oldFields[0], oldFields[1], oldFields[2], oldFields[3], oldFields[4]) ==
            DevJoinItem(newFields[0], newFields[1], newFields[2], newFields[3], newFields[4])) return;

        text.AppendLine().Append(oldIndex < 0 ? "新增　" : newIndex < 0 ? "移除　" : "修改　")
            .Append(newIndex < 0 ? oldFields[0] : newFields[0]);
        if (oldIndex >= 0) text.Append("　当前第 ").Append(oldIndex + 1).Append(" 行");
        if (newIndex >= 0) text.Append("　目标第 ").Append(newIndex + 1).Append(" 行");
        text.AppendLine();
        string[] labels = { "标题", "指令", "备用指令", "ULX", "注解" };
        for (int j = 1; j < labels.Length; j++)
        {
            if (oldFields[j] == newFields[j]) continue;
            if (oldIndex >= 0) text.Append("    前 · ").Append(labels[j]).Append("：").AppendLine(oldFields[j].Length == 0 ? "（空）" : oldFields[j]);
            if (newIndex >= 0) text.Append("    后 · ").Append(labels[j]).Append("：").AppendLine(newFields[j].Length == 0 ? "（空）" : newFields[j]);
        }
    }

    static string BuildTableDiffPreview(IList<string> before, string[] after, out string summary)
    {
        int a, c, d;
        ComputeTabDiff(before, after, out a, out c, out d, null, null, null);
        var text = new StringBuilder();
        var oldKeys = new List<string>();
        var newKeys = new List<string>();
        var oldIndex = IndexDiffRows(before, oldKeys);
        var newIndex = IndexDiffRows(after, newKeys);
        if (a == 0 && c == 0 && d == 0)
        {
            // 同一键下的原文也必须相同，避免把格式差异报成纯排序。
            bool rawChanged = false;
            for (int i = 0; i < newKeys.Count; i++)
            {
                int prev = oldIndex[newKeys[i]];
                if ((before[prev] ?? "") != (after[i] ?? "")) rawChanged = true;
                if (prev != i) text.Append("第 ").Append(prev + 1).Append(" 行 → 第 ").Append(i + 1)
                    .Append(" 行　").AppendLine(DiffRowFields(after[i])[0]);
            }
            summary = !rawChanged ? "仅排序变化" : text.Length == 0 ? "仅存储格式不同" : "排序和存储格式不同";
            return text.ToString();
        }
        summary = "新增 " + a + " / 修改 " + c + " / 移除 " + d;
        for (int i = 0; i < newKeys.Count; i++)
        {
            int prev;
            if (!oldIndex.TryGetValue(newKeys[i], out prev)) prev = -1;
            AppendDiffRow(text, before, prev, after, i);
        }
        for (int i = 0; i < oldKeys.Count; i++)
            if (!newIndex.ContainsKey(oldKeys[i])) AppendDiffRow(text, before, i, after, -1);
        return text.ToString();
    }

    static string DescribeTableChange(List<string> local, string[] target, bool compareLocal, out string counts)
    {
        return compareLocal ? BuildTableDiffPreview(target, local.ToArray(), out counts)
                            : BuildTableDiffPreview(local, target, out counts);
    }

    void ShowDiffDetailsDialog(IWin32Window owner, string title, Dictionary<string, string[]> targetTables, string direction, bool compareLocal = false)
    {
        var summary = new StringBuilder().AppendLine(direction);
        var headings = new List<string>();
        var pages = new List<string>();
        for (int i = 0; i < dataTabLabels.Length; i++)
        {
            string tab = dataTabLabels[i];
            string[] targetArr;
            if (!targetTables.TryGetValue(tab, out targetArr) || targetArr == null) continue;
            if (TabListEquals(dataTabLists[i], targetArr)) continue;
            string counts;
            string details = DescribeTableChange(dataTabLists[i], targetArr, compareLocal, out counts);
            string heading = "【" + tab + "】 " + counts;
            headings.Add(heading);
            pages.Add(direction + "\r\n\r\n" + heading + "\r\n" + details);
            summary.AppendLine(heading);
        }
        if (pages.Count == 0) summary.AppendLine("已对比的表没有差异。");

        using (var f = new Form())
        {
            f.Text = title;
            f.FormBorderStyle = FormBorderStyle.Sizable;
            f.StartPosition = FormStartPosition.CenterParent;
            f.AutoScaleMode = AutoScaleMode.None;
            f.MinimumSize = new Size(520, 380);
            f.ClientSize = new Size(640, 480);
            f.Font = TrackFont("Microsoft YaHei UI", 9.5f, FontStyle.Regular);

            var tb = new TextBox();
            tb.Multiline = true;
            tb.ReadOnly = true;
            tb.ScrollBars = ScrollBars.Vertical;
            tb.WordWrap = true;
            tb.Dock = DockStyle.Fill;
            f.Controls.Add(tb);

            var tables = new ComboBox();
            tables.DropDownStyle = ComboBoxStyle.DropDownList;
            tables.Dock = DockStyle.Top;
            tables.AccessibleName = "选择差异表";
            tables.Items.Add("全部表 · 变更摘要");
            tables.Items.AddRange(headings.ToArray());
            tables.SelectedIndexChanged += delegate
            {
                int index = tables.SelectedIndex - 1;
                tb.Text = index < 0 ? summary.ToString() : pages[index];
                tb.Select(0, 0);
                tb.ScrollToCaret();
            };
            tables.SelectedIndex = pages.Count == 0 ? 0 : 1;
            f.Controls.Add(tables);

            var bar = new Panel();
            bar.Dock = DockStyle.Bottom;
            bar.Width = f.ClientSize.Width;
            bar.Height = 46;
            var copy = new Button();
            copy.Text = "复制全部变更摘要";
            copy.SetBounds(12, 8, 154, 30);
            copy.Enabled = pages.Count > 0;
            copy.Click += delegate
            {
                copy.Text = TrySetClipboardText(summary.ToString()) ? "摘要已复制" : "复制失败，点击重试";
            };
            bar.Controls.Add(copy);
            var bClose = new Button();
            bClose.Text = "关闭";
            bClose.DialogResult = DialogResult.OK;
            bClose.SetBounds(530, 8, 96, 30);
            bClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bar.Controls.Add(bClose);
            f.Controls.Add(bar);

            f.AcceptButton = bClose;
            f.CancelButton = bClose;
            ThemeDialog(f);
            tb.Select(0, 0);
            f.ShowDialog(owner);
        }
    }

    bool dataFetchBusy;
    Action<string> notifyDataFetch;

    void ShowDataBackupManager(IWin32Window owner)
    {
        using (var dlg = new Form())
        {
            dlg.Text = "数据对比与本地备份管理";
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.MinimizeBox = false;
            dlg.MaximizeBox = false;
            dlg.ClientSize = new Size(780, 620);
            dlg.Font = TrackFont("Microsoft YaHei UI", 9.5f, FontStyle.Regular);

            var lblPendingInfo = new Label();
            lblPendingInfo.SetBounds(14, 12, 752, 22);
            lblPendingInfo.AutoEllipsis = true;
            lblPendingInfo.Font = TrackFont("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            dlg.Controls.Add(lblPendingInfo);

            var btnFetchData = new Button(); btnFetchData.Text = "检查/拉取最新数据"; btnFetchData.SetBounds(14, 40, 146, 30);
            var btnDiffDetail = new Button(); btnDiffDetail.Text = "查看详细差异"; btnDiffDetail.SetBounds(166, 40, 112, 30);
            var btnApplyKeep = new Button(); btnApplyKeep.Text = "采用新版(保留自改页)"; btnApplyKeep.SetBounds(284, 40, 166, 30);
            var btnApplyAll = new Button(); btnApplyAll.Text = "全部换新(清除自改)"; btnApplyAll.SetBounds(456, 40, 156, 30);
            var btnDiscardPend = new Button(); btnDiscardPend.Text = "放弃待更新暂存"; btnDiscardPend.SetBounds(618, 40, 148, 30);
            dlg.Controls.AddRange(new Control[] { btnFetchData, btnDiffDetail, btnApplyKeep, btnApplyAll, btnDiscardPend });

            var lvTabs = new BufferedListView();
            lvTabs.View = View.Details;
            lvTabs.FullRowSelect = true;
            lvTabs.GridLines = false;
            lvTabs.HideSelection = false;
            lvTabs.MultiSelect = false;
            lvTabs.SetBounds(14, 78, 752, 194);
            lvTabs.Columns.Add("数据表", 104);
            lvTabs.Columns.Add("当前来源", 156);
            lvTabs.Columns.Add("条目数", 78);
            lvTabs.Columns.Add("差异对比", 390);
            dlg.Controls.Add(lvTabs);

            var lblTabHint = new Label();
            lblTabHint.Text = "提示：仅改动过的页签记入 data-custom.txt，未改页随官方底表更新。";
            lblTabHint.ForeColor = Color.FromArgb(110, 122, 140);
            lblTabHint.SetBounds(14, 284, 514, 20);
            lblTabHint.AutoEllipsis = true;
            dlg.Controls.Add(lblTabHint);

            var btnClearOneTab = new Button();
            btnClearOneTab.Text = "清除选中页本地修改（还原官方）";
            btnClearOneTab.SetBounds(534, 280, 232, 28);
            dlg.Controls.Add(btnClearOneTab);

            var lblBakSec = new Label();
            lblBakSec.Text = "本地备份（.rxbak）· 手动备份包含卡片原图，自动备份仅保存图片路径";
            lblBakSec.Font = TrackFont("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            lblBakSec.ForeColor = Color.FromArgb(26, 58, 104);
            lblBakSec.SetBounds(14, 318, 752, 22);
            dlg.Controls.Add(lblBakSec);

            var lvBackups = new BufferedListView();
            lvBackups.View = View.Details;
            lvBackups.FullRowSelect = true;
            lvBackups.GridLines = false;
            lvBackups.HideSelection = false;
            lvBackups.MultiSelect = false;
            lvBackups.SetBounds(14, 344, 752, 182);
            lvBackups.Columns.Add("备份时间", 170);
            lvBackups.Columns.Add("类型", 60);
            lvBackups.Columns.Add("备注", 208);
            lvBackups.Columns.Add("包含内容", 290);
            dlg.Controls.Add(lvBackups);

            var btnBakCreate = new Button(); btnBakCreate.Text = "＋ 立即备份"; btnBakCreate.SetBounds(14, 536, 118, 32);
            var btnBakRestore = new Button(); btnBakRestore.Text = "还原选中…"; btnBakRestore.SetBounds(138, 536, 112, 32);
            var btnBakExport = new Button(); btnBakExport.Text = "导出当前(.rxbak)"; btnBakExport.SetBounds(256, 536, 136, 32);
            var btnBakImport = new Button(); btnBakImport.Text = "从外部读取…"; btnBakImport.SetBounds(398, 536, 126, 32);
            var btnBakDel = new Button(); btnBakDel.Text = "删除"; btnBakDel.SetBounds(530, 536, 86, 32);
            var btnBakDir = new Button(); btnBakDir.Text = "打开备份目录"; btnBakDir.SetBounds(622, 536, 144, 32);
            dlg.Controls.AddRange(new Control[] { btnBakCreate, btnBakRestore, btnBakExport, btnBakImport, btnBakDel, btnBakDir });

            var lblStatusBar = new Label();
            lblStatusBar.SetBounds(14, 583, 642, 22);
            lblStatusBar.AutoEllipsis = true;
            lblStatusBar.ForeColor = Color.FromArgb(90, 100, 116);
            dlg.Controls.Add(lblStatusBar);

            var btnClose = new Button();
            btnClose.Text = "关闭";
            btnClose.DialogResult = DialogResult.OK;
            btnClose.SetBounds(666, 578, 100, 32);
            dlg.Controls.Add(btnClose);

            Dictionary<string, string[]> pendingTables = null;
            List<string> backupPaths = new List<string>();

            Action refreshTabs = delegate
            {
                lvTabs.Items.Clear();
                pendingTables = null;
                bool hasPend = !string.IsNullOrEmpty(paths.PendingData) && File.Exists(paths.PendingData);
                if (hasPend)
                {
                    try { pendingTables = ReadReplacementTables(File.ReadAllBytes(paths.PendingData)); }
                    catch { pendingTables = null; }
                }

                var ovSet = new HashSet<string>(LoadOverrideTabNames(paths.Overrides), StringComparer.Ordinal);
                int sumAdd = 0, sumChg = 0, sumDel = 0;

                for (int i = 0; i < dataTabLabels.Length; i++)
                {
                    string lbl = dataTabLabels[i];
                    bool isOv = ovSet.Contains(lbl) || !TabListEquals(dataTabLists[i], i < dataTabBase.Length ? dataTabBase[i] : null);
                    string srcTxt = isOv ? "本地自定义修改" : "官方底表 (phrases.json)";

                    string diffTxt = "一致";
                    if (pendingTables != null)
                    {
                        string[] pArr;
                        if (pendingTables.TryGetValue(lbl, out pArr))
                        {
                            int a, c, d;
                            ComputeTabDiff(dataTabLists[i], pArr, out a, out c, out d, null, null, null);
                            sumAdd += a; sumChg += c; sumDel += d;
                            diffTxt = (a == 0 && c == 0 && d == 0) ? (TabListEquals(dataTabLists[i], pArr) ? "与新版一致" : "排序或存储格式不同")
                                : string.Format("对比新版：新增 {0} / 修改 {1} / 移除 {2}", a, c, d);
                        }
                    }
                    else if (isOv && i < dataTabBase.Length)
                    {
                        int a, c, d;
                        ComputeTabDiff(dataTabBase[i], dataTabLists[i], out a, out c, out d, null, null, null);
                        diffTxt = string.Format("相对底表：新增 {0} / 修改 {1} / 移除 {2}", a, c, d);
                    }

                    var it = new ListViewItem(lbl);
                    it.Tag = isOv ? "ov" : "";
                    it.SubItems.Add(srcTxt);
                    it.SubItems.Add(dataTabLists[i].Count + " 条");
                    it.SubItems.Add(diffTxt);
                    lvTabs.Items.Add(it);
                }

                bool usablePend = (pendingTables != null);
                btnApplyKeep.Enabled = !dataFetchBusy && usablePend;
                btnApplyAll.Enabled = !dataFetchBusy && usablePend;
                btnDiscardPend.Enabled = !dataFetchBusy && hasPend;
                btnDiffDetail.Enabled = usablePend || ovSet.Count > 0;

                if (usablePend)
                {
                    lblPendingInfo.Text = string.Format("⚠ 检测到已下载的新版数据表（phrases.new.json）：合计新增 {0}、修改 {1}、移除 {2}", sumAdd, sumChg, sumDel);
                    SetDynamicLabelColor(lblPendingInfo, Color.FromArgb(184, 88, 44));
                }
                else if (hasPend)
                {
                    lblPendingInfo.Text = "新版暂存无法读取或格式无效，请重新拉取数据。当前底表未更改。";
                    SetDynamicLabelColor(lblPendingInfo, ThemePalette.Warning);
                }
                else
                {
                    lblPendingInfo.Text = "当前暂无待应用的新版数据（可点下方按钮检查最新官方数据或管理本地备份）";
                    SetDynamicLabelColor(lblPendingInfo, Color.FromArgb(26, 58, 104));
                }
                btnClearOneTab.Enabled = false;
            };

            lvTabs.SelectedIndexChanged += delegate
            {
                bool canClr = (lvTabs.SelectedItems.Count > 0 && Convert.ToString(lvTabs.SelectedItems[0].Tag) == "ov");
                btnClearOneTab.Enabled = canClr;
            };

            // 仅缓存当前对话框的列表行。实际恢复始终重读文件并执行完整校验。
            var summaryRows = new Dictionary<string, Tuple<long, DateTime, ListViewItem>>(StringComparer.OrdinalIgnoreCase);
            Action refreshBackups = delegate
            {
                lvBackups.Items.Clear();
                backupPaths.Clear();
                string dir = paths.Backups;
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    var files = new List<string>(Directory.GetFiles(dir, "*.rxbak"));
                    files.Sort(delegate(string a, string b) { return string.CompareOrdinal(b, a); });
                    for (int i = 0; i < files.Count; i++)
                    {
                        long length;
                        DateTime modified;
                        try
                        {
                            var info = new FileInfo(files[i]);
                            length = info.Length;
                            modified = info.LastWriteTimeUtc;
                        }
                        catch (IOException) { continue; }
                        catch (UnauthorizedAccessException) { continue; }
                        Tuple<long, DateTime, ListViewItem> cached;
                        if (summaryRows.TryGetValue(files[i], out cached) && cached.Item1 == length && cached.Item2 == modified)
                        {
                            backupPaths.Add(files[i]);
                            lvBackups.Items.Add((ListViewItem)cached.Item3.Clone());
                            continue;
                        }
                        string cr, vr, kd, nt, pErr;
                        List<string> bKeys;
                        if (!ParseBackupSummary(files[i], out cr, out vr, out kd, out nt, out bKeys, out pErr))
                            continue;
                        backupPaths.Add(files[i]);
                        var tags = new List<string>();
                        if (bKeys.Contains("custom.txt")) tags.Add("自定义复制");
                        if (bKeys.Contains("pins.txt")) tags.Add("常用收藏");
                        if (bKeys.Contains(PersonalNotes.FileName)) tags.Add("个人备注");
                        if (bKeys.Contains("data-custom.txt")) tags.Add("指令修改");
                        if (bKeys.Contains("phrases.json")) tags.Add("底表");
                        if (bKeys.Contains("settings.ini")) tags.Add("设置");
                        if (bKeys.Contains("servers.txt")) tags.Add("收藏夹");
                        if (bKeys.Contains("crosshair.png.b64") || bKeys.Exists(delegate(string k) { return k.StartsWith(CrossAsset, StringComparison.Ordinal); })) tags.Add("准星图");

                        var item = new ListViewItem(string.IsNullOrEmpty(cr) ? Path.GetFileNameWithoutExtension(files[i]) : cr);
                        item.SubItems.Add(kd == "auto" ? "自动" : "手动");
                        item.SubItems.Add(nt ?? "");
                        item.SubItems.Add(string.Join(" · ", tags.ToArray()));
                        summaryRows[files[i]] = Tuple.Create(length, modified, (ListViewItem)item.Clone());
                        lvBackups.Items.Add(item);
                    }
                }
                btnBakRestore.Enabled = lvBackups.SelectedItems.Count > 0;
                btnBakDel.Enabled = lvBackups.SelectedItems.Count > 0;
            };

            lvBackups.SelectedIndexChanged += delegate
            {
                bool hasSel = lvBackups.SelectedItems.Count > 0;
                btnBakRestore.Enabled = hasSel;
                btnBakDel.Enabled = hasSel;
            };

            notifyDataFetch = delegate(string status)
            {
                if (dlg.IsDisposed) return;
                btnFetchData.Enabled = !dataFetchBusy;
                lblStatusBar.Text = status;
                refreshTabs();
            };
            btnFetchData.Click += delegate
            {
                if (dataFetchBusy) return;
                if (updBusy) { lblStatusBar.Text = "正在检查或下载更新，请稍后再试"; return; }
                if (string.IsNullOrEmpty(updateUrl) || !IsAllowedUpdateUrl(updateUrl))
                {
                    lblStatusBar.Text = "未配置有效的 https:// 更新地址";
                    return;
                }
                dataFetchBusy = true;
                notifyDataFetch("正在查询并比对线上最新指令表…");
                string uUrl = updateUrl;
                var th = new Thread(delegate()
                {
                    string statusMsg = "";
                    try
                    {
                        string json = HttpGetTextWithMirrors(uUrl, 10000, false);
                        string dUrl = MiniJson.JsonField(json, "dataUrl");
                        string dSha = MiniJson.JsonField(json, "dataSha256");
                        if (!IsAllowedUpdateUrl(dUrl) || string.IsNullOrEmpty(dSha) || dSha.Length != 64)
                            throw new Exception("线上清单未提供有效的 https:// 数据表下载地址");

                        string current = File.Exists(paths.Phrases) ? paths.Phrases : Data.SourcePath;
                        string curSha = File.Exists(current) ? Sha256File(current) : "";
                        if (string.Equals(curSha, dSha, StringComparison.OrdinalIgnoreCase))
                        {
                            TryDeleteFile(paths.PendingData, 1);
                            statusMsg = "线上数据表与本机当前基准一致（SHA256 相同），已是最新";
                        }
                        else
                        {
                            string tmp = paths.PendingData + ".upd";
                            TryDeleteFile(tmp, 1);
                            if (!DownloadAndVerifyWithMirrors(dUrl, dSha, tmp, null, true))
                                throw new Exception("数据表下载或 SHA256 校验失败");
                            string sErr;
                            if (!StagePendingDataFile(tmp, paths.PendingData, out sErr))
                                throw new Exception(sErr);
                            statusMsg = "已下载最新官方数据到本地（phrases.new.json），请在上方表格查看差异并决定是否应用";
                        }
                    }
                    catch (Exception ex)
                    {
                        statusMsg = "检查/下载最新数据失败：" + ex.Message;
                    }

                    SafeBeginInvoke(delegate
                    {
                        dataFetchBusy = false;
                        UpdatePendingDataStateUi();
                        if (notifyDataFetch != null) notifyDataFetch(statusMsg);
                    });
                });
                th.IsBackground = true;
                try { th.Start(); }
                catch (Exception ex)
                {
                    dataFetchBusy = false;
                    notifyDataFetch("启动下载失败：" + ex.Message);
                }
            };

            btnDiffDetail.Click += delegate
            {
                if (pendingTables != null)
                    ShowDiffDetailsDialog(dlg, "待应用新版数据差异详情 (phrases.new.json)", pendingTables, "当前页面内容 → 待应用新版");
                else
                {
                    var baseMap = new Dictionary<string, string[]>();
                    for (int i = 0; i < dataTabLabels.Length; i++)
                        if (i < dataTabBase.Length) baseMap[dataTabLabels[i]] = dataTabBase[i];
                    ShowDiffDetailsDialog(dlg, "本地修改与当前底表差异", baseMap, "当前官方底表 → 本地当前内容", true);
                }
            };

            btnApplyKeep.Click += delegate
            {
                if (pendingTables == null) return;
                if (MessageBox.Show(dlg,
                        "用已下载的 phrases.new.json 替换本地官方底表，并保留你已改过的页签？\r\n" +
                        "（替换前会自动备份配置和数据表，可随时恢复）",
                        "应用新版数据", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                    return;
                string err;
                if (!ProtectBeforeChange(dlg, "应用新版数据(保留自改页)前自动备份")) return;
                if (!ApplyPendingDataToDisk(paths.PendingData, paths.Phrases, paths.Overrides, false, null, out err))
                {
                    MessageBox.Show(dlg, "应用失败：" + err, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                bool refreshed = HotReloadRestoredState(false, true, false, false, false);
                refreshTabs();
                refreshBackups();
                lblStatusBar.Text = refreshed ? "已应用新版数据到未修改页签，你的自定义页签已保留并自动备份" : "新版已写入，但界面刷新失败，请重启后核对。";
            };

            btnApplyAll.Click += delegate
            {
                if (pendingTables == null) return;
                if (MessageBox.Show(dlg,
                        "全部替换为新版官方数据（将清空 data-custom.txt 中你对指令/物品等表的本地修改）？\r\n" +
                        "（替换前会自动备份配置和数据表，“自定义”页文案和设置不会受影响）",
                        "全部采用新版", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
                    return;
                string err;
                if (!ProtectBeforeChange(dlg, "全部换新前自动备份")) return;
                if (!ApplyPendingDataToDisk(paths.PendingData, paths.Phrases, paths.Overrides, true, null, out err))
                {
                    MessageBox.Show(dlg, "替换失败：" + err, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                bool refreshed = HotReloadRestoredState(false, true, false, false, false);
                refreshTabs();
                refreshBackups();
                lblStatusBar.Text = refreshed ? "已全部更新为新版官方数据并即时刷新" : "新版已写入，但界面刷新失败，请重启后核对。";
            };

            btnDiscardPend.Click += delegate
            {
                if (MessageBox.Show(dlg, "删除本地暂存的 phrases.new.json（不影响正在使用的数据）？",
                        "删除暂存", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                    return;
                TryDeleteFile(paths.PendingData, 2);
                refreshTabs();
                UpdatePendingDataStateUi();
                lblStatusBar.Text = "已删除待应用暂存文件";
            };

            btnClearOneTab.Click += delegate
            {
                if (lvTabs.SelectedItems.Count == 0) return;
                string tabName = lvTabs.SelectedItems[0].Text;
                int idx = Array.IndexOf(dataTabLabels, tabName);
                if (idx < 0 || idx >= dataTabBase.Length) return;
                if (MessageBox.Show(dlg, "清除「" + tabName + "」的本机修改，改回跟随当前官方底表？\r\n（清除前会自动备份一次）",
                        "清除单页修改", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                    return;
                if (!ProtectBeforeChange(dlg, "还原单页(" + tabName + ")前自动备份")) return;
                var previous = dataTabLists[idx];
                dataTabLists[idx] = new List<string>(dataTabBase[idx]);
                if (!SaveDataOverrides())
                {
                    dataTabLists[idx] = previous;
                    MessageBox.Show(dlg, "无法保存修改，已保留原数据。", "还原失败");
                    return;
                }
                RebuildDataPage(idx, false);
                refreshTabs();
                refreshBackups();
                lblStatusBar.Text = "已将「" + tabName + "」还原为当前底表数据";
            };

            btnBakCreate.Click += delegate
            {
                string note = PromptText("创建本地备份", "备份备注（可选）：", "手动备份");
                if (note == null) return;
                string path;
                if (CreateBackupSnapshot("manual", note.Length == 0 ? "手动备份" : note, out path))
                {
                    refreshBackups();
                    lblStatusBar.Text = "已保存本地备份：" + Path.GetFileName(path);
                }
                else
                {
                    if (path != null) MessageBox.Show(dlg, "保存备份失败：" + path, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };

            Action<string> doRestoreFromPath = delegate(string bakFile)
            {
                string cr, vr, kd, nt, pErr;
                Dictionary<string, byte[]> bFiles;
                if (!ParseBackupArchive(bakFile, out cr, out vr, out kd, out nt, out bFiles, out pErr))
                {
                    MessageBox.Show(dlg, "读取备份失败：" + pErr, "无法还原", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                bool rC, rO, rP, rSe, rSv, rImg, rPins, rNotes;
                if (!PromptRestoreChecklistDialog(dlg, "选择要还原的内容", cr, nt, bFiles,
                    out rC, out rO, out rP, out rSe, out rSv, out rImg, out rPins, out rNotes))
                    return;

                string snapshot;
                if (!CreateBackupSnapshot("auto", "还原备份前自动保护", out snapshot))
                {
                    MessageBox.Show(dlg, "无法创建保护快照，未开始还原：" + snapshot, "备份失败");
                    return;
                }
                string rErr;
                if (!RestoreBackupFiles(paths.Root, bFiles, rC, rO, rP, rSe, rSv, rImg, out rErr, rPins, rNotes))
                {
                    refreshBackups();
                    lblStatusBar.Text = "还原未完成，部分文件可能已更改。请核对数据。";
                    MessageBox.Show(dlg, "还原未完成：" + rErr + "\r\n已尝试回退已写入的配置。请核对数据，必要时从以下快照选择还原：\r\n"
                        + snapshot + "\r\n快照已脱敏，不含卡片原图和密钥。", "还原未完成", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                if (rNotes) personalNotes = new PersonalNotes(paths.Root);
                if (rPins) LoadPins();
                bool refreshed = HotReloadRestoredState(rC, rO || rP, rSe, rSv, rImg) && (!rNotes || !personalNotes.ReadFailed);
                if (rPins || rC) ExpandLegacyCardPins();
                if (rNotes || rPins || rO || rP || rC)
                {
                    if ((rNotes || rPins) && !rO && !rP) for (int i = 0; i < dataTabLabels.Length; i++) RebuildDataPage(i, false);
                    RefreshFavoritesPage();
                    UpdateNavBadges();
                    Invalidate(true);
                }
                if (rPins && pinsReadFailed) refreshed = false;
                refreshTabs();
                refreshBackups();
                lblStatusBar.Text = refreshed ? "已按勾选项还原配置并即时生效（原状态已自动备份）" : "文件已还原，但部分内容未能重新加载。请重启后核对。";
                if (!refreshed) MessageBox.Show(dlg, lblStatusBar.Text, "还原后刷新失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };

            btnBakRestore.Click += delegate
            {
                if (lvBackups.SelectedIndices.Count == 0) return;
                int si = lvBackups.SelectedIndices[0];
                if (si < 0 || si >= backupPaths.Count) return;
                doRestoreFromPath(backupPaths[si]);
            };

            btnBakExport.Click += delegate
            {
                using (var sfd = new SaveFileDialog())
                {
                    sfd.Filter = "RX 工具箱备份包 (*.rxbak)|*.rxbak|所有文件 (*.*)|*.*";
                    sfd.FileName = "RX工具箱备份-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".rxbak";
                    sfd.Title = "导出完整配置备份";
                    try { sfd.InitialDirectory = paths.Backups; } catch { }
                    if (sfd.ShowDialog(dlg) != DialogResult.OK) return;
                    if (!PrepareSettingsForBackup()) { MessageBox.Show(dlg, "无法读取或保存当前设置，请解除文件占用后重试。", "导出失败"); return; }
                    string crossImg = (overlay != null) ? overlay.CustomImagePath : "";
                    string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
                    string eErr;
                    if (CreateBackupArchiveToFile(sfd.FileName, paths.Root, exeDir, crossImg, "manual", "手动导出备份", out eErr, ConfirmMissingImages))
                        lblStatusBar.Text = "已导出备份包：" + sfd.FileName;
                    else if (eErr != null)
                        MessageBox.Show(dlg, "导出失败：" + eErr, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };

            btnBakImport.Click += delegate
            {
                using (var ofd = new OpenFileDialog())
                {
                    ofd.Filter = "RX 工具箱备份包 (*.rxbak)|*.rxbak|所有文件 (*.*)|*.*";
                    ofd.Title = "读取外部备份包";
                    if (ofd.ShowDialog(dlg) != DialogResult.OK) return;
                    doRestoreFromPath(ofd.FileName);
                }
            };

            btnBakDel.Click += delegate
            {
                if (lvBackups.SelectedIndices.Count == 0) return;
                int si = lvBackups.SelectedIndices[0];
                if (si < 0 || si >= backupPaths.Count) return;
                string f = backupPaths[si];
                if (MessageBox.Show(dlg, "确定删除选中的本地备份文件？\r\n" + Path.GetFileName(f),
                        "删除备份", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                    return;
                TryDeleteFile(f, 2);
                refreshBackups();
                lblStatusBar.Text = "已删除备份：" + Path.GetFileName(f);
            };

            btnBakDir.Click += delegate
            {
                try
                {
                    if (!string.IsNullOrEmpty(paths.Backups) && !Directory.Exists(paths.Backups))
                        Directory.CreateDirectory(paths.Backups);
                    using (var p = System.Diagnostics.Process.Start(paths.Backups)) { }
                }
                catch (Exception ex) { lblStatusBar.Text = "打开失败：" + ex.Message; }
            };

            dlg.AcceptButton = btnClose;
            dlg.CancelButton = btnClose;
            try
            {
                if (dataFetchBusy) notifyDataFetch("正在查询并比对线上最新指令表…");
                else refreshTabs();
                refreshBackups();
                ThemeDialog(dlg);
                dlg.ShowDialog(owner);
            }
            finally { notifyDataFetch = null; }
        }
    }
}
