using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace DentalClinic.Shared.Networking
{
    internal sealed class ConnectedClientInfo
    {
        public string ClientId { get; set; }
        public string StationName { get; set; }
        public string RemoteEndPoint { get; set; }
        public DateTime ConnectedAt { get; set; }
        public DateTime LastActivity { get; set; }
        public int MessagesReceived { get; set; }
        public int MessagesSent { get; set; }
    }

    internal sealed class PendingBookingRequest
    {
        public string RequestId { get; set; }
        public string ClientId { get; set; }
        public string StationName { get; set; }
        public int PatientId { get; set; }
        public int DoctorId { get; set; }
        public int TreatmentId { get; set; }
        public DateTime AppointmentDate { get; set; }
        public TimeSpan AppointmentTime { get; set; }
        public string Status { get; set; }
        public string Notes { get; set; }
        public DateTime ReceivedAt { get; set; }
    }

    internal sealed class ClinicTcpServer : IDisposable
    {
        private sealed class ClientSession : IDisposable
        {
            public string ClientId;
            public string StationName;
            public string RemoteEndPoint;
            public DateTime ConnectedAt;
            public DateTime LastActivity;
            public int MessagesReceived;
            public int MessagesSent;
            public TcpClient Client;
            public NetworkStream Stream;
            public SemaphoreSlim WriteLock = new SemaphoreSlim(1, 1);
            public CancellationTokenSource ClientCts = new CancellationTokenSource();

            public void Dispose()
            {
                try { ClientCts.Cancel(); } catch (ObjectDisposedException) { }
                try { Stream?.Close(); } catch { }
                try { Client?.Close(); } catch { }
                try { ClientCts.Dispose(); } catch { }
                try { WriteLock.Dispose(); } catch { }
            }
        }

        private readonly object _lifecycleLock = new object();
        private readonly object _clientsLock = new object();
        private readonly object _requestsLock = new object();

        private readonly Dictionary<string, ClientSession> _clients =
            new Dictionary<string, ClientSession>(StringComparer.Ordinal);
        private readonly List<Task> _clientTasks = new List<Task>();
        private readonly Dictionary<string, PendingBookingRequest> _pendingRequests =
            new Dictionary<string, PendingBookingRequest>(StringComparer.Ordinal);

        private TcpListener _listener;
        private CancellationTokenSource _serverCts;
        private Task _acceptLoopTask;
        private int _nextClientNumber;
        private bool _isRunning;
        private bool _disposed;

        public bool IsRunning
        {
            get
            {
                lock (_lifecycleLock)
                {
                    return _isRunning;
                }
            }
        }

        public int Port { get; private set; }
        public bool AutoApproveBookings { get; set; } = true;

        public event EventHandler<NetworkLogEventArgs> LogEvent;
        public event EventHandler<bool> StatusChanged;
        public event EventHandler ClientsChanged;
        public event EventHandler PendingRequestsChanged;

        public int ConnectedClientCount
        {
            get
            {
                lock (_clientsLock)
                {
                    return _clients.Count;
                }
            }
        }

        public List<ConnectedClientInfo> GetConnectedClientsSnapshot()
        {
            lock (_clientsLock)
            {
                return _clients.Values
                    .OrderBy(c => c.ConnectedAt)
                    .Select(c => new ConnectedClientInfo
                    {
                        ClientId = c.ClientId,
                        StationName = c.StationName,
                        RemoteEndPoint = c.RemoteEndPoint,
                        ConnectedAt = c.ConnectedAt,
                        LastActivity = c.LastActivity,
                        MessagesReceived = c.MessagesReceived,
                        MessagesSent = c.MessagesSent
                    })
                    .ToList();
            }
        }

        public List<PendingBookingRequest> GetPendingRequestsSnapshot()
        {
            lock (_requestsLock)
            {
                return _pendingRequests.Values
                    .OrderBy(r => r.ReceivedAt)
                    .ToList();
            }
        }

        public void Start(int port)
        {
            if (port < 1 || port > 65535)
            {
                throw new ArgumentOutOfRangeException("port", "Port number must be between 1 and 65535.");
            }

            lock (_lifecycleLock)
            {
                if (_disposed)
                {
                    throw new ObjectDisposedException("ClinicTcpServer");
                }
                if (_isRunning)
                {
                    throw new InvalidOperationException("The TCP server is already running.");
                }

                TcpListener listener = new TcpListener(IPAddress.Any, port);
                try
                {
                    listener.Start();
                }
                catch (SocketException ex)
                {
                    try { listener.Stop(); } catch { }
                    string reason = ex.SocketErrorCode == SocketError.AddressAlreadyInUse
                        ? string.Format(CultureInfo.InvariantCulture, "Port {0} is already in use by another process.", port)
                        : ex.Message;
                    Log("Network Error", "Failed to start server on port " + port + ": " + reason);
                    throw new InvalidOperationException("Could not start server on port " + port + ". " + reason, ex);
                }

                _listener = listener;
                Port = port;
                _serverCts = new CancellationTokenSource();
                _isRunning = true;

                CancellationToken token = _serverCts.Token;
                _acceptLoopTask = Task.Run(() => AcceptLoopAsync(listener, token), token);
            }

            Log("Server Started", string.Format(CultureInfo.InvariantCulture,
                "Listening for Dental Clinic clients on 0.0.0.0:{0} (localhost/127.0.0.1).", port));
            StatusChanged?.Invoke(this, true);
        }

        public async Task StopAsync()
        {
            TcpListener listener;
            CancellationTokenSource cts;
            Task acceptTask;
            List<ClientSession> sessions;
            List<Task> clientTasks;

            lock (_lifecycleLock)
            {
                if (!_isRunning)
                {
                    return;
                }

                _isRunning = false;
                listener = _listener;
                _listener = null;
                cts = _serverCts;
                _serverCts = null;
                acceptTask = _acceptLoopTask;
                _acceptLoopTask = null;
            }

            try
            {
                cts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            try
            {
                listener?.Stop();
            }
            catch (SocketException)
            {
            }

            lock (_clientsLock)
            {
                sessions = _clients.Values.ToList();
                _clients.Clear();
                clientTasks = _clientTasks.ToList();
            }

            foreach (ClientSession session in sessions)
            {
                session.Dispose();
            }

            lock (_requestsLock)
            {
                _pendingRequests.Clear();
            }

            List<Task> allWait = new List<Task>();
            if (acceptTask != null) allWait.Add(acceptTask);
            allWait.AddRange(clientTasks);

            if (allWait.Count > 0)
            {
                try
                {
                    Task completed = await Task.WhenAny(Task.WhenAll(allWait), Task.Delay(2000)).ConfigureAwait(false);
                    _ = completed;
                }
                catch
                {
                    // Shutdown errors already logged per loop.
                }
            }

            try { cts?.Dispose(); } catch { }

            ClientsChanged?.Invoke(this, EventArgs.Empty);
            PendingRequestsChanged?.Invoke(this, EventArgs.Empty);
            Log("Server Stopped", string.Format(CultureInfo.InvariantCulture,
                "Stopped listening on port {0}.", Port));
            StatusChanged?.Invoke(this, false);
        }

        private async Task AcceptLoopAsync(TcpListener listener, CancellationToken serverToken)
        {
            while (!serverToken.IsCancellationRequested)
            {
                TcpClient tcpClient = null;
                try
                {
                    tcpClient = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    if (serverToken.IsCancellationRequested)
                    {
                        tcpClient.Close();
                        break;
                    }

                    int num = Interlocked.Increment(ref _nextClientNumber);
                    string clientId = "C" + num.ToString("D3", CultureInfo.InvariantCulture);
                    string endpoint = tcpClient.Client?.RemoteEndPoint != null
                        ? tcpClient.Client.RemoteEndPoint.ToString()
                        : "unknown";

                    ClientSession session = new ClientSession
                    {
                        ClientId = clientId,
                        StationName = "Station-" + clientId,
                        RemoteEndPoint = endpoint,
                        ConnectedAt = DateTime.Now,
                        LastActivity = DateTime.Now,
                        Client = tcpClient,
                        Stream = tcpClient.GetStream()
                    };

                    lock (_clientsLock)
                    {
                        _clients[clientId] = session;
                    }

                    Log("Client Connected", string.Format(CultureInfo.InvariantCulture,
                        "{0} connected from {1}. Active clients: {2}.",
                        clientId, endpoint, ConnectedClientCount));
                    ClientsChanged?.Invoke(this, EventArgs.Empty);

                    Task handlerTask = Task.Run(() => HandleClientAsync(session, serverToken), serverToken);
                    lock (_clientsLock)
                    {
                        _clientTasks.Add(handlerTask);
                    }
                    _ = handlerTask.ContinueWith(t =>
                    {
                        lock (_clientsLock)
                        {
                            _clientTasks.Remove(handlerTask);
                        }
                    }, TaskScheduler.Default);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (SocketException ex)
                {
                    if (serverToken.IsCancellationRequested || !_isRunning)
                    {
                        break;
                    }
                    Log("Network Error", "Accept error: " + ex.Message);
                    await Task.Delay(150, serverToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (serverToken.IsCancellationRequested)
                    {
                        break;
                    }
                    Log("Network Error", "Unexpected accept error: " + ex.Message);
                    try { tcpClient?.Close(); } catch { }
                }
            }
        }

        private async Task HandleClientAsync(ClientSession session, CancellationToken serverToken)
        {
            using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
                serverToken, session.ClientCts.Token))
            {
                CancellationToken token = linked.Token;
                try
                {
                    while (!token.IsCancellationRequested)
                    {
                        ClinicMessage request = await ClinicTcpFraming.ReadMessageAsync(session.Stream, token).ConfigureAwait(false);
                        if (request == null)
                        {
                            break; // Clean disconnect by client.
                        }

                        lock (_clientsLock)
                        {
                            session.LastActivity = DateTime.Now;
                            session.MessagesReceived++;
                        }

                        Log("Message Received", string.Format(CultureInfo.InvariantCulture,
                            "From {0} ({1}): {2} {3}",
                            session.ClientId,
                            session.StationName,
                            request.Type,
                            string.IsNullOrWhiteSpace(request.Message) ? "" : "- " + request.Message));

                        ClientsChanged?.Invoke(this, EventArgs.Empty);

                        await ProcessClientRequestAsync(session, request, token).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Graceful shutdown.
                }
                catch (IOException ex)
                {
                    if (!token.IsCancellationRequested)
                    {
                        Log("Network Error", string.Format(CultureInfo.InvariantCulture,
                            "Connection I/O lost for {0} ({1}): {2}",
                            session.ClientId, session.StationName, ex.Message));
                    }
                }
                catch (SocketException ex)
                {
                    if (!token.IsCancellationRequested)
                    {
                        Log("Network Error", string.Format(CultureInfo.InvariantCulture,
                            "Socket error for {0} ({1}): {2}",
                            session.ClientId, session.StationName, ex.Message));
                    }
                }
                catch (ObjectDisposedException)
                {
                    // Disposed during shutdown.
                }
                catch (Exception ex)
                {
                    Log("Network Error", string.Format(CultureInfo.InvariantCulture,
                        "Error handling {0} ({1}): {2}",
                        session.ClientId, session.StationName, ex.Message));
                }
                finally
                {
                    bool removed;
                    lock (_clientsLock)
                    {
                        removed = _clients.Remove(session.ClientId);
                    }

                    session.Dispose();

                    if (removed)
                    {
                        Log("Client Disconnected", string.Format(CultureInfo.InvariantCulture,
                            "{0} ({1}) disconnected. Active clients: {2}.",
                            session.ClientId, session.StationName, ConnectedClientCount));
                        ClientsChanged?.Invoke(this, EventArgs.Empty);
                    }
                }
            }
        }

        private async Task ProcessClientRequestAsync(ClientSession session, ClinicMessage request, CancellationToken token)
        {
            string type = (request.Type ?? "").Trim().ToUpperInvariant();

            try
            {
                switch (type)
                {
                    case ClinicMessageTypes.Register:
                        {
                            string station = string.IsNullOrWhiteSpace(request.Sender)
                                ? session.StationName
                                : request.Sender.Trim();

                            lock (_clientsLock)
                            {
                                session.StationName = station;
                                session.LastActivity = DateTime.Now;
                            }
                            ClientsChanged?.Invoke(this, EventArgs.Empty);

                            ClinicMessage ack = ClinicMessage.Create(ClinicMessageTypes.RegisterAck, "ClinicServer");
                            ack.RequestId = request.RequestId;
                            ack.Success = true;
                            ack.Title = "Connected to Dental Clinic Server";
                            ack.Message = string.Format(CultureInfo.InvariantCulture,
                                "Registered as '{0}' ({1}). Connected stations: {2}.",
                                station, session.ClientId, ConnectedClientCount);

                            await SendToSessionAsync(session, ack, token).ConfigureAwait(false);
                            break;
                        }

                    case ClinicMessageTypes.GetCatalog:
                        {
                            Task<DataTable> pTask = SqlClinicStore.GetPatientsAsync(token);
                            Task<DataTable> dTask = SqlClinicStore.GetDoctorsAsync(token);
                            Task<DataTable> tTask = SqlClinicStore.GetTreatmentsAsync(token);
                            await Task.WhenAll(pTask, dTask, tTask).ConfigureAwait(false);

                            ClinicMessage response = ClinicMessage.Create(ClinicMessageTypes.CatalogData, "ClinicServer");
                            response.RequestId = request.RequestId;
                            response.Success = true;
                            response.Patients = pTask.Result.Rows.Cast<DataRow>()
                                .Select(r => new CatalogEntryDto
                                {
                                    Id = Convert.ToInt32(r["PatientId"], CultureInfo.InvariantCulture),
                                    Code = Convert.ToString(r["PatientCode"], CultureInfo.InvariantCulture),
                                    Name = Convert.ToString(r["FullName"], CultureInfo.InvariantCulture),
                                    Extra = Convert.ToString(r["Status"], CultureInfo.InvariantCulture)
                                }).ToList();
                            response.Doctors = dTask.Result.Rows.Cast<DataRow>()
                                .Select(r => new CatalogEntryDto
                                {
                                    Id = Convert.ToInt32(r["DoctorId"], CultureInfo.InvariantCulture),
                                    Code = Convert.ToString(r["DoctorCode"], CultureInfo.InvariantCulture),
                                    Name = Convert.ToString(r["FullName"], CultureInfo.InvariantCulture),
                                    Extra = Convert.ToString(r["SpecializationName"], CultureInfo.InvariantCulture)
                                }).ToList();
                            response.Treatments = tTask.Result.Rows.Cast<DataRow>()
                                .Select(r => new CatalogEntryDto
                                {
                                    Id = Convert.ToInt32(r["TreatmentId"], CultureInfo.InvariantCulture),
                                    Code = Convert.ToString(r["TreatmentCode"], CultureInfo.InvariantCulture),
                                    Name = Convert.ToString(r["Name"], CultureInfo.InvariantCulture),
                                    Extra = Convert.ToDecimal(r["Price"], CultureInfo.InvariantCulture).ToString("0.00", CultureInfo.InvariantCulture)
                                }).ToList();
                            response.Message = string.Format(CultureInfo.InvariantCulture,
                                "Catalog synced: {0} patients, {1} doctors, {2} treatments.",
                                response.Patients.Count, response.Doctors.Count, response.Treatments.Count);

                            await SendToSessionAsync(session, response, token).ConfigureAwait(false);
                            break;
                        }

                    case ClinicMessageTypes.GetAppointments:
                        {
                            DataTable table;
                            DateTime filterDate;
                            if (!string.IsNullOrWhiteSpace(request.Date) &&
                                DateTime.TryParseExact(request.Date.Trim(), "yyyy-MM-dd",
                                    CultureInfo.InvariantCulture, DateTimeStyles.None, out filterDate))
                            {
                                string status = string.IsNullOrWhiteSpace(request.Status) ? null : request.Status.Trim();
                                table = await SqlClinicStore.GetAppointmentsByDateStatusAsync(filterDate, status, token).ConfigureAwait(false);
                            }
                            else
                            {
                                table = await SqlClinicStore.GetAppointmentsAsync(token).ConfigureAwait(false);
                            }

                            ClinicMessage response = ClinicMessage.Create(ClinicMessageTypes.AppointmentsData, "ClinicServer");
                            response.RequestId = request.RequestId;
                            response.Success = true;
                            response.Appointments = table.Rows.Cast<DataRow>().Select(ToAppointmentDto).ToList();
                            response.Message = string.Format(CultureInfo.InvariantCulture,
                                "Loaded {0} appointment(s) from DentalClinicDB_CS312.", response.Appointments.Count);

                            await SendToSessionAsync(session, response, token).ConfigureAwait(false);
                            break;
                        }

                    case ClinicMessageTypes.CheckSlot:
                        {
                            DateTime date;
                            TimeSpan time;
                            if (request.DoctorId <= 0 ||
                                !TryParseDateAndTime(request.Date, request.Time, out date, out time))
                            {
                                await SendErrorAsync(session, request.RequestId,
                                    "Valid DoctorId, Date (yyyy-MM-dd), and Time (HH:mm) are required.", token).ConfigureAwait(false);
                                return;
                            }

                            bool exists = await SqlClinicStore.AppointmentSlotExistsAsync(
                                request.DoctorId, date, time, null, token).ConfigureAwait(false);

                            ClinicMessage response = ClinicMessage.Create(ClinicMessageTypes.SlotResult, "ClinicServer");
                            response.RequestId = request.RequestId;
                            response.Success = true;
                            response.DoctorId = request.DoctorId;
                            response.Date = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                            response.Time = DateTime.Today.Add(time).ToString("HH:mm", CultureInfo.InvariantCulture);
                            response.SlotAvailable = !exists;
                            response.Message = exists
                                ? "Slot is OCCUPIED: doctor already has a non-cancelled appointment."
                                : "Slot is AVAILABLE for booking.";

                            await SendToSessionAsync(session, response, token).ConfigureAwait(false);
                            break;
                        }

                    case ClinicMessageTypes.BookRequest:
                        {
                            await HandleBookRequestAsync(session, request, token).ConfigureAwait(false);
                            break;
                        }

                    case ClinicMessageTypes.UpdateStatus:
                        {
                            if (string.IsNullOrWhiteSpace(request.AppointmentCode) || string.IsNullOrWhiteSpace(request.Status))
                            {
                                await SendErrorAsync(session, request.RequestId,
                                    "AppointmentCode and Status are required.", token).ConfigureAwait(false);
                                return;
                            }

                            AppointmentRecordResult updated = await SqlClinicStore.UpdateAppointmentStatusByCodeAsync(
                                request.AppointmentCode, request.Status, token).ConfigureAwait(false);

                            ClinicMessage response = ClinicMessage.Create(ClinicMessageTypes.StatusUpdated, "ClinicServer");
                            response.RequestId = request.RequestId;
                            response.Success = true;
                            response.AppointmentCode = updated.AppointmentCode;
                            response.Status = updated.Status;
                            response.Appointments = new List<AppointmentDto> { ToAppointmentDto(updated) };
                            response.Message = string.Format(CultureInfo.InvariantCulture,
                                "Appointment {0} ({1} with {2}) updated to {3}.",
                                updated.AppointmentCode, updated.PatientName, updated.DoctorName, updated.Status);

                            await SendToSessionAsync(session, response, token).ConfigureAwait(false);
                            await BroadcastNotificationAsync("Appointment Status Updated",
                                string.Format(CultureInfo.InvariantCulture,
                                    "[{0}] {1} ({2}) -> {3}",
                                    session.StationName, updated.AppointmentCode, updated.PatientName, updated.Status),
                                token).ConfigureAwait(false);
                            break;
                        }

                    case ClinicMessageTypes.ClinicMessage:
                        {
                            if (string.IsNullOrWhiteSpace(request.Message))
                            {
                                await SendErrorAsync(session, request.RequestId,
                                    "Message text cannot be empty.", token).ConfigureAwait(false);
                                return;
                            }

                            ClinicMessage ack = ClinicMessage.Create(ClinicMessageTypes.MessageAck, "ClinicServer");
                            ack.RequestId = request.RequestId;
                            ack.Success = true;
                            ack.Message = "Clinic coordination message received and relayed: \"" + request.Message.Trim() + "\"";
                            await SendToSessionAsync(session, ack, token).ConfigureAwait(false);

                            await BroadcastNotificationAsync("Station Coordination Note",
                                string.Format(CultureInfo.InvariantCulture, "[{0}]: {1}",
                                    session.StationName, request.Message.Trim()),
                                token).ConfigureAwait(false);
                            break;
                        }

                    default:
                        await SendErrorAsync(session, request.RequestId,
                            "Unsupported request type: " + request.Type, token).ConfigureAwait(false);
                        break;
                }
            }
            catch (ClinicDataException ex)
            {
                await SendErrorAsync(session, request.RequestId, ex.Message, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                await SendErrorAsync(session, request.RequestId, "Server processing error: " + ex.Message, token).ConfigureAwait(false);
            }
        }

        private async Task HandleBookRequestAsync(ClientSession session, ClinicMessage request, CancellationToken token)
        {
            DateTime date;
            TimeSpan time;
            if (request.PatientId <= 0 || request.DoctorId <= 0 || request.TreatmentId <= 0 ||
                !TryParseDateAndTime(request.Date, request.Time, out date, out time))
            {
                await SendRejectedAsync(session, request.RequestId,
                    "Booking request must specify valid Patient, Doctor, Treatment, Date, and Time.", token).ConfigureAwait(false);
                return;
            }

            if (date.Date < DateTime.Today)
            {
                await SendRejectedAsync(session, request.RequestId,
                    "Appointment date cannot be in the past.", token).ConfigureAwait(false);
                return;
            }

            string targetStatus = string.IsNullOrWhiteSpace(request.Status) ? "Pending" : request.Status.Trim();
            bool slotTaken = await SqlClinicStore.AppointmentSlotExistsAsync(
                request.DoctorId, date, time, null, token).ConfigureAwait(false);
            if (slotTaken)
            {
                await SendRejectedAsync(session, request.RequestId,
                    string.Format(CultureInfo.InvariantCulture,
                        "Slot conflict: doctor already has an appointment on {0:yyyy-MM-dd} at {1}.",
                        date, DateTime.Today.Add(time).ToString("hh:mm tt", CultureInfo.InvariantCulture)),
                    token).ConfigureAwait(false);
                return;
            }

            if (AutoApproveBookings)
            {
                AppointmentRecordResult created = await SqlClinicStore.BookAppointmentAsync(new AppointmentData
                {
                    PatientId = request.PatientId,
                    DoctorId = request.DoctorId,
                    TreatmentId = request.TreatmentId,
                    AppointmentDate = date.Date,
                    AppointmentTime = time,
                    Status = targetStatus
                }, token).ConfigureAwait(false);

                ClinicMessage accepted = ClinicMessage.Create(ClinicMessageTypes.BookAccepted, "ClinicServer");
                accepted.RequestId = request.RequestId;
                accepted.Success = true;
                accepted.AppointmentCode = created.AppointmentCode;
                accepted.Status = created.Status;
                accepted.Appointments = new List<AppointmentDto> { ToAppointmentDto(created) };
                accepted.Message = string.Format(CultureInfo.InvariantCulture,
                    "Appointment {0} booked for {1} with {2} on {3:dd MMM yyyy} at {4}.",
                    created.AppointmentCode,
                    created.PatientName,
                    created.DoctorName,
                    created.AppointmentDate,
                    DateTime.Today.Add(created.AppointmentTime).ToString("hh:mm tt", CultureInfo.InvariantCulture));

                await SendToSessionAsync(session, accepted, token).ConfigureAwait(false);

                await BroadcastNotificationAsync("New Appointment Coordinated",
                    string.Format(CultureInfo.InvariantCulture,
                        "[{0}] Booked {1}: {2} with {3} ({4:dd MMM} {5})",
                        session.StationName,
                        created.AppointmentCode,
                        created.PatientName,
                        created.DoctorName,
                        created.AppointmentDate,
                        DateTime.Today.Add(created.AppointmentTime).ToString("HH:mm", CultureInfo.InvariantCulture)),
                    token).ConfigureAwait(false);
            }
            else
            {
                string reqId = string.IsNullOrWhiteSpace(request.RequestId)
                    ? Guid.NewGuid().ToString("N").Substring(0, 8)
                    : request.RequestId;

                PendingBookingRequest pending = new PendingBookingRequest
                {
                    RequestId = reqId,
                    ClientId = session.ClientId,
                    StationName = session.StationName,
                    PatientId = request.PatientId,
                    DoctorId = request.DoctorId,
                    TreatmentId = request.TreatmentId,
                    AppointmentDate = date.Date,
                    AppointmentTime = time,
                    Status = targetStatus,
                    Notes = request.Message ?? "",
                    ReceivedAt = DateTime.Now
                };

                lock (_requestsLock)
                {
                    _pendingRequests[reqId] = pending;
                }
                PendingRequestsChanged?.Invoke(this, EventArgs.Empty);

                ClinicMessage ack = ClinicMessage.Create(ClinicMessageTypes.RequestReceived, "ClinicServer");
                ack.RequestId = reqId;
                ack.Success = true;
                ack.Message = string.Format(CultureInfo.InvariantCulture,
                    "Booking request {0} received and queued for coordinator review.", reqId);
                await SendToSessionAsync(session, ack, token).ConfigureAwait(false);
            }
        }

        public async Task<bool> ApprovePendingRequestAsync(string requestId)
        {
            PendingBookingRequest pending;
            lock (_requestsLock)
            {
                if (!_pendingRequests.TryGetValue(requestId, out pending))
                {
                    return false;
                }
                _pendingRequests.Remove(requestId);
            }
            PendingRequestsChanged?.Invoke(this, EventArgs.Empty);

            CancellationToken token = _serverCts != null ? _serverCts.Token : CancellationToken.None;
            ClientSession target = FindClientSession(pending.ClientId);

            try
            {
                AppointmentRecordResult created = await SqlClinicStore.BookAppointmentAsync(new AppointmentData
                {
                    PatientId = pending.PatientId,
                    DoctorId = pending.DoctorId,
                    TreatmentId = pending.TreatmentId,
                    AppointmentDate = pending.AppointmentDate,
                    AppointmentTime = pending.AppointmentTime,
                    Status = pending.Status
                }, token).ConfigureAwait(false);

                if (target != null)
                {
                    ClinicMessage accepted = ClinicMessage.Create(ClinicMessageTypes.BookAccepted, "ClinicServer");
                    accepted.RequestId = pending.RequestId;
                    accepted.Success = true;
                    accepted.AppointmentCode = created.AppointmentCode;
                    accepted.Status = created.Status;
                    accepted.Appointments = new List<AppointmentDto> { ToAppointmentDto(created) };
                    accepted.Message = string.Format(CultureInfo.InvariantCulture,
                        "Coordinator approved request {0}: appointment {1} booked.",
                        pending.RequestId, created.AppointmentCode);

                    await SendToSessionAsync(target, accepted, token).ConfigureAwait(false);
                }

                await BroadcastNotificationAsync("Appointment Approved",
                    string.Format(CultureInfo.InvariantCulture,
                        "Appointment {0} approved for {1} with {2}.",
                        created.AppointmentCode, created.PatientName, created.DoctorName),
                    token).ConfigureAwait(false);
                return true;
            }
            catch (Exception ex)
            {
                if (target != null)
                {
                    await SendRejectedAsync(target, pending.RequestId, ex.Message, token).ConfigureAwait(false);
                }
                throw;
            }
        }

        public async Task<bool> RejectPendingRequestAsync(string requestId, string reason)
        {
            PendingBookingRequest pending;
            lock (_requestsLock)
            {
                if (!_pendingRequests.TryGetValue(requestId, out pending))
                {
                    return false;
                }
                _pendingRequests.Remove(requestId);
            }
            PendingRequestsChanged?.Invoke(this, EventArgs.Empty);

            CancellationToken token = _serverCts != null ? _serverCts.Token : CancellationToken.None;
            ClientSession target = FindClientSession(pending.ClientId);
            if (target != null)
            {
                string message = string.IsNullOrWhiteSpace(reason)
                    ? "Appointment request rejected by clinic coordinator."
                    : reason.Trim();
                await SendRejectedAsync(target, pending.RequestId, message, token).ConfigureAwait(false);
            }
            return true;
        }

        public async Task BroadcastNotificationAsync(
            string title,
            string message,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            List<ClientSession> snapshot;
            lock (_clientsLock)
            {
                snapshot = _clients.Values.ToList();
            }

            if (snapshot.Count == 0)
            {
                return;
            }

            ClinicMessage notification = ClinicMessage.Create(ClinicMessageTypes.ClinicNotification, "ClinicServer");
            notification.Success = true;
            notification.Title = string.IsNullOrWhiteSpace(title) ? "Clinic Broadcast" : title.Trim();
            notification.Message = message ?? "";

            foreach (ClientSession session in snapshot)
            {
                try
                {
                    await SendToSessionAsync(session, notification, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Log("Network Error", string.Format(CultureInfo.InvariantCulture,
                        "Broadcast failed for {0}: {1}", session.ClientId, ex.Message));
                }
            }
        }

        private ClientSession FindClientSession(string clientId)
        {
            lock (_clientsLock)
            {
                ClientSession session;
                return _clients.TryGetValue(clientId, out session) ? session : null;
            }
        }

        private async Task SendRejectedAsync(ClientSession session, string requestId, string reason, CancellationToken token)
        {
            ClinicMessage rejected = ClinicMessage.Create(ClinicMessageTypes.BookRejected, "ClinicServer");
            rejected.RequestId = requestId;
            rejected.Success = false;
            rejected.Message = reason;
            await SendToSessionAsync(session, rejected, token).ConfigureAwait(false);
        }

        private async Task SendErrorAsync(ClientSession session, string requestId, string error, CancellationToken token)
        {
            ClinicMessage err = ClinicMessage.Create(ClinicMessageTypes.Error, "ClinicServer");
            err.RequestId = requestId;
            err.Success = false;
            err.Message = error;
            await SendToSessionAsync(session, err, token).ConfigureAwait(false);
        }

        private async Task SendToSessionAsync(ClientSession session, ClinicMessage message, CancellationToken token)
        {
            await ClinicTcpFraming.SendMessageAsync(session.Stream, message, session.WriteLock, token).ConfigureAwait(false);

            lock (_clientsLock)
            {
                session.MessagesSent++;
                session.LastActivity = DateTime.Now;
            }

            Log("Message Sent", string.Format(CultureInfo.InvariantCulture,
                "To {0} ({1}): {2} {3}",
                session.ClientId,
                session.StationName,
                message.Type,
                string.IsNullOrWhiteSpace(message.Message) ? "" : "- " + message.Message));
            ClientsChanged?.Invoke(this, EventArgs.Empty);
        }

        private static bool TryParseDateAndTime(string dateText, string timeText, out DateTime date, out TimeSpan time)
        {
            date = DateTime.Today;
            time = TimeSpan.Zero;

            if (string.IsNullOrWhiteSpace(dateText) || string.IsNullOrWhiteSpace(timeText))
            {
                return false;
            }

            if (!DateTime.TryParseExact(dateText.Trim(), "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            {
                return false;
            }

            if (TimeSpan.TryParseExact(timeText.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out time))
            {
                return true;
            }

            DateTime parsedTime;
            if (DateTime.TryParseExact(timeText.Trim(), "hh:mm tt",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out parsedTime))
            {
                time = parsedTime.TimeOfDay;
                return true;
            }

            return false;
        }

        private static AppointmentDto ToAppointmentDto(DataRow row)
        {
            TimeSpan time = (TimeSpan)row["AppointmentTime"];
            DateTime date = Convert.ToDateTime(row["AppointmentDate"], CultureInfo.InvariantCulture);

            return new AppointmentDto
            {
                AppointmentId = Convert.ToInt32(row["AppointmentId"], CultureInfo.InvariantCulture),
                AppointmentCode = Convert.ToString(row["AppointmentCode"], CultureInfo.InvariantCulture),
                PatientId = Convert.ToInt32(row["PatientId"], CultureInfo.InvariantCulture),
                PatientName = Convert.ToString(row["PatientName"], CultureInfo.InvariantCulture),
                DoctorId = Convert.ToInt32(row["DoctorId"], CultureInfo.InvariantCulture),
                DoctorName = Convert.ToString(row["DoctorName"], CultureInfo.InvariantCulture),
                TreatmentId = Convert.ToInt32(row["TreatmentId"], CultureInfo.InvariantCulture),
                TreatmentName = Convert.ToString(row["TreatmentName"], CultureInfo.InvariantCulture),
                Date = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Time = DateTime.Today.Add(time).ToString("HH:mm", CultureInfo.InvariantCulture),
                Status = Convert.ToString(row["Status"], CultureInfo.InvariantCulture)
            };
        }

        private static AppointmentDto ToAppointmentDto(AppointmentRecordResult item)
        {
            return new AppointmentDto
            {
                AppointmentId = item.AppointmentId,
                AppointmentCode = item.AppointmentCode,
                PatientId = item.PatientId,
                PatientName = item.PatientName,
                DoctorId = item.DoctorId,
                DoctorName = item.DoctorName,
                TreatmentId = item.TreatmentId,
                TreatmentName = item.TreatmentName,
                Date = item.AppointmentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Time = DateTime.Today.Add(item.AppointmentTime).ToString("HH:mm", CultureInfo.InvariantCulture),
                Status = item.Status
            };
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

            try
            {
                _serverCts?.Cancel();
            }
            catch
            {
            }

            try
            {
                _listener?.Stop();
            }
            catch
            {
            }

            List<ClientSession> sessions;
            lock (_clientsLock)
            {
                sessions = _clients.Values.ToList();
                _clients.Clear();
            }
            foreach (ClientSession s in sessions)
            {
                s.Dispose();
            }
            try { _serverCts?.Dispose(); } catch { }
        }
    }
}
