using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using WSize = Windows.Foundation.Size;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

public partial class MainForm
{
    string lastFailedUploadNote = "";

    // ---------------- 在线版本库（Pages Functions + KV） ----------------
    string HubBase()
    {
        return (hubUrl ?? "").TrimEnd('/');
    }

    static bool ValidHub(string url, bool dev)
    {
        if (!IsAllowedUpdateUrl(url, dev)) return false;
        var uri = new Uri(url);
        return uri.Query.Length == 0 && uri.Fragment.Length == 0 && uri.UserInfo.Length == 0
            && (uri.IsLoopback && dev || uri.Host == "rx-toolbox.pages.dev" && uri.AbsolutePath.TrimEnd('/') == "/api");
    }

    static Exception HubHttpError(WebResponse response)
    {
        using (response)
        {
            var http = response as HttpWebResponse;
            string error = "";
            try { error = MiniJson.JsonField(HttpResponseReader.ReadResponseTextBounded(response, 65536), "error"); }
            catch { }
            return new IOException("HTTP " + (http == null ? 0 : (int)http.StatusCode)
                + (string.IsNullOrEmpty(error) ? "" : ": " + error));
        }
    }

    string HubRequestOnce(string url, string method, byte[] postBytes, bool useProxy, string key)
    {
        var req = CreateHttpRequest(url, 20000, "RXToolbox/" + AppInfo.APP_VERSION_NUM, useProxy);
        req.Method = method;
        req.AllowAutoRedirect = false;
        req.Headers["X-Key"] = key ?? "";
        if (postBytes != null)
        {
            req.ContentType = "application/json; charset=utf-8";
            req.ContentLength = postBytes.Length;
            using (var st = req.GetRequestStream()) st.Write(postBytes, 0, postBytes.Length);
        }
        using (var resp = (HttpWebResponse)req.GetResponse())
            return HttpResponseReader.ReadResponseTextBounded(resp, 4 * 1024 * 1024);
    }

    string HubCall(string baseUrl, string key, string path, string method, string body)
    {
        if (!ValidHub(baseUrl, Program.IsDev)) throw new Exception("请检查版本库地址。");
        string url = baseUrl + path;
        byte[] postBytes = body != null ? Encoding.UTF8.GetBytes(body) : null;
        string raw = null;
        try
        {
            raw = HubRequestOnce(url, method, postBytes, true, key);
        }
        catch (WebException we)
        {
            if (we.Response != null) throw HubHttpError(we.Response);
            // POST 超时可能已经写入。不能自动重发，否则可能重复提交。
            if (method != "GET" || we.Status == WebExceptionStatus.ProtocolError) throw;
            try
            {
                raw = HubRequestOnce(url, method, postBytes, false, key);
            }
            catch (WebException we2)
            {
                if (we2.Response != null) throw HubHttpError(we2.Response);
                throw;
            }
        }
        if (!string.IsNullOrEmpty(raw) && raw.IndexOf("\"ok\":false", StringComparison.Ordinal) >= 0)
        {
            string srvErr = MiniJson.JsonField(raw, "error");
            throw new Exception(string.IsNullOrEmpty(srvErr) ? "请求被服务器拒绝" : srvErr);
        }
        return raw;
    }

