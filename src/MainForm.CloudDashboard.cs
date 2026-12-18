using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows.Forms;

public partial class MainForm
{
    internal sealed class CloudEditionStats
    {
        internal bool Available;
        internal int TodayChk, TodayDl, RecentChk, RecentDl, TotalChk, TotalDl, RawKeys;
        internal string VerDistText = "暂无记录";
        internal string DlModeDistText = "暂无记录";
    }

    internal sealed class CloudDailyRow
    {
        internal string Day;
        internal int PlayerChk, PlayerDl, AdminChk, AdminDl, MergedChk, MergedDl;
    }

    internal sealed class CloudR2IpRow
    {
        internal string Id;
        internal long Bytes;
        internal int Count;
        internal string Last;
    }

    internal sealed class CloudStatsData
    {
        internal string FetchedAt = "";
        internal bool Cached;
        internal int Days = 14;
        internal string OssNote = "";
        internal string WarningsText = "";
        internal int TodayWrites;
        internal int TodayChk, TodayDl, RecentChk, RecentDl, TotalChk, TotalDl;
        internal CloudEditionStats Player = new CloudEditionStats();
        internal CloudEditionStats Admin = new CloudEditionStats();
        internal readonly List<CloudDailyRow> Daily = new List<CloudDailyRow>();
        internal bool R2Available;
        internal long R2TotalBytes;
        internal long R2CapBytes = 8L * 1024L * 1024L * 1024L;
        internal int R2TotalCount;
        internal readonly List<CloudR2IpRow> R2Ips = new List<CloudR2IpRow>();
    }

    internal sealed class CloudNodeHealth
    {
        internal string Id, Name, Url, Status, Version, Summary, Detail;
        internal bool Ok;
        internal long LatencyMs;
    }

    const string DashboardProbeUa = "RXCloudMonitor/1.0";
    const string DashboardFcUa = "RXToolbox/monitor";

    static CloudEditionStats ParseCloudEditionStats(Dictionary<string, object> dict)
    {
        var st = new CloudEditionStats();
        if (dict == null) return st;
        object av;
        st.Available = dict.TryGetValue("available", out av) && true.Equals(av);
        st.TodayChk = MiniJson.JsonDictInt(dict, "todayChk", 0);
        st.TodayDl = MiniJson.JsonDictInt(dict, "todayDl", 0);
        st.RecentChk = MiniJson.JsonDictInt(dict, "recentChk", 0);
        st.RecentDl = MiniJson.JsonDictInt(dict, "recentDl", 0);
        st.TotalChk = MiniJson.JsonDictInt(dict, "totalChk", 0);
        st.TotalDl = MiniJson.JsonDictInt(dict, "totalDl", 0);
        st.RawKeys = MiniJson.JsonDictInt(dict, "rawKeys", 0);

        object vdObj;
        var vdList = dict.TryGetValue("verDist", out vdObj) ? (vdObj as List<object>) : null;
        if (vdList != null && vdList.Count > 0)
        {
            var parts = new List<string>();
            for (int i = 0; i < vdList.Count; i++)
            {
                var row = vdList[i] as Dictionary<string, object>;
                if (row == null) continue;
                string ver = MiniJson.JsonDictStr(row, "ver");
                int cnt = MiniJson.JsonDictInt(row, "count", 0);
                if (!string.IsNullOrEmpty(ver)) parts.Add(ver + ": " + cnt);
            }
            if (parts.Count > 0) st.VerDistText = string.Join("，", parts.ToArray());
        }

        object dmObj;
        var dmList = dict.TryGetValue("dlModeDist", out dmObj) ? (dmObj as List<object>) : null;
        if (dmList != null && dmList.Count > 0)
        {
            var parts = new List<string>();
            for (int i = 0; i < dmList.Count; i++)
            {
                var row = dmList[i] as Dictionary<string, object>;
                if (row == null) continue;
                string mode = MiniJson.JsonDictStr(row, "mode");
                int cnt = MiniJson.JsonDictInt(row, "count", 0);
                if (!string.IsNullOrEmpty(mode)) parts.Add(mode + ": " + cnt);
            }
            if (parts.Count > 0) st.DlModeDistText = string.Join("，", parts.ToArray());
        }
        return st;
    }

