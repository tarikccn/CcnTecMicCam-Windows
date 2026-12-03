using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace CcnMicApp.Services
{
    public static class AdbUsbHelper
    {
        public static async Task<(bool Success, string Message)> EnableReverseAsync(int port)
        {
            var result = await RunAdbAsync($"reverse tcp:{port} tcp:{port}");
            if (result.Success)
                return result;

            // Cihaz offline görünüyorsa ADB bağlantısını yenileyip 1 kez daha dene
            if (result.Message.Contains("offline", StringComparison.OrdinalIgnoreCase))
            {
                await RunAdbAsync("reconnect offline");
                await Task.Delay(1000);
                return await RunAdbAsync($"reverse tcp:{port} tcp:{port}");
            }

            return result;
        }

        public static async Task RemoveReverseAsync(int port)
        {
            await RunAdbAsync($"reverse --remove tcp:{port}");
        }

        private static async Task<(bool Success, string Message)> RunAdbAsync(string arguments)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "adb",
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                if (proc == null)
                    return (false, "ADB başlatılamadı.");

                string stderr = await proc.StandardError.ReadToEndAsync();
                await proc.WaitForExitAsync();

                if (proc.ExitCode == 0)
                    return (true, "USB (ADB) tüneli aktif.");

                return (false, string.IsNullOrWhiteSpace(stderr)
                    ? "USB cihazı bulunamadı. USB Hata Ayıklama açık mı?"
                    : stderr.Trim());
            }
            catch
            {
                return (false, "Sistemde 'adb' bulunamadı (PATH'e ekli değil).");
            }
        }
    }
}