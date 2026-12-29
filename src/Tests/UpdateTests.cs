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
    static void TestUpdate(Action<string, bool, string> chk, string tmpDir)
    {
        string feedPath = Environment.GetEnvironmentVariable("RX_TEST_BULLETINS");
        if (!string.IsNullOrEmpty(feedPath))
        {
            byte[] rawFeed = File.ReadAllBytes(feedPath);
            chk("实际公告清单符合客户端限制",rawFeed.Length <= 65536 &&
                Bulletin.Parse(new UTF8Encoding(false,true).GetString(rawFeed)) != null,"");
        }
        const string feed = @"[{""id"":""test"",""revision"":""1"",""condition"":""join-f6"",""level"":""important"",
            ""title"":""F6"",""body"":""按键冲突"",""edition"":""admin"",""minVersion"":""2.0.7"",""maxVersion"":""2.0.10"",
            ""starts"":""2026-12-01T00:00:00Z"",""expires"":""2027-01-01T00:00:00Z""}]";
        var bulletin = Bulletin.Parse(feed)[0];
        DateTime when = new DateTime(2026,12,1,0,0,0,DateTimeKind.Utc);
        int key = (int)Keys.F6;
        chk("公告筛选版本、版别、有效期和单独 F6",
            bulletin.Matches(when,"admin","2.0.7",key,0) && bulletin.Matches(when,"admin","2.0.10",key,0)
            && !bulletin.Matches(when,"admin","2.0.11",key,0) && !bulletin.Matches(when,"player","2.0.7",key,0)
            && !bulletin.Matches(when,"admin","2.0.6",key,0) && !bulletin.Matches(when,"admin","2.0.7",key,2)
            && !bulletin.Matches(when,"admin","2.0.7",key+1,0) && !bulletin.Matches(when.AddTicks(-1),"admin","2.0.7",key,0)
            && !bulletin.Matches(when.AddMonths(1),"admin","2.0.7",key,0),"");
        bool rejects = true;
        foreach (string invalid in new[] { feed.Replace("join-f6","unknown"), feed.Replace("2027-01","bad"),
            feed.Replace("important","all"), feed.Replace("2.0.7","bad"), feed.TrimEnd(']')+","+feed.Substring(1), "{}" })
        {
            try { Bulletin.Parse(invalid); rejects = false; } catch (FormatException) {}
        }
        chk("畸形公告拒绝覆盖缓存，空数组可撤回公告",rejects && Bulletin.Parse("[]").Count == 0,"");
        // ---- 纯 C# 自更新（参数解析 / 同目录替换 / 回滚 / 清理 .old） ----
        chk("命令行 --after-update 解析",
            Program.ParseAfterUpdatePid(new string[] { "rx.exe", "--after-update", "4321", "--dev" }) == 4321
            && Program.ParseAfterUpdatePid(new string[] { "rx.exe", "--dev" }) == 0
            && Program.ParseAfterUpdatePid(new string[] { "rx.exe", "--after-update", "bad" }) == 0, "");

        string localHash = Sha256File(Application.ExecutablePath);
        chk("OpenTip 查询仅使用本机 EXE 的完整 SHA-256",
            OpenTipUrl(localHash) == "https://opentip.kaspersky.com/" + localHash.ToUpperInvariant() + "/results"
            && OpenTipUrl(localHash + "\n") == "" && OpenTipUrl(null) == ""
            && OpenTipUrl(localHash.Substring(1)) == "" && OpenTipUrl(new string('x', 64)) == "", "");

        using (var rail = new NavRail())
        {
            rail.Height = 600;
            rail.SelectKey("join", false);
            rail.SetUpdateNotice("1.9.7", false);
            var notice = rail.Controls[0];
            var view = (Button)notice.Controls[0];
            var close = (Button)notice.Controls[1];
            chk("更新提醒占用品牌区且不切换当前页面", notice.Visible && notice.Bottom <= 48
                && rail.SelectedKey == "join" && view.Text.Contains("1.9.7") && close.Visible, "");
            rail.FitWindow(780);
            chk("窄侧栏保留更新入口及完整版本提示", view.Text == "更新" && !close.Visible
                && view.AccessibleName.Contains("1.9.7") && notice.Right <= rail.Width, "");
            rail.FitWindow(1200);
            close.PerformClick();
            rail.SetUpdateNotice("1.9.7", false);
            chk("本次启动收起后同版本不再打扰", !notice.Visible, "");
            rail.SetUpdateNotice("1.9.8", true);
            chk("新版本重新提醒并标明必要更新", notice.Visible && view.Text.Contains("必要更新"), "");
            rail.SelectKey("about", false);
            rail.SetUpdateNotice("1.9.9", false);
            chk("关于页查看时不重复提醒", !notice.Visible, "");
            rail.SelectKey("join", false);
            rail.SetUpdateNotice("2.0.0", false);
            rail.SetUpdateNotice(null, false);
            chk("已是最新版本时恢复品牌区", !notice.Visible, "");
        }

        string updDir = Path.Combine(tmpDir, "upd_case");
        Directory.CreateDirectory(updDir);
        string exeF = Path.Combine(updDir, "RXToolbox.exe");
        string updExeF = exeF + ".upd";
        File.WriteAllText(exeF, "OLD_EXE");
        File.WriteAllText(updExeF, "NEW_EXE_12345");
        string dataF = Path.Combine(updDir, "phrases.json");
        string updDataF = dataF + ".upd";
        File.WriteAllText(dataF, "OLD_DATA");
        File.WriteAllText(updDataF, "NEW_DATA_67890");
        string oldExeU, oldDataU, swapErr;
        bool swapOk = ApplySelfUpdateFiles(
            exeF, updExeF, new FileInfo(updExeF).Length,
            dataF, updDataF, new FileInfo(updDataF).Length,
            out oldExeU, out oldDataU, out swapErr);
        chk("自更新原地替换成功",
            swapOk
            && File.ReadAllText(exeF) == "NEW_EXE_12345"
            && File.ReadAllText(oldExeU) == "OLD_EXE"
            && !File.Exists(updExeF)
            && File.ReadAllText(dataF) == "NEW_DATA_67890"
            && File.ReadAllText(oldDataU) == "OLD_DATA"
            && !File.Exists(updDataF), swapErr);

        RollbackSelfUpdateFiles(exeF, oldExeU, updExeF, dataF, oldDataU, updDataF);
        chk("自更新启动失败回滚成功",
            File.ReadAllText(exeF) == "OLD_EXE"
            && File.ReadAllText(dataF) == "OLD_DATA"
            && File.Exists(updExeF)
            && File.Exists(updDataF), "");

        File.WriteAllText(exeF + ".old.999", "STALE");
        string legacyOldF = Path.Combine(updDir, "RX工具箱 V1.7.exe.old.123");
        File.WriteAllText(legacyOldF, "LEGACY_STALE");
        CleanupUpdateArtifacts(exeF, dataF, false);
        chk("自更新残留 .old/.upd 清理",
            !File.Exists(exeF + ".old")
            && !File.Exists(exeF + ".old.999")
            && !File.Exists(legacyOldF)
            && !File.Exists(updExeF)
            && !File.Exists(dataF + ".old")
            && !File.Exists(updDataF), "");

        File.WriteAllText(updExeF, "NEW_EXE_SIZE_TEST");
        string dummyOldE, dummyOldD, badErr;
        bool badSwap = ApplySelfUpdateFiles(exeF, updExeF, 999999L, dataF, "", 0, out dummyOldE, out dummyOldD, out badErr);
        chk("自更新大小校验不符自动拒绝并保留旧版",
            !badSwap && File.ReadAllText(exeF) == "OLD_EXE", badErr);

        string freshData=Path.Combine(updDir,"fresh.json");
        File.WriteAllText(freshData+".upd","new");
        using (File.Open(exeF,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            bool applied=ApplySelfUpdateFiles(exeF,updExeF,new FileInfo(updExeF).Length,
                freshData,freshData+".upd",3,out dummyOldE,out dummyOldD,out badErr);
            chk("程序被占用时撤回首次写入的底表",!applied && !File.Exists(freshData)
                && File.ReadAllText(freshData+".upd")=="new",badErr);
        }
        chk("旧版本文件名迁移识别（仅匹配 RX工具箱 V*.exe）",
            Program.ShouldMigrateLegacyExeName("RX工具箱 V1.7.exe")
            && Program.ShouldMigrateLegacyExeName("rx工具箱 V1.6.2.exe")
            && !Program.ShouldMigrateLegacyExeName("Rx工具箱.exe")
            && !Program.ShouldMigrateLegacyExeName("OtherApp.exe"), "");

        chk("命令行 --migrated-from 与进程名识别",
            Program.ParseMigratedFromArg(new string[] { "rx.exe", "--after-update", "9", "--migrated-from", "RX工具箱 V1.7.exe" }) == "RX工具箱 V1.7.exe"
            && Program.IsRxToolboxProcessName("Rx工具箱")
            && Program.IsRxToolboxProcessName("RX工具箱 V1.7")
            && !Program.IsRxToolboxProcessName("notepad"), "");

        bool sawWarnLine;
        string strippedWarn = StripWarnChangelogLine("!!【重要提醒】测试", out sawWarnLine);
        chk("管理版窗口标题后缀标识", AppInfo.APP_EDITION_SUFFIX == "（管理版）", AppInfo.APP_EDITION_SUFFIX);
        bool has180Warn = false;
        for (int ci = 0; ci < CHANGELOG.Length; ci++)
        {
            if (CHANGELOG[ci].StartsWith("1.8.0|", StringComparison.Ordinal) && CHANGELOG[ci].Contains("Rx工具箱.exe"))
            {
                has180Warn = true;
                break;
            }
        }
        chk("更新日志首条与当前版本一致且高亮标记格式正确",
            CHANGELOG.Length > 4
            && CHANGELOG[0].StartsWith(AppInfo.APP_VERSION_NUM + "|", StringComparison.Ordinal)
            && has180Warn
            && sawWarnLine && strippedWarn.StartsWith("【重要提醒】", StringComparison.Ordinal), "");

        string selfExe = typeof(MainForm).Assembly.Location;
        string updCopy = Path.Combine(tmpDir, "self_upd_check.exe.upd");
        string fakeUpd = Path.Combine(tmpDir, "fake_upd_check.exe.upd");
        File.Copy(selfExe, updCopy, true);
        File.WriteAllText(fakeUpd, new string('X', 128));
        string valReason;
        bool valPass = ValidateUpdateExecutable(updCopy, AppInfo.APP_VERSION_NUM, out valReason);
        string verReason;
        bool verReject = !ValidateUpdateExecutable(updCopy, "9.9.9", out verReason);
        string fakeReason;
        bool fakeReject = !ValidateUpdateExecutable(fakeUpd, AppInfo.APP_VERSION_NUM, out fakeReason);
        bool unlockedDelete = false;
        try { File.Delete(updCopy); unlockedDelete = !File.Exists(updCopy); } catch { }
        chk("更新包 PE 魔数与 AssemblyName/版别校验且不锁文件句柄",
            valPass && verReject && fakeReject && unlockedDelete, valReason + " | " + verReason + " | " + fakeReason);
    }
}