    internal static CloudStatsData ParseCloudStatsSummary(string json)
    {
        if (string.IsNullOrEmpty(json)) throw new FormatException();
        var root = MiniJson.Parse(json) as Dictionary<string, object>;
        if (root == null) throw new FormatException();
        object okVal;
        if (!root.TryGetValue("ok", out okVal) || !true.Equals(okVal))
        {
            string err = MiniJson.JsonDictStr(root, "error");
            throw new FormatException(string.IsNullOrEmpty(err) ? "统计响应异常" : err);
        }

        var data = new CloudStatsData();
        data.FetchedAt = MiniJson.JsonDictStr(root, "fetchedAt");
        object cachedVal;
        data.Cached = root.TryGetValue("cached", out cachedVal) && true.Equals(cachedVal);
        data.Days = Math.Max(1, MiniJson.JsonDictInt(root, "days", 14));
        data.OssNote = MiniJson.JsonDictStr(root, "ossNote");
        data.TodayWrites = MiniJson.JsonDictInt(root, "todayWrites", 0);

        object warnObj;
        var warnList = root.TryGetValue("warnings", out warnObj) ? (warnObj as List<object>) : null;
        if (warnList != null && warnList.Count > 0)
        {
            var ws = new List<string>();
            for (int i = 0; i < warnList.Count; i++)
            {
                string w = Convert.ToString(warnList[i], CultureInfo.InvariantCulture);
                if (!string.IsNullOrEmpty(w)) ws.Add(w);
            }
            data.WarningsText = string.Join("；", ws.ToArray());
        }

        object mObj;
        var merged = root.TryGetValue("merged", out mObj) ? (mObj as Dictionary<string, object>) : null;
        if (merged != null)
        {
            data.TodayChk = MiniJson.JsonDictInt(merged, "todayChk", 0);
            data.TodayDl = MiniJson.JsonDictInt(merged, "todayDl", 0);
            data.RecentChk = MiniJson.JsonDictInt(merged, "recentChk", 0);
            data.RecentDl = MiniJson.JsonDictInt(merged, "recentDl", 0);
            data.TotalChk = MiniJson.JsonDictInt(merged, "totalChk", 0);
            data.TotalDl = MiniJson.JsonDictInt(merged, "totalDl", 0);
        }

        object pObj, aObj;
        if (root.TryGetValue("player", out pObj)) data.Player = ParseCloudEditionStats(pObj as Dictionary<string, object>);
        if (root.TryGetValue("admin", out aObj)) data.Admin = ParseCloudEditionStats(aObj as Dictionary<string, object>);

        object dObj;
        var dailyList = root.TryGetValue("daily", out dObj) ? (dObj as List<object>) : null;
        if (dailyList != null)
        {
            for (int i = 0; i < dailyList.Count; i++)
            {
                var item = dailyList[i] as Dictionary<string, object>;
                if (item == null) continue;
                var row = new CloudDailyRow();
                row.Day = MiniJson.JsonDictStr(item, "day");
                row.PlayerChk = MiniJson.JsonDictInt(item, "pChk", 0);
                row.PlayerDl = MiniJson.JsonDictInt(item, "pDl", 0);
                row.AdminChk = MiniJson.JsonDictInt(item, "aChk", 0);
                row.AdminDl = MiniJson.JsonDictInt(item, "aDl", 0);
                row.MergedChk = MiniJson.JsonDictInt(item, "mChk", 0);
                row.MergedDl = MiniJson.JsonDictInt(item, "mDl", 0);
                data.Daily.Add(row);
            }
        }

        object rObj;
        var r2 = root.TryGetValue("r2", out rObj) ? (rObj as Dictionary<string, object>) : null;
        if (r2 != null)
        {
            object r2Av;
            data.R2Available = r2.TryGetValue("available", out r2Av) && true.Equals(r2Av);
            data.R2TotalBytes = Math.Max(0L, MiniJson.JsonDictLong(r2, "totalBytes", 0L));
            data.R2CapBytes = Math.Max(1L, MiniJson.JsonDictLong(r2, "capBytes", 8L * 1024L * 1024L * 1024L));
            data.R2TotalCount = Math.Max(0, MiniJson.JsonDictInt(r2, "totalCount", 0));
            object ipsObj;
            var ipList = r2.TryGetValue("ips", out ipsObj) ? (ipsObj as List<object>) : null;
            if (ipList != null)
            {
                for (int i = 0; i < ipList.Count; i++)
                {
                    var item = ipList[i] as Dictionary<string, object>;
                    if (item == null) continue;
                    var ipRow = new CloudR2IpRow();
                    ipRow.Id = MiniJson.JsonDictStr(item, "id");
                    ipRow.Bytes = Math.Max(0L, MiniJson.JsonDictLong(item, "bytes", 0L));
                    ipRow.Count = Math.Max(0, MiniJson.JsonDictInt(item, "count", 0));
                    ipRow.Last = MiniJson.JsonDictStr(item, "last");
                    data.R2Ips.Add(ipRow);
                }
            }
        }
        return data;
    }

