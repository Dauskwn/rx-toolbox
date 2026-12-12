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
    static void TestDataAndBackup(Action<string, bool, string> chk, string tmpDir)
    {
        // ---- 分类折叠列表（独立说明条兼容 / 大类嵌套 / 键盘跳过 / 切档保留） ----
        using (var wl = new WrapList())
        {
            wl.Size = new Size(800, 480);
            string[] wLabels = new string[] {
                "提示：单独说明栏",
                "D级人员", "精巧手法", "强制夺取",
                "科研部门", "招募",
                "▓大类A", "子组1", "物品1", "子组2", "物品2"
            };
            string[] wValues = new string[] {
                "",
                "", "!a ^", "!b ^",
                "", "!c ^",
                "", "", "!g ^ 1", "", "!g ^ 2"
            };
            bool[] wHeads = new bool[] {
                true,
                true, false, false,
                true, false,
                true, true, false, true, false
            };
            string[] wNotes = new string[wLabels.Length];
            wl.SetData(wLabels, wValues, wHeads, wNotes);

            wl.ToggleSection(0, false);
            chk("分类折叠：无下属独立段不可折叠且不影响下方分组",
                !wl.IsCollapsible(0) && !wl.IsCollapsed(0) && !wl.IsRowHidden(1) && !wl.IsRowHidden(2), "");

            wl.Sel = 2;
            wl.ToggleSection(1, false);
            chk("分类折叠：点击收起普通分类并跳过已折叠条目",
                wl.IsCollapsible(1) && wl.IsCollapsed(1)
                && wl.IsRowHidden(2) && wl.IsRowHidden(3)
                && !wl.IsRowHidden(4) && !wl.IsRowHidden(5)
                && wl.Sel == -1 && wl.FindSelectable(1, 1) == 5, "");

            wl.ToggleSection(7, false);   // 先收起 子组1
            wl.ToggleSection(6, false);   // 再收起 ▓大类A
            bool bothHidden = wl.IsCollapsed(6) && wl.IsRowHidden(7) && wl.IsRowHidden(8) && wl.IsRowHidden(10) && !wl.IsRowHidden(6);
            wl.ToggleSection(6, false);   // 展开 ▓大类A，子组1应保持折叠
            chk("分类折叠：▓ 大类与子分类嵌套折叠及状态保留",
                bothHidden && !wl.IsCollapsed(6) && wl.IsCollapsed(7)
                && !wl.IsRowHidden(7) && wl.IsRowHidden(8) && !wl.IsRowHidden(10), "");

            string[] wValuesUlx = (string[])wValues.Clone();
            wValuesUlx[5] = "ulx c ^";
            wl.SetData(wLabels, wValuesUlx, wHeads, wNotes);
            chk("分类折叠：同表切档/填ID保留折叠状态",
                wl.IsCollapsed(1) && wl.IsCollapsed(7) && !wl.IsCollapsed(6), "");

            wl.ToggleSection(6, false);   // 收起 ▓大类A
            wl.ScrollToIndex(8);          // 跳转 子组1 下条目应自动展开 大类A 与 子组1
            chk("分类折叠：分类跳转自动展开父级与当前组",
                !wl.IsCollapsed(6) && !wl.IsCollapsed(7) && !wl.IsRowHidden(8), "");

            wl.SetData(new string[] { "物品1" }, new string[] { "!g ^ 1" }, new bool[] { false }, new string[] { "" });
            chk("分类折叠：进入筛选后复位折叠状态",
                !wl.IsCollapsed(0) && wl.FindSelectable(0, 1) == 0, "");

            // 验证禁用了 StandardDoubleClick 且动画进行中连点多个分类都能立即响应
            wl.SetData(wLabels, wValues, wHeads, wNotes);
            int top1 = wl.TestRowTop(1);
            wl.TestSimulateFastClickAtY(top1 + 6, 0);
            int top4DuringAnim = wl.TestRowTop(4);
            // 模拟点击第 2 个分类时上方仍在收缩导致 MouseUp 坐标相对位移 20px
            wl.TestSimulateFastClickAtY(top4DuringAnim + 6, 20);
            bool multiOk = !wl.TestHasStandardDoubleClick() && wl.IsCollapsed(1) && wl.IsCollapsed(4);
            // 同位置连续快速回点 2 次（相当于原地高速连击）也必须每次都切换成功
            int top1Now = wl.TestRowTop(1);
            wl.TestSimulateFastClickAtY(top1Now + 6, 0);
            bool expandOk = !wl.IsCollapsed(1);
            wl.TestSimulateFastClickAtY(top1Now + 6, 0);
            bool refoldOk = wl.IsCollapsed(1);
            chk("分类折叠：禁用双击吞点击且动画中快速连点多个分类均即时生效",
                multiOk && expandOk && refoldOk,
                "c1=" + wl.IsCollapsed(1) + " c4=" + wl.IsCollapsed(4));

            wl.DefaultCollapsed = true;
            wl.SetData(new string[0], new string[0], new bool[0], new string[0]);
            wl.SetData(wLabels, wValues, wHeads, wNotes);
            bool startAllFolded = !wl.IsCollapsed(0) && wl.IsCollapsed(1) && wl.IsCollapsed(4) && wl.IsCollapsed(6) && wl.IsCollapsed(7) && wl.AreAllCollapsed();
            wl.ToggleSection(1, false);
            wl.SetData(wLabels, wValuesUlx, wHeads, wNotes);
            bool keepUserAdj = !wl.IsCollapsed(1) && wl.IsCollapsed(4) && !wl.AreAllCollapsed();
            wl.SetAllCollapsed(false);
            bool expandedAll = !wl.IsCollapsed(1) && !wl.IsCollapsed(4) && !wl.IsCollapsed(6) && !wl.IsCollapsed(7) && !wl.AreAllCollapsed();
            wl.SetAllCollapsed(true);
            bool collapsedAll = wl.AreAllCollapsed();
            chk("分类折叠：默认全收起、单次运行保留手动状态与一键全部展开/收起",
                startAllFolded && keepUserAdj && expandedAll && collapsedAll, "");

            chk("纯说明条目与可折叠分类头视觉判定区分（IsInfoBanner vs IsCollapsible）",
                wl.IsInfoBanner(0) && !wl.IsCollapsible(0)
                && !wl.IsInfoBanner(1) && wl.IsCollapsible(1)
                && !wl.IsInfoBanner(2)
                && !wl.IsInfoBanner(6) && wl.IsCollapsible(6), "");
        }

        using (var wlPerf = new WrapList())
        {
            wlPerf.DefaultCollapsed = true;
            wlPerf.Size = new Size(760, 300);
            int grpCnt = 4, perGrp = 40;
            int totRows = grpCnt * (1 + perGrp);
            string[] pL = new string[totRows];
            string[] pV = new string[totRows];
            bool[] pH = new bool[totRows];
            string[] pN = new string[totRows];
            int pos = 0;
            for (int g = 0; g < grpCnt; g++)
            {
                pH[pos] = true; pL[pos] = "分组" + g; pV[pos] = ""; pN[pos] = ""; pos++;
                for (int r = 0; r < perGrp; r++)
                {
                    pH[pos] = false;
                    pL[pos] = "条目" + g + "_" + r;
                    pV[pos] = "!cmd ^ " + r;
                    pN[pos] = "注解" + r;
                    pos++;
                }
            }
            wlPerf.SetData(pL, pV, pH, pN);
            int vw0 = wlPerf.TestViewWidth;
            int m0 = wlPerf.TestMeasureCount;
            wlPerf.ToggleSection(0, false);   // 展开第0组（40项 > 300px，滚动条从无到有）
            int vw1 = wlPerf.TestViewWidth;
            int m1 = wlPerf.TestMeasureCount;
            wlPerf.ToggleSection(0, false);   // 收起第0组（滚动条从有到无）
            int m2 = wlPerf.TestMeasureCount;
            wlPerf.Height = 600;              // 纯垂直拉高窗口
            int m3 = wlPerf.TestMeasureCount;
            wlPerf.ToggleSection(0, false);
            wlPerf.ScrollTop = 180;
            int targetRow = 10;
            int relY = wlPerf.TestRowTop(targetRow) - wlPerf.ScrollTop + 8;
            int hitRow = wlPerf.TestHitTest(relY);
            chk("分类折叠性能：固定槽位按需懒测，滚动条切换与垂直缩放零重测且二分命中准确",
                m0 == 4 && vw0 == vw1 && m1 == 44 && m2 == 44 && m3 == 44 && hitRow == targetRow,
                string.Format("m0={0} m1={1} m2={2} m3={3} vw={4}/{5} hit={6}/{7}", m0, m1, m2, m3, vw0, vw1, hitRow, targetRow));
        }


        // ---- 数据更新选择、差异对比与 .rxbak 本地备份/还原 ----
        var bAdded = new List<string>();
        var bChg = new List<string>();
        var bRem = new List<string>();
        int dAdd, dChg, dDel;
        ComputeTabDiff(
            new string[] { DevJoinItem("甲", "!a", "", "", ""), DevJoinItem("甲", "!a2", "", "", ""), DevJoinItem("旧项", "!old", "", "", "") },
            new string[] { DevJoinItem("甲", "!a", "", "", ""), DevJoinItem("甲", "!a2_mod", "", "", ""), DevJoinItem("新项", "!new", "", "", "") },
            out dAdd, out dChg, out dDel, bAdded, bChg, bRem);
        chk("差异对比：重名区分与新增/修改/移除计数",
            dAdd == 1 && dChg == 1 && dDel == 1
            && bAdded.Count == 1 && bAdded[0] == "新项"
            && bChg.Count == 1 && bChg[0] == "甲"
            && bRem.Count == 1 && bRem[0] == "旧项", "");

        int secAdd, secChg, secDel;
        ComputeTabDiff(
            new string[] { "分组A", DevJoinItem("L85", "!g a1", "", "", ""), "分组B", DevJoinItem("L85", "!g b1", "", "", "") },
            new string[] { "分组A", "分组B", DevJoinItem("L85", "!g b1", "", "", "") },
            out secAdd, out secChg, out secDel, null, null, null);
        chk("差异对比：按所属分类隔离同名项（删除分组A不影响分组B）",
            secAdd == 0 && secChg == 0 && secDel == 1,
            string.Format("add={0} chg={1} del={2}", secAdd, secChg, secDel));

        chk("页签一致性判断（未改动表不写入 data-custom）",
            TabListEquals(new List<string>(new string[] { "x", "y" }), new string[] { "x", "y" })
            && !TabListEquals(new List<string>(new string[] { "x", "z" }), new string[] { "x", "y" }), "");

        string bakTestDir = Path.Combine(tmpDir, "bak_case");
        string bakSubDir = Path.Combine(bakTestDir, "backups");
        Directory.CreateDirectory(bakSubDir);
        string origCustom = "标题1\u0001内容A\u0002标题2\u0001多行\\n内容B\u0002";
        string origPhrases = "{\"指令表\":[{\"title\":\"测试指令\",\"text\":\"!ping\"}],\"技能表\":[],\"物品表\":[],\"模型表\":[],\"角色表\":[],\"SCP角色\":[]}";
        string origOverride = "###指令表\r\n测试指令\u0001!ping_custom\r\n###技能表\r\n自定义技能\u0001!ab\r\n";
        File.WriteAllText(Path.Combine(bakTestDir, "custom.txt"), origCustom, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(bakTestDir, "phrases.json"), origPhrases, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(bakTestDir, "data-custom.txt"), origOverride, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(bakTestDir, "settings.ini"), "ThemeMode=1\r\nHubKey=secret-test-key\r\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(bakTestDir, "servers.txt"), "1.2.3.4:27015|s1|srv\r\n", new UTF8Encoding(false));
        File.WriteAllBytes(Path.Combine(bakTestDir, "crosshair.png"), new byte[] { 137, 80, 78, 71, 1, 2, 3, 4 });

        string bakPkg = Path.Combine(bakSubDir, "20261117-120000_manual.rxbak");
        string bakErr;
        bool bakCreated = CreateBackupArchiveToFile(bakPkg, bakTestDir, bakTestDir, "", "manual", "测试备注{1}", out bakErr);
        string pCr = "", pVr = "", pKd = "", pNt = "", pErr = "";
        List<string> sumKeys = null;
        bool sumOk = bakCreated && ParseBackupSummary(bakPkg, out pCr, out pVr, out pKd, out pNt, out sumKeys, out pErr);
        chk("备份包轻量摘要读取（不解正文）", sumOk && sumKeys != null && sumKeys.Contains("settings.ini") && sumKeys.Contains("crosshair.png.b64"), pErr);
        Dictionary<string, byte[]> pFiles = null;
        bool bakParsed = bakCreated && ParseBackupArchive(bakPkg, out pCr, out pVr, out pKd, out pNt, out pFiles, out pErr);
        string bakIni = (pFiles != null && pFiles.ContainsKey("settings.ini")) ? Encoding.UTF8.GetString(pFiles["settings.ini"]) : "";
        chk("备份包 .rxbak 创建、脱敏与无损解析（剔除 HubKey）",
            bakParsed && pFiles != null
            && pKd == "manual" && pNt == "测试备注{1}"
            && Encoding.UTF8.GetString(pFiles["custom.txt"]) == origCustom
            && pFiles.ContainsKey("crosshair.png.b64")
            && pFiles["crosshair.png.b64"].Length == 8
            && bakIni.Contains("ThemeMode=1") && !bakIni.Contains("secret-test-key"), bakErr + " " + pErr);

        string badBak = Path.Combine(bakSubDir, "bad.rxbak");
        File.WriteAllText(badBak, "{\"format\":\"wrong\"}", Encoding.UTF8);
        Dictionary<string, byte[]> dummyFiles;
        string dummyErr;
        chk("备份包格式异常拦截",
            !ParseBackupArchive(badBak, out pCr, out pVr, out pKd, out pNt, out dummyFiles, out dummyErr), "");

        // 测试选择性恢复：先修改 custom 和 settings，只恢复 custom，确认 settings 未被覆盖
        File.WriteAllText(Path.Combine(bakTestDir, "custom.txt"), "被覆盖掉", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(bakTestDir, "settings.ini"), "ThemeMode=2\r\n", new UTF8Encoding(false));
        string rErr = "";
        bool selRestored = (pFiles != null) && RestoreBackupFiles(bakTestDir, pFiles, true, false, false, false, false, false, out rErr);
        chk("备份包选择性还原（只还原 custom 不动 settings）",
            selRestored
            && File.ReadAllText(Path.Combine(bakTestDir, "custom.txt"), Encoding.UTF8) == origCustom
            && File.ReadAllText(Path.Combine(bakTestDir, "settings.ini"), Encoding.UTF8) == "ThemeMode=2\r\n", rErr);

        // 测试暂存 phrases.new.json 与选择性替换（保留指定页修改）
        string pendSrc = Path.Combine(bakTestDir, "phrases.json.upd");
        string pendDst = Path.Combine(bakTestDir, "phrases.new.json");
        string newPhrases = "{\"指令表\":[{\"title\":\"测试指令\",\"text\":\"!ping2\"}],\"技能表\":[{\"title\":\"新技能\",\"text\":\"!ab2\"}],\"物品表\":[],\"模型表\":[],\"角色表\":[],\"SCP角色\":[]}";
        File.WriteAllText(pendSrc, newPhrases, new UTF8Encoding(false));
        string stgErr = "", appErr = "";
        bool stgOk = StagePendingDataFile(pendSrc, pendDst, out stgErr);
        bool appOk = stgOk && ApplyPendingDataToDisk(pendDst, Path.Combine(bakTestDir, "phrases.json"), Path.Combine(bakTestDir, "data-custom.txt"), false, new string[] { "技能表" }, out appErr);
        string[] remOv = LoadOverrideTabNames(Path.Combine(bakTestDir, "data-custom.txt"));
        chk("待应用新版暂存与按页保留/清除覆盖",
            appOk
            && !File.Exists(pendDst)
            && File.ReadAllText(Path.Combine(bakTestDir, "phrases.json"), Encoding.UTF8) == newPhrases
            && remOv.Length == 1 && remOv[0] == "指令表", stgErr + " " + appErr);

        // 测试自动备份轮转清理（只删多余 *_auto*.rxbak，不动 manual）
        for (int k = 1; k <= 5; k++)
            File.WriteAllText(Path.Combine(bakSubDir, "20261117-00000" + k + "_auto.rxbak"), "{}", Encoding.UTF8);
        int pruned = PruneAutoBackups(bakSubDir, 2);
        chk("自动备份数量裁剪且保留手动备份",
            pruned == 3
            && Directory.GetFiles(bakSubDir, "*_auto*.rxbak").Length == 2
            && File.Exists(bakPkg), "pruned=" + pruned);
    }
}
