using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace CcnMicApp.Video
{
    public sealed class SoftcamOutput : IDisposable
    {
        [DllImport("softcam.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr scCreateCamera(int width, int height, float framerate);

        [DllImport("softcam.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern void scDeleteCamera(IntPtr camera);

        [DllImport("softcam.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern void scSendFrame(IntPtr camera, IntPtr imageBits);

        private IntPtr _camera = IntPtr.Zero;
        private int _width;
        private int _height;
        private byte[] _bgrBuffer = Array.Empty<byte>();
        private readonly object _lock = new();

        public static string DllPath =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "softcam.dll");

        /// <summary>
        /// Sürücüyü Windows'a kaydeder (Tek seferlik yönetici izni ister).
        /// </summary>
        public static async Task<(bool Success, string Message)> RegisterDriverAsync()
        {
            if (!File.Exists(DllPath))
                return (false, $"softcam.dll bulunamadı:\n{DllPath}");

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "regsvr32.exe",
                    Arguments = $"/s \"{DllPath}\"",
                    Verb = "runas",
                    UseShellExecute = true
                };

                using var proc = Process.Start(psi);
                if (proc == null) return (false, "regsvr32 başlatılamadı.");

                await proc.WaitForExitAsync();
                return proc.ExitCode == 0
                    ? (true, "CCNTEC Virtual Camera kuruldu! Chrome/Meet/Discord'u yeniden başlatın.")
                    : (false, $"Kayıt başarısız (kod: {proc.ExitCode}).");
            }
            catch (Exception ex)
            {
                return (false, $"İşlem iptal edildi veya hata oluştu: {ex.Message}");
            }
        }

        public void Start(int width = 1280, int height = 720, float fps = 30f)
        {
            lock (_lock)
            {
                Stop();
                _width = width;
                _height = height;
                _bgrBuffer = new byte[width * height * 3];
                _camera = scCreateCamera(width, height, fps);
            }
        }

        public void SendFrame(Bitmap source)
        {
            lock (_lock)
            {
                if (_camera == IntPtr.Zero) return;

                using var resized = new Bitmap(_width, _height, PixelFormat.Format24bppRgb);
                using (var g = Graphics.FromImage(resized))
                {
                    g.Clear(Color.Black); // Dikey görüntüde yanlara siyah boşluk (pillarbox)
                    g.InterpolationMode = InterpolationMode.Bilinear;

                    // En-boy oranını koruyarak hedef çerçeveye sığdır
                    float scale = Math.Min((float)_width / source.Width, (float)_height / source.Height);
                    int drawW = (int)(source.Width * scale);
                    int drawH = (int)(source.Height * scale);
                    int offsetX = (_width - drawW) / 2;
                    int offsetY = (_height - drawH) / 2;

                    g.DrawImage(source, offsetX, offsetY, drawW, drawH);
                }

                var rect = new Rectangle(0, 0, _width, _height);
                var data = resized.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                try
                {
                    int rowBytes = _width * 3;
                    for (int y = 0; y < _height; y++)
                    {
                        Marshal.Copy(data.Scan0 + y * data.Stride, _bgrBuffer, y * rowBytes, rowBytes);
                    }
                }
                finally
                {
                    resized.UnlockBits(data);
                }

                var handle = GCHandle.Alloc(_bgrBuffer, GCHandleType.Pinned);
                try
                {
                    scSendFrame(_camera, handle.AddrOfPinnedObject());
                }
                finally
                {
                    handle.Free();
                }
            }
        }

        public void Stop()
        {
            lock (_lock)
            {
                if (_camera != IntPtr.Zero)
                {
                    scDeleteCamera(_camera);
                    _camera = IntPtr.Zero;
                }
            }
        }

        public void Dispose() => Stop();
    }
}