    static string FormatCloudTimeLocal(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "-";
        DateTime dt;
        if (DateTime.TryParse(raw, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out dt))
        {
            return dt.AddHours(8).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }
        return raw;
    }

    static CloudNodeHealth ProbeSingleCloudNode(string id, string name, string url, string ua, bool isFc)
    {
        var res = new CloudNodeHealth { Id = id, Name = name, Url = url, Status = "异常", Version = "", Summary = "", Detail = url };
        var sw = Stopwatch.StartNew();
        try
        {
            string raw = "";
            for (int attempt = 0; attempt < 2; attempt++)
            {
                bool useProxy = attempt == 0;
                try
                {
                    var req = CreateHttpRequest(url, 8000, ua, useProxy);
                    req.AllowAutoRedirect = false;
                    req.Method = "GET";
                    req.Accept = "application/json";
                    using (var resp = (HttpWebResponse)req.GetResponse())
                        raw = HttpResponseReader.ReadResponseTextBounded(resp, 262144);
                    break;
                }
                catch (WebException wex)
                {
                    if (wex.Response != null || !useProxy) throw;
                }
            }
            sw.Stop();
            res.LatencyMs = sw.ElapsedMilliseconds;
            var root = MiniJson.Parse((raw ?? "").Trim().TrimStart('\uFEFF')) as Dictionary<string, object>;
            if (root == null) throw new FormatException("响应不是 JSON 对象");

            if (!isFc)
            {
                string ver = MiniJson.JsonDictStr(root, "version").Trim();
                if (string.IsNullOrEmpty(ver)) throw new FormatException("缺少 version 字段");
                res.Ok = true;
                res.Status = "正常";
                res.Version = ver;
                res.Summary = "v" + ver;
            }
            else
            {
                object srvObj;
                var list = root.TryGetValue("servers", out srvObj) ? (srvObj as List<object>) : null;
                if (list == null || list.Count == 0) throw new FormatException("servers 列表为空");
                object staleObj;
                bool stale = root.TryGetValue("stale", out staleObj) && true.Equals(staleObj);
                res.Ok = true;
                res.Status = stale ? "降级(缓存)" : "正常";
                res.Summary = list.Count + " 个服务器" + (stale ? " · stale" : "");
            }
        }
        catch (WebException wex)
        {
            sw.Stop();
            res.LatencyMs = sw.ElapsedMilliseconds;
            var http = wex.Response as HttpWebResponse;
            res.Status = http != null ? ("HTTP " + (int)http.StatusCode) : "连接失败";
            res.Summary = wex.Message;
        }
        catch (Exception ex)
        {
            sw.Stop();
            res.LatencyMs = sw.ElapsedMilliseconds;
            res.Status = "异常";
            res.Summary = ex.Message;
        }
        return res;
    }

