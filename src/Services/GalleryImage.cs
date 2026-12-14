using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

internal static class GalleryImage
{
    static T WaitOp<T>(IAsyncOperation<T> op)
    {
        var done = new TaskCompletionSource<T>();
        op.Completed = delegate(IAsyncOperation<T> source, AsyncStatus status)
        {
            try { done.TrySetResult(source.GetResults()); }
            catch (Exception ex) { done.TrySetException(ex); }
        };
        if (!done.Task.Wait(15000))
        {
            op.Cancel();
            throw new TimeoutException();
        }
        return done.Task.Result;
    }

    // Worker thread only. The caller owns the returned bitmap.
    internal static Bitmap Decode(byte[] webp)
    {
        if (webp == null || webp.Length < 12 || webp.Length > 32 * 1024 * 1024 ||
            webp[0] != 'R' || webp[1] != 'I' || webp[2] != 'F' || webp[3] != 'F' ||
            webp[8] != 'W' || webp[9] != 'E' || webp[10] != 'B' || webp[11] != 'P') return null;

        Bitmap image = null;
        try
        {
            using (var stream = new InMemoryRandomAccessStream())
            {
                using (var writer = new DataWriter(stream))
                {
                    writer.WriteBytes(webp);
                    if (WaitOp<uint>(writer.StoreAsync()) != webp.Length) return null;
                    writer.DetachStream();
                }
                stream.Seek(0);
                var decoder = WaitOp(BitmapDecoder.CreateAsync(stream));
                uint w = decoder.PixelWidth, h = decoder.PixelHeight;
                if (w == 0 || h == 0 || w > 16384 || h > 16384 || w * h > 16000000) return null;

                var provider = WaitOp(decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8,
                    BitmapAlphaMode.Premultiplied, new BitmapTransform(),
                    ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage));
                byte[] pixels = provider.DetachPixelData();
                int rowBytes = (int)w * 4;
                if (pixels.Length != rowBytes * (int)h) return null;

                const PixelFormat format = PixelFormat.Format32bppPArgb;
                image = new Bitmap((int)w, (int)h, format);
                var bounds = new System.Drawing.Rectangle(0, 0, image.Width, image.Height);
                var data = image.LockBits(bounds, ImageLockMode.WriteOnly, format);
                try
                {
                    for (int y = 0; y < bounds.Height; y++)
                        Marshal.Copy(pixels, y * rowBytes, IntPtr.Add(data.Scan0, y * data.Stride), rowBytes);
                }
                finally { image.UnlockBits(data); }
            }
            return image;
        }
        catch (Exception)
        {
            if (image != null) image.Dispose();
            return null;
        }
    }
}
