using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

public partial class MainForm
{
    sealed class GalleryEntry
    {
        internal string Title, Group, Command, Note;
    }

    sealed class ModelPopup : Form
    {
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80; return cp; }
        }
    }

    // 每个模型页持有一份索引，最多缓存六张最近使用的双视图。文件更新后丢弃旧结果。
    sealed class GalleryPreview : IDisposable
    {
        readonly MainForm owner;
        readonly WrapList list;
        readonly Func<int, GalleryEntry> entry;
        readonly string path;
        readonly System.Windows.Forms.Timer delay = new System.Windows.Forms.Timer { Interval = 380 };
        readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();
        readonly Queue<string> order = new Queue<string>();
        readonly ModelPopup popup = new ModelPopup { Text = "模型悬停预览", FormBorderStyle = FormBorderStyle.None,
            ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, AutoScaleMode = AutoScaleMode.None };
        readonly PictureBox picture = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom };
        readonly Label caption = new Label { UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        internal GalleryIndex Index;
        internal Action Changed;
        int generation, hovered = -1, serial;
        bool disposed, decoding, opening;
        DateTime modified;
        long size;

        internal GalleryPreview(MainForm owner, WrapList list, Func<int, GalleryEntry> entry)
        {
            this.owner = owner; this.list = list; this.entry = entry;
            path = Path.Combine(owner.paths.Root, GalleryName);
            popup.Controls.AddRange(new Control[] { picture, caption });
            list.MouseMove += delegate(object sender, MouseEventArgs e) {
                if (Index == null || opening || e.Button != MouseButtons.None) return;
                int row = list.RowAt(e.Location);
                if (row == hovered && !popup.Visible) return;
                if (row == hovered && !popup.Bounds.Contains(Cursor.Position)) return;
                HidePreview();
                if (row < 0 || entry(row) == null) return;
                hovered = row; delay.Start();
            };
            list.MouseLeave += delegate { HidePreview(); };
            list.MouseDown += delegate { HidePreview(); };
            list.MouseWheel += delegate { HidePreview(); };
            list.KeyDown += delegate { HidePreview(); };
            list.CollapseChanged += delegate { HidePreview(); };
            owner.Deactivate += Deactivate;
            delay.Tick += delegate {
                if (!StillHovering()) { HidePreview(); return; }
                if (decoding) return;
                delay.Stop();
                var item = entry(hovered);
                if (item != null) Request(item, false);
            };
        }

        bool StillHovering()
        {
            return !disposed && hovered >= 0 && list.Visible && owner.ContainsFocus
                && list.RowAt(list.PointToClient(Cursor.Position)) == hovered;
        }

        void Deactivate(object sender, EventArgs e) { HidePreview(); }

        internal void HidePreview()
        {
            if (disposed) return;
            serial++; hovered = -1; delay.Stop();
            popup.Hide(); picture.Image = null;
        }

        void ClearImages()
        {
            foreach (var bitmap in cache.Values) bitmap.Dispose();
            cache.Clear(); order.Clear();
        }

        internal void Load()
        {
            if (disposed || !owner.IsHandleCreated || !list.IsHandleCreated) return;
            long length = 0; DateTime stamp = DateTime.MinValue;
            try
            {
                var file = new FileInfo(path);
                if (file.Exists && (file.Attributes & FileAttributes.ReparsePoint) == 0)
                { length = file.Length; stamp = file.LastWriteTimeUtc; }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            if (stamp == modified && size == length) return;
            modified = stamp; size = length;
            int revision = ++generation;
            HidePreview(); ClearImages(); Index = null; list.TextTips = true;
            if (Changed != null) Changed();
            if (size == 0) return;
            ThreadPool.QueueUserWorkItem(delegate {
                GalleryIndex built = null;
                try { built = GalleryIndex.Load(path); }
                catch (Exception ex) { Native.LogWarn("gallery index", ex); }
                owner.SafeBeginInvoke(delegate {
                    if (disposed || revision != generation) return;
                    Index = built; list.TextTips = Index == null;
                    if (Changed != null) Changed();
                    if (Index == null) { modified = DateTime.MinValue; return; }
                    hovered = list.RowAt(list.PointToClient(Cursor.Position));
                    if (hovered >= 0) delay.Start();
                });
            });
        }

        internal void AddActions(ContextMenuStrip menu, int row)
        {
            HidePreview();
            var item = entry(row);
            if (item == null || Index == null) return;
            var view = menu.Items.Add(Index.HasImage(item.Command) ? "查看模型大图…" : "图鉴暂无图片", null, delegate { Request(item, true); });
            view.Enabled = Index.HasImage(item.Command);
            string key = GalleryIndex.Key(item.Command);
            if (Index.SupportsLinks && key != "") menu.Items.Add("在离线图鉴中定位", null, delegate {
                try
                {
                    string url = new Uri(path).AbsoluteUri + "#rx-model=" + Uri.EscapeDataString(key) + "&group=" + Uri.EscapeDataString(item.Group)
                        + "&title=" + Uri.EscapeDataString(item.Title);
                    using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }
                }
                catch { owner.toast.ShowText("无法定位，请打开图鉴后按模型路径搜索"); }
            });
        }

        void Request(GalleryEntry item, bool large)
        {
            GalleryIndex index = Index;
            if (index == null || disposed || opening) return;
            int ticket = ++serial;
            string key = GalleryIndex.Key(item.Command);
            Bitmap hit;
            if (cache.TryGetValue(key, out hit)) { Show(item, hit, large, null); return; }
            if (!index.HasImage(item.Command)) { Show(item, null, false, "暂无预览图"); return; }
            if (decoding && !large) return;
            if (!large) decoding = true;
            else opening = true;
            ThreadPool.QueueUserWorkItem(delegate {
                Bitmap bitmap = null;
                try { bitmap = GalleryImage.Decode(index.ReadImage(item.Command)); }
                catch (Exception ex) { Native.LogWarn("gallery image", ex); }
                // UI 已销毁时仍需释放解码结果，不能仅依赖 BeginInvoke 回调。
                try
                {
                    list.Invoke(new MethodInvoker(delegate {
                        if (!large) decoding = false; else opening = false;
                        if (disposed || index != Index || !list.Visible || (!large && (ticket != serial || !StillHovering()))) return;
                        Bitmap image = bitmap;
                        if (image != null)
                        {
                            if (order.Count >= 6) { string old = order.Dequeue(); cache[old].Dispose(); cache.Remove(old); }
                            cache.Add(key, image); order.Enqueue(key); bitmap = null;
                        }
                        if (large && image != null) owner.SafeBeginInvoke(delegate {
                            if (!disposed && index == Index && list.Visible && cache.ContainsKey(key)) Show(item, cache[key], true, null);
                        });
                        else Show(item, image, large, image == null ? "无法解码，请用浏览器查看图鉴" : null);
                    }));
                }
                catch (Exception ex) { if (!disposed) Native.LogWarn("gallery preview", ex); }
                finally { if (bitmap != null) bitmap.Dispose(); }
            });
        }

        void Show(GalleryEntry item, Bitmap image, bool large, string message)
        {
            if (large)
            {
                if (image == null) { owner.toast.ShowText(message); return; }
                using (var dialog = new Form { Text = item.Title + " · " + item.Group, StartPosition = FormStartPosition.CenterParent,
                    ClientSize = new Size(920, 506), AutoScaleMode = AutoScaleMode.None, ShowInTaskbar = false, Font = owner.Font, KeyPreview = true })
                using (var copy = (Bitmap)image.Clone())
                {
                    dialog.Controls.Add(new PictureBox { Image = copy, Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom });
                    dialog.Controls.Add(new Label { Text = item.Command, Dock = DockStyle.Bottom, Height = 46, TextAlign = ContentAlignment.MiddleCenter, UseMnemonic = false });
                    dialog.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) dialog.Close(); };
                    owner.ThemeDialog(dialog); dialog.ShowDialog(owner);
                }
                return;
            }
            if (!StillHovering()) return;
            int h = image == null ? 0 : 178;
            popup.ClientSize = new Size(368, h + 66);
            popup.BackColor = ThemePalette.SurfaceAlt;
            picture.SetBounds(6, 6, 356, h); picture.Image = image;
            caption.SetBounds(10, h + 8, 350, 54); caption.ForeColor = ThemePalette.TextPrimary; caption.Font = owner.Font;
            caption.Text = item.Title + " · " + (message ?? item.Group) + "\r\n" + GalleryIndex.Key(item.Command);
            Point pos = Cursor.Position;
            Rectangle area = Screen.FromPoint(pos).WorkingArea;
            int x = pos.X + 22 + popup.Width <= area.Right ? pos.X + 22 : pos.X - popup.Width - 22;
            popup.Location = new Point(Math.Max(area.Left,x), Math.Max(area.Top, Math.Min(area.Bottom - popup.Height, pos.Y + 14)));
            popup.Show(owner);
        }

        public void Dispose()
        {
            if (disposed) return;
            HidePreview(); disposed = true; owner.Deactivate -= Deactivate;
            delay.Dispose(); popup.Dispose(); ClearImages(); Index = null;
        }
    }
}
