using NAudio.CoreAudioApi;
using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CcnMicApp.Audio
{
    public sealed class AudioDeviceItem
    {
        public int DeviceNumber { get; init; }
        public string Name { get; init; } = string.Empty;
        public override string ToString() => Name;
    }

    public sealed class VirtualCableAudioOutput : IDisposable
    {
        private readonly WaveFormat _format = new(48000, 16, 1);
        private BufferedWaveProvider? _waveProvider;
        private WasapiOut? _wasapiOut;

        public bool NoiseGateEnabled { get; set; } = false;
        public float NoiseGateThreshold { get; set; } = 0.025f;

        public IReadOnlyList<AudioDeviceItem> GetOutputDevices()
        {
            var devices = new List<AudioDeviceItem>();
            for (int i = 0; i < WaveOut.DeviceCount; i++)
            {
                var caps = WaveOut.GetCapabilities(i);
                devices.Add(new AudioDeviceItem
                {
                    DeviceNumber = i,
                    Name = caps.ProductName
                });
            }
            return devices;
        }

        public int? FindCableInputDeviceNumber()
        {
            for (int i = 0; i < WaveOut.DeviceCount; i++)
            {
                var caps = WaveOut.GetCapabilities(i);
                if (caps.ProductName.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return null;
        }

        public void Start(int deviceNumber)
        {
            Stop();

            string selectedName = WaveOut.GetCapabilities(deviceNumber).ProductName;

            using var enumerator = new MMDeviceEnumerator();
            var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).ToList();

            var device = devices.FirstOrDefault(d =>
                             d.FriendlyName.StartsWith(selectedName, StringComparison.OrdinalIgnoreCase))
                         ?? devices.FirstOrDefault(d =>
                             d.FriendlyName.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase));

            if (device == null)
                throw new InvalidOperationException($"WASAPI ses cihazı bulunamadı: {selectedName}");

            _waveProvider = new BufferedWaveProvider(_format)
            {
                DiscardOnBufferOverflow = true
            };

            // 40 ms WASAPI tamponu: USB'de hâlâ anlık, Wi-Fi'de çok daha kararlı
            _wasapiOut = new WasapiOut(device, AudioClientShareMode.Shared, true, 40);
            _wasapiOut.Init(_waveProvider);
            _wasapiOut.Play();
        }

        public void WritePcmSamples(byte[] buffer, int offset, int count)
        {
            if (_waveProvider == null || count <= 0)
                return;

            if (NoiseGateEnabled)
            {
                ApplyNoiseGate(buffer, offset, count, NoiseGateThreshold);
            }

            // Wi-Fi jitter'ı için 250 ms'ye kadar tolerans tanı; aşarsa sadece eski kısmı kırp
            int maxBufferBytes = _format.AverageBytesPerSecond / 4; // ~250 ms
            if (_waveProvider.BufferedBytes > maxBufferBytes)
            {
                _waveProvider.ClearBuffer();
            }

            _waveProvider.AddSamples(buffer, offset, count);
        }

        private static void ApplyNoiseGate(byte[] buffer, int offset, int count, float threshold)
        {
            float peak = 0f;
            for (int i = offset; i + 1 < offset + count; i += 2)
            {
                short sample = BitConverter.ToInt16(buffer, i);
                float abs = Math.Abs(sample / 32768f);
                if (abs > peak) peak = abs;
            }

            if (peak < threshold)
            {
                Array.Clear(buffer, offset, count);
            }
        }

        public void Stop()
        {
            if (_wasapiOut != null)
            {
                try
                {
                    _wasapiOut.Stop();
                    _wasapiOut.Dispose();
                }
                catch { }
                _wasapiOut = null;
            }

            _waveProvider = null;
        }

        public void Dispose() => Stop();
    }
}