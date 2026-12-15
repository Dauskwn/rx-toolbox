using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;

public partial class MainForm
{
    // ===== V1.9 管理版现代工作台壳层（左侧导航轨 + 全局上下文顶栏 + 交互底栏 + 命令面板） =====
    NavRail navRail;
    Panel adminRightHost;
    Panel headerBar;
    Panel pageHost;
    StatusPillBar statusPillBar;

    Label lblHeaderTitle;
    Label lblHeaderSub;
    TextBox txtGlobalTarget;
    Button btnTargetHistory;
    Button btnTargetClear;
    Panel btnGlobalSearch;

    Dictionary<string, Control> navPages = new Dictionary<string, Control>(StringComparer.Ordinal);
    string activeNavKey = "";
    Panel favPagePanel;
    WrapList favWrapList;
    RxSegmentedControl favSegMode;
    Label lblFavSummary;
    List<PaletteEntry> favViewEntries = new List<PaletteEntry>();

    // 各数据表页签的外部联动回调（同步全局目标 ID）
    Dictionary<int, Action> dataTargetSyncCallbacks = new Dictionary<int, Action>();

    // 全局目标玩家 & 历史记忆
    string globalTargetName = "";
    readonly List<string> recentTargets = new List<string>();
    bool suppressGlobalTargetEvent = false;

    // 收藏（pins.txt）与最近使用（单次/持久化）
    readonly HashSet<string> pinnedKeys = new HashSet<string>(StringComparer.Ordinal);
    readonly List<string> recentPinKeys = new List<string>();
    readonly Dictionary<int, string[]> rowPinKeys = new Dictionary<int, string[]>();
    readonly Dictionary<int, string[]> rowPinGroups = new Dictionary<int, string[]>();
    bool pinsReadFailed;
    const string CardPinPrefix = "自定义\u0001\u0001";

    void ExpandLegacyCardPins()
    {
        var oldKeys = new HashSet<string>();
        for (int i = 0; i < cardStore.Count; i++)
        {
            var card = cardStore[i];
            string old = MakePinKey("自定义", card.Title);
            if (!pinnedKeys.Contains(old)) continue;
            pinnedKeys.Add(CardPinPrefix + card.Id);
            oldKeys.Add(old);
        }
        pinnedKeys.ExceptWith(oldKeys);
    }

    // 旧收藏只有表名和标题。重名时保留旧版显示的全部条目，之后可逐项取消。
    void IndexRowPins(int tab, string label, string[] titles, string[] identities, string[] groups)
    {
        var counts = new Dictionary<string, int>();
        for (int i = 0; i < titles.Length; i++) if (identities[i] != null)
        {
            int n;
            counts.TryGetValue(titles[i], out n);
            counts[titles[i]] = n + 1;
        }
        var keys = new string[titles.Length];
        var seen = new Dictionary<string, int>();
        var expanded = new HashSet<string>();
        for (int i = 0; i < titles.Length; i++)
        {
            if (identities[i] == null) continue;
            string old = MakePinKey(label, titles[i]);
            string exact = old + "\u0001" + identities[i];
            if (counts[titles[i]] == 1)
            {
                keys[i] = pinnedKeys.Contains(exact) || recentPinKeys.Contains(exact) ? exact : old;
                groups[i] = "";
                continue;
            }
            int ordinal;
            seen.TryGetValue(exact, out ordinal);
            seen[exact] = ordinal + 1;
            keys[i] = ordinal == 0 ? exact : exact + ":" + ordinal;
            if (pinnedKeys.Contains(old)) { pinnedKeys.Add(keys[i]); expanded.Add(old); }
        }
        pinnedKeys.ExceptWith(expanded);
        rowPinKeys[tab] = keys;
        rowPinGroups[tab] = groups;
    }
    readonly Dictionary<string, string> titlePyCache = new Dictionary<string, string>(StringComparer.Ordinal);
    readonly Dictionary<string, PinyinTitle> titlePinyinCache = new Dictionary<string, PinyinTitle>(StringComparer.Ordinal);
    bool navRailCollapsed = false;
    int paletteOpacityPct = CommandPaletteForm.DefaultOpacityPct;
    string paletteExcluded = "模型表";
    int paletteDockMode = CommandPaletteForm.DockCenter;
    IntPtr palettePrevFg = IntPtr.Zero;
    ToolTip tipGlobalSearch;
    SearchTriggerPill globalSearchPill;

    // 管理版三个工具一级页面容器
    Panel joinNavPage, crossNavPage, timerNavPage, macroNavPage;

    public static string MakePinKey(string sourceTab, string title)
    {
        return (sourceTab ?? "") + "\u0001" + (title ?? "");
    }

    string GetCachedPinyin(string title)
    {
        if (string.IsNullOrEmpty(title)) return "";
        string py;
        if (titlePyCache.TryGetValue(title, out py)) return py;
        py = PinyinHelper.GetInitials(title);
        titlePyCache[title] = py;
        return py;
    }

    PinyinTitle GetCachedPinyinTitle(string title)
    {
        if (string.IsNullOrEmpty(title)) return PinyinTitle.Empty;
        PinyinTitle pt;
        if (titlePinyinCache.TryGetValue(title, out pt)) return pt;
        pt = PinyinHelper.BuildTitle(title);
        titlePinyinCache[title] = pt;
        return pt;
    }

    void LoadPins()
    {
        pinsReadFailed = false;
        pinnedKeys.Clear();
        try
        {
            foreach (string raw in File.ReadAllLines(paths.Pins, new UTF8Encoding(false, true)))
            {
                string line = (raw ?? "").Trim();
                if (line.Length == 0) continue;
                pinnedKeys.Add(line);
            }
        }
        catch (FileNotFoundException) { }
        catch (Exception ex) { pinsReadFailed = true; Native.Log("pins load fail: " + ex.Message); }
    }

    bool SavePins()
    {
        try
        {
            if (pinsReadFailed || string.IsNullOrEmpty(paths.Pins)) return false;
            if (pinnedKeys.Overlaps(CardStorePinKeys()) && !cardStore.EnsureIdsPersisted()) return false;
            var arr = new List<string>(pinnedKeys);
            arr.Sort(StringComparer.Ordinal);
            return TextFile.AtomicWriteText(paths.Pins, string.Join("\r\n", arr.ToArray()));
        }
        catch (Exception ex) { Native.Log("pins save fail: " + ex.Message); return false; }
    }

    IEnumerable<string> CardStorePinKeys()
    {
        for (int i = 0; i < cardStore.Count; i++) yield return CardPinPrefix + cardStore[i].Id;
    }

    public bool IsPinnedKey(string pinKey)
    {
        return !string.IsNullOrEmpty(pinKey) && pinnedKeys.Contains(pinKey);
    }

