using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

public partial class MainForm
{
    PersonalNotes personalNotes;
    readonly Dictionary<int, string[]> personalKeys = new Dictionary<int, string[]>();

    PersonalNote NoteAt(int tab, int row)
    {
        string[] keys;
        return personalNotes != null && personalKeys.TryGetValue(tab, out keys) && row >= 0 && row < keys.Length
            ? personalNotes.Get(keys[row]) : null;
    }

    bool PersonalMatches(PersonalNote p, string token)
    {
        if (p == null) return false;
        string text = PersonalText(p);
        return text.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0
            || p.Status.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0
            || PinyinHelper.Matches(GetCachedPinyinTitle(text), token);
    }

    static string JoinNote(string left, string right)
    {
        if (string.IsNullOrWhiteSpace(left)) return right ?? "";
        return string.IsNullOrWhiteSpace(right) ? left : left + " | " + right;
    }

    static string PersonalText(PersonalNote p)
    {
        return p == null ? "" : JoinNote(p.Alias, p.Note);
    }

    static string WithPersonalNote(string original, PersonalNote p)
    {
        if (p == null) return original;
        return JoinNote(JoinNote(original, PersonalText(p)), p.Status);
    }

    bool EditPersonalNote(string key, string title, string original)
    {
        if (personalNotes.ReadFailed)
        {
            MessageBox.Show(this, "个人备注文件无法读取，已停止写入。请检查文件或从备份还原个人备注。", "个人备注");
            return false;
        }
        var prior = personalNotes.Get(key);
        using (var f = new Form { Text = "个人备注", ClientSize = new Size(500, 306), Font = Font,
            AutoScaleMode = AutoScaleMode.None, FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false, MinimizeBox = false, MaximizeBox = false })
        {
            var note = new TextBox { Left = 92, Top = 77, Width = 390, Height = 115, MaxLength = 4096, Multiline = true,
                ScrollBars = ScrollBars.Vertical, Text = PersonalText(prior) };
            var status = new ThemedComboBox { Left = 92, Top = 205, Width = 158, DropDownStyle = ComboBoxStyle.DropDownList };
            status.Items.AddRange(new object[] { "不标记", "已验证", "待验证", "暂时失效", "活动限定" });
            if (prior != null && prior.Status.Length != 0 && !status.Items.Contains(prior.Status)) status.Items.Add(prior.Status);
            status.SelectedIndex = prior == null ? 0 : Math.Max(0, status.Items.IndexOf(prior.Status));
            var save = new Button { Text = "保存", Left = 293, Top = 256, Width = 91, Height = 34 };
            var cancel = new Button { Text = "取消", Left = 391, Top = 256, Width = 91, Height = 34, DialogResult = DialogResult.Cancel };
            var clear = new Button { Text = "清空备注", Left = 16, Top = 256, Width = 100, Height = 34, Enabled = prior != null };
            string moveFrom = null;
            if (prior == null)
            {
                var unmatched = new HashSet<string>(personalNotes.Keys);
                foreach (var keys in personalKeys.Values) unmatched.ExceptWith(keys);
                if (unmatched.Count > 0)
                {
                    var recover = new Button { Text = "找回未关联备注…", Left = 122, Top = 256, Width = 158, Height = 34 };
                    f.Controls.Add(recover);
                    recover.Click += delegate {
                        using (var chooser = new Form { Text = "选择旧备注，保存后移至当前条目", ClientSize = new Size(480, 286),
                            Font = Font, AutoScaleMode = AutoScaleMode.None, StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false })
                        {
                            var list = new ListBox { Left = 12, Top = 12, Width = 456, Height = 218, HorizontalScrollbar = true };
                            var ids = new List<string>(unmatched);
                            foreach (string id in ids) list.Items.Add(WithPersonalNote("", personalNotes.Get(id)));
                            var choose = new Button { Text = "填入备注", Left = 364, Top = 242, Width = 104, Height = 32, DialogResult = DialogResult.OK };
                            chooser.Controls.AddRange(new Control[] { list, choose });
                            ThemeDialog(chooser);
                            if (chooser.ShowDialog(f) != DialogResult.OK || list.SelectedIndex < 0) return;
                            moveFrom = ids[list.SelectedIndex];
                            var old = personalNotes.Get(moveFrom);
                            prior = old;
                            note.Text = PersonalText(old);
                            if (old.Status.Length != 0 && !status.Items.Contains(old.Status)) status.Items.Add(old.Status);
                            status.SelectedIndex = Math.Max(0, status.Items.IndexOf(old.Status));
                            recover.Text = "已选旧备注 · 重选";
                        }
                    };
                }
            }
            clear.Click += delegate { note.Clear(); status.SelectedIndex = 0; note.Focus(); };
            f.Controls.AddRange(new Control[] {
                new Label { Text = title, UseMnemonic = false, AutoEllipsis = true, Left = 16, Top = 14, Width = 466, Height = 24, Font = TrackFont("Microsoft YaHei UI", 10, FontStyle.Bold) },
                new Label { Text = string.IsNullOrEmpty(original) ? "备注支持关键词、拼音和首字母搜索。" : "原注解：" + original, UseMnemonic = false, AutoEllipsis = true, Left = 16, Top = 42, Width = 466, Height = 26 },
                new Label { Text = "我的备注", Left = 16, Top = 80, Width = 74 }, note,
                new Label { Text = "验证状态", Left = 16, Top = 208, Width = 74 }, status,
                new Label { Text = "仅本地保存，不改原始指令", Left = 265, Top = 208, Width = 218 }, clear, save, cancel });
            save.Click += delegate {
                string body = note.Text.Replace("\r\n", " ").Replace('\r',' ').Replace('\n',' ').Replace('\t',' ').Trim();
                // 旧别名与备注合计可能超过 4096 字；仅改状态或找回时沿用原字段。
                bool unchanged = prior != null && note.Text == PersonalText(prior);
                if (!personalNotes.Save(key, unchanged ? prior.Alias : "", unchanged ? prior.Note : body, status.SelectedIndex == 0 ? "" : status.Text, moveFrom))
                { MessageBox.Show(f, "保存失败，请检查目录权限或文件是否已被其他实例修改。", "个人备注"); return; }
                f.DialogResult = DialogResult.OK;
            };
            f.AcceptButton = save; f.CancelButton = cancel;
            ThemeDialog(f);
            return f.ShowDialog(this) == DialogResult.OK;
        }
    }
}
