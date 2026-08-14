using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace ChatServer
{
    public class ChatService
    {
        // Stats
        private int _totalMessages = 0;
        private readonly DateTime _startTime = DateTime.UtcNow;

        // Clients list
        private readonly ConcurrentDictionary<string, TcpClient> _tcpClients = new();
        private readonly ConcurrentDictionary<string, IPEndPoint> _udpClients = new(); 

        // ==== Homework 1 & 2: TCP Server for broadcasting messages ====
        public async Task StartTcpServerAsync()
        {
            var tcpListener = new TcpListener(IPAddress.Any, 5000);
            tcpListener.Start();
            Console.WriteLine("TCP Server started on port 5000");

            while (true)
            {
                try
                {
                    var client = await tcpListener.AcceptTcpClientAsync();
                    var endpoint = client.Client.RemoteEndPoint?.ToString() ?? Guid.NewGuid().ToString();
                    _tcpClients.TryAdd(endpoint, client);
                    
                    _ = Task.Run(() => HandleTcpClientAsync(client, endpoint));
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"TCP Accept Error: {ex.Message}");
                }
            }
        }

        private async Task HandleTcpClientAsync(TcpClient client, string endpoint)
        {
            using var stream = client.GetStream();
            var buffer = new byte[4096];

            try
            {
                while (client.Connected)
                {
                    int bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length);
                    if (bytesRead == 0) break; // Disconnected

                    string message = Encoding.UTF8.GetString(buffer, 0, bytesRead);
                    Console.WriteLine($"TCP Received from {endpoint}: {message}");
                    Interlocked.Increment(ref _totalMessages);

                    // Broadcast to all other TCP clients
                    await BroadcastTcpMessageAsync(message, endpoint);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"TCP Client {endpoint} error: {ex.Message}");
            }
            finally
            {
                _tcpClients.TryRemove(endpoint, out _);
                client.Close();
                Console.WriteLine($"TCP Client {endpoint} disconnected");
            }
        }

        private async Task BroadcastTcpMessageAsync(string message, string senderEndpoint)
        {
            var data = Encoding.UTF8.GetBytes(message);
            foreach (var kvp in _tcpClients)
            {
                if (kvp.Key != senderEndpoint) // Do not send back to sender (Homework 2 requirement)
                {
                    try
                    {
                        var stream = kvp.Value.GetStream();
                        await stream.WriteAsync(data, 0, data.Length);
                    }
                    catch
                    {
                        // Ignore write errors
                    }
                }
            }
        }

        // ==== Homework 3: UDP Server for notifications ====
        public async Task StartUdpServerAsync()
        {
            using var udpClient = new UdpClient(5001);
            Console.WriteLine("UDP Server started on port 5001");

            while (true)
            {
                try
                {
                    var result = await udpClient.ReceiveAsync();
                    string message = Encoding.UTF8.GetString(result.Buffer);
                    Console.WriteLine($"UDP Received from {result.RemoteEndPoint}: {message}");

                    var parts = message.Split(':', 2);
                    if (parts.Length == 2)
                    {
                        string action = parts[0];
                        string name = parts[1];
                        string endpointStr = result.RemoteEndPoint.ToString();
                        string notification = "";

                        if (action == "CONNECT")
                        {
                            notification = $"{name} ONLINE";
                            _udpClients.TryAdd(endpointStr, result.RemoteEndPoint);
                        }
                        else if (action == "DISCONNECT")
                        {
                            notification = $"{name} OFFLINE";
                            _udpClients.TryRemove(endpointStr, out _);
                        }

                        if (!string.IsNullOrEmpty(notification))
                        {
                            // Broadcast notification to all known UDP clients EXCEPT sender
                            await BroadcastUdpMessageAsync(udpClient, notification, endpointStr);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"UDP Error: {ex.Message}");
                }
            }
        }

        private async Task BroadcastUdpMessageAsync(UdpClient udpClient, string message, string senderEndpointStr)
        {
            var data = Encoding.UTF8.GetBytes(message);
            foreach (var kvp in _udpClients)
            {
                if (kvp.Key != senderEndpointStr)
                {
                    try
                    {
                        await udpClient.SendAsync(data, data.Length, kvp.Value);
                    }
                    catch
                    {
                        // Ignore
                    }
                }
            }
        }

        // ==== Homework 4: HTTP Stats ====
        public int GetOnlineUsersCount() => _udpClients.Count;
        public int GetTotalMessagesCount() => _totalMessages;
        public TimeSpan GetUptime() => DateTime.UtcNow - _startTime;
    }
}
