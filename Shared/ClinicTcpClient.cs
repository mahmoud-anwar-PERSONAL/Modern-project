using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace DentalClinic.Shared.Networking
{
    internal enum ClientConnectionState
    {
        Disconnected,
        Connecting,
        Connected,
        Reconnecting
    }

    internal sealed class ClinicTcpClient : IDisposable
    {
        private readonly object _stateLock = new object();
        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);

        private TcpClient _tcpClient;
        private NetworkStream _stream;
        private CancellationTokenSource _receiveCts;
        private Task _receiveTask;
        private ClientConnectionState _state = ClientConnectionState.Disconnected;
        private bool _disposed;

        public string LastHost { get; private set; }
        public int LastPort { get; private set; }
        public string StationName { get; private set; } = "Clinic Station";

        public ClientConnectionState ConnectionState
        {
            get
            {
                lock (_stateLock)
                {
                    return _state;
                }
            }
        }

        public bool IsConnected
        {
            get
            {
                lock (_stateLock)
                {
                    return _state == ClientConnectionState.Connected &&
                           _tcpClient != null &&
                           _tcpClient.Connected &&
                           _stream != null;
                }
            }
        }

        public event EventHandler<ClientConnectionState> ConnectionStateChanged;
        public event EventHandler<ClinicMessage> MessageReceived;
        public event EventHandler<NetworkLogEventArgs> LogEvent;

        public static void ValidateEndpoint(string host, string portText, out string validatedHost, out int validatedPort)
        {
            if (string.IsNullOrWhiteSpace(host))
            {
                throw new ArgumentException("Server IP address or hostname cannot be empty.");
            }

            validatedHost = host.Trim();
            IPAddress parsedIp;
            if (!IPAddress.TryParse(validatedHost, out parsedIp))
            {
                if (Uri.CheckHostName(validatedHost) == UriHostNameType.Unknown)
                {
                    throw new ArgumentException("Please enter a valid IPv4/IPv6 address or hostname (for example 127.0.0.1).");
                }
            }

            if (string.IsNullOrWhiteSpace(portText) ||
                !int.TryParse(portText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out validatedPort) ||
                validatedPort < 1 ||
                validatedPort > 65535)
            {
                throw new ArgumentException("Port number must be an integer between 1 and 65535.");
            }
        }

        public async Task ConnectAsync(
            string host,
            int port,
            string stationName,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(host))
            {
                throw new ArgumentException("Server IP address or hostname is required.", "host");
            }
            if (port < 1 || port > 65535)
            {
                throw new ArgumentOutOfRangeException("port", "Port must be between 1 and 65535.");
            }

            lock (_stateLock)
            {
                if (_disposed)
                {
                    throw new ObjectDisposedException("ClinicTcpClient");
                }
                if (_state == ClientConnectionState.Connected || _state == ClientConnectionState.Connecting)
                {
                    throw new InvalidOperationException("Client is already connected or connecting.");
                }
                _state = ClientConnectionState.Connecting;
            }
            ConnectionStateChanged?.Invoke(this, ClientConnectionState.Connecting);

            string trimmedHost = host.Trim();
            string station = string.IsNullOrWhiteSpace(stationName) ? "Clinic Station" : stationName.Trim();
            LastHost = trimmedHost;
            LastPort = port;
            StationName = station;

            TcpClient client = new TcpClient();
            try
            {
                using (cancellationToken.Register(() =>
                {
                    try { client.Close(); } catch { }
                }))
                {
                    await client.ConnectAsync(trimmedHost, port).ConfigureAwait(false);
                }

                cancellationToken.ThrowIfCancellationRequested();

                NetworkStream stream = client.GetStream();
                CancellationTokenSource receiveCts = new CancellationTokenSource();

                lock (_stateLock)
                {
                    _tcpClient = client;
                    _stream = stream;
                    _receiveCts = receiveCts;
                    _state = ClientConnectionState.Connected;
                    _receiveTask = Task.Run(() => ReceiveLoopAsync(stream, receiveCts.Token), receiveCts.Token);
                }

                Log("Client Connected", string.Format(CultureInfo.InvariantCulture,
                    "Connected to Dental Clinic Server at {0}:{1} as '{2}'.",
                    trimmedHost, port, station));
                ConnectionStateChanged?.Invoke(this, ClientConnectionState.Connected);

                ClinicMessage register = ClinicMessage.Create(ClinicMessageTypes.Register, station);
                register.Message = "Station registration";
                await SendAsync(register, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { client.Close(); } catch { }
                SetDisconnectedState("Connection Failed", "Connection attempt was cancelled.");
                throw;
            }
            catch (SocketException ex)
            {
                try { client.Close(); } catch { }
                string detail = ex.SocketErrorCode == SocketError.ConnectionRefused
                    ? string.Format(CultureInfo.InvariantCulture,
                        "Server unavailable at {0}:{1} (connection refused).", trimmedHost, port)
                    : ex.Message;
                SetDisconnectedState("Connection Failed", detail);
                throw new IOException(detail, ex);
            }
            catch (Exception ex)
            {
                try { client.Close(); } catch { }
                SetDisconnectedState("Connection Failed", ex.Message);
                throw;
            }
        }

        public async Task ReconnectAsync(
            string host,
            int port,
            string stationName,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            await DisconnectAsync().ConfigureAwait(false);

            lock (_stateLock)
            {
                if (_disposed)
                {
                    throw new ObjectDisposedException("ClinicTcpClient");
                }
                _state = ClientConnectionState.Reconnecting;
            }
            ConnectionStateChanged?.Invoke(this, ClientConnectionState.Reconnecting);

            await ConnectAsync(host, port, stationName, cancellationToken).ConfigureAwait(false);
        }

        public async Task SendAsync(
            ClinicMessage message,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (message == null)
            {
                throw new ArgumentNullException("message");
            }

            NetworkStream stream;
            lock (_stateLock)
            {
                if (_state != ClientConnectionState.Connected || _tcpClient == null || !_tcpClient.Connected || _stream == null)
                {
                    throw new InvalidOperationException("Cannot send request while disconnected from the server.");
                }
                stream = _stream;
            }

            if (string.IsNullOrWhiteSpace(message.Sender))
            {
                message.Sender = StationName;
            }

            try
            {
                await ClinicTcpFraming.SendMessageAsync(stream, message, _sendLock, cancellationToken).ConfigureAwait(false);

                Log("Message Sent", string.Format(CultureInfo.InvariantCulture,
                    "{0} {1}",
                    message.Type,
                    string.IsNullOrWhiteSpace(message.Message) ? "" : "- " + message.Message));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (ex is IOException || ex is SocketException || ex is ObjectDisposedException)
            {
                Log("Network Error", "Send failed: " + ex.Message);
                await DisconnectInternalAsync("Connection lost while sending data.").ConfigureAwait(false);
                throw new IOException("Send failed: " + ex.Message, ex);
            }
        }

        public Task DisconnectAsync()
        {
            return DisconnectInternalAsync("Disconnected by client.");
        }

        private async Task DisconnectInternalAsync(string reason)
        {
            TcpClient client;
            NetworkStream stream;
            CancellationTokenSource receiveCts;
            Task receiveTask;
            bool wasConnected;

            lock (_stateLock)
            {
                wasConnected = _state != ClientConnectionState.Disconnected || _tcpClient != null;
                _state = ClientConnectionState.Disconnected;
                client = _tcpClient;
                _tcpClient = null;
                stream = _stream;
                _stream = null;
                receiveCts = _receiveCts;
                _receiveCts = null;
                receiveTask = _receiveTask;
                _receiveTask = null;
            }

            try { receiveCts?.Cancel(); } catch (ObjectDisposedException) { }
            try { stream?.Close(); } catch { }
            try { client?.Close(); } catch { }

            if (receiveTask != null && Task.CurrentId != receiveTask.Id)
            {
                try
                {
                    await Task.WhenAny(receiveTask, Task.Delay(1500)).ConfigureAwait(false);
                }
                catch
                {
                }
            }

            try { receiveCts?.Dispose(); } catch { }

            if (wasConnected)
            {
                Log("Client Disconnected", reason);
                ConnectionStateChanged?.Invoke(this, ClientConnectionState.Disconnected);
            }
        }

        private async Task ReceiveLoopAsync(NetworkStream stream, CancellationToken token)
        {
            string disconnectReason = null;
            string disconnectCategory = "Client Disconnected";

            try
            {
                while (!token.IsCancellationRequested)
                {
                    ClinicMessage incoming = await ClinicTcpFraming.ReadMessageAsync(stream, token).ConfigureAwait(false);
                    if (incoming == null)
                    {
                        disconnectReason = "Server closed the connection.";
                        break;
                    }

                    Log("Message Received", string.Format(CultureInfo.InvariantCulture,
                        "{0} {1}",
                        incoming.Type,
                        string.IsNullOrWhiteSpace(incoming.Message) ? "" : "- " + incoming.Message));

                    MessageReceived?.Invoke(this, incoming);
                }
            }
            catch (OperationCanceledException)
            {
                // Normal disconnect.
            }
            catch (IOException ex)
            {
                if (!token.IsCancellationRequested)
                {
                    disconnectCategory = "Network Error";
                    disconnectReason = "Connection lost: " + ex.Message;
                }
            }
            catch (SocketException ex)
            {
                if (!token.IsCancellationRequested)
                {
                    disconnectCategory = "Network Error";
                    disconnectReason = "Socket error: " + ex.Message;
                }
            }
            catch (ObjectDisposedException)
            {
                // Disposed during disconnect.
            }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested)
                {
                    disconnectCategory = "Network Error";
                    disconnectReason = "Receive error: " + ex.Message;
                }
            }

            if (disconnectReason != null)
            {
                CleanupAfterRemoteDisconnect(disconnectCategory, disconnectReason);
            }
        }

        private void CleanupAfterRemoteDisconnect(string category, string reason)
        {
            TcpClient client;
            NetworkStream stream;
            CancellationTokenSource receiveCts;
            bool changed;

            lock (_stateLock)
            {
                changed = _state != ClientConnectionState.Disconnected;
                _state = ClientConnectionState.Disconnected;
                client = _tcpClient;
                _tcpClient = null;
                stream = _stream;
                _stream = null;
                receiveCts = _receiveCts;
                _receiveCts = null;
                _receiveTask = null;
            }

            try { receiveCts?.Cancel(); } catch { }
            try { stream?.Close(); } catch { }
            try { client?.Close(); } catch { }
            try { receiveCts?.Dispose(); } catch { }

            if (changed)
            {
                Log(category, reason);
                ConnectionStateChanged?.Invoke(this, ClientConnectionState.Disconnected);
            }
        }

        private void SetDisconnectedState(string category, string message)
        {
            lock (_stateLock)
            {
                _state = ClientConnectionState.Disconnected;
                _tcpClient = null;
                _stream = null;
                _receiveCts = null;
                _receiveTask = null;
            }
            Log(category, message);
            ConnectionStateChanged?.Invoke(this, ClientConnectionState.Disconnected);
        }

        private void Log(string category, string message)
        {
            LogEvent?.Invoke(this, new NetworkLogEventArgs
            {
                Timestamp = DateTime.Now,
                Category = category,
                Message = message
            });
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;

            try { _receiveCts?.Cancel(); } catch { }
            try { _stream?.Close(); } catch { }
            try { _tcpClient?.Close(); } catch { }
            try { _receiveCts?.Dispose(); } catch { }
            try { _sendLock.Dispose(); } catch { }
        }
    }
}