    static string Sha256Text(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text ?? "");
        using (var sha = new System.Security.Cryptography.SHA256Managed())
        {
            byte[] hash = sha.ComputeHash(bytes);
            var sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
            return sb.ToString();
        }
    }

    static string HubStr(Dictionary<string, object> o, string k)
    {
        object v;
        if (!o.TryGetValue(k, out v) || v == null) return "";
        if (v is double) return ((long)Math.Round((double)v)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "";
    }

    internal static List<string[]> ParseHubList(string json)
    {
        var rows = new List<string[]>();
        if (string.IsNullOrEmpty(json)) throw new FormatException();
        var root = MiniJson.Parse(json) as Dictionary<string, object>;
        if (root == null || !root.ContainsKey("ok") || !true.Equals(root["ok"])) throw new FormatException();
        object itemsObj;
        if (!root.TryGetValue("items", out itemsObj)) throw new FormatException();
        var items = itemsObj as List<object>;
        if (items == null) throw new FormatException();
        for (int i = 0; i < items.Count; i++)
        {
            var o = items[i] as Dictionary<string, object>;
            if (o == null) throw new FormatException();
            string id = HubStr(o, "id");
            if (!Regex.IsMatch(id, "^[a-z0-9-]+$")) throw new FormatException();
            string ts = HubStr(o, "ts");
            string when = ts;
            try
            {
                DateTime dt = DateTime.Parse(ts, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);
                when = dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            }
            catch { }
            rows.Add(new string[] {
                when,
                HubStr(o, "author"),
                HubStr(o, "note"),
                HubStr(o, "size"),
                id
            });
        }
        return rows;
    }

    internal static string HubErrorText(Exception ex)
    {
        string m = ex == null ? "" : ex.Message;
        string low = m.ToLowerInvariant();
        if (m.IndexOf("unauthorized", StringComparison.OrdinalIgnoreCase) >= 0)
            return "密钥无效或未填写，请检查版本库设置";
        if (m.IndexOf("forbidden", StringComparison.OrdinalIgnoreCase) >= 0)
            return "该密钥没有权限执行此操作（只有管理员密钥可删除）";
        if (low.Contains("rate limited") || low.Contains("daily write quota"))
            return "操作过于频繁或已达到今日写入配额上限，请稍后再试";
        if (low.Contains("timed out") || low.Contains("超时"))
            return "连接服务器超时，检查网络或服务器地址";
        if (low.Contains("resolve") || low.Contains("解析"))
            return "无法解析域名，请检查网络和服务器地址";
        if (low.Contains("502") || low.Contains("503") || low.Contains("500"))
            return "服务器暂时不可用，稍后再试";
        if (low.Contains("connection") || low.Contains("连接"))
            return "连不上服务器，检查网络或地址是否填错";
        return m;
    }

    void ShowSelectedVersionDetail(string prefixLine)
    {
        if (lvVersions == null || txtDevStatus == null) return;
        if (lvVersions.SelectedItems.Count == 0)
        {
            if (!string.IsNullOrEmpty(prefixLine)) DevSetStatus(prefixLine);
            return;
        }
        var it = lvVersions.SelectedItems[0];
        string when = it.Text ?? "";
        string who = it.SubItems.Count > 1 ? (it.SubItems[1].Text ?? "") : "";
        string rawNote = "";
        if (it.SubItems.Count > 2)
        {
            object tagNote = it.SubItems[2].Tag;
            rawNote = tagNote != null ? Convert.ToString(tagNote) : (it.SubItems[2].Text ?? "");
        }
        string sz = it.SubItems.Count > 3 ? (it.SubItems[3].Text ?? "") : "";
        string id = Convert.ToString(it.Tag) ?? "";

        var sb = new StringBuilder();
        if (!string.IsNullOrEmpty(prefixLine)) sb.Append(prefixLine).Append("\r\n");
        sb.Append("选中版本：").Append(when);
        if (who.Length > 0) sb.Append("　|　提交人：").Append(who);
        if (sz.Length > 0) sb.Append("　|　大小：").Append(sz);
        if (id.Length > 0) sb.Append("　|　ID：").Append(id);
        sb.Append("\r\n----------------------------------------\r\n");
        if (string.IsNullOrWhiteSpace(rawNote))
            sb.Append("（无备注说明）");
        else
            sb.Append(rawNote.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        DevSetStatus(sb.ToString());
    }

    volatile bool hubBusy = false;
    bool hubDrawing, hubPrompt;
    int hubContext, hubRetries;
    System.Windows.Forms.Timer hubRetry;
    readonly HubReconciliation hubChanges = new HubReconciliation();

    // 服务器已确认提交或删除，但 KV 列表可能仍返回更早的快照。
    internal sealed class HubReconciliation
    {
        internal readonly List<string[]> Pending = new List<string[]>();
        readonly Dictionary<string, DateTime> removed = new Dictionary<string, DateTime>();
        internal void Reset() { Pending.Clear(); removed.Clear(); }
        internal void Deleted(string id, DateTime now)
        {
            Pending.RemoveAll(row => row[4] == id);
            removed[id] = now.AddMinutes(3);
        }
        internal List<string[]> Merge(List<string[]> incoming, DateTime now)
        {
            foreach (string id in new List<string>(removed.Keys)) if (removed[id] <= now) removed.Remove(id);
            var seen = new HashSet<string>();
            var rows = new List<string[]>();
            foreach (var row in incoming)
            {
                if (removed.ContainsKey(row[4])) continue;
                if (seen.Add(row[4])) rows.Add(row);
            }
            Pending.RemoveAll(row => seen.Contains(row[4]));
            rows.InsertRange(0, Pending);
            return rows;
        }
    }

    void InvalidateHubContext()
    {
        hubContext++;
        if (hubRetry != null) hubRetry.Stop();
        hubChanges.Reset();
        lastFailedUploadNote = "";
        if (lvVersions != null) lvVersions.Items.Clear();
        DevSetStatus("版本库设置已更改。请刷新列表后再选择版本。");
    }

    void ScheduleHubRefresh(bool restart)
    {
        if (restart) hubRetries = 0;
        if (hubRetry == null)
        {
            hubRetry = new System.Windows.Forms.Timer(uiComponents);
            hubRetry.Tick += delegate
            {
                if (hubBusy || hubPrompt) return;
                hubRetry.Stop();
                if (isClosing || activeNavKey != "dev" || !Visible) return;
                hubRetries++;
                DevHubRefresh();
            };
        }
        hubRetry.Stop();
        if (hubRetries >= 3) return;
        hubRetry.Interval = new int[] { 6000, 20000, 45000 }[hubRetries];
        hubRetry.Start();
    }

    void DrawVersions(List<string[]> rows, string selectedId)
    {
        hubDrawing = true;
        lvVersions.BeginUpdate();
        try
        {
            lvVersions.Items.Clear();
            foreach (var row in rows)
            {
                string note = row[2] ?? "";
                var item = new ListViewItem(row[0]) { Tag = row[4], ToolTipText = note };
                item.SubItems.Add(row[1]);
                item.SubItems.Add(note.Replace('\r', ' ').Replace('\n', ' ')).Tag = note;
                int size;
                item.SubItems.Add(int.TryParse(row[3], out size) ? (size / 1024.0).ToString("0.#") + " KB" : row[3]);
                lvVersions.Items.Add(item);
                if (row[4] == selectedId) item.Selected = true;
            }
        }
        finally { lvVersions.EndUpdate(); hubDrawing = false; }
        if (lvVersions.SelectedItems.Count > 0) lvVersions.SelectedItems[0].EnsureVisible();
    }

    void HubRunAsync(string busyMsg, string path, string method, string body, Action<string, Exception> done)
    {
        if (hubBusy)
        {
            toast.ShowText("正在请求服务器，请稍候…");
            return;
        }
        hubBusy = true;
        string endpoint = HubBase(), key = hubKey;
        int context = hubContext;
        txtHubUrl.ReadOnly = txtHubKey.ReadOnly = true;
        DevSetStatus(busyMsg);
        ThreadPool.QueueUserWorkItem(delegate
        {
            string res = null;
            Exception err = null;
            try { res = HubCall(endpoint, key, path, method, body); }
            catch (Exception ex) { err = ex; }
            SafeBeginInvoke(delegate
            {
                hubBusy = false;
                txtHubUrl.ReadOnly = txtHubKey.ReadOnly = false;
                if (context == hubContext && endpoint == HubBase() && key == hubKey) done(res, err);
            });
        });
    }

    void DevHubRefresh()
    {
        HubRunAsync("正在刷新版本列表…", "/list", "GET", null,
            delegate(string json, Exception ex)
            {
                if (ex != null)
                {
                    DevSetStatus("刷新失败，保留上次结果：" + HubErrorText(ex));
                    return;
                }
                List<string[]> rows;
                try { rows = ParseHubList(json); }
                catch (FormatException) { DevSetStatus("版本列表格式异常，请稍后重试。"); return; }
                if (lvVersions == null) return;
                string selected = lvVersions.SelectedItems.Count == 0 ? "" : Convert.ToString(lvVersions.SelectedItems[0].Tag);
                rows = hubChanges.Merge(rows, DateTime.UtcNow);
                DrawVersions(rows, selected);
                bool waiting = hubChanges.Pending.Count > 0;
                ShowSelectedVersionDetail("当前显示 " + rows.Count + " 个版本。" + (waiting ? "已提交，等待云端列表同步。" : ""));
                if (waiting) ScheduleHubRefresh(false);
                else if (hubRetry != null) hubRetry.Stop();
            });
    }

    void DevHubUpload()
    {
        if (string.IsNullOrEmpty(hubKey))
        {
            DevSetStatus("请先在“密钥”框中填写密钥后再上传。");
            return;
        }
        if (hubBusy)
        {
            toast.ShowText("正在请求服务器，请稍候…");
            return;
        }
        // 上传者由服务器按密钥绑定，客户端不再询问
        int added = 0, changed = 0, deleted = 0;
        for (int i = 0; i < dataTabLists.Length; i++)
        {
            int a, c, d;
            ComputeTabDiff(dataTabBase[i], dataTabLists[i], out a, out c, out d, null, null, null);
            added += a; changed += c; deleted += d;
        }
        hubPrompt = true;
        string note;
        try { note = PromptText("提交完整快照 · 相对官方底表新增 " + added + "、修改 " + changed + "、删除 " + deleted,
            "提交说明（可留空）", lastFailedUploadNote, true); }
        finally { hubPrompt = false; }
        if (note == null) return;
        string data = BuildDataSnapshot(false, "", note);
        string body = "{\"note\":\"" + MiniJson.JsonEsc(note) +
                      "\",\"sha256\":\"" + Sha256Text(data) +
                      "\",\"data\":\"" + MiniJson.JsonEsc(data) + "\"}";
        HubRunAsync("正在上传数据到服务器…", "/submit", "POST", body,
            delegate(string resp, Exception ex)
            {
                if (ex != null)
                {
                    lastFailedUploadNote = note;
                    DevSetStatus((ex is WebException ? "无法确认提交结果，请先刷新列表，避免重复提交。" : "提交失败：") + HubErrorText(ex) + "（已暂存说明）");
                    return;
                }
                string id = ConfirmedHubId(resp);
                if (id.Length > 0)
                {
                    lastFailedUploadNote = "";
                    string who = MiniJson.JsonField(resp, "author");
                    var pending = new string[] { "等待列表同步", who, note, Encoding.UTF8.GetByteCount(data).ToString(), id };
                    hubChanges.Pending.Insert(0, pending);
                    var current = new List<string[]> { pending };
                    foreach (ListViewItem item in lvVersions.Items)
                        if (Convert.ToString(item.Tag) != id) current.Add(new string[] { item.Text, item.SubItems[1].Text, Convert.ToString(item.SubItems[2].Tag), item.SubItems[3].Text, Convert.ToString(item.Tag) });
                    DrawVersions(current, id);
                    DevSetStatus("已提交，等待云端列表同步。版本 ID：" + id);
                    ScheduleHubRefresh(true);
                }
                else
                {
                    lastFailedUploadNote = note;
                    DevSetStatus("未收到有效的提交确认。请先刷新列表，提交说明已暂存。");
                }
            });
    }

    static string ConfirmedHubId(string json)
    {
        try
        {
            var obj = MiniJson.Parse(json ?? "") as Dictionary<string, object>;
            if (obj == null || !obj.ContainsKey("ok") || !true.Equals(obj["ok"])) return "";
            string id = HubStr(obj, "id");
            return Regex.IsMatch(id, "^[a-z0-9-]+$") ? id : "";
        }
        catch (FormatException) { return ""; }
    }

    void DevHubDownload()
    {
        if (lvVersions == null || lvVersions.SelectedItems.Count == 0)
        {
            DevSetStatus("请先在列表中选择一个版本。");
            return;
        }
        string id = Convert.ToString(lvVersions.SelectedItems[0].Tag);
        HubRunAsync("正在从服务器下载版本 " + id + "…", "/get?id=" + Uri.EscapeDataString(id), "GET", null,
            delegate(string resp, Exception ex)
            {
                if (ex != null)
                {
                    DevSetStatus("下载失败：" + HubErrorText(ex));
                    return;
                }
                string data = "";
                string metaSha = "";
                try
                {
                    var rootObj = MiniJson.Parse(resp) as Dictionary<string, object>;
                    if (rootObj != null && rootObj.ContainsKey("ok") && true.Equals(rootObj["ok"]))
                    {
                        data = HubStr(rootObj, "data");
                        object metaObj;
                        if (rootObj.TryGetValue("meta", out metaObj))
                        {
                            var metaDict = metaObj as Dictionary<string, object>;
                            if (metaDict != null) metaSha = HubStr(metaDict, "sha").Trim();
                        }
                    }
                }
                catch { data = ""; }
                if (string.IsNullOrEmpty(data))
                {
                    DevSetStatus("无法获取该版本数据：" + resp);
                    return;
                }
                if (metaSha.Length > 0 && !string.Equals(Sha256Text(data), metaSha, StringComparison.OrdinalIgnoreCase))
                {
                    DevSetStatus("下载数据 SHA-256 校验失败，已中止应用。");
                    return;
                }
                string meta;
                var parsed = ParseDataSnapshot(data, out meta);
                if (parsed.Count == 0)
                {
                    DevSetStatus("数据解析失败，格式异常。");
                    return;
                }
                var sb = new StringBuilder();
                foreach (var kv in parsed)
                {
                    int i = Array.IndexOf(dataTabLabels, kv.Key), a, c, d;
                    if (i < 0) continue;
                    ComputeTabDiff(dataTabLists[i], kv.Value, out a, out c, out d, null, null, null);
                    sb.AppendFormat("· {0}：新增 {1}、修改 {2}、删除 {3}\r\n", kv.Key, a, c, d);
                }
                if (sb.Length == 0) { DevSetStatus("快照中没有本程序支持的数据表。"); return; }
                hubPrompt = true;
                DialogResult answer;
                try { answer = MessageBox.Show(this, "版本 " + id + "\r\n" + meta + "\r\n" + sb + "\r\n应用到本地？程序会先备份，再替换上述数据表。",
                    "确认应用快照", MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2); }
                finally { hubPrompt = false; }
                if (answer != DialogResult.OK)
                {
                    DevSetStatus("已取消应用版本 " + id + "。");
                    return;
                }
                if (!ApplyDataOverrides(parsed, "应用线上版本(" + id + ")前自动备份")) return;
                DevSetStatus("已应用版本 " + id + "（原数据已自动备份），已即时生效。");
            });
    }

    void DevHubDelete()
    {
        if (lvVersions == null || lvVersions.SelectedItems.Count == 0)
        {
            DevSetStatus("请先在列表中选择一个版本。");
            return;
        }
        if (hubBusy)
        {
            toast.ShowText("正在请求服务器，请稍候…");
            return;
        }
        var it = lvVersions.SelectedItems[0];
        string id = Convert.ToString(it.Tag);
        string who = it.SubItems.Count > 1 ? it.SubItems[1].Text : "";
        string note = it.SubItems.Count > 2 ? it.SubItems[2].Text : "";
        string ask = "确定要从服务器删除这个版本吗？\r\n\r\n" + it.Text + "　" + who + "\r\n" + note +
                     "\r\n\r\n删除后无法恢复，所有人的列表中也会同步移除。";
        hubPrompt = true;
        try { if (MessageBox.Show(this, ask, "删除版本", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return; }
        finally { hubPrompt = false; }
        HubRunAsync("正在删除版本 " + id + "…", "/del?id=" + Uri.EscapeDataString(id), "POST", "",
            delegate(string resp, Exception ex)
            {
                if (ex != null)
                {
                    DevSetStatus((ex is WebException ? "无法确认删除结果，请刷新列表核对。" : "删除失败：") + HubErrorText(ex));
                    return;
                }
                if (ConfirmedHubId(resp) == id)
                {
                    hubChanges.Deleted(id, DateTime.UtcNow);
                    if (it.ListView == lvVersions) lvVersions.Items.Remove(it);
                    DevSetStatus("已删除版本：" + id);
                    ScheduleHubRefresh(true);
                }
                else if (resp != null && resp.IndexOf("forbidden", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    DevSetStatus("当前身份没有删除权限，请使用管理员密钥。");
                }
                else
                {
                    DevSetStatus("未收到该版本的删除确认，请刷新列表核对。");
                }
            });
    }

    static readonly byte[] HUB_KEY_ENTROPY = Encoding.UTF8.GetBytes("RXToolbox.HubKey.v1");

    internal static string ProtectHubKey(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        try
        {
            byte[] raw = Encoding.UTF8.GetBytes(plain);
            byte[] enc = System.Security.Cryptography.ProtectedData.Protect(
                raw, HUB_KEY_ENTROPY, System.Security.Cryptography.DataProtectionScope.CurrentUser);
            return "dpapi:" + Convert.ToBase64String(enc);
        }
        catch (Exception ex)
        {
            Native.LogWarn("ProtectHubKey", ex);
            return "";
        }
    }

    internal static string UnprotectHubKey(string encoded)
    {
        if (string.IsNullOrEmpty(encoded)) return "";
        if (!encoded.StartsWith("dpapi:", StringComparison.Ordinal)) return encoded;
        try
        {
            byte[] enc = Convert.FromBase64String(encoded.Substring(6));
            byte[] raw = System.Security.Cryptography.ProtectedData.Unprotect(
                enc, HUB_KEY_ENTROPY, System.Security.Cryptography.DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(raw);
        }
        catch (Exception ex)
        {
            Native.LogWarn("UnprotectHubKey", ex);
            return "";
        }
    }

    void LoadHubSettings()
    {
        try
        {
            if (string.IsNullOrEmpty(paths.Settings) || !File.Exists(paths.Settings)) return;
            string encVal = "";
            string plainVal = "";
            foreach (string line in File.ReadAllLines(paths.Settings, Encoding.UTF8))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                if (k == "DevTools") devToolsOn = (v == "1");
                else if (k == "HubUrl") hubUrl = v;
                else if (k == "HubKeyEnc") encVal = v;
                else if (k == "HubKey") plainVal = v;
            }
            string dec = UnprotectHubKey(encVal);
            hubKey = !string.IsNullOrEmpty(dec) ? dec : plainVal;
        }
        catch (Exception ex) { Native.LogWarn("LoadHubSettings", ex); }
    }

    void SaveHubSettings()
    {
        SaveSettings();
    }

    // ---------------- 开发者工具 ----------------
    // 数据快照文件格式（Tab 分隔，Excel 可直接打开）：

    string BuildDataSnapshot(bool submission, string author, string note)
    {
        var sb = new StringBuilder();
        sb.Append("# RX 工具箱 数据表\n");
        sb.Append("# 版本 ").Append(AppInfo.APP_VERSION_NUM).Append("\n");
        sb.Append("# 时间 ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm")).Append("\n");
        if (submission)
        {
            sb.Append("# 提交人 ").Append(DevCell(author)).Append("\n");
            sb.Append("# 说明 ").Append(DevCell(note)).Append("\n");
        }
        else if (!string.IsNullOrEmpty(note))
        {
            sb.Append("# 说明 ").Append(DevCell(note)).Append("\n");
        }
        sb.Append("# 每行一条，Tab 分隔：标题 / 主指令 / 备用 / ulx / 备注。空行和 # 开头的行会被忽略。\n");
        sb.Append("# 主指令留空的行是分组标题（界面上显示为蓝色）。\n\n");
        for (int i = 0; i < dataTabLabels.Length; i++)
        {
            sb.Append("【").Append(dataTabLabels[i]).Append("】\n");
            sb.Append("标题\t主指令\t备用\tulx\t备注\n");
            List<string> rows = dataTabLists[i];
            for (int k = 0; k < rows.Count; k++)
            {
                string t, m, a, u, n;
                DevSplitItem(rows[k], out t, out m, out a, out u, out n);
                sb.Append(DevCell(t)).Append('\t').Append(DevCell(m)).Append('\t')
                  .Append(DevCell(a)).Append('\t').Append(DevCell(u)).Append('\t')
                  .Append(DevCell(n)).Append('\n');
            }
            sb.Append("\n");
        }
        return sb.ToString();
    }

    static string UnescapeDevCell(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\\' && i + 1 < s.Length)
            {
                char n = s[i + 1];
                if (n == 'n') { sb.Append("\r\n"); i++; continue; }
                if (n == 'r') { i++; continue; }
                if (n == 't') { sb.Append('\t'); i++; continue; }
                if (n == '\\') { sb.Append('\\'); i++; continue; }
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    internal static Dictionary<string, List<string>> ParseDataSnapshot(string text, out string meta)
    {
        meta = "";
        var map = new Dictionary<string, List<string>>();
        if (string.IsNullOrEmpty(text)) return map;
        string[] lines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
        string cur = null;
        bool headerSkipped = false;
        foreach (string raw in lines)
        {
            string line = raw ?? "";
            if (line.Length == 0) { headerSkipped = false; continue; }
            if (line[0] == '#')
            {
                if (line.StartsWith("# 提交人", StringComparison.Ordinal) ||
                    line.StartsWith("# 说明", StringComparison.Ordinal) ||
                    line.StartsWith("# 版本", StringComparison.Ordinal))
                    meta += UnescapeDevCell(line.Substring(1).Trim()) + "　";
                continue;
            }
            if (line[0] == '【')
            {
                int end = line.IndexOf('】');
                cur = end > 1 ? line.Substring(1, end - 1) : null;
                if (cur != null && !map.ContainsKey(cur)) map[cur] = new List<string>();
                headerSkipped = false;
                continue;
            }
            if (cur == null) continue;
            if (!headerSkipped && line.StartsWith("标题", StringComparison.Ordinal)) { headerSkipped = true; continue; }
            string[] cells = line.Split('\t');
            string title = cells.Length > 0 ? UnescapeDevCell(cells[0]) : "";
            string main = cells.Length > 1 ? UnescapeDevCell(cells[1]) : "";
            string alt = cells.Length > 2 ? UnescapeDevCell(cells[2]) : "";
            string ulx = cells.Length > 3 ? UnescapeDevCell(cells[3]) : "";
            string note = cells.Length > 4 ? UnescapeDevCell(cells[4]) : "";
            if (title.Length == 0) continue;
            map[cur].Add(DevJoinItem(title, main, alt, ulx, note));
        }
        return map;
    }

    void DevSetStatus(string text)
    {
        if (txtDevStatus == null) return;
        txtDevStatus.Text = text ?? "";
        txtDevStatus.SelectionStart = 0;
        txtDevStatus.SelectionLength = 0;
    }

    void DevExport(bool submission)
    {
        try
        {
            string author = "", note = "";
            if (submission)
            {
                author = PromptText("生成本次提交", "提交人（你的名字或昵称）：", "");
                if (author == null) return;
                note = PromptText("生成本次提交", "这次改了什么（支持多行，可留空）：", "", true);
                if (note == null) note = "";
            }
            string path;
            using (var dlg = new SaveFileDialog())
            {
                dlg.Filter = submission ? "提交包 (*.rxdata)|*.rxdata|所有文件 (*.*)|*.*"
                                        : "数据快照 (*.rxdata)|*.rxdata|所有文件 (*.*)|*.*";
                dlg.FileName = (submission ? "RX提交-" : "RX数据-") + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".rxdata";
                dlg.Title = submission ? "保存提交包" : "导出数据表";
                dlg.InitialDirectory = Path.GetDirectoryName(paths.Overrides);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                path = dlg.FileName;
            }
            File.WriteAllText(path, BuildDataSnapshot(submission, author, note), new UTF8Encoding(true));
            DevSetStatus("已保存：" + path + "\r\n\r\n" +
                (submission ? "将该文件发送给作者即可。" : "可用 Excel 打开编辑，完成后再点击“导入数据”。"));
        }
        catch (Exception ex)
        {
            DevSetStatus("导出失败：" + ex.Message);
        }
    }

    void DevImport()
    {
        try
        {
            string path;
            using (var dlg = new OpenFileDialog())
            {
                dlg.Filter = "数据文件 (*.rxdata;*.txt;*.tsv)|*.rxdata;*.txt;*.tsv|所有文件 (*.*)|*.*";
                dlg.Title = "导入数据表";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                path = dlg.FileName;
            }
            string meta;
            var parsed = ParseDataSnapshot(File.ReadAllText(path, Encoding.UTF8), out meta);
            if (parsed.Count == 0)
            {
                DevSetStatus("未在该文件中识别到任何数据表。\r\n请确认其为通过“导出数据”或“生成提交包”生成的 .rxdata 文件。");
                return;
            }

            // 统计差异
            var report = new StringBuilder();
            int totalNew = 0, totalDel = 0, totalChg = 0;
            foreach (var kv in parsed)
            {
                int idx = Array.IndexOf(dataTabLabels, kv.Key);
                if (idx < 0) { report.Append("· ").Append(kv.Key).Append("：本程序没有这个表，已跳过\r\n"); continue; }
                int add, chg, del;
                ComputeTabDiff(dataTabLists[idx], kv.Value, out add, out chg, out del, null, null, null);
                totalNew += add; totalDel += del; totalChg += chg;
                report.Append("· ").Append(kv.Key).Append("：共 ").Append(kv.Value.Count)
                      .Append(" 条，新增 ").Append(add).Append("、修改 ").Append(chg)
                      .Append("、删除 ").Append(del).Append("\r\n");
            }

            string msg = (meta.Length > 0 ? meta + "\r\n\r\n" : "") + report +
                "\r\n合计：新增 " + totalNew + "，修改 " + totalChg + "，删除 " + totalDel + "\r\n\r\n" +
                "应用后将自动先创建一个本地备份，并仅保存与官方基准有差异的页签，是否继续？";
            if (MessageBox.Show(this, msg, "导入预览", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
                return;

            if (!ApplyDataOverrides(parsed, "导入 .rxdata 数据前自动备份")) return;
            DevSetStatus(report.ToString() + "\r\n已保存差异页签并即时刷新页面（原数据已自动备份）。");
        }
        catch (Exception ex)
        {
            DevSetStatus("导入失败：" + ex.Message);
        }
    }

    // 把表写进内存并重建页面：导入/下载后不用重启
    void HotApplyOverrides(Dictionary<string, List<string>> tables)
    {
        if (tables == null || dataTabLabels == null) return;
        foreach (var kv in tables)
        {
            int idx = Array.IndexOf(dataTabLabels, kv.Key);
            if (idx < 0 || idx >= dataTabLists.Length) continue;
            dataTabLists[idx] = new List<string>(kv.Value);
            RebuildDataPage(idx);
        }
    }


    bool ApplyDataOverrides(Dictionary<string, List<string>> tables, string autoBakReason)
    {
        if (!ProtectBeforeChange(this, autoBakReason)) return false;
        HotApplyOverrides(tables);   // 立刻生效，不用重启
        if (SaveDataOverrides()) return true;
        HotReloadRestoredState(false, true, false, false, false);
        DevSetStatus("未能写入本地修改，已重新读取磁盘数据。");
        return false;
    }

    Panel BuildDevPage()
    {
        var page = new Panel();
        page.Text = "开发者工具";
        page.BackColor = Color.White;
        Font fBody = TrackFont("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
        Font fHint = TrackFont("Microsoft YaHei UI", 9f, FontStyle.Regular);

        var host = new Panel();
        host.Dock = DockStyle.Fill;
        host.BackColor = Color.White;
        host.AutoScroll = true;
        page.Controls.Add(host);

        int x = 20, y = 16, w = 700;

        var t1 = new Label();
        t1.Text = "本地数据";
        t1.Font = TrackFont("Microsoft YaHei UI", 15f, FontStyle.Bold);
        t1.ForeColor = Color.FromArgb(26, 58, 104);
        t1.SetBounds(x, y, w, 34);
        t1.UseMnemonic = false;
        host.Controls.Add(t1);
        y += 38;

        var t2 = new Label();
        t2.Text = "导入前可查看各表的变化。应用快照会自动备份当前数据。";
        t2.Font = fHint;
        t2.ForeColor = Color.FromArgb(112, 124, 142);
        t2.SetBounds(x, y, w, 22);
        t2.UseMnemonic = false;
        host.Controls.Add(t2);
        y += 34;

        var bExport = new Button();
        bExport.Text = "导出数据";
        bExport.FlatStyle = FlatStyle.Flat;
        bExport.FlatAppearance.BorderColor = Color.FromArgb(180, 205, 238);
        bExport.SetBounds(x, y, 120, 34);
        bExport.Click += delegate { DevExport(false); };
        host.Controls.Add(bExport);

        var bSubmit = new Button();
        bSubmit.Text = "生成提交包";
        bSubmit.FlatStyle = FlatStyle.Flat;
        bSubmit.FlatAppearance.BorderColor = Color.FromArgb(180, 205, 238);
        bSubmit.SetBounds(x + 130, y, 120, 34);
        bSubmit.Click += delegate { DevExport(true); };
        host.Controls.Add(bSubmit);

        var bImport = new Button();
        bImport.Text = "导入数据";
        bImport.FlatStyle = FlatStyle.Flat;
        bImport.FlatAppearance.BorderColor = Color.FromArgb(180, 205, 238);
        bImport.SetBounds(x + 260, y, 120, 34);
        bImport.Click += delegate { DevImport(); };
        host.Controls.Add(bImport);

        var bFolder = new Button();
        bFolder.Text = "打开数据目录";
        bFolder.FlatStyle = FlatStyle.Flat;
        bFolder.FlatAppearance.BorderColor = Color.FromArgb(180, 205, 238);
        bFolder.SetBounds(x + 390, y, 130, 34);
        bFolder.Click += delegate
        {
            try { using (var p = System.Diagnostics.Process.Start(Path.GetDirectoryName(paths.Overrides))) { } }
            catch (Exception ex) { DevSetStatus("打开失败：" + ex.Message); }
        };
        host.Controls.Add(bFolder);
        y += 46;

        var tip = new Label();
        tip.Text = "离线提交：编辑数据后，生成提交包并发送给作者。\r\n在线提交：填写密钥后提交所有表。其他设备需等列表同步后才能看到新版本。";
        tip.Font = fHint;
        tip.ForeColor = Color.FromArgb(120, 130, 146);
        tip.SetBounds(x, y, w, 44);
        tip.UseMnemonic = false;
        host.Controls.Add(tip);
        y += 50;

        // ---------- 在线版本库 ----------
        y = AddAboutSection(host, "在线版本库", x, y, w + 10);

        LoadHubSettings();

        var lbUrl = new Label();
        lbUrl.Text = "服务器";
        lbUrl.Font = fHint;
        lbUrl.SetBounds(x, y + 3, 50, 22);
        host.Controls.Add(lbUrl);

        txtHubUrl = new TextBox();
        txtHubUrl.Text = hubUrl;
        txtHubUrl.Font = fHint;
        txtHubUrl.SetBounds(x + 52, y, 396, 24);
        host.Controls.Add(txtHubUrl);

        var lbKey = new Label();
        lbKey.Text = "密钥";
        lbKey.Font = fHint;
        lbKey.SetBounds(x + 458, y + 3, 40, 22);
        host.Controls.Add(lbKey);

        txtHubKey = new TextBox();
        txtHubKey.Text = hubKey;
        txtHubKey.Font = fHint;
        txtHubKey.UseSystemPasswordChar = true;
        txtHubKey.SetBounds(x + 496, y, 150, 24);
        txtHubUrl.TextChanged += delegate { InvalidateHubContext(); };
        txtHubKey.TextChanged += delegate { InvalidateHubContext(); };
        host.Controls.Add(txtHubKey);
        y += 34;

        Func<bool> saveHub = delegate
        {
            if (hubBusy) { toast.ShowText("正在处理上一项请求，请稍候"); return false; }
            string address = txtHubUrl.Text.Trim().TrimEnd('/');
            if (!ValidHub(address, Program.IsDev)) { DevSetStatus("请填写管理版版本库地址：https://rx-toolbox.pages.dev/api"); return false; }
            hubUrl = address;
            hubKey = txtHubKey.Text.Trim();
            SaveHubSettings();
            return true;
        };
        var bSave = new Button();
        bSave.Text = "保存设置";
        bSave.FlatStyle = FlatStyle.Flat;
        bSave.FlatAppearance.BorderColor = Color.FromArgb(180, 205, 238);
        bSave.SetBounds(x, y, 96, 32);
        bSave.Click += delegate
        {
            if (!saveHub()) return;
            DevSetStatus("服务器设置已保存。");
        };
        host.Controls.Add(bSave);

        var bUp = new Button();
        bUp.Text = "提交完整快照";
        bUp.FlatStyle = FlatStyle.Flat;
        bUp.FlatAppearance.BorderColor = Color.FromArgb(180, 205, 238);
        bUp.SetBounds(x + 104, y, 118, 32);
        bUp.Click += delegate
        {
            if (saveHub()) DevHubUpload();
        };
        host.Controls.Add(bUp);

        var bList = new Button();
        bList.Text = "刷新列表";
        bList.FlatStyle = FlatStyle.Flat;
        bList.FlatAppearance.BorderColor = Color.FromArgb(180, 205, 238);
        bList.SetBounds(x + 230, y, 96, 32);
        bList.Click += delegate
        {
            if (saveHub()) DevHubRefresh();
        };
        host.Controls.Add(bList);

        var bDel = new Button();
        bDel.Text = "删除选中";
        bDel.FlatStyle = FlatStyle.Flat;
        bDel.FlatAppearance.BorderColor = Color.FromArgb(232, 190, 190);
        bDel.ForeColor = Color.FromArgb(150, 60, 60);
        bDel.SetBounds(x + 512, y, 100, 32);
        bDel.Click += delegate { DevHubDelete(); };
        host.Controls.Add(bDel);

        var bDown = new Button();
        bDown.Text = "下载并查看差异…";
        bDown.FlatStyle = FlatStyle.Flat;
        bDown.FlatAppearance.BorderColor = Color.FromArgb(180, 205, 238);
        bDown.SetBounds(x + 334, y, 170, 32);
        bDown.Click += delegate { DevHubDownload(); };
        host.Controls.Add(bDown);
        y += 42;

        lvVersions = new BufferedListView();
        lvVersions.View = View.Details;
        lvVersions.FullRowSelect = true;
        lvVersions.MultiSelect = false;
        lvVersions.HideSelection = false;
        lvVersions.ShowItemToolTips = true;
        lvVersions.Font = fHint;
        lvVersions.SetBounds(x, y, w, 168);
        lvVersions.Columns.Add("时间", 132);
        lvVersions.Columns.Add("提交人", 110);
        lvVersions.Columns.Add("备注", 320);
        lvVersions.Columns.Add("大小", 70);
        lvVersions.SelectedIndexChanged += delegate { if (!hubBusy && !hubDrawing) ShowSelectedVersionDetail(null); };
        lvVersions.DoubleClick += delegate { DevHubDownload(); };

        var cmsVer = new ContextMenuStrip();
        uiComponents.Add(cmsVer);
        var miCopyNote = new ToolStripMenuItem("复制备注说明");
        miCopyNote.Click += delegate
        {
            if (lvVersions.SelectedItems.Count == 0) return;
            var it = lvVersions.SelectedItems[0];
            string rawNote = "";
            if (it.SubItems.Count > 2)
            {
                object tagNote = it.SubItems[2].Tag;
                rawNote = tagNote != null ? Convert.ToString(tagNote) : (it.SubItems[2].Text ?? "");
            }
            if (string.IsNullOrWhiteSpace(rawNote))
            {
                toast.ShowText("该版本没有备注说明");
                return;
            }
            if (TrySetClipboardText(rawNote.Replace("\r\n", "\n").Replace("\n", "\r\n")))
                toast.ShowText("已复制完整备注说明");
        };
        var miDownVer = new ToolStripMenuItem("下载并查看差异…");
        miDownVer.Click += delegate { DevHubDownload(); };
        var miDelVer = new ToolStripMenuItem("删除此版本");
        miDelVer.Click += delegate { DevHubDelete(); };
        cmsVer.Items.AddRange(new ToolStripItem[] { miCopyNote, new ToolStripSeparator(), miDownVer, miDelVer });
        cmsVer.Opening += delegate
        {
            bool hasSel = lvVersions.SelectedItems.Count > 0;
            miCopyNote.Enabled = hasSel;
            miDownVer.Enabled = hasSel;
            miDelVer.Enabled = hasSel;
        };
        lvVersions.ContextMenuStrip = cmsVer;
        host.Controls.Add(lvVersions);
        y += 178;

        txtDevStatus = new TextBox();
        txtDevStatus.Multiline = true;
        txtDevStatus.ReadOnly = true;
        txtDevStatus.WordWrap = true;
        txtDevStatus.ScrollBars = ScrollBars.Vertical;
        txtDevStatus.BorderStyle = BorderStyle.FixedSingle;
        txtDevStatus.BackColor = Color.FromArgb(248, 250, 253);
        txtDevStatus.Font = fHint;
        txtDevStatus.SetBounds(x, y, w, 140);
        txtDevStatus.Text = "刷新列表后，单击版本查看完整备注，双击下载并查看差异。";
        host.Controls.Add(txtDevStatus);
        y += 152;

        Action layoutDev = delegate
        {
            int cw = Math.Max(w, host.ClientSize.Width - x * 2);
            lvVersions.Width = cw;
            txtDevStatus.Width = cw;
            int fixedW = lvVersions.Columns[0].Width + lvVersions.Columns[1].Width + lvVersions.Columns[3].Width + 24;
            int noteW = Math.Max(240, cw - fixedW);
            if (lvVersions.Columns[2].Width != noteW) lvVersions.Columns[2].Width = noteW;
        };
        host.Resize += delegate { layoutDev(); };
        layoutDev();

        host.AutoScrollMinSize = new Size(w + 60, y + 20);
        return page;
    }
}
