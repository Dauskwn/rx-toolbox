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
    static void TestSoundBackup(Action<string, bool, string> chk, string tmpDir)
    {
        string src = Path.Combine(tmpDir, "sound-src"), dst = Path.Combine(tmpDir, "sound-dst");
        Directory.CreateDirectory(src);
        string archive = Path.Combine(tmpDir, "sound.rxbak"), err, created, version, kind, note;
        byte[] wave = Convert.FromBase64String("UklGRiwAAABXQVZFZm10IBAAAAABAAEAQB8AAEAfAAABAAgAZGF0YQgAAACAgICAgICAgA==");
        string id = JoinAlerts.StoreWave(src, wave);
        string ini = "JoinConnectSound=" + id + "\r\nJoinRoundSound=" + id;
        File.WriteAllText(Path.Combine(src, "settings.ini"), ini);
        File.WriteAllText(Path.Combine(src, "sounds", "unused.wav"), "unused");
        var files = new Dictionary<string, byte[]>();
        bool packed = CreateBackupArchiveToFile(archive, src, "", "", "manual", "", out err)
            && ParseBackupArchive(archive, out created, out version, out kind, out note, out files, out err);
        chk("提示音仅打包引用并去重", packed && files.Count == 2 && files.ContainsKey(SoundAsset + id), err);
        File.Delete(Path.Combine(src, "sounds", id + ".wav"));
        Dictionary<string, byte[]> fallback;
        chk("缺音手动备份中止，自动保护回退系统音", !CreateBackupArchiveToFile(archive, src, "", "", "manual", "", out err)
            && CreateBackupArchiveToFile(archive, src, "", "", "auto", "", out err)
            && ParseBackupArchive(archive, out created, out version, out kind, out note, out fallback, out err)
            && note.Contains("系统音") && Encoding.UTF8.GetString(fallback["settings.ini"]) == ini.Replace(id, "system"), err);
        string target = Path.Combine(dst, "settings.ini");
        chk("不选设置不落地提示音", RestoreBackupFiles(dst, files, false, false, false, false, false, false, out err)
            && !Directory.Exists(Path.Combine(dst, "sounds")), err);
        chk("提示音跨目录还原", packed && RestoreBackupFiles(dst, files, false, false, false, true, false, false, out err)
            && File.ReadAllText(target) == ini && Sha256Bytes(JoinAlerts.StoredWave(dst, id)) == id, err);
        Directory.CreateDirectory(dst);
        File.WriteAllText(target, "original");
        files.Remove(SoundAsset + id);
        chk("提示音缺失拒绝复用目标目录文件", !RestoreBackupFiles(dst, files, false, false, false, true, false, false, out err), err);
        wave[44] ^= 1;
        files[SoundAsset + id] = wave;
        chk("提示音哈希不符拒绝还原", !RestoreBackupFiles(dst, files, false, false, false, true, false, false, out err), err);
        wave[20] = 3;
        string bad = Sha256Bytes(wave);
        files[SoundAsset + bad] = wave;
        files["settings.ini"] = Encoding.UTF8.GetBytes(ini.Replace(id, bad));
        chk("哈希正确但非 PCM 拒绝还原，保留原设置", !RestoreBackupFiles(dst, files, false, false, false, true, false, false, out err)
            && File.ReadAllText(target) == "original" && !File.Exists(Path.Combine(dst, "sounds", bad + ".wav")), err);
    }

    static void TestPersonalNotes(Action<string, bool, string> chk, string tmpDir)
    {
        string root = Path.Combine(tmpDir, "notes-test"), target = Path.Combine(tmpDir, "notes-restored");
        Directory.CreateDirectory(root);
        string first = PersonalNotes.Key("模型表", "组甲", "示例", "demo"), second = PersonalNotes.Key("模型表", "组乙", "示例", "demo");
        var notes = new PersonalNotes(root);
        chk("个人备注按分类隔离，重启可读", notes.Save(first, "星河", "原文不变", "已验证") && new PersonalNotes(root).Get(first).Alias == "星河" && notes.Get(second) == null, "");
        chk("旧别名合并为可搜索备注，注解与状态以竖线分隔",
            WithPersonalNote("原注解", notes.Get(first)) == "原注解 | 星河 | 原文不变 | 已验证"
            && JoinNote("demo", WithPersonalNote("", null)) == "demo", "");
        var single = new PersonalNote { Alias = "", Note = "机器人", Status = "" };
        chk("单备注无冗余标签，支持全拼和首字母", WithPersonalNote("", single) == "机器人"
            && PinyinHelper.MatchScore(PersonalText(single), "jiqiren") > 0
            && PinyinHelper.MatchScore(PersonalText(single), "jqr") > 0, "");
        var stale = new PersonalNotes(root);
        chk("手动关联旧备注，拒绝旧快照覆盖", notes.Save(second,"星河","保留","已验证", first) && notes.Get(first) == null
            && !stale.Save(first,"旧数据","","") && new PersonalNotes(root).Get(second).Note == "保留", "");
        string archive = Path.Combine(tmpDir,"notes.rxbak"), err, created, ver, kind, note;
        var files = new Dictionary<string, byte[]>();
        bool ok = CreateBackupArchiveToFile(archive, root, "", "", "manual", "", out err)
            && ParseBackupArchive(archive, out created, out ver, out kind, out note, out files, out err)
            && RestoreBackupFiles(target, files, false,false,false,false,false,false,out err,false,true);
        chk("个人备注可单独备份还原", ok && new PersonalNotes(target).Get(second).Status == "已验证", err);
        files[PersonalNotes.FileName] = Encoding.UTF8.GetBytes("broken");
        chk("损坏备注拒绝覆盖已有数据", ok && !RestoreBackupFiles(target, files, false,false,false,false,false,false,out err,false,true)
            && new PersonalNotes(target).Get(second).Alias == "星河", "");
        string summary;
        string[] a = { DevJoinItem("例甲","demo","alt","","原注解"), DevJoinItem("例乙","two","","","") };
        string diff = BuildTableDiffPreview(a, new[] { DevJoinItem("例甲","demo","newalt","","新注解"), a[1] }, out summary);
        chk("差异保留备用指令和注解原文", diff.Contains("前 · 备用指令：alt") && diff.Contains("后 · 备用指令：newalt") && diff.Contains("原注解") && diff.Contains("新注解"), "");
        BuildTableDiffPreview(a, new[] { a[1], a[0] }, out summary);
        chk("仅排序不会报为新增或删除", summary == "仅排序变化", summary);
    }

    static void TestDataAndBackup(Action<string, bool, string> chk, string tmpDir)
    {
        string txnRoot=Path.Combine(tmpDir,"restore-rollback");
        Directory.CreateDirectory(txnRoot);
        string pinPath=Path.Combine(txnRoot,"pins.txt"), serverPath=Path.Combine(txnRoot,"servers.txt");
        File.WriteAllText(pinPath,"original");
        File.WriteAllText(serverPath,"existing");
        var incomingFiles=new Dictionary<string,byte[]>();
        incomingFiles["pins.txt"]=Encoding.UTF8.GetBytes("changed");
        incomingFiles["servers.txt"]=Encoding.UTF8.GetBytes("replacement");
        string rollbackError;
        using (File.Open(serverPath,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
        {
            chk("收藏读取失败与空列表分开",ServerListService.LoadFavorites(serverPath)==null,"");
            chk("还原服务器失败回退已写入的星标",
                !RestoreBackupFiles(txnRoot,incomingFiles,false,false,false,false,true,false,out rollbackError,true)
                && File.ReadAllText(pinPath)=="original",rollbackError);
        }
        TestPersonalNotes(chk, tmpDir);
        TestSoundBackup(chk, tmpDir);
        string sampleGallery = Path.Combine(tmpDir, "model-lookup.html");
        string previewData = "UklGRjoAAABXRUJQVlA4IC4AAADQAQCdASoCAAEAAUAmJaACdLoB+AADsAD+82mX/mwIGaH0wf+mkeNI8aR8poAA";
        File.WriteAllText(sampleGallery, "<script id=\"models\" type=\"application/json\">["
            + "{\"group\":\"甲\",\"path\":\"models/Test.mdl\",\"pic\":\"\"},"
            + "{\"group\":\"乙\",\"path\":\"models/test.mdl\",\"pic\":\"" + previewData + "\"}]</script>");
        var gallery = GalleryIndex.Load(sampleGallery);
        const string modelCommand = @"!setmodel ^ models\TEST.mdl";
        chk("图鉴跨分类同路径复用原图，拒绝异常路径及不支持的命令", gallery.HasImage(modelCommand)
            && Convert.ToBase64String(gallery.ReadImage(modelCommand)) == previewData && !gallery.SupportsLinks
            && GalleryIndex.Key("!setmodel ^ models/../test.mdl") == "" && GalleryIndex.Key("!other ^ models/test.mdl") == "", "");
        File.AppendAllText(sampleGallery, "<script>function locateModel(){}</script>");
        chk("图鉴更新后旧索引失效，新版支持按条目定位", gallery.ReadImage(modelCommand) == null && GalleryIndex.Load(sampleGallery).SupportsLinks, "");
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
            chk("二级分类缩进且一级汇总所有子项", wl.SectionIndent(1) == 0 && wl.SectionIndent(6) == 0
                && wl.SectionIndent(7) > 0 && wl.SectionCount(6) == 2 && wl.SectionCount(7) == 1, "");
            string[] oneGroup = { "说明", "唯一分类", "示例" };
            bool[] oneHeads = { true, true, false };
            wl.SetData(oneGroup, new[] { "", "", "demo" }, oneHeads);
            bool open = !wl.IsRowHidden(2) && wl.IsCollapsible(1) && !wl.AreAllCollapsed();
            wl.ToggleSection(1, false);
            wl.SetData(oneGroup, new[] { "", "", "demo2" }, oneHeads);
            bool kept = wl.IsRowHidden(2) && wl.AreAllCollapsed();
            wl.SetAllCollapsed(false);
            chk("单分类忽略说明，默认展开、手动收起后切档保留、可再次展开", open && kept && !wl.IsRowHidden(2), "");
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

        string localCounts, pendingCounts;
        var addedLocal = new List<string> { DevJoinItem("本地新增", "!new", "", "", "") };
        DescribeTableChange(addedLocal, new string[0], true, out localCounts);
        DescribeTableChange(addedLocal, new string[0], false, out pendingCounts);
        chk("差异详情按底表到本地、本地到待更新分别计数", localCounts == "新增 1 / 修改 0 / 移除 0"
            && pendingCounts == "新增 0 / 修改 0 / 移除 1", localCounts + " " + pendingCounts);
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
        string crossSrcDir = Path.Combine(tmpDir, "cross-src"), crossDstDir = Path.Combine(tmpDir, "cross-dst");
        Directory.CreateDirectory(crossSrcDir);
        string firstImage = Path.Combine(crossSrcDir, "甲,一;.png"), otherImage = Path.Combine(crossSrcDir, "乙.png");
        using (var picture = new Bitmap(12, 12))
        {
            picture.SetPixel(6, 6, Color.Red);
            picture.Save(firstImage, System.Drawing.Imaging.ImageFormat.Png);
            picture.SetPixel(6, 6, Color.Blue);
            picture.Save(otherImage, System.Drawing.Imaging.ImageFormat.Png);
        }
        var crossList = CrosshairPreset.CreateDefaultPresets();
        crossList[0].CustomImagePath = crossList[3].CustomImagePath = firstImage;
        crossList[1].CustomImagePath = otherImage;
        string crossIni = "CrossPresets=" + CrosshairPreset.SerializePresets(crossList) + "\r\nCrossPresetIdx=1\r\nCrossImg=" + otherImage;
        File.WriteAllText(Path.Combine(crossSrcDir, "settings.ini"), crossIni);
        var crossFiles = new Dictionary<string, byte[]>();
        bool packedCross = CreateBackupArchiveToFile(badBak, crossSrcDir, "", otherImage, "manual", "", out bakErr)
            && ParseBackupArchive(badBak, out pCr, out pVr, out pKd, out pNt, out crossFiles, out pErr);
        chk("准星备份只打包两张不同的图，配置不含源目录", packedCross && crossFiles.Count == 3
            && !Encoding.UTF8.GetString(crossFiles["settings.ini"]).Contains("cross-src"), bakErr + pErr);
        File.Delete(firstImage); File.Delete(otherImage); File.Delete(badBak);
        chk("手动准星缺图中止，自动保护仍保留设置", !CreateBackupArchiveToFile(badBak, crossSrcDir, "", "", "manual", "", out bakErr)
            && !File.Exists(badBak) && CreateBackupArchiveToFile(badBak, crossSrcDir, "", "", "auto", "", out bakErr), bakErr);
        File.Delete(badBak);
        bool crossRestored = packedCross && RestoreBackupFiles(crossDstDir, crossFiles, false, false, false, true, false, false, out pErr);
        string crossTarget = Path.Combine(crossDstDir, "settings.ini");
        string restoredText = crossRestored ? File.ReadAllText(crossTarget) : "";
        var mapped = CrosshairPreset.DeserializePresets(crossRestored ? File.ReadAllLines(crossTarget)[0].Substring(13) : "");
        using (var one = Overlay.PrepareCrosshairImage(mapped[0].CustomImagePath))
        using (var two = Overlay.PrepareCrosshairImage(mapped[1].CustomImagePath))
            chk("跨目录恢复非活动、共享及当前准星，矢量方案保持不变", one != null && two != null && one.GetPixel(6, 6).R == 255
                && two.GetPixel(6, 6).B == 255 && mapped[0].CustomImagePath == mapped[3].CustomImagePath && mapped[2].CustomImagePath == ""
                && restoredText.Contains("CrossImg=" + mapped[1].CustomImagePath) && restoredText.Contains("CrossPresetIdx=1"), pErr);
        var badCross = new Dictionary<string, byte[]>(crossFiles);
        foreach (string key in crossFiles.Keys) if (key.StartsWith("crosshair/")) badCross[key] = new byte[3];
        chk("损坏准星备份不覆盖设置", crossRestored && !RestoreBackupFiles(crossDstDir, badCross, false, false, false, true, false, false, out pErr)
            && File.ReadAllText(crossTarget) == restoredText, "");
        var oldCross = new Dictionary<string, byte[]> { { "settings.ini", Encoding.UTF8.GetBytes(crossIni) }, { "crosshair.png.b64", File.ReadAllBytes(mapped[1].CustomImagePath) } };
        chk("旧版单张准星同步重定位活动方案", RestoreBackupFiles(crossDstDir, oldCross, false, false, false, true, false, true, out pErr)
            && CrosshairPreset.DeserializePresets(File.ReadAllLines(crossTarget)[0].Substring(13))[1].CustomImagePath == Path.Combine(crossDstDir, "crosshair.png"), pErr);
        oldCross["settings.ini"] = Encoding.UTF8.GetBytes("CrossPresetIdx=2\r\nCrossPresets=" + CrosshairPreset.SerializePresets(crossList));
        chk("旧备份残留单图不替换当前矢量方案", RestoreBackupFiles(crossDstDir, oldCross, false, false, false, true, false, true, out pErr)
            && !File.ReadAllText(crossTarget).Contains("CrossImg="), pErr);
        var broken = new AppPaths(Path.Combine(bakTestDir, "missing"));
        Directory.CreateDirectory(broken.Root);
        var originalCards = new CustomStore(broken);
        originalCards.Load();
        string missingBody = CustomBody.BuildLocalImageBody(@"custom-images\missing.png");
        originalCards.Append("缺图测试", missingBody, "图片组");
        chk("缺图默认拒绝，取消不写备份", !CreateBackupArchiveToFile(badBak, broken.Root, "", "", "manual", "", out bakErr)
            && !CreateBackupArchiveToFile(badBak, broken.Root, "", "", "manual", "", out bakErr, delegate { return false; })
            && !File.Exists(badBak), "");
        chk("缺图自动保护不阻断", CreateBackupArchiveToFile(badBak, broken.Root, "", "", "auto", "", out bakErr), bakErr);
        var restored = new AppPaths(Path.Combine(bakTestDir, "restored"));
        Directory.CreateDirectory(restored.Root);
        Dictionary<string, byte[]> partialFiles;
        bool partialOk = CreateBackupArchiveToFile(badBak, broken.Root, "", "", "manual", "", out bakErr,
            delegate(string details) { return details.Contains("missing.png"); })
            && ParseBackupArchive(badBak, out pCr, out pVr, out pKd, out pNt, out partialFiles, out pErr)
            && RestoreBackupFiles(restored.Root, partialFiles, true, false, false, false, false, false, out pErr);
        var restoredCards = new CustomStore(restored);
        restoredCards.Load();
        chk("确认缺图后仅备份使用占位，并能还原标题和分组", partialOk && pNt.Contains("占位")
            && restoredCards.Count == 1 && restoredCards[0].Group == "图片组" && restoredCards[0].Title == "缺图测试"
            && restoredCards[0].Body.Contains("原图缺失") && File.ReadAllText(broken.Custom).Contains(missingBody), bakErr + pErr);
        originalCards.Append("异常路径", CustomBody.BuildLocalImageBody(@"custom-images\..\outside.png"));
        chk("异常路径禁止绕过", !CreateBackupArchiveToFile(badBak, broken.Root, "", "", "manual", "", out bakErr,
            delegate { return true; }) && bakErr.Contains("路径异常"), bakErr);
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

        File.WriteAllText(pendDst, newPhrases);
        File.WriteAllText(pendSrc, "{}");
        chk("空对象更新不覆盖有效暂存", !StagePendingDataFile(pendSrc, pendDst, out stgErr) && File.ReadAllText(pendDst) == newPhrases, stgErr);
        File.WriteAllText(pendDst, "{\"指令表\":[{\"title\":\"示例\"},null]}");
        chk("损坏行不能静默丢弃并替换底表", !ApplyPendingDataToDisk(pendDst, Path.Combine(bakTestDir, "phrases.json"), null, false, null, out appErr)
            && File.ReadAllText(Path.Combine(bakTestDir, "phrases.json")) == newPhrases, appErr);
        var badTable = new Dictionary<string, byte[]> { { "phrases.json", new byte[0] }, { "pins.txt", Encoding.UTF8.GetBytes("test") } };
        string testPins = Path.Combine(bakTestDir,"pins.txt");
        File.WriteAllText(testPins, "before");
        chk("损坏底表先于写入拦截，取消勾选仍可还原收藏", !RestoreBackupFiles(bakTestDir,badTable,false,false,true,false,false,false,out appErr,true)
            && File.ReadAllText(testPins) == "before" && RestoreBackupFiles(bakTestDir,badTable,false,false,false,false,false,false,out appErr,true)
            && File.ReadAllText(testPins) == "test", appErr);

        // 自动备份需同时满足工具箱文件命名规则和内部类型。
        for (int k = 1; k <= 5; k++)
            CreateBackupArchiveToFile(Path.Combine(bakSubDir, "20261117-00000" + k + "_auto.rxbak"),
                bakTestDir, bakTestDir, "", "auto", "", out bakErr);
        string userCopy = Path.Combine(bakSubDir, "个人_auto_留档.rxbak");
        string disguised = Path.Combine(bakSubDir, "20261118-000000_auto.rxbak");
        File.Copy(bakPkg, userCopy);
        File.Copy(bakPkg, disguised);
        int pruned = PruneAutoBackups(bakSubDir, 2);
        chk("自动备份数量裁剪且保留手动备份",
            pruned == 3
            && Directory.GetFiles(bakSubDir, "20261117-*_auto.rxbak").Length == 2
            && File.Exists(userCopy) && File.Exists(disguised)
            && File.Exists(bakPkg), "pruned=" + pruned);

        string sampleStatsJson = "{\"ok\":true,\"fetchedAt\":\"2026-12-16 20:00:00\",\"cached\":true,\"days\":14,"
            + "\"ossNote\":\"rx-toolbox-logs 已连接\",\"warnings\":[],\"todayWrites\":72,"
            + "\"merged\":{\"todayChk\":54,\"todayDl\":16,\"recentChk\":386,\"recentDl\":67,\"totalChk\":671,\"totalDl\":94},"
            + "\"player\":{\"available\":true,\"todayChk\":39,\"todayDl\":7,\"recentChk\":201,\"recentDl\":18,\"totalChk\":350,\"totalDl\":25,\"rawKeys\":586,\"verDist\":[{\"ver\":\"1.8.0\",\"count\":193}],\"dlModeDist\":[{\"mode\":\"updater\",\"count\":23}]},"
            + "\"admin\":{\"available\":true,\"todayChk\":17,\"todayDl\":9,\"recentChk\":188,\"recentDl\":51,\"totalChk\":324,\"totalDl\":72,\"rawKeys\":727,\"verDist\":[{\"ver\":\"1.9.0\",\"count\":95}],\"dlModeDist\":[{\"mode\":\"updater\",\"count\":62}]},"
            + "\"daily\":[{\"day\":\"2026-12-16\",\"pChk\":39,\"pDl\":7,\"aChk\":17,\"aDl\":9,\"mChk\":54,\"mDl\":16}],"
            + "\"r2\":{\"available\":true,\"totalBytes\":35188046,\"capBytes\":8589934592,\"totalCount\":8,\"ips\":[{\"id\":\"1.165.*.*\",\"bytes\":20480,\"count\":1,\"last\":\"2026-12-16T01:00:00Z\"}]}}";
        var parsedStats = ParseCloudStatsSummary(sampleStatsJson);
        chk("管理版云端统计响应解析（跨云去重、每日明细与脱敏 R2）",
            parsedStats != null && parsedStats.Cached && parsedStats.TodayChk == 54 && parsedStats.TotalDl == 94
            && parsedStats.Player.VerDistText.Contains("1.8.0: 193") && parsedStats.Daily.Count == 1
            && parsedStats.R2Available && parsedStats.R2Ips.Count == 1 && parsedStats.R2Ips[0].Id == "1.165.*.*", "");
    }
}