    static CloudNodeHealth[] ProbeAllCloudNodes()
    {
        var specs = new[]
        {
            new[] { "cf_admin", "CF 管理版", "https://rx-toolbox.pages.dev/version.json", DashboardProbeUa, "0" },
            new[] { "cf_player", "CF 玩家版", "https://rx-tools.pages.dev/version.json", DashboardProbeUa, "0" },
            new[] { "oss_admin", "OSS 管理版", "https://rx-toolbox-updates.oss-cn-hangzhou.aliyuncs.com/admin/version.json", DashboardProbeUa, "0" },
            new[] { "oss_player", "OSS 玩家版", "https://rx-toolbox-updates.oss-cn-hangzhou.aliyuncs.com/player/version.json", DashboardProbeUa, "0" },
            new[] { "fc_proxy", "阿里云 FC 状态代理", ServerStatusService.SERVER_STATUS_API_URL, DashboardFcUa, "1" }
        };
        var results = new CloudNodeHealth[specs.Length];
        var threads = new Thread[specs.Length];
        for (int i = 0; i < specs.Length; i++)
        {
            int idx = i;
            threads[i] = new Thread(delegate()
            {
                string[] sp = specs[idx];
                results[idx] = ProbeSingleCloudNode(sp[0], sp[1], sp[2], sp[3], sp[4] == "1");
            });
            threads[i].IsBackground = true;
            threads[i].Start();
        }
        for (int i = 0; i < threads.Length; i++) threads[i].Join();
        return results;
    }

    static string CheckCloudVersionParity(CloudNodeHealth[] nodes)
    {
        var byId = new Dictionary<string, CloudNodeHealth>();
        if (nodes != null)
        {
            for (int i = 0; i < nodes.Length; i++)
                if (nodes[i] != null) byId[nodes[i].Id] = nodes[i];
        }
        var notes = new List<string>();
        string[,] pairs = new string[,] { { "管理版", "cf_admin", "oss_admin" }, { "玩家版", "cf_player", "oss_player" } };
        for (int i = 0; i < 2; i++)
        {
            CloudNodeHealth cf = null, oss = null;
            byId.TryGetValue(pairs[i, 1], out cf);
            byId.TryGetValue(pairs[i, 2], out oss);
            string cv = cf != null ? cf.Version : "";
            string ov = oss != null ? oss.Version : "";
            if (cf == null || oss == null || !cf.Ok || !oss.Ok)
                notes.Add(pairs[i, 0] + " 节点未全通（CF:" + (cv.Length > 0 ? cv : "失败") + " / OSS:" + (ov.Length > 0 ? ov : "失败") + "）");
            else if (!string.Equals(cv, ov, StringComparison.Ordinal))
                notes.Add(pairs[i, 0] + " 版本不一致（CF " + cv + " ≠ OSS " + ov + "）");
            else
                notes.Add(pairs[i, 0] + " v" + cv + " 一致");
        }
        return string.Join("；", notes.ToArray());
    }

