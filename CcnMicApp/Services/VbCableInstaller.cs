using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Threading.Tasks;

namespace CcnMicApp.Services
{
    public static class VbCableInstaller
    {
        private const string DownloadUrl = "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack43.zip";

        public static async Task<bool> DownloadAndInstallAsync(Action<string>? onStatus = null)
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "CcnMic_VBCable");
            string zipPath = Path.Combine(tempDir, "vbcable.zip");

            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);

                Directory.CreateDirectory(tempDir);

                onStatus?.Invoke("VB-Cable sürücüsü indiriliyor...");
                using (var http = new HttpClient())
                {
                    var data = await http.GetByteArrayAsync(DownloadUrl);
                    await File.WriteAllBytesAsync(zipPath, data);
                }

                onStatus?.Invoke("Arşiv çıkarılıyor...");
                ZipFile.ExtractToDirectory(zipPath, tempDir, true);

                string setupName = Environment.Is64BitOperatingSystem
                    ? "VBCABLE_Setup_x64.exe"
                    : "VBCABLE_Setup.exe";

                string setupPath = Path.Combine(tempDir, setupName);
                if (!File.Exists(setupPath))
                    return false;

                onStatus?.Invoke("Sanal mikrofon kuruluyor (Yönetici izni bekleniyor)...");
                var psi = new ProcessStartInfo
                {
                    FileName = setupPath,
                    Arguments = "-i -h", // -i: install, -h: hidden (sessiz kurulum)
                    Verb = "runas",      // UAC yönetici izni ister
                    UseShellExecute = true
                };

                using var proc = Process.Start(psi);
                if (proc == null)
                    return false;

                await proc.WaitForExitAsync();
                return proc.ExitCode == 0;
            }
            catch
            {
                return false;
            }
        }
    }
}