    public bool TogglePinKey(string pinKey, string displayTitle)
    {
        if (string.IsNullOrEmpty(pinKey)) return false;
        bool nowPinned = pinnedKeys.Add(pinKey);
        if (!nowPinned) pinnedKeys.Remove(pinKey);
        if (!SavePins())
        {
            if (nowPinned) pinnedKeys.Remove(pinKey); else pinnedKeys.Add(pinKey);
            if (toast != null) toast.ShowText("收藏保存失败，已保留原状态。请检查文件权限和磁盘空间。");
            return !nowPinned;
        }
        if (toast != null && !string.IsNullOrEmpty(displayTitle))
            toast.ShowText((nowPinned ? "已收藏到「常用收藏」：" : "已取消收藏：") + displayTitle);
        UpdateNavBadges();
        RefreshFavoritesPage();
        return nowPinned;
    }

    void RecordRecentCopy(string key)
    {
        if (string.IsNullOrEmpty(key)) return;
        recentPinKeys.Remove(key);
        recentPinKeys.Insert(0, key);
        if (recentPinKeys.Count > 15) recentPinKeys.RemoveRange(15, recentPinKeys.Count - 15);
        if (activeNavKey == "fav") RefreshFavoritesPage();
    }

    internal event Action TargetPreviewChanged;

    void SetGlobalTarget(string name, bool recordHistory, bool typing = false)
    {
        string clean = (name ?? "").Trim();
        bool changed = globalTargetName != clean;
        globalTargetName = clean;
        if (!typing && txtGlobalTarget != null && txtGlobalTarget.Text != clean)
        {
            suppressGlobalTargetEvent = true;
            try { txtGlobalTarget.Text = clean; }
            finally { suppressGlobalTargetEvent = false; }
        }
        UpdateHeaderBar();
        if (recordHistory && clean.Length > 0)
        {
            recentTargets.RemoveAll(delegate(string s) { return string.Equals(s, clean, StringComparison.OrdinalIgnoreCase); });
            recentTargets.Insert(0, clean);
            if (recentTargets.Count > 8) recentTargets.RemoveRange(8, recentTargets.Count - 8);
            SaveSettings();
        }
        if (!changed) return;
        if (TargetPreviewChanged != null) TargetPreviewChanged();
        SyncActiveDataTarget();
        if (activeNavKey == "fav") RefreshFavoritesPage();
    }

    void SyncActiveDataTarget()
    {
        int index;
        Action sync;
        if (activeNavKey.StartsWith("data:", StringComparison.Ordinal) && int.TryParse(activeNavKey.Substring(5), out index)
            && dataTargetSyncCallbacks.TryGetValue(index, out sync)) sync();
    }

    static NavIconKind IconForDataTab(string title)
    {
        string t = title ?? "";
        if (t.IndexOf("指令", StringComparison.Ordinal) >= 0) return NavIconKind.Terminal;
        if (t.IndexOf("技能", StringComparison.Ordinal) >= 0) return NavIconKind.Bolt;
        if (t.IndexOf("物品", StringComparison.Ordinal) >= 0) return NavIconKind.Box;
        if (t.IndexOf("模型", StringComparison.Ordinal) >= 0) return NavIconKind.Cube;
        if (t.IndexOf("SCP", StringComparison.OrdinalIgnoreCase) >= 0) return NavIconKind.Biohazard;
        if (t.IndexOf("角色", StringComparison.Ordinal) >= 0) return NavIconKind.User;
        return NavIconKind.Terminal;
    }

