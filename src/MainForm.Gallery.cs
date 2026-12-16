using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

public partial class MainForm
{
    const string GalleryName = "RX模型图鉴_管理版.html";
    bool galleryDownloading, galleryChecking;
    int galleryRevision, galleryPercent;
    DateTime galleryNextCheck;
    string galleryRemoteHash, galleryLocalHash;
    Action refreshGallery;
    event Action galleryInstalled;

    string GalleryBase()
    {
        Uri test;
        if (Program.IsDev && Uri.TryCreate(updateUrl, UriKind.Absolute, out test)
            && test.Scheme == "http" && test.IsLoopback && test.UserInfo.Length == 0)
            return test.GetLeftPart(UriPartial.Authority) + "/";
        return new Uri(new Uri(AppInfo.UPDATE_URL_DEFAULT), "/").AbsoluteUri;
    }

    static string ReadGalleryHash(string site)
    {
        string hash = Encoding.ASCII.GetString(HttpGetBytesWithMirrors(site + "gallery.sha256?t=" +
            DateTime.UtcNow.Ticks, 6000, "RXToolbox-Gallery", 256, true)).Trim();
        if (!Regex.IsMatch(hash, @"\A[0-9a-f]{64}\z")) throw new InvalidDataException("图鉴清单无效");
        return hash;
    }

    void CheckGallery(string path)
    {
        if (galleryChecking || galleryDownloading || DateTime.UtcNow < galleryNextCheck) return;
        galleryChecking = true;
        int revision = galleryRevision;
        string site = GalleryBase();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string local = null, remote = null;
            try
            {
                if (File.Exists(path)) local = Sha256File(path);
                remote = ReadGalleryHash(site);
            }
            catch (Exception ex) { Native.LogWarn("Gallery check", ex); }
            SafeBeginInvoke(delegate
            {
                galleryChecking = false;
                if (revision != galleryRevision) return;
                galleryLocalHash = local;
                galleryRemoteHash = remote;
                galleryNextCheck = DateTime.UtcNow.AddMinutes(remote == null ? 1 : 15);
                if (refreshGallery != null) refreshGallery();
            });
        });
    }

    void DownloadGallery(string path)
    {
        if (galleryDownloading) return;
        galleryDownloading = true;
        galleryPercent = 0;
        int revision = ++galleryRevision;
        bool replacing = File.Exists(path);
        string previousHash = galleryLocalHash;
        string site = GalleryBase();
        if (refreshGallery != null) refreshGallery();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string installed = null;
            try
            {
                string hash = ReadGalleryHash(site);
                Action<int> progress = delegate(int percent)
                {
                    SafeBeginInvoke(delegate
                    {
                        if (!galleryDownloading || revision != galleryRevision) return;
                        galleryPercent = percent;
                        if (refreshGallery != null) refreshGallery();
                    });
                };
                if (!DownloadAndVerifyWithMirrors(site + "gallery.bin?v=" + hash, hash, temp, progress, false))
                    throw new IOException("图鉴下载或校验失败");
                if (replacing)
                {
                    if (Sha256File(path) != previousHash) throw new IOException("图鉴已被其他程序更改");
                    File.Replace(temp, path, null);
                }
                else File.Move(temp, path);
                installed = hash;
            }
            catch (Exception ex) { Native.LogWarn("Gallery download", ex); }
            finally { TryDeleteFile(temp, 1); }
            SafeBeginInvoke(delegate
            {
                galleryDownloading = false;
                if (installed != null)
                {
                    galleryRemoteHash = galleryLocalHash = installed;
                    if (galleryInstalled != null) galleryInstalled();
                    galleryNextCheck = DateTime.UtcNow.AddMinutes(15);
                    toast.ShowText("离线图鉴已保存，点击「打开离线图鉴」查看");
                }
                else
                {
                    galleryNextCheck = DateTime.MinValue;
                    toast.ShowText(File.Exists(path) ? "更新失败，原图鉴仍可使用" : "图鉴暂时无法下载，请稍后重试");
                }
                if (refreshGallery != null) refreshGallery();
            });
        });
    }

    Control CreateGalleryActions(Control page)
    {
        string path = Path.Combine(paths.Root, GalleryName);
        var panel = new Panel();
        var open = new ToolActionButton { Text = "打开离线图鉴" };
        var fetch = new ToolActionButton();
        foreach (var b in new[] { open, fetch })
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(180, 205, 238);
            b.BackColor = Color.FromArgb(232, 240, 252);
            b.ForeColor = Color.FromArgb(24, 64, 128);
            panel.Controls.Add(b);
        }
        Action render = delegate
        {
            if (panel.IsDisposed) return;
            bool exists = File.Exists(path);
            bool update = exists && galleryRemoteHash != null && galleryLocalHash != null && galleryRemoteHash != galleryLocalHash;
            bool split = exists && (update || galleryDownloading);
            open.Visible = exists;
            open.Text = split ? "打开" : "打开离线图鉴";
            open.SetBounds(split ? 0 : 40, 0, split ? 50 : 122, 28);
            fetch.Visible = !exists || split;
            fetch.Enabled = !galleryDownloading;
            string progress = galleryPercent > 0 ? " " + galleryPercent + "%" : "…";
            fetch.Text = galleryDownloading ? (exists ? "更新中" : "下载中") + progress : (exists ? "更新图鉴" : "下载离线图鉴");
            fetch.SetBounds(split ? 55 : 40, 0, split ? 107 : 122, 28);
        };
        open.Click += delegate
        {
            if (!File.Exists(path)) { render(); return; }
            try { using (var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })) { } }
            catch (Exception ex) { Native.LogWarn("Gallery open", ex); toast.ShowText("无法打开图鉴，请用浏览器打开 HTML 文件"); }
        };
        fetch.Click += delegate
        {
            if (File.Exists(path) && (!open.Visible || galleryLocalHash == null)) { render(); return; }
            DownloadGallery(path);
        };
        page.VisibleChanged += delegate
        {
            if (!page.Visible) return;
            refreshGallery = render;
            render();
            CheckGallery(path);
        };
        panel.Disposed += delegate { if (refreshGallery == render) refreshGallery = null; };
        refreshGallery = render;
        render();
        return panel;
    }
}
