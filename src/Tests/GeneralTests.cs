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
    static void TestSettingsLifecycle(Action<string, bool, string> chk, string tmpDir)
    {
        string dir = Path.Combine(tmpDir, "startup");
        Directory.CreateDirectory(dir);
        var local = new AppPaths(dir);
        string commitPath = Path.Combine(dir, "locked.txt");
        File.WriteAllText(commitPath, "original");
        int writes = 0;
        using (var lockedFile = File.Open(commitPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bool ok = TextFile.AtomicWrite(commitPath, delegate(Stream stream) { writes++; stream.WriteByte(1); });
            chk("提交冲突不会重放写入委托或覆盖原文件", !ok && writes == 1 && File.ReadAllText(commitPath) == "original", "");
        }
        chk("解除占用后可以继续保存", TextFile.AtomicWriteText(commitPath,"ready") && File.ReadAllText(commitPath) == "ready", "");
        string wakeTitle = "RX 工具箱 " + AppInfo.APP_VERSION + AppInfo.APP_EDITION_SUFFIX;
        chk("托盘唤醒只匹配同版正式主窗口", Native.IsEditionMainTitle(wakeTitle)
            && !Native.IsEditionMainTitle(wakeTitle + " · DEV") && !Native.IsEditionMainTitle("倒计时")
            && !Native.IsEditionMainTitle(wakeTitle + "（玩家版）"), "");
        var ini = new SettingsStore();
        ini.Set("MySteamName","RX\r\nsecond line\0");
        ini.Set("AutoUpdate",0);
        chk("昵称不会在设置里另起一行",ini.Save(local.Settings) &&
            File.ReadAllLines(local.Settings).Length == 2 && !File.ReadAllText(local.Settings).Contains("\0"),"");
        const string address = "127.0.0.1:27015";
        string png = Path.Combine(dir, "sample.png");
        using (var image = new Bitmap(24,24))
        {
            using (var g = Graphics.FromImage(image)) g.Clear(Color.Green);
            image.Save(png,System.Drawing.Imaging.ImageFormat.Png);
        }
        File.WriteAllText(local.Favorites,address+"|Example|\r\n");
        ini.Set("NavCollapsed",1);
        ini.Set("Checked",address);
        ini.Set("CrossImg",png);
        ini.Set("HubKeyEnc","dpapi:unreadable");
        ini.Set("RecentTargets","旧昵称|玩家");
        ini.Save(local.Settings);
        using (var mf = new MainForm(null,new [] { "测试" }, new [] { new string[0] },dir))
        {
            var rule = mf.keyMacros[0];
            int oldTrigger = rule.TriggerVk, oldMod = rule.TriggerMod;
            rule.TriggerVk = mf.filterKeys[0] / 16;
            rule.TriggerMod = mf.filterKeys[0] % 16;
            bool filterConflict = mf.MacroConflictAt(0).Length > 0;
            rule.TriggerVk = rule.TargetVks[0]; rule.TriggerMod = 2;
            chk("按住宏识别滤镜快捷键和带修饰键的自触发",filterConflict && mf.MacroConflictAt(0).Length > 0,"");
            rule.TriggerVk = oldTrigger; rule.TriggerMod = oldMod;
            string disk = File.ReadAllText(local.Settings);
            chk("收起导航启动时保留准星图片和已选服务器", !mf.settingsReloadFailed &&
                mf.overlay.CustomImagePath == png && disk.Contains("CrossImg="+png) && disk.Contains("Checked="+address), "");
            int before = mf.origFore.Count;
            for (int i=0; i<10; i++)
                using (var dlg = new Form())
                {
                    dlg.Controls.Add(new Button());
                    mf.ThemeDialog(dlg);
                }
            chk("连续释放十个对话框后主题字典回到原大小",mf.origFore.Count == before, "");
            bool legacy = mf.recentTargets.Count == 2;
            mf.SetGlobalTarget("한글 | 玩家",true);
            mf.recentTargets.Clear();
            chk("历史昵称兼容旧列表和带竖线的完整名称",legacy && mf.LoadSettings() &&
                mf.recentTargets.Count == 3 && mf.recentTargets[0] == "한글 | 玩家", "");
            chk("无法解密时保存其他设置仍保留密文",File.ReadAllText(local.Settings).Contains("HubKeyEnc=dpapi:unreadable"),"");
            string snapshot;
            mf.settingsReloadFailed = true;
            byte[] original = File.ReadAllBytes(local.Settings);
            bool busy;
            using (var locked = File.Open(local.Settings,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
                busy = !mf.PrepareSettingsForBackup();
            bool saved = mf.CreateBackupSnapshot("auto","读取恢复测试",out snapshot);
            chk("短暂占用解除后可备份磁盘设置且不覆盖原文件",busy && saved && File.Exists(snapshot) &&
                Convert.ToBase64String(original) == Convert.ToBase64String(File.ReadAllBytes(local.Settings)), "");
            string error;
            var files = new Dictionary<string,byte[]> {
                { "settings.ini",Encoding.UTF8.GetBytes("ThemeMode=1\r\nHubKeyEnc=dpapi:foreign\r\n") }
            };
            mf.hkVk[1] = (int)Keys.F2;
            bool restored = RestoreBackupFiles(dir,files,false,false,false,true,false,false,out error);
            chk("还原旧设置保留本机密文且缺省热键恢复默认",restored && mf.LoadSettings()
                && mf.preservedHubCipher == "dpapi:unreadable" && mf.hkVk[1] == HKDefVk[1] && mf.themeMode == 1,error);
        }
    }

    static void TestGeneral(Action<string, bool, string> chk)
    {
        // ---- 1. 条目编码/解析往返 ----
        string[] samples = new string[]
        {
            DevJoinItem("普通", "!a ^", "", "", ""),
            DevJoinItem("只有注解", "!b ^", "", "", "这是注解"),
            DevJoinItem("带备用", "!c ^", "!devforcespawn ^ c", "", ""),
            DevJoinItem("备用加注解", "!d ^", "!dev ^ d", "", "注解D"),
            DevJoinItem("带ulx", "!e ^", "", "ulx e ^", ""),
            DevJoinItem("三样都有", "!f ^", "!dev ^ f", "ulx f ^", "注解F"),
        };
        foreach (string item in samples)
        {
            string t0, m0, a0, u0, n0;
            DevSplitItem(item, out t0, out m0, out a0, out u0, out n0);
            string again = DevJoinItem(t0, m0, a0, u0, n0);
            chk("编码往返 " + t0, again == item, "期望 " + Esc0(item) + " 实际 " + Esc0(again));
            chk("注解不串行 " + t0,
                m0.IndexOf('\u0003') < 0 && m0.IndexOf('\u0004') < 0 && m0.IndexOf('\u0002') < 0,
                "主指令 = " + Esc0(m0));
        }

        // ---- 2. 快照解析 ----
        string snap = "# 注释\r\n【指令表】\r\n标题\t主指令\t备用\tulx\t备注\r\n" +
                      "分组\t\t\t\t\r\n甲\t!x ^\t\t\t注解甲\r\n乙\t!y ^\t!dev ^ y\tulx y ^\t\r\n" +
                      "【物品表】\r\n标题\t主指令\t备用\tulx\t备注\r\n丙\t!giveweapon ^ w\t\t\t\r\n";
        string meta;
        var parsed = ParseDataSnapshot(snap, out meta);
        chk("快照表数=2", parsed.Count == 2, "实际 " + parsed.Count);
        chk("指令表 3 条", parsed.ContainsKey("指令表") && parsed["指令表"].Count == 3,
            parsed.ContainsKey("指令表") ? parsed["指令表"].Count.ToString() : "缺表");

        // ---- 3. ulx 推导 ----
        chk("ulx: !x ^", UlxOf("!x ^", "") == "ulx x ^", UlxOf("!x ^", ""));
        chk("ulx: 已有写法优先", UlxOf("!x ^", "ulx force_spawn ^ X") == "ulx force_spawn ^ X", "");
        chk("ulx: 非 ! 命令不变", UlxOf("stopsound", "") == "stopsound", UlxOf("stopsound", ""));
        chk("ulx: 已是 ulx 不变", UlxOf("ulx luarun X()", "") == "ulx luarun X()", "");

        // ---- 4. JSON 转义 ----
        string raw = "引号\"反斜杠\\换行\n制表\t控制\u000b\u000c中文";
        string esc = MiniJson.JsonEsc(raw);
        chk("JSON 往返", MiniJson.JsonUnesc(esc) == raw && esc.IndexOf("\\u000b", StringComparison.Ordinal) >= 0, "得到 " + Esc0(MiniJson.JsonUnesc(esc)));
        chk("JSON 字段读取", MiniJson.JsonField("{\"a\":\"x\\ny\",\"b\":2}", "a") == "x\ny", "");
        string pathSnap = "C:\\Games\\SteamLibrary\\steamapps\\common\\GarrysMod\\garrysmod\\addons\\sample\\file.txt";
        string pathJson = "{\"ok\":true,\"data\":\"" + MiniJson.JsonEsc(pathSnap) + "\"}";
        string pathRead = MiniJson.JsonField(pathJson, "data");
        chk("JSON 反斜杠路径不二次反转义", pathRead == pathSnap, "得到 " + Esc0(pathRead));

        // ---- 5. 版本比较 ----
        chk("版本 1.6.1 > 1.6.0", CompareVersion("1.6.1", "1.6.0") > 0, "");
        chk("版本 1.6.10 > 1.6.9", CompareVersion("1.6.10", "1.6.9") > 0, "");
        chk("版本 1.6.0 == 1.6.0", CompareVersion("1.6.0", "1.6.0") == 0, "");
        chk("版本 1.5.9 < 1.6.0", CompareVersion("1.5.9", "1.6.0") < 0, "");

                // ---- 5.4 目标名替换 ----
        chk("游戏进程识别兼容 x64 且不匹配相似名称", Native.IsGmodProcess("GMod_X64")
            && Native.IsGmodProcess("gmod_win64") && !Native.IsGmodProcess("gmod_helper"), "");
        chk("目标名：模板已有引号时不重复包裹", ApplyCustomTarget("!tp \"{target}\" ^","a;b") == "!tp \"a;b\" \"a;b\"", "");
        chk("目标名：普通替换", ApplyTargetName("!strip ^", "暮嵐") == "!strip 暮嵐", ApplyTargetName("!strip ^", "暮嵐"));
        chk("目标名：含空格加引号", ApplyTargetName("!strip ^", "John Smith") == "!strip \"John Smith\"", ApplyTargetName("!strip ^", "John Smith"));
        chk("目标名：已带引号不重复加", ApplyTargetName("!strip ^", "\"A B\"") == "!strip \"A B\"", "");
        chk("目标名：留空不动", ApplyTargetName("!strip ^", "  ") == "!strip ^", "");
        chk("目标名：没有 ^ 不动", ApplyTargetName("stopsound", "X") == "stopsound", "");
        chk("目标名：多个 ^ 全部替换", ApplyTargetName("!cmd ^ ^", "X") == "!cmd X X", ApplyTargetName("!cmd ^ ^", "X"));
        chk("目标名：含分号自动加引号防控制台断句", ApplyTargetName("!tp ^", "a;b") == "!tp \"a;b\"", ApplyTargetName("!tp ^", "a;b"));
        chk("不生成含内部引号或控制字符的目标指令，保留不涉及目标的文本",
            ApplyTargetName("!tp ^","A\"B") == "" && ApplyCustomTarget("!tp {target}","A\nB") == ""
            && ApplyCustomTarget("普通文本","A\nB") == "普通文本" && ForceQuoteTargetName("A\"B") == ""
            && ApplyTargetName("!tp ^","한글 | 玩家") == "!tp \"한글 | 玩家\"", "");

        var pkt = new List<byte>();
        pkt.AddRange(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x44, 4 });
        Action<byte, string, int, float> addPl = delegate(byte pIdx, string nm, int sc, float dur)
        {
            pkt.Add(pIdx);
            pkt.AddRange(Encoding.UTF8.GetBytes(nm));
            pkt.Add(0);
            pkt.AddRange(BitConverter.GetBytes(sc));
            pkt.AddRange(BitConverter.GetBytes(dur));
        };
        addPl(0, "顾彼惜朝", 3, 125.9f);
        addPl(1, "若葉 睦", 0, 12.1f);
        addPl(2, "   ", 0, 5.0f);
        addPl(3, "♯###503", -1, 3600.0f);
        var parsedPls = ServerQueryService.ParseA2SPlayersPayload(pkt.ToArray());
        var truncPls = ServerQueryService.ParseA2SPlayersPayload(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x44, 1, 0, 65, 66 });
        chk("A2S_PLAYER 协议包解析：正常解码中/日/符号昵称、过滤空槽与截断兜底",
            parsedPls.Count == 3
            && parsedPls[0].Name == "顾彼惜朝" && parsedPls[0].DurationSec == 125 && parsedPls[0].Score == 3
            && parsedPls[1].Name == "若葉 睦" && parsedPls[1].DurationSec == 12
            && parsedPls[2].Name == "♯###503" && parsedPls[2].DurationSec == 3600
            && truncPls.Count == 0, "");

        string jamoName = "한국".Normalize(NormalizationForm.FormD);
        pkt.Clear();
        pkt.AddRange(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x44, 3 });
        addPl(0, "한국인", 0, 1);
        addPl(1, jamoName, 0, 50);
        addPl(2, "한국어", 0, 100);
        var korean = ServerQueryService.ParseA2SPlayersPayload(pkt.ToArray());
        bool exactFirst = true;
        for (int mode = 0; mode < 3; mode++)
        {
            var hits = OnlinePlayerPickerForm.FilterAndSort(korean, "한국", true, mode);
            exactFirst &= hits.Count == 3 && hits[0].Name == jamoName;
        }
        chk("韩文组合与分解写法互搜，三种排序均完整昵称优先", exactFirst &&
            OnlinePlayerPickerForm.FilterAndSort(korean, jamoName, true, 0).Count == 3, "");
        var context = new PalettePlayerContext {
            Servers = new List<OnlineServerEntry> { new OnlineServerEntry { Addr = "test" } },
            Cache = new Dictionary<string, OnlinePlayerCache> {
                { "test", new OnlinePlayerCache { Players = korean, FetchedAt = DateTime.Now } }
            }
        };
        string pickedName = null, copiedName = null;
        context.OnTargetChanged = delegate(string name) { pickedName = name; };
        context.OnCopyPlayerName = delegate(string name, bool quoted) { copiedName = name; };
        using (var palette = new CommandPaletteForm(null, "", null, null, null, 100, null, 0, null, false, context))
        {
            const BindingFlags privateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
            var input = (TextBox)typeof(CommandPaletteForm).GetField("txtQuery", privateInstance).GetValue(palette);
            var processKey = typeof(CommandPaletteForm).GetMethod("ProcessCmdKey", privateInstance);
            input.Text = "＠　한";
            input.Text += "국";
            processKey.Invoke(palette, new object[] { new Message(), Keys.Enter });
            input.Text = "@한국";
            processKey.Invoke(palette, new object[] { new Message(), Keys.Shift | Keys.Enter });
        }
        chk("Alt+K 全角＠选人和半角 @ 复制均保留服务器原始韩文", pickedName == jamoName && copiedName == jamoName, "");
        korean.Add(new A2SPlayerInfo { Name = "한국", DurationSec = 200 });
        chk("规范化同名不合并，原文完全相同的玩家优先",
            OnlinePlayerPickerForm.FilterAndSort(korean, "한국", true, 0)[0].Name == "한국" &&
            OnlinePlayerPickerForm.FilterAndSort(korean, jamoName, true, 1)[0].Name == jamoName, "");

        var fpSrc = new List<A2SPlayerInfo>();
        fpSrc.Add(new A2SPlayerInfo { Name = "Bot15", DurationSec = 500, IsBot = true });
        fpSrc.Add(new A2SPlayerInfo { Name = "顾彼惜朝（omo）", DurationSec = 180, IsBot = false, NamePinyin = PinyinHelper.BuildTitle("顾彼惜朝（omo）") });
        fpSrc.Add(new A2SPlayerInfo { Name = "若葉 睦", DurationSec = 20, IsBot = false, NamePinyin = PinyinHelper.BuildTitle("若葉 睦") });
        fpSrc.Add(new A2SPlayerInfo { Name = "♯###503", DurationSec = 600, IsBot = false, NamePinyin = PinyinHelper.BuildTitle("♯###503") });
        var fpAllNoBot = OnlinePlayerPickerForm.FilterAndSort(fpSrc, "", true, 0);
        var fpWithBot = OnlinePlayerPickerForm.FilterAndSort(fpSrc, "", false, 1);
        var fpPy = OnlinePlayerPickerForm.FilterAndSort(fpSrc, "gbxc", true, 0);
        var fpSym = OnlinePlayerPickerForm.FilterAndSort(fpSrc, "###", true, 2);
        chk("选人：刷新后保留同名唯一目标，目标消失或重名时不自动改选",
            OnlinePlayerPickerForm.RestorePlayerSelection(fpAllNoBot, new A2SPlayerInfo { Name = "♯###503" }) == 2
            && OnlinePlayerPickerForm.RestorePlayerSelection(fpPy, fpSrc[2]) == -1
            && OnlinePlayerPickerForm.RestorePlayerSelection(new List<A2SPlayerInfo> { fpSrc[2], fpSrc[2] }, new A2SPlayerInfo { Name = fpSrc[2].Name }) == -1, "");
        chk("在线玩家筛选排序：空搜留全量、隐藏 Bot、拼音/符号命中与三种排序模式",
            fpAllNoBot.Count == 3 && fpAllNoBot[0].Name == "若葉 睦" && fpAllNoBot[2].Name == "♯###503"
            && fpWithBot.Count == 4 && fpWithBot[0].Name == "♯###503"
            && fpPy.Count == 1 && fpPy[0].Name == "顾彼惜朝（omo）"
            && fpSym.Count == 1 && fpSym[0].Name == "♯###503"
            && A2SPlayerInfo.DetectBotName("Bot15") && !A2SPlayerInfo.DetectBotName("Bottom"), "");

        // ---- 5.5 条目编辑器（PromptItem 走 DevSplitItem/DevJoinItem）----
                string editRaw = "带注解条目" + "\u0001" + "!cmd ^" + "\u0002" + "\u0003" + "这是注解";
                string et, em, ea, eu, en;
                DevSplitItem(editRaw, out et, out em, out ea, out eu, out en);
                chk("编辑器：读得到注解", en == "这是注解", "得到 " + Esc0(en));
                chk("编辑器：命令没被注解污染", em == "!cmd ^", "得到 " + Esc0(em));
                chk("编辑器：原样存回", DevJoinItem(et, em, ea, eu, en) == editRaw, "不一致");
                string dirtyJoined = DevJoinItem("标\u0003题", "指\u0004令", "备\u0001用", "ulx\u0002x", "注\u0003解");
                string ct0, cm0, ca0, cu0, cn0;
                DevSplitItem(dirtyJoined, out ct0, out cm0, out ca0, out cu0, out cn0);
                chk("TextFile.CleanCtrl：过滤 \\u0001~\\u0004 防串列",
                    ct0 == "标 题" && cm0 == "指 令" && ca0 == "备 用" && cu0 == "ulx x" && cn0 == "注 解",
                    Esc0(dirtyJoined));

                // ---- 5.6 data-custom.txt 转义往返 ----
                chk("持久化转义往返", UnescapeItem(EscapeItem(editRaw)) == editRaw, "不一致");

        // ---- 6. 内置数据体检 ----
        int badCmd = 0, badUlx = 0, emptyTitle = 0, total = 0;
        var tables = new Dictionary<string, string[]>();
        tables["指令表"] = Data.Command;
        tables["技能表"] = Data.Ability;
        tables["物品表"] = Data.Weapon;
        tables["模型表"] = Data.Model;
        tables["角色表"] = Data.Job;
        tables["SCP角色"] = Data.Scp;
        foreach (var kv in tables)
        {
            foreach (string item in kv.Value)
            {
                total++;
                string t0, m0, a0, u0, n0;
                DevSplitItem(item, out t0, out m0, out a0, out u0, out n0);
                if (t0.Trim().Length == 0) emptyTitle++;
                if (m0.IndexOf('\u0003') >= 0 || m0.IndexOf('\u0002') >= 0 || m0.IndexOf('\u0004') >= 0) badCmd++;
                if (!string.IsNullOrEmpty(u0) && !u0.StartsWith("ulx", StringComparison.OrdinalIgnoreCase)) badUlx++;
            }
        }
        if (!Data.Loaded || total == 0)
        {
            chk("数据体检（无数据文件，跳过）", true, "");
        }
        else
        {
            chk("数据总条数 > 0", total > 0, "实际 " + total);
        }
        if (Data.Loaded && total > 0)
        {
            chk("没有空标题", emptyTitle == 0, "空标题 " + emptyTitle + " 条");
            chk("指令里没有残留分隔符", badCmd == 0, badCmd + " 条");
            chk("显式 ulx 都以 ulx 开头", badUlx == 0, badUlx + " 条");
        }
    }
}