    static string BuildCloudDashboardReport(CloudStatsData stats, CloudNodeHealth[] nodes, string parityText)
    {
        var sb = new StringBuilder();
        sb.Append("RX 工具箱云端监控简报");
        if (stats != null && !string.IsNullOrEmpty(stats.FetchedAt))
            sb.Append("（北京时间：").Append(stats.FetchedAt).Append(stats.Cached ? " · 5分钟缓存" : "").Append("）");
        sb.Append("\r\n");

        if (nodes != null && nodes.Length > 0)
        {
            sb.Append("\r\n=== 1. 本机实测云端节点健康 ===\r\n");
            for (int i = 0; i < nodes.Length; i++)
            {
                var n = nodes[i];
                sb.AppendFormat(CultureInfo.InvariantCulture, "  {0}  |  {1}  |  {2} ms  |  {3}\r\n",
                    n.Name, n.Status, n.LatencyMs, n.Summary);
            }
            sb.Append("  双源版本一致性：").Append(parityText).Append("\r\n");
        }

        if (stats != null)
        {
            sb.AppendFormat(CultureInfo.InvariantCulture, "\r\n=== 2. 跨云使用人数汇总（近 {0} 日 / 留存期） ===\r\n", stats.Days);
            sb.Append("  阿里云 OSS 日志：").Append(stats.OssNote).Append("\r\n");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  今日合并去重：活跃 {0} 人  |  下载 {1} 人\r\n", stats.TodayChk, stats.TodayDl);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  近 {0} 日合并去重：活跃 {1} 人  |  下载 {2} 人\r\n", stats.Days, stats.RecentChk, stats.RecentDl);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  留存期合并去重：活跃 {0} 人  |  下载 {1} 人  （今日 KV 写入：{2} / 1000）\r\n",
                stats.TotalChk, stats.TotalDl, stats.TodayWrites);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  玩家版：今日 {0}/{1} · 近{2}日 {3}/{4} · 累计 {5}/{6}\r\n",
                stats.Player.TodayChk, stats.Player.TodayDl, stats.Days, stats.Player.RecentChk, stats.Player.RecentDl,
                stats.Player.TotalChk, stats.Player.TotalDl);
            sb.Append("    版本分布：").Append(stats.Player.VerDistText).Append("\r\n");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  管理版：今日 {0}/{1} · 近{2}日 {3}/{4} · 累计 {5}/{6}\r\n",
                stats.Admin.TodayChk, stats.Admin.TodayDl, stats.Days, stats.Admin.RecentChk, stats.Admin.RecentDl,
                stats.Admin.TotalChk, stats.Admin.TotalDl);
            sb.Append("    版本分布：").Append(stats.Admin.VerDistText).Append("\r\n");

            if (stats.R2Available)
            {
                double usedMb = stats.R2TotalBytes / 1048576.0;
                double capMb = stats.R2CapBytes / 1048576.0;
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "\r\n=== 3. CF R2 图床占用 ===\r\n  {0:0.00} MB / {1:0} MB（{2:0.00}%） · 共 {3} 张 · {4} 个记录\r\n",
                    usedMb, capMb, usedMb * 100.0 / capMb, stats.R2TotalCount, stats.R2Ips.Count);
            }
        }
        return sb.ToString();
    }

    void ShowCloudDashboard(string endpoint, string key)
    {
        using (var form = new Form())
        {
            form.Text = "云端监控看板 · 只读";
            form.Font = Font;
            form.ClientSize = new Size(880, 580);
            form.MinimumSize = new Size(760, 520);
            form.AutoScaleMode = AutoScaleMode.None;
            form.FormBorderStyle = FormBorderStyle.Sizable;
            form.StartPosition = FormStartPosition.CenterParent;
            form.ShowInTaskbar = false;
            form.MinimizeBox = false;
            form.BackColor = Color.White;

            var lblDays = new Label { Text = "统计天数", Left = 16, Top = 18, Width = 62, Height = 24 };
            var cmbDays = new ComboBox { Left = 82, Top = 14, Width = 68, DropDownStyle = ComboBoxStyle.DropDownList };
            cmbDays.Items.AddRange(new object[] { "7", "14", "30", "45" });
            cmbDays.SelectedIndex = 1;
            var btnRefresh = new Button { Text = "刷新", Left = 160, Top = 12, Width = 84, Height = 30 };
            var btnCopy = new Button { Text = "复制文字简报", Left = 252, Top = 12, Width = 114, Height = 30, Enabled = false };
            var lblTime = new Label { Text = "等待加载…", Left = 376, Top = 18, Width = 488, Height = 24, TextAlign = ContentAlignment.MiddleRight,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, ForeColor = ThemePalette.TextMuted };
            form.Controls.AddRange(new Control[] { lblDays, cmbDays, btnRefresh, btnCopy, lblTime });

            var tabs = new TabControl { Left = 14, Top = 50, Width = 852, Height = 474,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            var tabOverview = new TabPage("总览与节点健康") { BackColor = Color.White };
            var tabUsage = new TabPage("使用人数与版本分布") { BackColor = Color.White };
            var tabR2 = new TabPage("R2 图床占用") { BackColor = Color.White };
            tabs.TabPages.AddRange(new TabPage[] { tabOverview, tabUsage, tabR2 });
            form.Controls.Add(tabs);

            // Tab 1: 总览与节点健康
            var txtOverview = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(248, 250, 253) };
            var lvHealth = new BufferedListView { View = View.Details,
                FullRowSelect = true, MultiSelect = false, HideSelection = false, HeaderStyle = ColumnHeaderStyle.Nonclickable };
            lvHealth.Columns.Add("服务节点", 148);
            lvHealth.Columns.Add("状态", 96);
            lvHealth.Columns.Add("耗时", 76);
            lvHealth.Columns.Add("当前版本 / 负载", 190);
            lvHealth.Columns.Add("节点地址", 296);
            var lblParity = new Label { Text = "双源版本校验：等待探测…" };
            tabOverview.Controls.AddRange(new Control[] { txtOverview, lvHealth, lblParity });

            // Tab 2: 使用人数与版本分布
            var lvDaily = new BufferedListView { View = View.Details,
                FullRowSelect = true, MultiSelect = false, HideSelection = false, HeaderStyle = ColumnHeaderStyle.Nonclickable };
            lvDaily.Columns.Add("日期 (北京时间)", 128);
            lvDaily.Columns.Add("玩家 活跃", 92);
            lvDaily.Columns.Add("玩家 下载", 92);
            lvDaily.Columns.Add("管理 活跃", 92);
            lvDaily.Columns.Add("管理 下载", 92);
            lvDaily.Columns.Add("双端合并 活跃", 112);
            lvDaily.Columns.Add("双端合并 下载", 112);
            var txtDist = new TextBox { Multiline = true, ReadOnly = true,
                ScrollBars = ScrollBars.Vertical, BackColor = Color.FromArgb(248, 250, 253) };
            tabUsage.Controls.AddRange(new Control[] { lvDaily, txtDist });

            // Tab 3: R2 图床占用
            var lblR2 = new Label { Text = "等待加载 R2 图床统计…" };
            var barR2 = new ProgressBar { Minimum = 0, Maximum = 1000 };
            var lvR2 = new BufferedListView { View = View.Details,
                FullRowSelect = true, MultiSelect = false, HideSelection = false, HeaderStyle = ColumnHeaderStyle.Nonclickable };
            lvR2.Columns.Add("用户匿名键 / 脱敏 IP", 280);
            lvR2.Columns.Add("已用空间 (MB)", 130);
            lvR2.Columns.Add("图片数", 90);
            lvR2.Columns.Add("最近上传 (北京时间)", 220);
            tabR2.Controls.AddRange(new Control[] { lblR2, barR2, lvR2 });

            Action layoutTabPages = delegate
            {
                Size s1 = tabOverview.ClientSize;
                if (s1.Width > 40 && s1.Height > 80)
                {
                    int w = s1.Width - 20;
                    int ovH = Math.Min(156, Math.Max(108, s1.Height / 3));
                    int parityH = 26;
                    txtOverview.SetBounds(10, 10, w, ovH);
                    lblParity.SetBounds(10, s1.Height - parityH - 8, w, parityH);
                    lvHealth.SetBounds(10, ovH + 18, w, Math.Max(80, s1.Height - ovH - parityH - 34));
                }

                Size s2 = tabUsage.ClientSize;
                if (s2.Width > 40 && s2.Height > 80)
                {
                    int w = s2.Width - 20;
                    int distH = Math.Min(156, Math.Max(118, s2.Height / 3));
                    txtDist.SetBounds(10, s2.Height - distH - 10, w, distH);
                    lvDaily.SetBounds(10, 10, w, Math.Max(90, s2.Height - distH - 28));
                }

                Size s3 = tabR2.ClientSize;
                if (s3.Width > 40 && s3.Height > 80)
                {
                    int w = s3.Width - 24;
                    lblR2.SetBounds(12, 12, w, 24);
                    barR2.SetBounds(12, 40, w, 16);
                    lvR2.SetBounds(12, 64, w, Math.Max(90, s3.Height - 76));
                }
            };
            tabOverview.Resize += delegate { layoutTabPages(); };
            tabUsage.Resize += delegate { layoutTabPages(); };
            tabR2.Resize += delegate { layoutTabPages(); };
            tabs.SelectedIndexChanged += delegate { layoutTabPages(); };

            var lblStatus = new Label { Left = 16, Top = 536, Width = 740, Height = 28,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, Text = "正在读取云端看板…" };
            var btnClose = new Button { Text = "关闭", Left = 770, Top = 532, Width = 96, Height = 32,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right, DialogResult = DialogResult.Cancel };
            form.Controls.AddRange(new Control[] { lblStatus, btnClose });
            form.CancelButton = btnClose;

            CloudStatsData latestStats = null;
            CloudNodeHealth[] latestNodes = null;
            string latestParity = "";
            bool busy = false;
            var stop = new CancellationTokenSource();
            form.FormClosed += delegate { stop.Cancel(); };

            Action<bool> loadData = delegate(bool forceRefresh)
            {
                if (busy || stop.IsCancellationRequested) return;
                busy = true;
                btnRefresh.Enabled = cmbDays.Enabled = false;
                lblStatus.Text = "正在拉取跨云统计并探测 5 个服务节点…";
                int days;
                if (!int.TryParse(Convert.ToString(cmbDays.SelectedItem), out days)) days = 14;

                ThreadPool.QueueUserWorkItem(delegate
                {
                    CloudStatsData statsData = null;
                    CloudNodeHealth[] nodes = null;
                    string statsErr = null;
                    Exception healthErr = null;

                    var tHealth = new Thread(delegate()
                    {
                        try { nodes = ProbeAllCloudNodes(); }
                        catch (Exception ex) { healthErr = ex; }
                    });
                    tHealth.IsBackground = true;
                    tHealth.Start();

                    try
                    {
                        string path = "/stats?days=" + days + (forceRefresh ? "&refresh=1" : "");
                        statsData = ParseCloudStatsSummary(HubCall(endpoint, key, path, "GET", null));
                    }
                    catch (Exception ex) { statsErr = ex.Message; }

                    tHealth.Join();
                    if (stop.IsCancellationRequested) return;

                    SafeBeginInvoke(delegate
                    {
                        if (stop.IsCancellationRequested || form.IsDisposed) return;
                        busy = false;
                        btnRefresh.Enabled = cmbDays.Enabled = true;

                        latestNodes = nodes;
                        latestParity = CheckCloudVersionParity(nodes);

                        lvHealth.BeginUpdate();
                        try
                        {
                            lvHealth.Items.Clear();
                            if (nodes != null)
                            {
                                for (int i = 0; i < nodes.Length; i++)
                                {
                                    var n = nodes[i];
                                    var it = new ListViewItem(n.Name);
                                    it.SubItems.Add(n.Status);
                                    it.SubItems.Add(n.LatencyMs + " ms");
                                    it.SubItems.Add(n.Summary);
                                    it.SubItems.Add(n.Detail);
                                    it.ForeColor = n.Ok ? (n.Status == "正常" ? Color.FromArgb(22, 101, 52) : Color.FromArgb(180, 83, 9)) : Color.FromArgb(185, 28, 28);
                                    lvHealth.Items.Add(it);
                                }
                            }
                        }
                        finally { lvHealth.EndUpdate(); }
                        lblParity.Text = "双源版本校验：" + latestParity + (statsData != null && !string.IsNullOrEmpty(statsData.OssNote) ? ("    |    OSS：" + statsData.OssNote) : "");

                        if (statsData != null)
                        {
                            latestStats = statsData;
                            btnCopy.Enabled = true;
                            lblTime.Text = "北京时间：" + statsData.FetchedAt + (statsData.Cached ? "（5 分钟内缓存）" : "（实时）");

                            var ov = new StringBuilder();
                            ov.AppendFormat(CultureInfo.InvariantCulture,
                                "今日合并去重：活跃 {0} 人  |  下载 {1} 人    （玩家 {2}/{3} · 管理 {4}/{5}）\r\n",
                                statsData.TodayChk, statsData.TodayDl,
                                statsData.Player.TodayChk, statsData.Player.TodayDl,
                                statsData.Admin.TodayChk, statsData.Admin.TodayDl);
                            ov.AppendFormat(CultureInfo.InvariantCulture,
                                "近 {0} 日合并去重：活跃 {1} 人  |  下载 {2} 人    （留存期累计：{3} 活跃 / {4} 下载）\r\n",
                                statsData.Days, statsData.RecentChk, statsData.RecentDl, statsData.TotalChk, statsData.TotalDl);
                            ov.AppendFormat(CultureInfo.InvariantCulture,
                                "今日 KV 写入：{0} / 1000    |    R2 图床：{1:0.00} MB / {2:0} MB（共 {3} 张）\r\n",
                                statsData.TodayWrites, statsData.R2TotalBytes / 1048576.0, statsData.R2CapBytes / 1048576.0, statsData.R2TotalCount);
                            ov.Append("阿里云 OSS 日志：").Append(statsData.OssNote);
                            if (!string.IsNullOrEmpty(statsData.WarningsText))
                                ov.Append("\r\n提示：").Append(statsData.WarningsText);
                            txtOverview.Text = ov.ToString();

                            lvDaily.BeginUpdate();
                            try
                            {
                                lvDaily.Items.Clear();
                                for (int i = 0; i < statsData.Daily.Count; i++)
                                {
                                    var d = statsData.Daily[i];
                                    lvDaily.Items.Add(new ListViewItem(new[]
                                    {
                                        d.Day, d.PlayerChk.ToString(), d.PlayerDl.ToString(),
                                        d.AdminChk.ToString(), d.AdminDl.ToString(),
                                        d.MergedChk.ToString(), d.MergedDl.ToString()
                                    }));
                                }
                            }
                            finally { lvDaily.EndUpdate(); }

                            txtDist.Text =
                                "【玩家版】（累计活跃 " + statsData.Player.TotalChk + " / 下载 " + statsData.Player.TotalDl + "）\r\n"
                                + "  版本分布：" + statsData.Player.VerDistText + "\r\n"
                                + "  下载方式：" + statsData.Player.DlModeDistText + "\r\n\r\n"
                                + "【管理版】（累计活跃 " + statsData.Admin.TotalChk + " / 下载 " + statsData.Admin.TotalDl + "）\r\n"
                                + "  版本分布：" + statsData.Admin.VerDistText + "\r\n"
                                + "  下载方式：" + statsData.Admin.DlModeDistText;

                            lvR2.BeginUpdate();
                            try
                            {
                                lvR2.Items.Clear();
                                if (statsData.R2Available)
                                {
                                    double usedMb = statsData.R2TotalBytes / 1048576.0;
                                    double capMb = Math.Max(1.0, statsData.R2CapBytes / 1048576.0);
                                    int permille = (int)Math.Max(0, Math.Min(1000, Math.Round(usedMb * 1000.0 / capMb)));
                                    barR2.Value = permille;
                                    lblR2.Text = string.Format(CultureInfo.InvariantCulture,
                                        "全局存储：{0:0.00} MB / {1:0} MB（{2:0.00}%，安全上限 8 GB） · 共 {3} 张 · {4} 条记录（已脱敏）",
                                        usedMb, capMb, usedMb * 100.0 / capMb, statsData.R2TotalCount, statsData.R2Ips.Count);
                                    for (int i = 0; i < statsData.R2Ips.Count; i++)
                                    {
                                        var r = statsData.R2Ips[i];
                                        lvR2.Items.Add(new ListViewItem(new[]
                                        {
                                            r.Id,
                                            string.Format(CultureInfo.InvariantCulture, "{0:0.00}", r.Bytes / 1048576.0),
                                            r.Count.ToString(),
                                            FormatCloudTimeLocal(r.Last)
                                        }));
                                    }
                                }
                                else
                                {
                                    barR2.Value = 0;
                                    lblR2.Text = "未读取到 R2 图床数据（请确认 Pages 已绑定 PLAYER_KV）。";
                                }
                            }
                            finally { lvR2.EndUpdate(); }

                            lblStatus.Text = healthErr == null
                                ? "云端看板已更新（全部有效协作者密钥可用）。"
                                : ("统计已更新；节点巡检部分异常：" + healthErr.Message);
                        }
                        else
                        {
                            btnCopy.Enabled = latestNodes != null;
                            txtOverview.Text = "云端统计读取失败：" + (statsErr ?? "未知错误");
                            lblStatus.Text = "云端统计读取失败，请核对版本库密钥或网络。";
                        }
                    });
                });
            };

            btnRefresh.Click += delegate { loadData(true); };
            cmbDays.SelectedIndexChanged += delegate { loadData(false); };
            btnCopy.Click += delegate
            {
                string rep = BuildCloudDashboardReport(latestStats, latestNodes, latestParity);
                if (!string.IsNullOrEmpty(rep) && CopyToClipboard("云端监控简报", rep))
                    lblStatus.Text = "已复制云端监控文字简报到剪贴板。";
            };

            ThemeDialog(form);
            form.Shown += delegate { layoutTabPages(); loadData(false); };
            form.ShowDialog(this);
        }
    }
}
