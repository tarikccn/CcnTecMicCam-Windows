using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using Fleck;

namespace CcnMicApp.Network
{
    public sealed class LanAudioServer : IDisposable
    {
        private WebSocketServer? _server;
        private readonly ConcurrentDictionary<Guid, IWebSocketConnection> _clients = new();

        public event Action<byte[], int, int>? AudioChunkReceived;
        public event Action<byte[]>? VideoFrameReceived;
        public event Action<string>? ClientConnected;
        public event Action<string>? ClientDisconnected;
        public event Action<string>? ControlMessageReceived;

       

        public static string GetLocalIPv4Address()
        {
            try
            {
                var host = Dns.GetHostEntry(Dns.GetHostName());
                var ip = host.AddressList.FirstOrDefault(x =>
                    x.AddressFamily == AddressFamily.InterNetwork &&
                    !IPAddress.IsLoopback(x) &&
                    !x.ToString().StartsWith("169.254."));

                return ip?.ToString() ?? "127.0.0.1";
            }
            catch
            {
                return "127.0.0.1";
            }
        }

        public void Start(int port = 8765, bool usbOnly = false)
        {
            Stop();

            string bindIp = usbOnly ? "127.0.0.1" : GetLocalIPv4Address();
            FleckLog.Level = LogLevel.Warn;
            _server = new WebSocketServer($"ws://{bindIp}:{port}")
            {
                RestartAfterListenError = true
            };

            _server.Start(socket =>
            {
                socket.OnOpen = () =>
                {
                    string clientIp = socket.ConnectionInfo.ClientIpAddress;
                    bool isLoopback = clientIp == "127.0.0.1" || clientIp == "::1";

                    // Mod uyuşmuyorsa bağlantıyı anında kes
                    if (usbOnly && !isLoopback)
                    {
                        socket.Close();
                        return;
                    }
                    if (!usbOnly && isLoopback)
                    {
                        socket.Close();
                        return;
                    }

                    _clients[socket.ConnectionInfo.Id] = socket;
                    var endpoint = $"{clientIp}:{socket.ConnectionInfo.ClientPort}";
                    ClientConnected?.Invoke(endpoint);
                };

                socket.OnClose = () =>
                {
                    _clients.TryRemove(socket.ConnectionInfo.Id, out _);
                    var endpoint = $"{socket.ConnectionInfo.ClientIpAddress}:{socket.ConnectionInfo.ClientPort}";
                    ClientDisconnected?.Invoke(endpoint);
                };

                socket.OnMessage = msg =>
                {
                    if (!string.IsNullOrWhiteSpace(msg))
                        ControlMessageReceived?.Invoke(msg);
                };

                socket.OnBinary = bytes =>
                {
                    if (bytes is not { Length: > 1 }) return;

                    if (bytes[0] == 0x01)
                    {
                        AudioChunkReceived?.Invoke(bytes, 1, bytes.Length - 1);
                    }
                    else if (bytes[0] == 0x02)
                    {
                        var frameBytes = new byte[bytes.Length - 1];
                        Buffer.BlockCopy(bytes, 1, frameBytes, 0, frameBytes.Length);
                        VideoFrameReceived?.Invoke(frameBytes);
                    }
                };
            });
        }

        public void SendControlMessage(string message)
        {
            foreach (var client in _clients.Values)
            {
                try
                {
                    if (client.IsAvailable)
                        client.Send(message);
                }
                catch { }
            }
        }

        public void Stop()
        {
            foreach (var client in _clients.Values)
            {
                try { client.Close(); } catch { }
            }
            _clients.Clear();

            if (_server != null)
            {
                _server.Dispose();
                _server = null;
            }
        }

        public void Dispose() => Stop();
    }
}