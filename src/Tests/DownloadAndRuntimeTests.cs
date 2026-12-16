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
    static void TestDownloadAndRuntime(Action<string, bool, string> chk, string tmpDir)
    {
        string src = Path.Combine(tmpDir, "payload.bin");
        string payload = "RX toolbox data payload " + DateTime.Now.Ticks;
        File.WriteAllText(src, payload);
        string goodSha = Sha256File(src);
        string dest = Path.Combine(tmpDir, "got.bin");
        string fileUrl = new Uri(src).AbsoluteUri;

        chk("更新下载 + SHA256 校验通过", DownloadAndVerify(fileUrl, goodSha, dest, null, true) && File.Exists(dest), "");
        chk("更新下载：哈希不对时拒绝", !DownloadAndVerify(fileUrl, new string('0', 64), Path.Combine(tmpDir, "bad.bin"), null, true), "");
        chk("更新下载：空哈希时拒绝", !DownloadAndVerify(fileUrl, "", Path.Combine(tmpDir, "emptysha.bin"), null, true), "");
        chk("更新下载：域名白名单、仅 --dev 放行本机回环并拒绝未授权 HTTPS",
            !IsHttpsUrl("http://rx-tools.pages.dev/a.exe")
            && IsHttpsUrl("https://rx-tools.pages.dev/a.exe")
            && IsAllowedUpdateUrl("https://rx-tools.pages.dev/a.exe", false)
            && IsAllowedUpdateUrl("https://github.com/Dauskwn/rx-tools/releases/download/v1.8.2/a.exe", false)
            && !IsAllowedUpdateUrl("https://github.com/other/rx-tools/releases/download/v1.8.2/a.exe", false)
            && !IsAllowedUpdateUrl("https://evil.example.com/a.exe", true)
            && !IsAllowedUpdateUrl("https://evil-rx-tools.pages.dev/a.exe", true)
            && !IsAllowedUpdateUrl("http://example.com/a.exe", true)
            && !IsAllowedUpdateUrl("http://192.168.1.10/a.exe", true)
            && !IsAllowedUpdateUrl("http://127.0.0.1:18080/version.json", false)
            && IsAllowedUpdateUrl("http://127.0.0.1:18080/version.json", true)
            && IsAllowedUpdateUrl("http://localhost:18080/a.exe", true)
            && !DownloadAndVerify("http://example.com/a.exe", goodSha, Path.Combine(tmpDir, "http.bin")), "");
        chk("更新下载：生产默认拒绝 file:// 与 UNC 路径",
            !DownloadAndVerify(fileUrl, goodSha, Path.Combine(tmpDir, "blocked_file.bin"))
            && !DownloadAndVerify("file://attacker/share/evil.exe", goodSha, Path.Combine(tmpDir, "blocked_unc.bin"), null, true), "");
        chk("更新跳转校验：仅允许官方域名且禁止 HTTPS 降级或跳转第三方域名",
            IsAllowedRedirectTarget("https://rx-tools.pages.dev/a", "https://objects.githubusercontent.com/b", false)
            && !IsAllowedRedirectTarget("https://rx-tools.pages.dev/a", "https://cdn.example.com/b", false)
            && !IsAllowedRedirectTarget("https://rx-tools.pages.dev/a", "http://cdn.example.com/b", true)
            && !IsAllowedRedirectTarget("https://rx-tools.pages.dev/a", "http://127.0.0.1:8080/b", true)
            && IsAllowedRedirectTarget("http://127.0.0.1:18080/a", "http://127.0.0.1:18080/b", true), "");
        bool ossAdminAllowed = IsAllowedUpdateUrl("https://rx-toolbox-updates.oss-cn-hangzhou.aliyuncs.com/admin/version.json", false);
        string[] candAdminOss = BuildUpdateCandidateUrls("https://rx-toolbox.pages.dev/Rx%E5%B7%A5%E5%85%B7%E7%AE%B1.exe", true);
        string[] candPlayerCf = BuildUpdateCandidateUrls("https://rx-tools.pages.dev/version.json", false);
        string[] candGalleryCf = BuildUpdateCandidateUrls("https://rx-toolbox-updates.oss-cn-hangzhou.aliyuncs.com/admin/gallery.bin?v=abc123", false);
        string[] candPlayerOss = BuildUpdateCandidateUrls("https://rx-toolbox-updates.oss-cn-hangzhou.aliyuncs.com/player/servers.json", true);
        string[] candApi = BuildUpdateCandidateUrls("https://rx-tools.pages.dev/api/server-status", true);
        string[] candLoop = BuildUpdateCandidateUrls("http://127.0.0.1:18080/version.json", true);
        string[] candGh = BuildUpdateCandidateUrls("https://github.com/Dauskwn/rx-tools/releases/download/v1.9.2/a.exe", true);
        chk("阿里云 OSS 白名单与策略 A 双源映射校验",
            IsAllowedUpdateUrl("https://rx-toolbox-updates.oss-cn-hangzhou.aliyuncs.com/player/version.json", false)
            && ossAdminAllowed
            && !IsAllowedUpdateUrl("https://rx-toolbox-updates.oss-cn-hangzhou.aliyuncs.com/version.json", true)
            && !IsAllowedUpdateUrl("https://rx-toolbox-updates.oss-cn-hangzhou.aliyuncs.com/other/a.exe", true)
            && !IsAllowedUpdateUrl("http://rx-toolbox-updates.oss-cn-hangzhou.aliyuncs.com/player/a.exe", true)
            && !IsAllowedUpdateUrl("https://evil-rx-toolbox-updates.oss-cn-hangzhou.aliyuncs.com/player/a.exe", true)
            && candAdminOss.Length == 2
            && candAdminOss[0] == "https://rx-toolbox-updates.oss-cn-hangzhou.aliyuncs.com/admin/Rx%E5%B7%A5%E5%85%B7%E7%AE%B1.exe"
            && candAdminOss[1] == "https://rx-toolbox.pages.dev/Rx%E5%B7%A5%E5%85%B7%E7%AE%B1.exe"
            && candPlayerCf.Length == 2
            && candPlayerCf[0] == "https://rx-tools.pages.dev/version.json"
            && candPlayerCf[1] == "https://rx-toolbox-updates.oss-cn-hangzhou.aliyuncs.com/player/version.json"
            && candGalleryCf.Length == 2
            && candGalleryCf[0] == "https://rx-toolbox.pages.dev/gallery.bin?v=abc123"
            && candGalleryCf[1] == "https://rx-toolbox-updates.oss-cn-hangzhou.aliyuncs.com/admin/gallery.bin?v=abc123"
            && candPlayerOss.Length == 2
            && candPlayerOss[0] == "https://rx-toolbox-updates.oss-cn-hangzhou.aliyuncs.com/player/servers.json"
            && candPlayerOss[1] == "https://rx-tools.pages.dev/servers.json"
            && candApi.Length == 1 && candApi[0] == "https://rx-tools.pages.dev/api/server-status"
            && candLoop.Length == 1 && candLoop[0] == "http://127.0.0.1:18080/version.json"
            && candGh.Length == 1 && candGh[0] == "https://github.com/Dauskwn/rx-tools/releases/download/v1.9.2/a.exe", "");
        using (var testBmp = new Bitmap(32, 16, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(testBmp)) g.Clear(Color.Black);
            using (var sb1 = OcrService.CreateSoftwareBitmapFromBitmap(testBmp, 1))
            using (var sb2 = OcrService.CreateSoftwareBitmapFromBitmap(testBmp, 2))
            {
                chk("OCR 零 PNG 位图直传：scale=1 与 scale=2 正常生成 SoftwareBitmap",
                    sb1 != null && sb1.PixelWidth == 32 && sb1.PixelHeight == 16
                    && sb2 != null && sb2.PixelWidth == 64 && sb2.PixelHeight == 32, "");
            }
        }
        Native.LogWarn(null, null);
        Native.LogWarn("selftest", new InvalidOperationException("rate-limit-check"));
        Native.LogWarn("selftest", new InvalidOperationException("rate-limit-check"));
        chk("Native.LogWarn 空参数与限流调用不抛异常", true, "");

        string savedLogPath = Native.LogPath;
        try
        {
            string testLog = Path.Combine(tmpDir, "rx_test.log");
            Native.LogPath = testLog;
            long emptySz = Native.GetLogSizeBytes();
            File.WriteAllBytes(testLog, new byte[12]);
            File.WriteAllBytes(testLog + ".old", new byte[8]);
            long twoSz = Native.GetLogSizeBytes();
            bool cleared = Native.ClearLog();
            long afterSz = Native.GetLogSizeBytes();
            chk("Native.GetLogSizeBytes / ClearLog 统计与清空主备日志准确",
                emptySz == 0 && twoSz == 20 && cleared && afterSz == 0
                && !File.Exists(testLog) && !File.Exists(testLog + ".old"), "");
        }
        finally { Native.LogPath = savedLogPath; }

        chk("准星中心偏移钳制 Overlay.ClampOffset 边界正确",
            Overlay.ClampOffset(-999) == Overlay.OffsetMin
            && Overlay.ClampOffset(999) == Overlay.OffsetMax
            && Overlay.ClampOffset(3) == 3, "");

        var cpList = new List<CrosshairPreset>();
        var cpA = new CrosshairPreset
        {
            Name = "狙击红点,微偏", StyleIndex = 2, ColorIndex = 4, Thickness = 3, Length = 12, Gap = 4,
            DotSize = 3, OutlineWidth = 2, OpacityPct = 85, OffsetX = -2, OffsetY = 3, CustomImagePath = ""
        };
        var cpB = new CrosshairPreset
        {
            Name = "自定义;PNG", StyleIndex = 0, ColorIndex = 0, Thickness = 2, Length = 10, Gap = 5,
            DotSize = 1, OutlineWidth = 1, OpacityPct = 90, OffsetX = 1, OffsetY = -1,
            CustomImagePath = @"C:\dir\cross,semi;test.png"
        };
        cpList.Add(cpA);
        cpList.Add(cpB);
        string cpSer = CrosshairPreset.SerializePresets(cpList);
        var cpBack = CrosshairPreset.DeserializePresets(cpSer);
        chk("准星方案 CrosshairPreset 序列化往返无损（含特殊标点与偏移）",
            cpBack.Count == 2
            && cpBack[0].Name == "狙击红点,微偏" && cpBack[0].OffsetX == -2 && cpBack[0].OffsetY == 3 && cpBack[0].OpacityPct == 85
            && cpBack[1].Name == "自定义;PNG" && cpBack[1].CustomImagePath == @"C:\dir\cross,semi;test.png", "");

        var cpDefaults = CrosshairPreset.DeserializePresets("broken-data");
        using (var ovTest = new Overlay())
        {
            cpDefaults[1].ApplyScalarToOverlay(ovTest);
            bool matchBefore = cpDefaults[1].MatchesOverlay(ovTest);
            ovTest.OffsetX = 2;
            bool matchAfter = cpDefaults[1].MatchesOverlay(ovTest);
            chk("准星默认方案 4 套加载与 MatchesOverlay 匹配/改动检测",
                cpDefaults.Count == 4 && matchBefore && !matchAfter, "");
        }

        using (var strip = new CrosshairPresetStrip())
        {
            strip.Size = new Size(498, 136);
            strip.Presets = cpDefaults;
            var rc0 = strip.GetCardRect(0);
            var rc3 = strip.GetCardRect(3);
            chk("CrosshairPresetStrip 卡片命中测试与单实例唤醒消息常量检查",
                strip.HitTest(new Point(rc0.X + 4, rc0.Y + 4)) == 0
                && strip.HitTest(new Point(rc3.X + 4, rc3.Y + 4)) == 3
                && Native.WM_RX_WAKE == 0x8001, "");
            var many = CrosshairPreset.CreateDefaultPresets();
            for (int i = 4; i < CrosshairPreset.Limit; i++)
                many.Add(new CrosshairPreset { Name = CrosshairPreset.UniqueName(many, "导入") });
            strip.Presets = CrosshairPreset.DeserializePresets(CrosshairPreset.SerializePresets(many));
            strip.RefreshRange(23);
            var endCard = strip.GetCardRect(23);
            chk("准星滚动到最后一个方案并正确命中", strip.Presets.Count == 24 && strip.Presets[23].Name == "导入 20"
                && !endCard.IsEmpty && strip.HitTest(new Point(endCard.X + 5, endCard.Y + 5)) == 23 && strip.GetCardRect(0).IsEmpty, "");
            strip.RefreshRange(0);
            chk("切回首个准星时滚动归位", strip.HitTest(new Point(5, 5)) == 0, "");
        }
        Func<string, bool> invalidJson = delegate(string text)
        {
            try { MiniJson.Parse(text); return false; }
            catch (FormatException) { return true; }
        };
        chk("MiniJson：拒绝截断、重复键和尾随内容", invalidJson("{bad:123,@}") && invalidJson("[1,")
            && invalidJson("[1,]") && invalidJson("{}x") && invalidJson("{\"ok\":true,\"ok\":false}")
            && invalidJson("01") && invalidJson("1e+") && invalidJson("\"\\uZ123\"")
            && (double)MiniJson.Parse(" -1.25e2 ") == -125, "");
        chk("MiniJson：字面量精确校验（拒绝畸形 txyz/fxyz/nxyz）",
            invalidJson("txyz") && invalidJson("fxyz") && invalidJson("nxyz")
            && true.Equals(MiniJson.Parse("true"))
            && false.Equals(MiniJson.Parse("false"))
            && MiniJson.Parse("null") == null, "");
        chk("保留 Ctrl+F10，允许单独 F10", IsReservedHotkey(0x79, 2) && !IsReservedHotkey(0x79, 0), "");
        var releaseQuery = new TaskCompletionSource<int>();
        var finishedQuery = new TaskCompletionSource<int>();
        var lateResult = ServerQueryService.QueryBatch<int>(1, 60, delegate(int index)
        {
            releaseQuery.Task.Wait(1000);
            finishedQuery.TrySetResult(1);
            return 1;
        });
        releaseQuery.TrySetResult(1);
        finishedQuery.Task.Wait(300);
        chk("查服超时：迟到结果不回写快照", lateResult.Length == 1 && lateResult[0] == 0, "");
        string encHub = ProtectHubKey("test-hub-secret-191");
        chk("HubKey DPAPI 加密落盘与解密往返一致",
            encHub.StartsWith("dpapi:", StringComparison.Ordinal) && UnprotectHubKey(encHub) == "test-hub-secret-191", "");
        byte[] redactedBoth = RedactHubKeyFromSettings(Encoding.UTF8.GetBytes("ThemeMode=1\r\nHubKey=plain\r\nHubKeyEnc=" + encHub + "\r\n"));
        string redactedTxt = Encoding.UTF8.GetString(redactedBoth);
        chk("备份脱敏：同时剔除明文 HubKey 与密文 HubKeyEnc",
            redactedTxt.IndexOf("HubKey", StringComparison.Ordinal) < 0 && redactedTxt.IndexOf("ThemeMode=1", StringComparison.Ordinal) >= 0, "");
        chk("MiniJson：超深嵌套安全拦截不栈溢出",
            Data.ParseTables(new string('[', 120) + new string(']', 120)) == null, "");
        chk("版本库错误提示：识别 401 unauthorized",
            HubErrorText(new Exception("HTTP 401: unauthorized")).IndexOf("密钥无效", StringComparison.Ordinal) >= 0, "");
        string mlSnap = "【指令表】\r\n标题\t主指令\t备用\tulx\t备注\r\n" +
                        "多行项\t" + DevCell("say hi\nsay\tbye") + "\t\t\t" + DevCell("带说明") + "\r\n";
        string mlMeta;
        var mlParsed = ParseDataSnapshot(mlSnap, out mlMeta);
        string mlT = "", mlM = "", mlA = "", mlU = "", mlN = "";
        if (mlParsed.ContainsKey("指令表") && mlParsed["指令表"].Count == 1)
            DevSplitItem(mlParsed["指令表"][0], out mlT, out mlM, out mlA, out mlU, out mlN);
        chk("快照多行与制表符无损往返", mlM.Contains("\n") && mlM.Contains("say\tbye") && mlN == "带说明", Esc0(mlM));
        var hubRows = ParseHubList("{\"ok\":true,\"items\":[{\"id\":\"2026-ab\",\"ts\":\"2026-11-16T12:00:00Z\",\"author\":\"王月\",\"note\":\"含{花括号}备注\",\"size\":2048}]}");
        chk("版本库列表：备注含花括号不丢失", hubRows.Count == 1 && hubRows[0][2] == "含{花括号}备注", "");
        var reports=new[]{new[]{"1","2026-12-15","玩家版","1.9.2","美化管理","其他","=测试,\"内容\"\r\n第二行","私密联系"}};
        var reportCsv=FormatFeedback(reports,true,false);
        var reportJson=(List<object>)MiniJson.Parse(FormatFeedback(reports,false,false));
        var reportItem=(Dictionary<string,object>)reportJson[0];
        chk("反馈 CSV 防公式且默认排除联系方式",reportCsv.Contains("\"'=测试,\"\"内容\"\"") && !reportCsv.Contains("私密联系"),"");
        chk("反馈 JSON 保留正文且仅显式导出联系字段",(string)reportItem["message"]==reports[0][6] && !reportItem.ContainsKey("contact") && FormatFeedback(reports,false,true).Contains("私密联系"),"");
        var sync = new HubReconciliation();
        var nowHub = DateTime.UtcNow;
        sync.Pending.Add(hubRows[0]);
        chk("版本库：提交确认先于列表，随后按 ID 合并", sync.Merge(new List<string[]>(), nowHub).Count == 1
            && sync.Merge(new List<string[]> { hubRows[0], hubRows[0] }, nowHub).Count == 1 && sync.Pending.Count == 0, "");
        sync.Deleted("2026-ab", nowHub);
        chk("版本库：删除后过滤旧列表", sync.Merge(hubRows, nowHub.AddSeconds(60)).Count == 0, "");
        sync.Reset();
        chk("版本库：新身份独立，拒绝无效确认及更新下载域名", sync.Merge(hubRows, nowHub).Count == 1
            && ConfirmedHubId("{\"ok\":false,\"id\":\"2026-ab\"}") == ""
            && !ValidHub("https://objects.githubusercontent.com/api", false) && ValidHub("https://rx-toolbox.pages.dev/api", false), "");
        chk("ulx 名字映射（forcespawn → force_spawn）",
            UlxOf("!forcespawn ^ x", "") == "ulx force_spawn ^ x"
            && UlxOf("!devforcespawn ^ x", "") == "ulx dev_force_spawn ^ x"
            && UlxOf("!forcescp ^ x", "") == "ulx force_scp ^ x"
            && UlxOf("!forceround", "") == "ulx forceround", "");
        chk("IsHttpUrl 严格协议与主机校验",
            IsHttpUrl("https://rx-tools.pages.dev/")
            && IsHttpUrl("http://example.com/path")
            && !IsHttpUrl("https://")
            && !IsHttpUrl("javascript:alert(1)")
            && !IsHttpUrl("file:///C:/test.txt")
            && !IsHttpUrl("https://example.com/\r\nevil"), "");

        chk("ImageService 保留网段 IP 校验",
            ImageService.IsPrivateOrLoopbackIp(IPAddress.Parse("192.0.0.1"))
            && ImageService.IsPrivateOrLoopbackIp(IPAddress.Parse("192.0.2.1"))
            && ImageService.IsPrivateOrLoopbackIp(IPAddress.Parse("198.18.0.1"))
            && ImageService.IsPrivateOrLoopbackIp(IPAddress.Parse("198.19.255.254"))
            && ImageService.IsPrivateOrLoopbackIp(IPAddress.Parse("198.51.100.1"))
            && ImageService.IsPrivateOrLoopbackIp(IPAddress.Parse("203.0.113.1"))
            && ImageService.IsPrivateOrLoopbackIp(IPAddress.Parse("2001:db8::1"))
            && !ImageService.IsPrivateOrLoopbackIp(IPAddress.Parse("1.1.1.1")), "");

        string validZip = Path.Combine(tmpDir, "archive_valid.zip");
        File.WriteAllBytes(validZip, new byte[] { 0x50, 0x4B, 0x05, 0x06 });
        bool archiveOk = false, archiveSlashRejected = false, archiveMissingRejected = false;
        try { AddonArchive.ValidateArchivePath(validZip); archiveOk = true; } catch { }
        try { AddonArchive.ValidateArchivePath(validZip + "\\"); } catch (IOException) { archiveSlashRejected = true; }
        try { AddonArchive.ValidateArchivePath(Path.Combine(tmpDir, "no_such_pack.zip")); } catch (IOException) { archiveMissingRejected = true; }
        chk("AddonArchive 压缩包路径与末尾反斜杠校验",
            archiveOk && archiveSlashRejected && archiveMissingRejected, "");
    }
}
