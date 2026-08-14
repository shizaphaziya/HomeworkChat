using System;
using System.Collections.ObjectModel;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace ChatClient
{
    public partial class MainWindow : Window
    {
        // Homework 1 & 2: TCP Client
        private TcpClient? _tcpClient;
        private NetworkStream? _tcpStream;

        // Homework 3: UDP Client
        private UdpClient? _udpClient;

        // Homework 4: HTTP Client
        private readonly HttpClient _httpClient = new HttpClient();

        private string? _userName;
        private bool _isConnected = false;
        private int _onlineCount = 0;

        private const string ServerIp = "127.0.0.1";
        private const int TcpPort = 5000;
        private const int UdpPort = 5001;
        private const string HttpApiUrl = "http://127.0.0.1:5236/api/stats";

        private readonly ObservableCollection<string> _chatMessages = new ObservableCollection<string>();
        private readonly DispatcherTimer _timer = new DispatcherTimer();

        public MainWindow()
        {
            InitializeComponent();
            
            ChatListBox.ItemsSource = _chatMessages;

            // Poll for online count every 5 seconds (Homework 4 logic used to update UI)
            _timer.Interval = TimeSpan.FromSeconds(5);
            _timer.Tick += async (s, e) => {
                if (_isConnected)
                {
                    await UpdateOnlineCountAsync();
                }
            };
            _timer.Start();
        }

        private async void ConnectButton_Click(object? sender, RoutedEventArgs e)
        {
            if (_isConnected) return;
            if (string.IsNullOrWhiteSpace(NameTextBox.Text))
            {
                AddMessageToChat("System", "Please enter a nickname.");
                return;
            }

            _userName = NameTextBox.Text;
            
            try
            {
                // Connect TCP
                _tcpClient = new TcpClient();
                await _tcpClient.ConnectAsync(ServerIp, TcpPort);
                _tcpStream = _tcpClient.GetStream();
                _isConnected = true;
                
                NameTextBox.IsEnabled = false;
                ConnectButton.IsEnabled = false;
                
                // Start listening for TCP messages (Homework 1 & 2)
                _ = Task.Run(ReceiveTcpMessagesAsync);

                // Connect UDP and send CONNECT notification (Homework 3)
                _udpClient = new UdpClient();
                _udpClient.Connect(ServerIp, UdpPort);
                await SendUdpNotificationAsync($"CONNECT:{_userName}");
                
                // Start listening for UDP notifications (Homework 3)
                _ = Task.Run(ReceiveUdpNotificationsAsync);

                AddMessageToChat("System", "Connected to server.");
                await UpdateOnlineCountAsync();
            }
            catch (Exception ex)
            {
                AddMessageToChat("System", $"Connection error: {ex.Message}");
            }
        }

        private async void SendButton_Click(object? sender, RoutedEventArgs e)
        {
            await SendMessageAsync();
        }

        private async void MessageTextBox_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                await SendMessageAsync();
            }
        }

        // ==== Homework 1 & 2: TCP Messaging ====
        private async Task SendMessageAsync()
        {
            if (!_isConnected || _tcpStream == null || string.IsNullOrWhiteSpace(MessageTextBox.Text)) return;

            string message = $"{_userName}: {MessageTextBox.Text}";
            byte[] data = Encoding.UTF8.GetBytes(message);

            try
            {
                await _tcpStream.WriteAsync(data, 0, data.Length);
                AddMessageToChat(_userName ?? "Me", MessageTextBox.Text);
                MessageTextBox.Clear();
            }
            catch (Exception ex)
            {
                AddMessageToChat("System", $"Send error: {ex.Message}");
            }
        }

        private async Task ReceiveTcpMessagesAsync()
        {
            var buffer = new byte[4096];
            try
            {
                while (_isConnected && _tcpClient != null && _tcpClient.Connected && _tcpStream != null)
                {
                    int bytesRead = await _tcpStream.ReadAsync(buffer, 0, buffer.Length);
                    if (bytesRead == 0) break;

                    string message = Encoding.UTF8.GetString(buffer, 0, bytesRead);
                    await Dispatcher.UIThread.InvokeAsync(() => AddMessageToChatRaw(message));
                }
            }
            catch
            {
                if (_isConnected)
                {
                    await Dispatcher.UIThread.InvokeAsync(() => AddMessageToChat("System", "Disconnected from server (TCP)."));
                }
            }
        }

        // ==== Homework 3: UDP Notifications ====
        private async Task SendUdpNotificationAsync(string message)
        {
            if (_udpClient == null) return;
            byte[] data = Encoding.UTF8.GetBytes(message);
            await _udpClient.SendAsync(data, data.Length);
        }

        private async Task ReceiveUdpNotificationsAsync()
        {
            try
            {
                while (_isConnected && _udpClient != null)
                {
                    var result = await _udpClient.ReceiveAsync();
                    string message = Encoding.UTF8.GetString(result.Buffer);
                    await Dispatcher.UIThread.InvokeAsync(() => AddMessageToChatRaw($"[NOTIFICATION] {message}"));
                }
            }
            catch
            {
                // Ignoring errors on disconnect
            }
        }

        // ==== Homework 4: HTTP Weather & Stats ====
        private async void WeatherButton_Click(object? sender, RoutedEventArgs e)
        {
            if (!_isConnected) return;
            try
            {
                // Simple weather from open-meteo (Moscow coordinates for example)
                string url = "https://api.open-meteo.com/v1/forecast?latitude=55.75&longitude=37.61&current_weather=true";
                string json = await _httpClient.GetStringAsync(url);
                using JsonDocument doc = JsonDocument.Parse(json);
                var current = doc.RootElement.GetProperty("current_weather");
                double temp = current.GetProperty("temperature").GetDouble();
                
                string weatherMsg = $"Moscow Weather: {temp}°C";
                MessageTextBox.Text = weatherMsg;
                await SendMessageAsync();
            }
            catch (Exception ex)
            {
                AddMessageToChat("System", $"Weather fetch error: {ex.Message}");
            }
        }

        private async void StatsButton_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                string json = await _httpClient.GetStringAsync(HttpApiUrl);
                using JsonDocument doc = JsonDocument.Parse(json);
                int users = doc.RootElement.GetProperty("onlineUsers").GetInt32();
                int msgs = doc.RootElement.GetProperty("totalMessages").GetInt32();
                
                AddMessageToChat("System", $"Server Stats -> Online Users: {users}, Total Messages: {msgs}");
            }
            catch (Exception ex)
            {
                AddMessageToChat("System", $"Stats fetch error: {ex.Message}");
            }
        }

        private async Task UpdateOnlineCountAsync()
        {
            try
            {
                string json = await _httpClient.GetStringAsync(HttpApiUrl + "/users");
                using JsonDocument doc = JsonDocument.Parse(json);
                _onlineCount = doc.RootElement.GetProperty("onlineUsers").GetInt32();
                OnlineCountTextBlock.Text = $"Online: {_onlineCount}";
            }
            catch
            {
                // Ignore error, maybe server is unreachable temporarily
            }
        }

        // Helpers
        private void AddMessageToChat(string sender, string message)
        {
            AddMessageToChatRaw($"{sender}: {message}");
        }

        private void AddMessageToChatRaw(string text)
        {
            _chatMessages.Add(text);
            ChatScrollViewer.ScrollToEnd();
        }

        protected override async void OnClosing(WindowClosingEventArgs e)
        {
            base.OnClosing(e);
            if (_isConnected)
            {
                _isConnected = false;
                await SendUdpNotificationAsync($"DISCONNECT:{_userName}");
                _tcpClient?.Close();
                _udpClient?.Close();
            }
        }
    }
}
