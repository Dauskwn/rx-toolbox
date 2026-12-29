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
    static void TestHudAndNavigation(Action<string, bool, string> chk, string tmpDir)
    {
        var display = new Rectangle(-1280, 0, 1280, 720);
        var message = new Rectangle(-800, 56, 320, 44);
        var timerBox = new Rectangle(-730, 44, 180, 84);
        var movedToast = new Rectangle(Toast.AvoidTimer(display, message, timerBox), message.Size);
        chk("副屏提示框避让计时与事件，隐藏倒计时恢复原位", !movedToast.IntersectsWith(timerBox) && display.Contains(movedToast)
            && Toast.AvoidTimer(display, message, Rectangle.Empty) == message.Location, "");
        var nStd = TimerChainPreset.CreateDefaultPresets()[1].Nodes;
        // ---- V1.9.0 HUD 渲染与下一事件预告 ----
        var next1 = TimerChainPreset.FindNextUpcomingNode(nStd, 960);
        var next2 = TimerChainPreset.FindNextUpcomingNode(nStd, 920);
        var nextNone = TimerChainPreset.FindNextUpcomingNode(nStd, 10);
        chk("倒计时下一事件预告 FindNextUpcomingNode",
            next1 != null && next1.LabelText == "15:00 轻收开门"
            && next2 != null && next2.LabelText == "14:30到13:30间 刷支援"
            && nextNone == null, "");

        string pngPath = Path.Combine(tmpDir, "alpha_cross.png");
        using (var srcPng = new Bitmap(16, 16, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            for (int py = 0; py < 16; py++)
                for (int px = 0; px < 16; px++)
                    srcPng.SetPixel(px, py, Color.FromArgb(0, 0, 0, 0));
            srcPng.SetPixel(8, 8, Color.FromArgb(120, 0, 255, 0));
            srcPng.Save(pngPath, System.Drawing.Imaging.ImageFormat.Png);
        }
        using (Bitmap outPng = Overlay.PrepareCrosshairImage(pngPath))
        {
            chk("32-bit 准星 PrepareCrosshairImage 保留 PNG 半透明 Alpha",
                outPng != null && outPng.GetPixel(0, 0).A == 0 && outPng.GetPixel(8, 8).A == 120,
                outPng == null ? "null" : ("a=" + outPng.GetPixel(8, 8).A));
        }

        string bmpPath = Path.Combine(tmpDir, "opaque_cross.bmp");
        string managed = CrosshairImages.Store(tmpDir, CrosshairImages.Snapshot(pngPath));
        string duplicate = CrosshairImages.Store(tmpDir, CrosshairImages.Snapshot(pngPath));
        File.Delete(pngPath);
        using (var saved = Overlay.PrepareCrosshairImage(managed))
            chk("托管准星去重且删除原件后仍保留透明度", managed == duplicate && saved != null && saved.GetPixel(8, 8).A == 120, "");
        using (var srcBmp = new Bitmap(16, 16, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
        {
            for (int py = 0; py < 16; py++)
                for (int px = 0; px < 16; px++)
                    srcBmp.SetPixel(px, py, Color.Black);
            srcBmp.SetPixel(8, 8, Color.White);
            srcBmp.Save(bmpPath, System.Drawing.Imaging.ImageFormat.Bmp);
        }
        using (Bitmap outBmp = Overlay.PrepareCrosshairImage(bmpPath))
        {
            chk("32-bit 准星 PrepareCrosshairImage 不透明图自动抠底",
                outBmp != null && outBmp.GetPixel(0, 0).A == 0 && outBmp.GetPixel(8, 8).A == 255,
                outBmp == null ? "null" : ("corner=" + outBmp.GetPixel(0, 0).A + " center=" + outBmp.GetPixel(8, 8).A));
        }

        var secondary = new Rectangle(-1280,-200,1280,720);
        bool fits = true;
        for (int anchor = 0; anchor < CountdownOverlay.AnchorNames.Length; anchor++)
            foreach (int x in new[] { -1000, 0, 1000 })
                foreach (int y in new[] { -1000, 0, 1000 })
                    fits &= secondary.Contains(new Rectangle(CountdownOverlay.AnchorLocation(secondary,180,72,anchor,x,y),new Size(180,72)));
        chk("倒计时负坐标副屏和极端偏移均在屏内", fits && CountdownOverlay.AnchorLocation(secondary,180,72,1,0,24) == new Point(-730,-156), "");
        using (var ovDef = new Overlay())
        using (var cdDef = new CountdownOverlay())
        {
            chk("HUD 默认外观与语义色板检查",
                ovDef.OutlineWidth == 1 && ovDef.OpacityPct == 100
                && !cdDef.UseCardStyle
                && !ThemePalette.Accent.IsEmpty
                && !ThemePalette.Success.IsEmpty
                && !ThemePalette.Danger.IsEmpty
                && ThemePalette.Success.ToArgb() != ThemePalette.Danger.ToArgb(), "");
        }

        Color bgItem, fgItem, bgRole, fgRole, bgScp, fgScp, bgCust, fgCust;
        ThemePalette.GetSourceBadgeColors("物品表", out bgItem, out fgItem);
        ThemePalette.GetSourceBadgeColors("角色表", out bgRole, out fgRole);
        ThemePalette.GetSourceBadgeColors("SCP角色", out bgScp, out fgScp);
        ThemePalette.GetSourceBadgeColors("自定义", out bgCust, out fgCust);
        chk("管理版来源徽标语义色板区分",
            !bgItem.IsEmpty && !fgItem.IsEmpty && !bgRole.IsEmpty && !fgRole.IsEmpty
            && !bgScp.IsEmpty && !fgScp.IsEmpty && !bgCust.IsEmpty && !fgCust.IsEmpty
            && fgItem.ToArgb() != fgRole.ToArgb() && fgRole.ToArgb() != fgScp.ToArgb()
            && fgScp.ToArgb() != fgCust.ToArgb(), "");

        // ---- V1.9.0 管理版工作台、拼音与命令面板自检 ----
        chk("拼音首字母引擎 PinyinHelper.GetInitials",
            PinyinHelper.GetInitials("血肉枪") == "xrq"
            && PinyinHelper.GetInitials("MTF开局") == "mtfkj"
            && PinyinHelper.GetInitials("清理") == "ql"
            && PinyinHelper.GetInitials("") == "",
            PinyinHelper.GetInitials("血肉枪"));

        var equalScores = new List<PaletteEntry>();
        for(int i=0;i<250;i++) equalScores.Add(new PaletteEntry {Title="指令"+i,RecentOrder=-1});
        var ranked=CommandPaletteForm.ScoreAndFilter(equalScores,"指令",120);
        chk("全局搜索同分截断保留原表顺序",ranked.Count==120 && ranked[0]==equalScores[0] && ranked[119]==equalScores[119],"");
        var palEntries = new List<PaletteEntry>();
        palEntries.Add(new PaletteEntry
        {
            PinKey = MakePinKey("指令表", "标题精确"),
            SourceTab = "指令表", Title = "标题精确", Body = "!ex", Alt = "", Ulx = "", Note = "",
            IsPinned = false, RecentOrder = -1
        });
        palEntries.Add(new PaletteEntry
        {
            PinKey = MakePinKey("物品表", "血肉枪"),
            SourceTab = "物品表", Title = "血肉枪", Body = "!give ^ xrq", Alt = "", Ulx = "", Note = "",
            IsPinned = false, RecentOrder = -1
        });
        palEntries.Add(new PaletteEntry
        {
            PinKey = MakePinKey("角色表", "置顶常用"),
            SourceTab = "角色表", Title = "置顶常用", Body = "!fs ^ mtf", Alt = "", Ulx = "", Note = "",
            IsPinned = true, RecentOrder = -1
        });
        var topPinned = CommandPaletteForm.ScoreAndFilter(palEntries, "", 10);
        var hitPy = CommandPaletteForm.ScoreAndFilter(palEntries, "xrq", 10);
        var hitAnd = CommandPaletteForm.ScoreAndFilter(palEntries, "物品 xrq", 10);
        chk("全局命令面板跨表检索评分与置顶排序",
            topPinned.Count >= 1 && topPinned[0].Title == "置顶常用"
            && hitPy.Count == 1 && hitPy[0].Title == "血肉枪"
            && hitAnd.Count == 1 && hitAnd[0].Title == "血肉枪", "");

        palEntries[1].RecentOrder = 0;
        var emptyFull = CommandPaletteForm.ScoreAndFilter(palEntries, "", 10);
        chk("命令面板空查询不折叠（收藏 → 最近复制 → 普通条目完整保留）",
            emptyFull.Count == 3
            && emptyFull[0].Title == "置顶常用"
            && emptyFull[1].Title == "血肉枪"
            && emptyFull[2].Title == "标题精确", "");

        chk("自定义动态目标替换 ApplyCustomTarget",
            ApplyCustomTarget("!give {target} gun", "John Doe") == "!give \"John Doe\" gun"
            && ApplyCustomTarget("!tp ^", "Alice") == "!tp Alice"
            && ApplyCustomTarget("!give {target} gun", "") == "!give ^ gun"
            && ForceQuoteTargetName("Alice") == "\"Alice\""
            && ForceQuoteTargetName("John Doe") == "\"John Doe\""
            && ForceQuoteTargetName("\"Alice\"") == "\"Alice\""
            && ForceQuoteTargetName("") == "", "");

        chk("目标昵称中的占位符保持原文，不重复展开", ApplyCustomTarget("{target} / ^", "A^ B") == "\"A^ B\" / \"A^ B\""
            && ApplyCustomTarget("^ / {target}", "{target}^Q") == "{target}^Q / {target}^Q", "");
        chk("常用收藏键与备份清单包含 pins.txt",
            MakePinKey("物品表", "血肉枪") == "物品表\u0001血肉枪"
            && Array.IndexOf(BackupFileNames, "pins.txt") >= 0, "");

        chk("命令面板半透明工具函数 Clamp 与预设轮换",
            CommandPaletteForm.ClampOpacityPct(10) == 55
            && CommandPaletteForm.ClampOpacityPct(120) == 100
            && CommandPaletteForm.ClampOpacityPct(86) == 86
            && CommandPaletteForm.NextOpacityPreset(86) == 74
            && CommandPaletteForm.NextOpacityPreset(100) == 86, "");

        var scrTest = new Rectangle(0, 0, 1920, 1080);
        var rcC = CommandPaletteForm.ComputeDockBounds(scrTest, CommandPaletteForm.DockCenter);
        var rcL = CommandPaletteForm.ComputeDockBounds(scrTest, CommandPaletteForm.DockLeft);
        var rcR = CommandPaletteForm.ComputeDockBounds(scrTest, CommandPaletteForm.DockRight);
        chk("命令面板三档弹出位置与抽屉尺寸计算",
            CommandPaletteForm.NormalizeDockMode(99) == CommandPaletteForm.DockCenter
            && CommandPaletteForm.NextDockMode(0) == 1
            && CommandPaletteForm.NextDockMode(1) == 2
            && CommandPaletteForm.NextDockMode(2) == 0
            && CommandPaletteForm.DockModeLabel(0) == "居中"
            && CommandPaletteForm.DockModeLabel(1) == "左侧"
            && CommandPaletteForm.DockModeLabel(2) == "右侧"
            && rcC.Width == 700 && rcC.Height == 470
            && rcL.X == 12 && rcL.Width == 456 && rcL.Height >= 520 && rcL.Height <= 920
            && rcR.Right == 1908 && rcR.Width == 456 && rcR.Height == rcL.Height, "");

        var pyRobot = PinyinHelper.BuildTitle("机器人");
        chk("智能拼音：全拼 / 首字母 / 混拼与防误搜边界对齐",
            PinyinHelper.MatchScore(pyRobot, "jqr") > 0
            && PinyinHelper.MatchScore(pyRobot, "jiqiren") > 0
            && PinyinHelper.MatchScore(pyRobot, "jiqr") > 0
            && PinyinHelper.MatchScore(pyRobot, "jiqir") > 0
            && PinyinHelper.MatchScore(pyRobot, "jqir") > 0
            && PinyinHelper.MatchScore(pyRobot, "jiqiren") > PinyinHelper.MatchScore(pyRobot, "jqr")
            && PinyinHelper.MatchScore(pyRobot, "iq") == 0
            && PinyinHelper.MatchScore(pyRobot, "ir") == 0
            && PinyinHelper.MatchScore(pyRobot, "iren") == 0
            && PinyinHelper.MatchScore(pyRobot, "jrn") == 0, "");

        chk("智能拼音：GBK 二级字与游戏常用生僻字补全",
            PinyinHelper.GetInitials("混沌分裂者") == "hdflz"
            && PinyinHelper.MatchScore("混沌分裂者", "hdflz") > 0
            && PinyinHelper.MatchScore("混沌分裂者", "hundun") > 0
            && PinyinHelper.MatchScore("混沌分裂者", "hundunflz") > 0
            && PinyinHelper.MatchScore("霰弹枪", "xdq") > 0
            && PinyinHelper.MatchScore("霰弹枪", "xiandan") > 0
            && PinyinHelper.MatchScore("霰弹枪", "xiandq") > 0
            && PinyinHelper.MatchScore("手铐", "sk") > 0
            && PinyinHelper.MatchScore("手铐", "shk") > 0
            && PinyinHelper.MatchScore("手铐", "shoukao") > 0, "");

        chk("智能拼音：多音字（重/血）与 lv/lu 别名支持",
            PinyinHelper.MatchScore("重装", "zz") > 0
            && PinyinHelper.MatchScore("重装", "zhongz") > 0
            && PinyinHelper.MatchScore("重装", "cz") > 0
            && PinyinHelper.MatchScore("重装", "chongz") > 0
            && PinyinHelper.MatchScore("血肉枪", "xrq") > 0
            && PinyinHelper.MatchScore("血肉枪", "xuerq") > 0
            && PinyinHelper.MatchScore("血肉枪", "xuerouqiang") > 0
            && PinyinHelper.MatchScore("血肉枪", "xierouqiang") > 0
            && PinyinHelper.MatchScore("绿卡", "lvka") > 0
            && PinyinHelper.MatchScore("绿卡", "luka") > 0
            && PinyinHelper.MatchScore("绿卡", "lk") > 0, "");

        var pyRankEntries = new List<PaletteEntry>();
        pyRankEntries.Add(new PaletteEntry
        {
            PinKey = MakePinKey("物品表", "暗黑步枪"),
            SourceTab = "物品表", Title = "暗黑步枪", Body = "!give ^ ahbq", Alt = "", Ulx = "", Note = "",
            TitlePinyin = PinyinHelper.BuildTitle("暗黑步枪"),
            IsPinned = false, RecentOrder = -1
        });
        pyRankEntries.Add(new PaletteEntry
        {
            PinKey = MakePinKey("物品表", "阿卡特突击步枪"),
            SourceTab = "物品表", Title = "阿卡特突击步枪", Body = "!give ^ akt", Alt = "", Ulx = "", Note = "",
            TitlePinyin = PinyinHelper.BuildTitle("阿卡特突击步枪"),
            IsPinned = false, RecentOrder = -1
        });
        pyRankEntries.Add(new PaletteEntry
        {
            PinKey = MakePinKey("物品表", "AK47"),
            SourceTab = "物品表", Title = "AK47", Body = "!give ^ ak47", Alt = "", Ulx = "", Note = "",
            TitlePinyin = PinyinHelper.BuildTitle("AK47"),
            IsPinned = false, RecentOrder = -1
        });
        pyRankEntries.Add(new PaletteEntry
        {
            PinKey = MakePinKey("物品表", "机器人"),
            SourceTab = "物品表", Title = "机器人", Body = "!give ^ bot", Alt = "", Ulx = "", Note = "",
            TitlePinyin = PinyinHelper.BuildTitle("机器人"),
            IsPinned = false, RecentOrder = -1
        });
        var rankAk = CommandPaletteForm.ScoreAndFilter(pyRankEntries, "ak", 10);
        var rankJiqr = CommandPaletteForm.ScoreAndFilter(pyRankEntries, "jiqr", 10);
        chk("智能拼音：英文标题优先于拼音模糊匹配且混拼命中精确条目",
            rankAk.Count >= 1 && rankAk[0].Title == "AK47"
            && rankJiqr.Count == 1 && rankJiqr[0].Title == "机器人", "");

        var notePyEntries = new List<PaletteEntry>();
        notePyEntries.Add(new PaletteEntry
        {
            PinKey = MakePinKey("角色表", "MEG生化专家"),
            SourceTab = "角色表", Title = "MEG生化专家", Body = "!forcespawn ^ MEG Chemist", Alt = "", Ulx = "", Note = "化学兵",
            TitlePinyin = PinyinHelper.BuildTitle("MEG生化专家"),
            IsPinned = false, RecentOrder = -1
        });
        notePyEntries.Add(new PaletteEntry
        {
            PinKey = MakePinKey("角色表", "化学测试"),
            SourceTab = "角色表", Title = "化学测试", Body = "!forcespawn ^ Test", Alt = "", Ulx = "", Note = "示例",
            TitlePinyin = PinyinHelper.BuildTitle("化学测试"),
            IsPinned = false, RecentOrder = -1
        });
        var hitHuaxue = CommandPaletteForm.ScoreAndFilter(notePyEntries, "huaxue", 10);
        var hitHxb = CommandPaletteForm.ScoreAndFilter(notePyEntries, "hxb", 10);
        chk("官方条目备注支持全拼与首字母搜索，且标题优先于备注",
            hitHuaxue.Count == 2 && hitHuaxue[0].Title == "化学测试" && hitHuaxue[1].Title == "MEG生化专家"
            && hitHxb.Count == 1 && hitHxb[0].Title == "MEG生化专家", "");

        var pickerCache = new Dictionary<string, OnlinePlayerCache> {
            { "test", new OnlinePlayerCache { FetchedAt = DateTime.Now, Players = new List<A2SPlayerInfo>() } }
        };
        using (var picker = new OnlinePlayerPickerForm(
            new List<OnlineServerEntry> { new OnlineServerEntry { Addr = "test", Label = "测试" } },
            "test", "", true, 0, pickerCache, null, null, null, null))
        {
            const BindingFlags pickerFlags = BindingFlags.NonPublic | BindingFlags.Instance;
            var queryCount = typeof(OnlinePlayerPickerForm).GetField("querySeq", pickerFlags);
            bool deferred = (int)queryCount.GetValue(picker) == 0;
            typeof(Form).GetMethod("OnShown", pickerFlags).Invoke(picker, new object[] { EventArgs.Empty });
            chk("在线选人首次查询延后至 Shown，构造时不查询", deferred && (int)queryCount.GetValue(picker) == 1, "");
        }
        string iq1, iq2, iq3, iq4, iq5;
        bool p1 = CommandPaletteForm.TryParseInlinePlayerQuery("@", out iq1);
        bool p2 = CommandPaletteForm.TryParseInlinePlayerQuery("@张三", out iq2);
        bool p3 = CommandPaletteForm.TryParseInlinePlayerQuery("@  xm", out iq3);
        bool p4 = CommandPaletteForm.TryParseInlinePlayerQuery("xrq", out iq4);
        bool p5 = CommandPaletteForm.TryParseInlinePlayerQuery("", out iq5);
        string sl1 = CommandPaletteForm.ShortServerLabel("1服 · RXBreach (18/64)");
        string sl2 = CommandPaletteForm.ShortServerLabel("");
        string sl3 = CommandPaletteForm.ShortServerLabel("123456789012345678901234567890 (1/64)");
        chk("命令面板 @ 选人前缀解析与服务器胶囊短标题格式化",
            p1 && iq1 == ""
            && p2 && iq2 == "张三"
            && p3 && iq3 == "xm"
            && !p4 && iq4 == ""
            && !p5 && iq5 == ""
            && sl1 == "1服 · RXBreach"
            && sl2 == "选择服务器"
            && sl3 == "1234567890123456789…", "");
    }
}
