using System;
using System.Collections.Generic;
using CcnMicApp.Audio;
using CcnMicApp.Network;

namespace CcnMicApp.Services
{
    public sealed class MicStreamCoordinator : IDisposable
    {
        private readonly VirtualCableAudioOutput _audioOutput = new();
        private readonly LanAudioServer _audioServer = new();

        public event Action<string>? StatusChanged;
        public event Action<float>? AudioLevelChanged;
        public event Action<byte[]>? VideoFrameReceived;

        public event Action<string>? ControlMessageReceived;
       

        public MicStreamCoordinator()
        {
            _audioServer.AudioChunkReceived += OnAudioChunkReceived;
            _audioServer.ClientConnected += ep => StatusChanged?.Invoke($"Client connected: {ep}");
            _audioServer.ClientDisconnected += ep => StatusChanged?.Invoke($"Client disconnected ({ep}) — Waiting...");
            _audioServer.VideoFrameReceived += frame => VideoFrameReceived?.Invoke(frame);
            _audioServer.ControlMessageReceived += msg => ControlMessageReceived?.Invoke(msg);
        }

        public string LocalIp => LanAudioServer.GetLocalIPv4Address();

        public IReadOnlyList<AudioDeviceItem> GetAudioDevices() => _audioOutput.GetOutputDevices();

        public int? AutoDetectCableDevice() => _audioOutput.FindCableInputDeviceNumber();

        public void Start(int port, int deviceNumber, bool usbOnly = false)
        {
            _audioOutput.Start(deviceNumber);
            _audioServer.Start(port, usbOnly);
            string host = usbOnly ? "127.0.0.1" : LocalIp;
            StatusChanged?.Invoke($"Listening on ws://{host}:{port}");
        }

        public void Stop()
        {
            _audioServer.Stop();
            _audioOutput.Stop();
            StatusChanged?.Invoke("Stopped");
        }

        public void SendCameraCommand(bool enabled) => _audioServer.SendControlMessage($"cam:{(enabled ? 1 : 0)}");
        public void SendResolutionCommand(string res) => _audioServer.SendControlMessage($"res:{res}");
        private void OnAudioChunkReceived(byte[] buffer, int offset, int count)
        {
            _audioOutput.WritePcmSamples(buffer, offset, count);

            // Canlı ses seviyesi (0.0 - 1.0) hesapla
            float peak = 0f;
            for (int i = offset; i + 1 < offset + count; i += 2)
            {
                short sample = BitConverter.ToInt16(buffer, i);
                float abs = Math.Abs(sample / 32768f);
                if (abs > peak) peak = abs;
            }

            AudioLevelChanged?.Invoke(peak);
        }

        public void SendFpsCommand(int fps) => _audioServer.SendControlMessage($"fps:{fps}");

        public void Dispose()
        {
            _audioServer.Dispose();
            _audioOutput.Dispose();
        }

        public bool NoiseGateEnabled
        {
            get => _audioOutput.NoiseGateEnabled;
            set => _audioOutput.NoiseGateEnabled = value;
        }

        public float NoiseGateThreshold
        {
            get => _audioOutput.NoiseGateThreshold;
            set => _audioOutput.NoiseGateThreshold = value;
        }
    }
}