    int CountDataCommands(List<string> rows)
    {
        if (rows == null) return 0;
        int n = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            string t, b, a, ux, nt;
            DevSplitItem(rows[i] ?? "", out t, out b, out a, out ux, out nt);
            if (!string.IsNullOrEmpty(b)) n++;
        }
        return n;
    }

    void BuildAdminShell(string[] tabTitles, string[][] tabItems)
    {
        LoadPins();
        ExpandLegacyCardPins();

        BuildStatusBar();

        // 左侧可折叠导航轨
        navRail = new NavRail();
        navRail.Dock = DockStyle.Left;
        navRail.SelectionChanged += delegate(string key) { SwitchNavPage(key); };
        navRail.CollapseToggled += delegate
        {
            navRailCollapsed = navRail.UserCollapsed;
            SaveSettings();
            LayoutHeaderBar();
            SyncSettingsPageUi();
        };

        // 右侧主工作区
        adminRightHost = new NavWorkspace(navRail);
        adminRightHost.Dock = DockStyle.Fill;
        adminRightHost.BackColor = ThemePalette.Canvas;

        // 顶部全局上下文栏（页面标题 + 全局目标玩家 + 全局搜索 Alt+K）
        headerBar = new Panel();
        headerBar.Dock = DockStyle.Top;
        headerBar.Height = 50;
        headerBar.BackColor = ThemePalette.Surface;
        headerBar.Paint += delegate(object snd, PaintEventArgs pe)
        {
            using (var pen = new Pen(ThemePalette.BorderSubtle, 1f))
                pe.Graphics.DrawLine(pen, 0, headerBar.Height - 1, headerBar.Width, headerBar.Height - 1);
        };

        lblHeaderTitle = new Label();
        lblHeaderTitle.Font = TrackFont("Microsoft YaHei UI", 11.5f, FontStyle.Bold);
        lblHeaderTitle.ForeColor = ThemePalette.TextPrimary;
        lblHeaderTitle.BackColor = Color.Transparent;
        lblHeaderTitle.AutoEllipsis = true;
        lblHeaderTitle.UseMnemonic = false;
        lblHeaderTitle.SetBounds(16, 6, 170, 22);
        headerBar.Controls.Add(lblHeaderTitle);

        lblHeaderSub = new Label();
        lblHeaderSub.Font = TrackFont("Microsoft YaHei UI", 8.2f, FontStyle.Regular);
        lblHeaderSub.ForeColor = ThemePalette.TextMuted;
        lblHeaderSub.BackColor = Color.Transparent;
        lblHeaderSub.AutoEllipsis = true;
        lblHeaderSub.UseMnemonic = false;
        lblHeaderSub.SetBounds(16, 28, 220, 16);
        headerBar.Controls.Add(lblHeaderSub);

        var lblTgtPrefix = new Label();
        lblTgtPrefix.Name = "lblTgtPrefix";
        lblTgtPrefix.Text = "目标玩家：";
        lblTgtPrefix.Font = TrackFont("Microsoft YaHei UI", 8.8f, FontStyle.Regular);
        lblTgtPrefix.ForeColor = ThemePalette.TextSecondary;
        lblTgtPrefix.BackColor = Color.Transparent;
        lblTgtPrefix.TextAlign = ContentAlignment.MiddleRight;
        lblTgtPrefix.SetBounds(224, 13, 82, 24);
        headerBar.Controls.Add(lblTgtPrefix);

        txtGlobalTarget = new TextBox();
        txtGlobalTarget.Font = TrackFont("Microsoft YaHei UI", 9.2f, FontStyle.Regular);
        txtGlobalTarget.SetBounds(308, 12, 152, 25);
        txtGlobalTarget.HandleCreated += delegate
        {
            try { Native.SetCueBanner(txtGlobalTarget.Handle, "自己 (^) · 输入昵称"); } catch { }
        };
        txtGlobalTarget.TextChanged += delegate
        {
            if (suppressGlobalTargetEvent) return;
            SetGlobalTarget(txtGlobalTarget.Text, false, true);
        };
        txtGlobalTarget.Leave += delegate
        {
            SetGlobalTarget(txtGlobalTarget.Text, true);
        };
        txtGlobalTarget.KeyDown += delegate(object snd, KeyEventArgs ke)
        {
            if (ke.KeyCode == Keys.Enter)
            {
                SetGlobalTarget(txtGlobalTarget.Text, true);
                ke.Handled = true;
                ke.SuppressKeyPress = true;
                toast.ShowText(string.IsNullOrEmpty(globalTargetName) ? "目标已重置为 ^（自己）" : ("全局目标已设为：" + globalTargetName));
            }
            else if (ke.KeyCode == Keys.Escape)
            {
                SetGlobalTarget("", false);
                ke.Handled = true;
                ke.SuppressKeyPress = true;
            }
        };
        headerBar.Controls.Add(txtGlobalTarget);

        btnTargetClear = new Button();
        btnTargetClear.Text = "×";
        btnTargetClear.Font = TrackFont("Microsoft YaHei UI", 9f, FontStyle.Bold);
        btnTargetClear.FlatStyle = FlatStyle.Flat;
        btnTargetClear.Cursor = Cursors.Hand;
        btnTargetClear.Visible = false;
        btnTargetClear.SetBounds(462, 12, 24, 25);
        btnTargetClear.Click += delegate { SetGlobalTarget("", false); txtGlobalTarget.Focus(); };
        var tipClr = new ToolTip(uiComponents);
        tipClr.SetToolTip(btnTargetClear, "清空目标，恢复为自己（^）");
        headerBar.Controls.Add(btnTargetClear);

        btnTargetHistory = new Button();
        btnTargetHistory.Text = "▾";
        btnTargetHistory.Font = TrackFont("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
        btnTargetHistory.FlatStyle = FlatStyle.Flat;
        btnTargetHistory.Cursor = Cursors.Hand;
        btnTargetHistory.SetBounds(488, 12, 26, 25);
        btnTargetHistory.Click += delegate { ShowTargetHistoryMenu(); };
        var tipHist = new ToolTip(uiComponents);
        tipHist.SetToolTip(btnTargetHistory, "选择最近用过的目标玩家");
        headerBar.Controls.Add(btnTargetHistory);

        btnOnlinePlayers = new Button();
        btnOnlinePlayers.Text = "在线选人";
        btnOnlinePlayers.Font = TrackFont("Microsoft YaHei UI", 8.3f, FontStyle.Bold);
        btnOnlinePlayers.FlatStyle = FlatStyle.Flat;
        btnOnlinePlayers.BackColor = Color.FromArgb(228, 242, 255);
        btnOnlinePlayers.ForeColor = Color.FromArgb(24, 64, 128);
        btnOnlinePlayers.FlatAppearance.BorderColor = Color.FromArgb(140, 185, 240);
        btnOnlinePlayers.Cursor = Cursors.Hand;
        btnOnlinePlayers.SetBounds(518, 12, 68, 25);
        btnOnlinePlayers.Click += delegate { OpenOnlinePlayerPicker(); };
        var tipOnline = new ToolTip(uiComponents);
        tipOnline.SetToolTip(btnOnlinePlayers, "查看服务器在线玩家，点击设为目标或复制昵称");
        headerBar.Controls.Add(btnOnlinePlayers);

        // 右侧全局搜索触发胶囊（动态联动全局热键）
        globalSearchPill = new SearchTriggerPill();
        btnGlobalSearch = globalSearchPill;
        btnGlobalSearch.SetBounds(540, 10, 236, 30);
        btnGlobalSearch.Click += delegate { OpenCommandPalette(false); };
        tipGlobalSearch = new ToolTip(uiComponents);
        headerBar.Controls.Add(btnGlobalSearch);

        headerBar.Resize += delegate { LayoutHeaderBar(); };

        pageHost = new Panel();
        pageHost.Dock = DockStyle.Fill;
        pageHost.BackColor = ThemePalette.Surface;

        adminRightHost.Controls.Add(pageHost);
        adminRightHost.Controls.Add(headerBar);

        Controls.Add(adminRightHost);
        Controls.Add(navRail);
        Controls.Add(statusPillBar);

        // 构建全部页面并注册到导航轨
        personalNotes = new PersonalNotes(paths.Root);
        favPagePanel = BuildFavoritesPage();
        RegisterNavPage("fav", "常用收藏", "指令库", NavIconKind.Star, pinnedKeys.Count, favPagePanel);

        if (tabTitles != null)
        {
            dataTabLabels = new string[tabTitles.Length];
            dataTabLists = new List<string>[tabTitles.Length];
            dataTabBase = new string[tabTitles.Length][];
            var overrides = LoadDataOverrides();

            for (int i = 0; i < tabTitles.Length; i++)
            {
                string[] items = (tabItems != null && i < tabItems.Length) ? tabItems[i] : null;
                dataTabBase[i] = items ?? new string[0];
                var list = new List<string>();
                if (items != null) list.AddRange(items);
                List<string> ov;
                if (overrides.TryGetValue(tabTitles[i], out ov)) list = ov;

                dataTabLabels[i] = tabTitles[i];
                dataTabLists[i] = list;
                Panel tp = BuildTextPage(tabTitles[i], list.ToArray(), i);
                RegisterNavPage("data:" + i, tabTitles[i], "指令库", IconForDataTab(tabTitles[i]), CountDataCommands(list), tp);
            }
        }

        customPage = BuildCustomPage();
        RegisterNavPage("custom", "自定义复制", "实战工具", NavIconKind.Bookmark, cardStore.Count, customPage);

        BuildAdminToolNavPages();

        devPage = BuildDevPage();
        RegisterNavPage("dev", "开发者工具", "BOTTOM", NavIconKind.Wrench, 0, devPage);
        NavItem devNav = navRail.FindItem("dev");
        if (devNav != null) devNav.Visible = devToolsOn;

        settingsPage = BuildSettingsPage();
        RegisterNavPage("settings", "设置", "BOTTOM", NavIconKind.Settings, 0, settingsPage);

        aboutPage = BuildAboutPage();
        RegisterNavPage("about", "关于与更新", "BOTTOM", NavIconKind.Info, 0, aboutPage);

        LayoutHeaderBar();
        UpdateGlobalSearchShortcut();
        UpdateNavBadges();
        SwitchNavPage(dataTabLabels.Length > 0 ? "data:0" : "fav");
    }

    void UpdateGlobalSearchShortcut()
    {
        try
        {
            string hk = KeyName(9);
            if (string.IsNullOrEmpty(hk) || hk == "?") hk = "Alt+K";
            bool unavailable = hotkeysOff || DuplicateBinding(9);
            if (globalSearchPill != null && !globalSearchPill.IsDisposed)
            {
                globalSearchPill.ShortcutText = unavailable ? "点击" : hk;
                globalSearchPill.Invalidate();
            }
            if (tipGlobalSearch != null && btnGlobalSearch != null && !btnGlobalSearch.IsDisposed)
            {
                tipGlobalSearch.SetToolTip(btnGlobalSearch,
                    unavailable ? "点击打开全局搜索" : "按 " + hk + " 呼出或收起快捷搜索（可在设置中改键）");
            }
        }
        catch { }
    }

    class SearchTriggerPill : Panel
    {
        bool hovered = false;
        Font fHint, fKbd;
        public string ShortcutText = "Alt+K";

        public SearchTriggerPill()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                   | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            fHint = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular);
            fKbd = new Font("Consolas", 8f, FontStyle.Bold);
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int w = ClientSize.Width, h = ClientSize.Height;
            g.Clear(ThemePalette.Surface);
            Rectangle rc = new Rectangle(0, 0, w - 1, h - 1);
            using (var bg = new SolidBrush(hovered ? ThemePalette.Hover : ThemePalette.SurfaceAlt))
                Native.FillRoundedRect(g, bg, rc, 7);
            using (var bp = new Pen(hovered ? ThemePalette.Accent : ThemePalette.Border, 1f))
                Native.DrawRoundedRect(g, bp, rc, 7);

            UiIcons.Draw(g, NavIconKind.Search, new Rectangle(9, (h - 14) / 2, 14, 14),
                hovered ? ThemePalette.Accent : ThemePalette.TextMuted, false);

            string sc = string.IsNullOrEmpty(ShortcutText) ? "Alt+K" : ShortcutText;
            Size ksz = TextRenderer.MeasureText(g, sc, fKbd);
            int kbdW = Math.Max(46, Math.Min(96, ksz.Width + 12));
            Rectangle kbd = new Rectangle(w - kbdW - 8, (h - 18) / 2, kbdW, 18);
            using (var kb = new SolidBrush(ThemePalette.Surface))
                Native.FillRoundedRect(g, kb, kbd, 4);
            using (var kp = new Pen(ThemePalette.BorderSubtle, 1f))
                Native.DrawRoundedRect(g, kp, kbd, 4);
            TextRenderer.DrawText(g, sc, fKbd, kbd, ThemePalette.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

            TextRenderer.DrawText(g, "全局搜索", fHint,
                new Rectangle(28, 0, Math.Max(40, kbd.Left - 32), h),
                hovered ? ThemePalette.TextPrimary : ThemePalette.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (fHint != null) { fHint.Dispose(); fHint = null; }
                if (fKbd != null) { fKbd.Dispose(); fKbd = null; }
            }
            base.Dispose(disposing);
        }
    }

    void RegisterNavPage(string key, string title, string group, NavIconKind icon, int count, Control pageCtrl)
    {
        if (pageCtrl == null) return;
        pageCtrl.Dock = DockStyle.Fill;
        pageCtrl.Visible = false;
        navPages[key] = pageCtrl;
        if (pageHost != null && pageCtrl.Parent != pageHost)
            pageHost.Controls.Add(pageCtrl);

        NavItem existing = navRail.FindItem(key);
        if (existing == null)
        {
            navRail.Items.Add(new NavItem
            {
                Key = key,
                Text = title,
                Group = group,
                Icon = icon,
                BadgeCount = count
            });
        }
        else
        {
            existing.Text = title;
            existing.BadgeCount = count;
        }
        navRail.Invalidate();
    }

    void BuildAdminToolNavPages()
    {
        joinNavPage = new Panel();
        joinNavPage.BackColor = ThemePalette.Surface;
        CreateJoinPanel(joinNavPage, 6);

        crossNavPage = new Panel();
        crossNavPage.BackColor = ThemePalette.Surface;
        CreateCrossPanel(crossNavPage, 6);

        timerNavPage = new Panel();
        timerNavPage.BackColor = ThemePalette.Surface;
        CreateTimerPanel(timerNavPage, 6);

        macroNavPage = new Panel();
        macroNavPage.BackColor = ThemePalette.Surface;
        CreateMacroPanel(macroNavPage, 6);

        CreateToolUtilityButtons();
        macroNavPage.Resize += delegate { LayoutMacroPanel(); };

        RegisterNavPage("join", "挤服助手", "实战工具", NavIconKind.Server, 0, joinNavPage);
        RegisterNavPage("cross", "屏幕准星", "实战工具", NavIconKind.Crosshair, 0, crossNavPage);
        RegisterNavPage("timer", "倒计时", "实战工具", NavIconKind.Timer, 0, timerNavPage);
        RegisterNavPage("macros", "自定义按键", "实战工具", NavIconKind.Keyboard, 0, macroNavPage);
        RegisterNavPage("addons", "美化管理", "实战工具", NavIconKind.Layers, 0, addonHost);

        LoadFavs();
        FillSrvList();
        ApplyModeUi();
        UpdateHotkeyLabels();
    }

    void SwitchNavPage(string key)
    {
        if (string.IsNullOrEmpty(key) || !navPages.ContainsKey(key)) return;
        if (key == "addons" && !PrepareAddonPage()) { navRail.SelectKey(activeNavKey,false); return; }
        activeNavKey = key;
        SyncActiveDataTarget();
        if (navRail != null) navRail.SelectKey(key, false);

        foreach (var kv in navPages)
            kv.Value.Visible = (kv.Key == key);

        Control cur = navPages[key];
        cur.BringToFront();

        if (key == "fav") RefreshFavoritesPage();
        else if (key == "join") { LayoutJoin(); }
        else if (key == "cross") { LayoutCrossPanel(); if (crossPreview != null) crossPreview.Invalidate(); }
        else if (key == "timer") { LayoutTimer(); }
        else if (key == "macros") { LayoutMacroPanel(); RefreshMacroListUi(); }
        else if (key == "settings") { SyncSettingsPageUi(); LayoutSettingsPage(); }

        UpdateHeaderBar();
    }

    void UpdateHeaderBar()
    {
        if (lblHeaderTitle == null || lblHeaderSub == null) return;
        NavItem it = (navRail != null) ? navRail.FindItem(activeNavKey) : null;
        string title = (it != null) ? it.Text : "RX 工具箱";
        lblHeaderTitle.Text = title;

        bool showTarget = (activeNavKey == "fav" || activeNavKey == "custom" || activeNavKey.StartsWith("data:", StringComparison.Ordinal));
        Control pref = (headerBar != null) ? headerBar.Controls["lblTgtPrefix"] : null;
        if (pref != null) pref.Visible = showTarget;
        if (txtGlobalTarget != null) txtGlobalTarget.Visible = showTarget;
        if (btnTargetHistory != null) btnTargetHistory.Visible = showTarget;
        if (btnOnlinePlayers != null) btnOnlinePlayers.Visible = showTarget;
        if (btnTargetClear != null) btnTargetClear.Visible = showTarget && !string.IsNullOrEmpty(globalTargetName);

        if (activeNavKey == "fav")
            lblHeaderSub.Text = "已收藏 " + pinnedKeys.Count + " 项 · 最近用过 " + recentPinKeys.Count + " 项";
        else if (activeNavKey.StartsWith("data:", StringComparison.Ordinal))
            lblHeaderSub.Text = (it != null ? ("共 " + it.BadgeCount + " 条 · 单击复制") : "单击复制");
        else if (activeNavKey == "custom")
            lblHeaderSub.Text = cardStore.Count + " 张卡片 · {target} 联动";
        else if (activeNavKey == "join")
            lblHeaderSub.Text = "已收藏 " + favList.Length + " 台服务器 · 点击列标题排序";
        else if (activeNavKey == "cross")
            lblHeaderSub.Text = CrossSummary();
        else if (activeNavKey == "addons")
            lblHeaderSub.Text = "本地美化包";
        else if (activeNavKey == "timer")
            lblHeaderSub.Text = TimerSummary();
        else if (activeNavKey == "macros")
            lblHeaderSub.Text = MacroSummary();
        else if (activeNavKey == "dev")
            lblHeaderSub.Text = "玩家反馈 · 本地指令表 · 在线版本库";
        else if (activeNavKey == "settings")
            lblHeaderSub.Text = "外观、快捷搜索、在线选人、热键与备份";
        else if (activeNavKey == "about")
            lblHeaderSub.Text = AppInfo.APP_VERSION + " · 构建 " + AppInfo.APP_BUILD_DATE + " · 单文件绿色版";
        LayoutHeaderBar();
    }

    void LayoutHeaderBar()
    {
        if (headerBar == null) return;
        int w = headerBar.ClientSize.Width;
        if (w < 300) return;

        int searchW = Math.Max(176, Math.Min(240, w - 550));
        if (btnGlobalSearch != null)
            btnGlobalSearch.SetBounds(w - searchW - 14, 10, searchW, 30);

        int rightEdge = (btnGlobalSearch != null) ? (btnGlobalSearch.Left - 14) : (w - 14);
        int curRight = rightEdge;
        if (btnOnlinePlayers != null)
        {
            btnOnlinePlayers.SetBounds(curRight - 68, 12, 68, 25);
            curRight = btnOnlinePlayers.Left - 4;
        }
        if (btnTargetHistory != null)
        {
            btnTargetHistory.SetBounds(curRight - 26, 12, 26, 25);
            curRight = btnTargetHistory.Left - 2;
        }
        bool hasClr = !string.IsNullOrEmpty(globalTargetName);
        if (txtGlobalTarget != null)
        {
            txtGlobalTarget.BackColor = hasClr ? ThemePalette.WarningSoft : ThemePalette.InputBg;
            txtGlobalTarget.ForeColor = ThemePalette.TextPrimary;
        }
        int clrSpace = hasClr ? 26 : 0;
        if (btnTargetClear != null) btnTargetClear.SetBounds(curRight - 24, 12, 24, 25);
        curRight -= clrSpace;

        bool compactTgt = (w < 780);
        int prefW = compactTgt ? 48 : 82;
        int boxW = Math.Max(104, Math.Min(160, curRight - prefW - 148));
        if (txtGlobalTarget != null) txtGlobalTarget.SetBounds(curRight - boxW, 12, boxW, 25);
        Control pref = headerBar.Controls["lblTgtPrefix"];
        if (pref != null && txtGlobalTarget != null)
        {
            string wantPref = compactTgt ? "目标：" : "目标玩家：";
            if (pref.Text != wantPref) pref.Text = wantPref;
            pref.SetBounds(txtGlobalTarget.Left - prefW - 2, 13, prefW, 24);
        }

        bool showTarget = (activeNavKey == "fav" || activeNavKey == "custom" || activeNavKey.StartsWith("data:", StringComparison.Ordinal));
        rightEdge = LayoutToolActions(rightEdge);
        int titleMax = (showTarget && pref != null) ? Math.Max(110, pref.Left - 12) : Math.Max(160, rightEdge - 24);
        if (lblHeaderTitle != null) lblHeaderTitle.Width = titleMax;
        if (lblHeaderSub != null) lblHeaderSub.Width = titleMax;
    }

    List<OnlineServerEntry> BuildOnlineServerEntries()
    {
        var srvEntries = new List<OnlineServerEntry>();
        if (favList == null || favList.Length == 0) return srvEntries;
        for (int i = 0; i < favList.Length; i++)
        {
            string addr = ServerListService.AddrOf(favList[i]);
            if (string.IsNullOrEmpty(addr)) continue;
            string[] parts = (favList[i] ?? "").Split('|');
            string alias = (parts.Length > 1) ? parts[1].Trim() : "";
            string real = (i < favName.Length && !string.IsNullOrEmpty(favName[i])) ? favName[i] : "";
            string title = !string.IsNullOrEmpty(alias)
                ? (string.IsNullOrEmpty(real) ? alias : (alias + " · " + TextFile.Shorten(real)))
                : (string.IsNullOrEmpty(real) ? addr : TextFile.Shorten(real));
            int pc = (i < favCount.Length) ? favCount[i] : -2;
            int mc = (i < favMax.Length) ? favMax[i] : 0;
            string cntTag = (pc >= 0 && mc > 0) ? (" (" + pc + "/" + mc + ")") : "";
            srvEntries.Add(new OnlineServerEntry { Addr = addr, Label = title + cntTag });
        }
        return srvEntries;
    }

    string ResolveInitialOnlineServerAddr(List<OnlineServerEntry> srvEntries)
    {
        if (srvEntries == null || srvEntries.Count == 0) return "";
        string initAddr = !string.IsNullOrEmpty(timerResolvedAutoAddr) && srvEntries.Exists(s => s.Addr == timerResolvedAutoAddr)
            ? timerResolvedAutoAddr : onlinePickerAddr;
        if (!string.IsNullOrEmpty(initAddr))
        {
            bool found = false;
            for (int i = 0; i < srvEntries.Count; i++)
            {
                if (string.Equals(srvEntries[i].Addr, initAddr, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    break;
                }
            }
            if (!found) initAddr = "";
        }
        if (string.IsNullOrEmpty(initAddr))
            initAddr = SelectedAddr();
        if (string.IsNullOrEmpty(initAddr))
            initAddr = srvEntries[0].Addr;
        return initAddr;
    }

    void OpenOnlinePlayerPicker()
    {
        if (favList == null || favList.Length == 0)
        {
            toast.ShowText("请先在左侧「挤服助手」添加服务器");
            return;
        }
        List<OnlineServerEntry> srvEntries = BuildOnlineServerEntries();
        if (srvEntries.Count == 0)
        {
            toast.ShowText("暂无可用的服务器地址");
            return;
        }
        string initAddr = ResolveInitialOnlineServerAddr(srvEntries);

        using (var dlg = new OnlinePlayerPickerForm(
            srvEntries,
            initAddr,
            mySteamName,
            onlinePickerHideBots,
            onlinePickerSortMode,
            onlinePlayerCache,
            delegate(string pickedName)
            {
                SetGlobalTarget(pickedName, true);
                toast.ShowText(string.IsNullOrEmpty(pickedName)
                    ? "目标已重置为 ^（自己）"
                    : ("全局目标已设为：" + pickedName));
            },
            delegate(string rawName)
            {
                CopyToClipboard("玩家昵称", rawName);
            },
            delegate(string rawName)
            {
                CopyToClipboard("玩家昵称(引号)", ForceQuoteTargetName(rawName));
            },
            delegate(string nm, bool hideBots, int sortMode, string lastAddr)
            {
                bool dirty = (mySteamName != (nm ?? ""))
                    || (onlinePickerHideBots != hideBots)
                    || (onlinePickerSortMode != sortMode)
                    || (onlinePickerAddr != (lastAddr ?? ""));
                bool nameChanged = (mySteamName != (nm ?? ""));
                SetGameNickname(nm);
                onlinePickerHideBots = hideBots;
                onlinePickerSortMode = sortMode;
                onlinePickerAddr = lastAddr ?? "";
                if (dirty)
                {
                    SaveSettings();
                    SyncSettingsPageUi();
                }
                if (timerAutoSync && IsTimerAutoFollowMode())
                {
                    if (nameChanged) RefreshTimerAutoFollowServerAsync(true);
                    else SyncTimerFromServerStatus(true);
                }
            }))
        {
            dlg.ShowDialog(this);
        }
    }

    internal string ActiveCustomTarget { get { return globalTargetName; } }

    internal void UpdateNavBadges()
    {
        if (navRail == null) return;
        NavItem favIt = navRail.FindItem("fav");
        if (favIt != null) favIt.BadgeCount = pinnedKeys.Count;
        for (int i = 0; i < dataTabLists.Length; i++)
        {
            NavItem dit = navRail.FindItem("data:" + i);
            if (dit != null) dit.BadgeCount = CountDataCommands(dataTabLists[i]);
        }
        NavItem custIt = navRail.FindItem("custom");
        if (custIt != null) custIt.BadgeCount = cardStore.Count;
        navRail.Invalidate();
        UpdateHeaderBar();
    }

    void ShowTargetHistoryMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Closed += delegate { SafeBeginInvoke(delegate { menu.Dispose(); }); };

        var miSelf = new ToolStripMenuItem("🎯 自己 (^)");
        miSelf.Click += delegate { SetGlobalTarget("", false); };
        menu.Items.Add(miSelf);

        if (recentTargets.Count > 0)
        {
            menu.Items.Add(new ToolStripSeparator());
            for (int i = 0; i < recentTargets.Count; i++)
            {
                string name = recentTargets[i];
                var mi = new ToolStripMenuItem(name);
                mi.Click += delegate { SetGlobalTarget(name, true); };
                menu.Items.Add(mi);
            }
            menu.Items.Add(new ToolStripSeparator());
            var miClr = new ToolStripMenuItem("清空最近目标历史");
            miClr.Click += delegate { recentTargets.Clear(); SaveSettings(); toast.ShowText("已清空目标历史"); };
            menu.Items.Add(miClr);
        }
        else
        {
            menu.Items.Add(new ToolStripSeparator());
            var miEmpty = new ToolStripMenuItem("（暂无历史目标，输入玩家名按回车自动记住）");
            miEmpty.Enabled = false;
            menu.Items.Add(miEmpty);
        }
        menu.Show(btnTargetHistory, new Point(0, btnTargetHistory.Height + 2));
    }

    // ===== 常用收藏 & 最近使用 聚合视图 =====
    Panel BuildFavoritesPage()
    {
        var page = new Panel();
        page.BackColor = ThemePalette.Surface;

        var bar = new Panel();
        bar.Dock = DockStyle.Top;
        bar.Height = 46;
        bar.BackColor = ThemePalette.SurfaceAlt;
        bar.Paint += delegate(object snd, PaintEventArgs pe)
        {
            using (var pen = new Pen(ThemePalette.BorderSubtle, 1f))
                pe.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
        };

        favSegMode = new RxSegmentedControl();
        favSegMode.Items = new string[] { "主指令", "控制台 ulx" };
        favSegMode.SetBounds(12, 8, 180, 30);
        favSegMode.SelectedIndexChanged += delegate { RefreshFavoritesPage(); };
        bar.Controls.Add(favSegMode);

        lblFavSummary = new Label();
        lblFavSummary.Text = "点任意指令左侧 ★ 收藏后会自动汇聚于此";
        lblFavSummary.ForeColor = ThemePalette.TextSecondary;
        lblFavSummary.BackColor = Color.Transparent;
        lblFavSummary.AutoEllipsis = true;
        lblFavSummary.SetBounds(206, 13, 380, 22);
        bar.Controls.Add(lblFavSummary);

        var btnClearRec = new Button();
        btnClearRec.Text = "清空最近记录";
        btnClearRec.FlatStyle = FlatStyle.Flat;
        btnClearRec.SetBounds(600, 9, 108, 28);
        btnClearRec.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnClearRec.Click += delegate
        {
            recentPinKeys.Clear();
            ClearRecentCards();
            toast.ShowText("已清空最近复制记录");
        };
        bar.Controls.Add(btnClearRec);
        bar.Resize += delegate
        {
            btnClearRec.Left = Math.Max(340, bar.ClientSize.Width - btnClearRec.Width - 12);
            lblFavSummary.Width = Math.Max(120, btnClearRec.Left - lblFavSummary.Left - 12);
        };

        favWrapList = new WrapList();
        favWrapList.Dock = DockStyle.Fill;
        favWrapList.Font = TrackFont("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
        favWrapList.EmptyText = "还没有收藏或最近使用的指令。\r\n点任意数据表条目前面的 ★ 即可加入常用收藏，或按 Alt+K 快速搜索。";
        favWrapList.IsRowPinned = delegate(int idx)
        {
            if (idx < 0 || idx >= favViewEntries.Count || favViewEntries[idx] == null) return false;
            return IsPinnedKey(favViewEntries[idx].PinKey);
        };
        favWrapList.ItemPinToggled += delegate(int idx)
        {
            if (idx < 0 || idx >= favViewEntries.Count || favViewEntries[idx] == null) return;
            PaletteEntry pe = favViewEntries[idx];
            TogglePinKey(pe.PinKey, pe.Title);
        };
        favWrapList.ItemActivated += delegate
        {
            int k = favWrapList.Sel;
            if (k < 0 || k >= favViewEntries.Count || favViewEntries[k] == null) return;
            PaletteEntry pe = favViewEntries[k];
            if (pe.IsCustom)
            {
                CopyCustomEntry(pe.Title, pe.Body, false, pe.CardId);
                return;
            }
            bool ulx = (favSegMode != null && favSegMode.SelectedIndex == 1);
            string cmd = ResolvePaletteCommand(pe, ulx);
            if (CopyToClipboard(pe.Title, cmd)) RecordRecentCopy(pe.PinKey);
        };

        page.Controls.Add(favWrapList);
        page.Controls.Add(bar);
        return page;
    }

    List<PaletteEntry> BuildAllPaletteEntries()
    {
        var list = new List<PaletteEntry>(1800);
        var recentIdx = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < recentPinKeys.Count; i++)
            if (!recentIdx.ContainsKey(recentPinKeys[i])) recentIdx[recentPinKeys[i]] = i;

        for (int ti = 0; ti < dataTabLabels.Length; ti++)
        {
            string tabName = dataTabLabels[ti];
            List<string> rows = dataTabLists[ti];
            if (rows == null) continue;
            for (int r = 0; r < rows.Count; r++)
            {
                string t, b, a, ux, nt;
                DevSplitItem(rows[r] ?? "", out t, out b, out a, out ux, out nt);
                if (string.IsNullOrEmpty(b)) continue;
                string pk = rowPinKeys[ti][r];
                string group = rowPinGroups[ti][r];
                var personal = NoteAt(ti, r);
                string personalText = PersonalText(personal);
                int rOrd;
                if (!recentIdx.TryGetValue(pk, out rOrd)) rOrd = -1;
                list.Add(new PaletteEntry
                {
                    PinKey = pk,
                    SourceTab = tabName,
                    Title = t,
                    Body = b,
                    Alt = a,
                    Ulx = ux,
                    Note = WithPersonalNote(JoinNote(group, nt), personal),
                    Alias = personalText,
                    AliasPinyin = personalText.Length == 0 ? null : GetCachedPinyinTitle(personalText),
                    TitlePy = GetCachedPinyin(t),
                    TitlePinyin = GetCachedPinyinTitle(t),
                    IsCustom = false,
                    IsPinned = pinnedKeys.Contains(pk),
                    RecentOrder = rOrd
                });
            }
        }

        for (int ci = 0; ci < cardStore.Count; ci++)
        {
            string ct = cardStore[ci].Title ?? "";
            string cx = cardStore[ci].Body;
            int imageKind; string imageSource;
            if (CustomBody.ParseCustomBody(cx, out imageKind, out imageSource) && imageKind == 2)
                cx = CustomBody.BuildUrlImageBody(imageSource);
            if (ct.Length == 0) continue;
            string pk = CardPinPrefix + cardStore[ci].Id;
            int rOrd;
            if (!recentIdx.TryGetValue(pk, out rOrd)) rOrd = -1;
            list.Add(new PaletteEntry
            {
                PinKey = pk,
                SourceTab = "自定义",
                CardId = cardStore[ci].Id,
                Title = ct,
                Body = cx,
                Alt = "",
                Ulx = "",
                Note = cardStore[ci].Group,
                TitlePy = GetCachedPinyin(ct),
                TitlePinyin = GetCachedPinyinTitle(ct),
                IsCustom = true,
                IsPinned = pinnedKeys.Contains(pk),
                RecentOrder = rOrd
            });
        }
        return list;
    }

    string ResolvePaletteCommand(PaletteEntry entry, bool ulxMode)
    {
        if (entry == null) return "";
        if (entry.IsCustom)
        {
            int ik;
            string isrc;
            if (CustomBody.ParseCustomBody(entry.Body, out ik, out isrc))
            {
                if (ik == 1)
                    return (ImageService.IsGifSource(isrc) ? "[本地GIF] " : "[本地图片] ") + System.IO.Path.GetFileName(isrc);
                return (ImageService.IsGifSource(isrc) ? "[GIF直链] " : "[图片直链] ") + isrc;
            }
            return ApplyCustomTarget(entry.Body, globalTargetName);
        }
        string raw = entry.Body;
        if (ulxMode)
        {
            bool ulxAuto = (entry.SourceTab == null || entry.SourceTab.IndexOf("模型", StringComparison.Ordinal) < 0);
            if (!string.IsNullOrEmpty(entry.Ulx)) raw = entry.Ulx;
            else if (ulxAuto && raw.Length > 1 && raw[0] == '!')
                raw = "ulx " + UlxName(raw.Substring(1));
        }
        return ApplyTargetName(raw, globalTargetName);
    }

    public static string ApplyCustomTarget(string body, string targetName)
    {
        if (string.IsNullOrEmpty(body)) return "";
        string idTxt = (targetName ?? "").Trim();
        string rep = idTxt.Length == 0 ? "^" : QuoteTargetName(idTxt);
        // 先统一模板中的占位符，再替换一次，避免再次解释昵称内的 ^ 或 {target}。
        return body.Replace("{target}", "^").Replace("^", rep);
    }

    void RefreshFavoritesPage()
    {
        if (favWrapList == null) return;
        List<PaletteEntry> all = BuildAllPaletteEntries();
        var pinnedList = new List<PaletteEntry>();
        var recentList = new List<PaletteEntry>();
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].IsPinned) pinnedList.Add(all[i]);
            else if (all[i].RecentOrder >= 0) recentList.Add(all[i]);
        }
        recentList.Sort(delegate(PaletteEntry a, PaletteEntry b) { return a.RecentOrder.CompareTo(b.RecentOrder); });

        bool ulx = (favSegMode != null && favSegMode.SelectedIndex == 1);
        var labels = new List<string>();
        var values = new List<string>();
        var heads = new List<bool>();
        var notes = new List<string>();
        favViewEntries.Clear();

        if (pinnedList.Count > 0)
        {
            labels.Add("★ 我的常用收藏（" + pinnedList.Count + " 项）");
            values.Add(""); heads.Add(true); notes.Add(""); favViewEntries.Add(null);
            for (int i = 0; i < pinnedList.Count; i++)
            {
                PaletteEntry e = pinnedList[i];
                labels.Add("[" + e.SourceTab.Replace("表", "") + "] " + e.Title);
                values.Add(ResolvePaletteCommand(e, ulx));
                heads.Add(false);
                notes.Add(e.Note);
                favViewEntries.Add(e);
            }
        }
        if (recentList.Count > 0)
        {
            labels.Add("最近复制（" + recentList.Count + " 项）");
            values.Add(""); heads.Add(true); notes.Add(""); favViewEntries.Add(null);
            for (int i = 0; i < recentList.Count; i++)
            {
                PaletteEntry e = recentList[i];
                labels.Add("[" + e.SourceTab.Replace("表", "") + "] " + e.Title);
                values.Add(ResolvePaletteCommand(e, ulx));
                heads.Add(false);
                notes.Add(e.Note);
                favViewEntries.Add(e);
            }
        }

        favWrapList.DefaultCollapsed = false;
        favWrapList.SetData(labels.ToArray(), values.ToArray(), heads.ToArray(), notes.ToArray());
        if (lblFavSummary != null)
            lblFavSummary.Text = "收藏 " + pinnedList.Count + " 项 · 最近 " + recentList.Count + " 项（联动顶部目标玩家，单击即复制）";
    }

    CommandPaletteForm activePalette;

    void OpenCommandPalette(bool fromGlobalHotkey, string initialSearch = null)
    {
        try
        {
            if (activePalette != null && !activePalette.IsDisposed)
            {
                if (fromGlobalHotkey)
                {
                    IntPtr prev = palettePrevFg;
                    try { activePalette.Close(); } catch { }
                    if (prev != IntPtr.Zero && prev != Handle)
                    {
                        try { Native.SetForegroundWindow(prev); } catch { }
                    }
                }
                else
                {
                    activePalette.Activate();
                    if (initialSearch != null) activePalette.SearchCommands(initialSearch);
                }
                return;
            }
            IntPtr prevFg = fromGlobalHotkey ? Native.GetForegroundWindow() : IntPtr.Zero;
            palettePrevFg = prevFg;
            List<PaletteEntry> all = BuildAllPaletteEntries();
            List<OnlineServerEntry> srvEntries = BuildOnlineServerEntries();
            PalettePlayerContext playerCtx = null;
            if (srvEntries.Count > 0)
            {
                playerCtx = new PalettePlayerContext
                {
                    Servers = srvEntries,
                    InitialServerAddr = ResolveInitialOnlineServerAddr(srvEntries),
                    MySteamName = mySteamName,
                    HideBots = onlinePickerHideBots,
                    SortMode = onlinePickerSortMode,
                    Cache = onlinePlayerCache,
                    OnTargetChanged = delegate(string pickedName)
                    {
                        SetGlobalTarget(pickedName, true);
                    },
                    OnCopyPlayerName = delegate(string rawName, bool quoted)
                    {
                        if (quoted) CopyToClipboard("玩家昵称(引号)", ForceQuoteTargetName(rawName));
                        else CopyToClipboard("玩家昵称", rawName);
                        if (fromGlobalHotkey && prevFg != IntPtr.Zero && prevFg != Handle)
                        {
                            try { Native.SetForegroundWindow(prevFg); } catch { }
                        }
                    },
                    OnServerChanged = delegate(string addr)
                    {
                        string next = addr ?? "";
                        if (!string.Equals(onlinePickerAddr, next, StringComparison.OrdinalIgnoreCase))
                        {
                            onlinePickerAddr = next;
                            SaveSettings();
                        }
                    }
                };
            }
            activePalette = new CommandPaletteForm(
                all,
                globalTargetName,
                delegate(PaletteEntry entry, bool ulx) { return ResolvePaletteCommand(entry, ulx); },
                delegate(PaletteEntry entry, bool ulx)
                {
                    if (entry != null && entry.IsCustom)
                    {
                        CopyCustomEntry(entry.Title, entry.Body, false, entry.CardId);
                    }
                    else
                    {
                        string cmd = ResolvePaletteCommand(entry, ulx);
                        if (CopyToClipboard(entry.Title, cmd)) RecordRecentCopy(entry.PinKey);
                    }
                    if (fromGlobalHotkey && prevFg != IntPtr.Zero && prevFg != Handle)
                    {
                        try { Native.SetForegroundWindow(prevFg); } catch { }
                    }
                },
                delegate(string pk)
                {
                    return TogglePinKey(pk, "");
                },
                paletteOpacityPct,
                delegate(int pct)
                {
                    paletteOpacityPct = pct;
                    SaveSettings();
                    SyncSettingsPageUi();
                },
                paletteDockMode,
                delegate(int dm)
                {
                    paletteDockMode = dm;
                    SaveSettings();
                    SyncSettingsPageUi();
                },
                fromGlobalHotkey,
                playerCtx, paletteExcluded, delegate(string excluded)
                {
                    paletteExcluded = excluded;
                    SaveSettings();
                });
            IntPtr palHandle = IntPtr.Zero;
            activePalette.HandleCreated += delegate { if (activePalette != null) palHandle = activePalette.Handle; };
            activePalette.FormClosed += delegate
            {
                activePalette = null;
                if (fromGlobalHotkey && prevFg != IntPtr.Zero && prevFg != Handle)
                {
                    IntPtr curFg = Native.GetForegroundWindow();
                    if (curFg == IntPtr.Zero || curFg == Handle || curFg == palHandle)
                    {
                        try { Native.SetForegroundWindow(prevFg); } catch { }
                    }
                }
            };
            activePalette.Show(fromGlobalHotkey ? null : this);
            if (initialSearch != null) activePalette.SearchCommands(initialSearch);
        }
        catch (Exception ex) { Native.Log("palette EX: " + ex.Message); }
    }

    bool HandleAdminShortcut(Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.F) && activeNavKey.StartsWith("data:", StringComparison.Ordinal))
        {
            Control[] boxes = pageHost.Controls.Find("tableFilter", true);
            foreach (Control c in boxes) if (c.Visible && c is TextBox) { c.Focus(); ((TextBox)c).SelectAll(); return true; }
        }
        if (keyData == (Keys.Alt | Keys.K))
        {
            OpenCommandPalette(false);
            return true;
        }
        return false;
    }

}
