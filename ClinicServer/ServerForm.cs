using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using System.Windows.Forms;
using DentalClinic.Shared;
using DentalClinic.Shared.Networking;

namespace ClinicServer
{
    public class ServerForm : Form
    {
        private readonly ClinicTcpServer _server = new ClinicTcpServer();

        private Panel pnlHeader;
        private Label lblTitle;
        private Label lblSubtitle;
        private Label lblServerStatus;

        private Panel pnlBody;
        private Panel pnlControlsCard;
        private Label lblPort;
        private TextBox txtPort;
        private Button btnStartServer;
        private Button btnStopServer;
        private CheckBox chkAutoApprove;
        private Label lblBroadcast;
        private TextBox txtBroadcast;
        private Button btnBroadcast;

        private Panel pnlClientsCard;
        private Label lblClientsTitle;
        private Label lblClientCount;
        private DataGridView dgvClients;

        private Panel pnlPendingCard;
        private Label lblPendingTitle;
        private DataGridView dgvPending;
        private Button btnApproveRequest;
        private Button btnRejectRequest;

        private Panel pnlLogsCard;
        private Label lblLogsTitle;
        private Button btnClearLogs;
        private TextBox txtLogs;

        private bool _closingConfirmed;
        private bool _shuttingDown;

        public ServerForm()
        {
            InitializeUi();
            WireEvents();
            UpdateServerStateUi(false);
        }

        private void InitializeUi()
        {
            Text = "Dental Clinic - Appointment Coordination Server";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(1020, 700);
            ClientSize = new Size(1180, 780);
            Font = UiTheme.BodyFont;
            UiTheme.StylePage(this);

            pnlHeader = new Panel();
            pnlHeader.Dock = DockStyle.Top;
            pnlHeader.Height = 96;
            UiTheme.StyleHeader(pnlHeader);
            Controls.Add(pnlHeader);

            lblTitle = new Label();
            lblTitle.Text = "Dental Clinic Coordination Server";
            UiTheme.StyleTitle(lblTitle);
            pnlHeader.Controls.Add(lblTitle);

            lblSubtitle = new Label();
            lblSubtitle.Text = "Multi-client TCP Appointment Coordination Server (DentalClinicDB_CS312)";
            UiTheme.StyleSubtitle(lblSubtitle);
            pnlHeader.Controls.Add(lblSubtitle);

            lblServerStatus = new Label();
            lblServerStatus.AutoSize = false;
            lblServerStatus.Font = UiTheme.ButtonFont;
            lblServerStatus.TextAlign = ContentAlignment.MiddleCenter;
            lblServerStatus.BackColor = Color.FromArgb(248, 226, 226);
            lblServerStatus.ForeColor = Color.FromArgb(165, 36, 36);
            lblServerStatus.Text = "STOPPED";
            pnlHeader.Controls.Add(lblServerStatus);

            pnlBody = new Panel();
            pnlBody.Dock = DockStyle.Fill;
            pnlBody.BackColor = UiTheme.Background;
            Controls.Add(pnlBody);
            pnlBody.BringToFront();

            // Controls Card
            pnlControlsCard = new Panel();
            UiTheme.StyleCard(pnlControlsCard);
            pnlBody.Controls.Add(pnlControlsCard);

            lblPort = new Label { AutoSize = true, Text = "TCP Port:", Font = UiTheme.SmallBoldFont, ForeColor = UiTheme.TextPrimary };
            pnlControlsCard.Controls.Add(lblPort);

            txtPort = new TextBox { Text = "5050", MaxLength = 5 };
            UiTheme.StyleTextBox(txtPort, "5050");
            pnlControlsCard.Controls.Add(txtPort);

            btnStartServer = new Button();
            UiTheme.StylePrimary(btnStartServer, "Start Server");
            pnlControlsCard.Controls.Add(btnStartServer);

            btnStopServer = new Button();
            UiTheme.StyleAction(btnStopServer, "Stop Server", Color.FromArgb(185, 48, 48));
            pnlControlsCard.Controls.Add(btnStopServer);

            chkAutoApprove = new CheckBox
            {
                AutoSize = true,
                Checked = true,
                Text = "Auto-approve valid booking requests",
                Font = UiTheme.SmallBoldFont,
                ForeColor = UiTheme.TextPrimary
            };
            pnlControlsCard.Controls.Add(chkAutoApprove);

            lblBroadcast = new Label { AutoSize = true, Text = "Clinic Broadcast:", Font = UiTheme.SmallBoldFont, ForeColor = UiTheme.TextPrimary };
            pnlControlsCard.Controls.Add(lblBroadcast);

            txtBroadcast = new TextBox { MaxLength = 300 };
            UiTheme.StyleTextBox(txtBroadcast, "Type notification to broadcast to all connected stations...");
            pnlControlsCard.Controls.Add(txtBroadcast);

            btnBroadcast = new Button();
            UiTheme.StyleSecondary(btnBroadcast, "Send Broadcast");
            pnlControlsCard.Controls.Add(btnBroadcast);

            // Connected Clients Card
            pnlClientsCard = new Panel();
            UiTheme.StyleCard(pnlClientsCard);
            pnlBody.Controls.Add(pnlClientsCard);

            lblClientsTitle = new Label { Text = "Connected Clients" };
            UiTheme.StyleSection(lblClientsTitle);
            pnlClientsCard.Controls.Add(lblClientsTitle);

            lblClientCount = new Label
            {
                AutoSize = false,
                Text = "Active: 0",
                Font = UiTheme.SmallBoldFont,
                ForeColor = UiTheme.Primary,
                TextAlign = ContentAlignment.MiddleRight
            };
            pnlClientsCard.Controls.Add(lblClientCount);

            dgvClients = new DataGridView();
            UiTheme.StyleGrid(dgvClients);
            dgvClients.AutoGenerateColumns = false;
            dgvClients.Columns.Add(new DataGridViewTextBoxColumn { Name = "colClientId", HeaderText = "ID", DataPropertyName = "ClientId", FillWeight = 55 });
            dgvClients.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStation", HeaderText = "Station", DataPropertyName = "StationName", FillWeight = 135 });
            dgvClients.Columns.Add(new DataGridViewTextBoxColumn { Name = "colEndpoint", HeaderText = "Endpoint", DataPropertyName = "RemoteEndPoint", FillWeight = 130 });
            dgvClients.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRx", HeaderText = "Rx", DataPropertyName = "MessagesReceived", FillWeight = 45 });
            dgvClients.Columns.Add(new DataGridViewTextBoxColumn { Name = "colTx", HeaderText = "Tx", DataPropertyName = "MessagesSent", FillWeight = 45 });
            pnlClientsCard.Controls.Add(dgvClients);

            // Pending Requests Card
            pnlPendingCard = new Panel();
            UiTheme.StyleCard(pnlPendingCard);
            pnlBody.Controls.Add(pnlPendingCard);

            lblPendingTitle = new Label { Text = "Pending Requests (Manual Mode)" };
            UiTheme.StyleSection(lblPendingTitle);
            pnlPendingCard.Controls.Add(lblPendingTitle);

            dgvPending = new DataGridView();
            UiTheme.StyleGrid(dgvPending);
            dgvPending.AutoGenerateColumns = false;
            dgvPending.Columns.Add(new DataGridViewTextBoxColumn { Name = "colReqId", HeaderText = "Req ID", DataPropertyName = "RequestId", FillWeight = 65 });
            dgvPending.Columns.Add(new DataGridViewTextBoxColumn { Name = "colReqStation", HeaderText = "Station", DataPropertyName = "StationName", FillWeight = 110 });
            dgvPending.Columns.Add(new DataGridViewTextBoxColumn { Name = "colReqPatient", HeaderText = "Patient #", DataPropertyName = "PatientId", FillWeight = 60 });
            dgvPending.Columns.Add(new DataGridViewTextBoxColumn { Name = "colReqDoctor", HeaderText = "Doctor #", DataPropertyName = "DoctorId", FillWeight = 60 });
            dgvPending.Columns.Add(new DataGridViewTextBoxColumn { Name = "colReqDate", HeaderText = "Date", DataPropertyName = "DateDisplay", FillWeight = 85 });
            dgvPending.Columns.Add(new DataGridViewTextBoxColumn { Name = "colReqTime", HeaderText = "Time", DataPropertyName = "TimeDisplay", FillWeight = 65 });
            pnlPendingCard.Controls.Add(dgvPending);

            btnApproveRequest = new Button();
            UiTheme.StyleAction(btnApproveRequest, "Approve", Color.FromArgb(22, 128, 78));
            pnlPendingCard.Controls.Add(btnApproveRequest);

            btnRejectRequest = new Button();
            UiTheme.StyleAction(btnRejectRequest, "Reject", Color.FromArgb(185, 48, 48));
            pnlPendingCard.Controls.Add(btnRejectRequest);

            // Activity Logs Card
            pnlLogsCard = new Panel();
            UiTheme.StyleCard(pnlLogsCard);
            pnlBody.Controls.Add(pnlLogsCard);

            lblLogsTitle = new Label { Text = "Server Activity Log" };
            UiTheme.StyleSection(lblLogsTitle);
            pnlLogsCard.Controls.Add(lblLogsTitle);

            btnClearLogs = new Button();
            UiTheme.StyleSecondary(btnClearLogs, "Clear Log");
            pnlLogsCard.Controls.Add(btnClearLogs);

            txtLogs = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(248, 250, 252),
                ForeColor = UiTheme.TextPrimary,
                Font = new Font("Consolas", 9.5F, FontStyle.Regular),
                BorderStyle = BorderStyle.FixedSingle
            };
            pnlLogsCard.Controls.Add(txtLogs);

            LayoutControls();
            Resize += (s, e) => LayoutControls();
        }

        private void LayoutControls()
        {
            if (pnlBody == null || pnlBody.ClientSize.Width < 400)
            {
                return;
            }

            lblTitle.Location = new Point(24, 14);
            lblSubtitle.Location = new Point(26, 62);
            lblServerStatus.SetBounds(pnlHeader.ClientSize.Width - 230, 26, 206, 40);

            int w = pnlBody.ClientSize.Width;
            int h = pnlBody.ClientSize.Height;
            int margin = 20;
            int gap = 14;

            // Controls card
            int ctrlHeight = 96;
            pnlControlsCard.SetBounds(margin, 16, w - margin * 2, ctrlHeight);
            lblPort.Location = new Point(18, 19);
            txtPort.SetBounds(86, 13, 86, 30);
            btnStartServer.SetBounds(184, 11, 130, 34);
            btnStopServer.SetBounds(324, 11, 130, 34);
            chkAutoApprove.Location = new Point(474, 18);

            lblBroadcast.Location = new Point(18, 59);
            int bcBtnWidth = 150;
            btnBroadcast.SetBounds(pnlControlsCard.ClientSize.Width - 18 - bcBtnWidth, 51, bcBtnWidth, 34);
            txtBroadcast.SetBounds(132, 53, Math.Max(120, btnBroadcast.Left - 144), 30);

            // Middle row: Clients + Pending
            int midTop = 16 + ctrlHeight + gap;
            int midHeight = Math.Max(190, (h - midTop - margin - gap) / 2);
            int halfWidth = (w - margin * 2 - gap) / 2;

            pnlClientsCard.SetBounds(margin, midTop, halfWidth, midHeight);
            lblClientsTitle.Location = new Point(16, 12);
            lblClientCount.SetBounds(halfWidth - 140, 14, 124, 24);
            dgvClients.SetBounds(16, 46, halfWidth - 32, midHeight - 60);

            pnlPendingCard.SetBounds(margin + halfWidth + gap, midTop, w - margin * 2 - halfWidth - gap, midHeight);
            int pw = pnlPendingCard.ClientSize.Width;
            lblPendingTitle.Location = new Point(16, 12);
            btnRejectRequest.SetBounds(pw - 110, 10, 94, 30);
            btnApproveRequest.SetBounds(btnRejectRequest.Left - 102, 10, 94, 30);
            dgvPending.SetBounds(16, 46, pw - 32, midHeight - 60);

            // Bottom row: Logs
            int logTop = midTop + midHeight + gap;
            int logHeight = Math.Max(140, h - logTop - margin);
            pnlLogsCard.SetBounds(margin, logTop, w - margin * 2, logHeight);
            lblLogsTitle.Location = new Point(16, 12);
            btnClearLogs.SetBounds(pnlLogsCard.ClientSize.Width - 116, 10, 100, 30);
            txtLogs.SetBounds(16, 46, pnlLogsCard.ClientSize.Width - 32, logHeight - 60);
        }

        private void WireEvents()
        {
            btnStartServer.Click += btnStartServer_Click;
            btnStopServer.Click += btnStopServer_Click;
            btnBroadcast.Click += btnBroadcast_Click;
            btnApproveRequest.Click += btnApproveRequest_Click;
            btnRejectRequest.Click += btnRejectRequest_Click;
            btnClearLogs.Click += (s, e) => txtLogs.Clear();
            chkAutoApprove.CheckedChanged += (s, e) =>
            {
                _server.AutoApproveBookings = chkAutoApprove.Checked;
                AppendLog("Configuration", "Auto-approve valid booking requests: " + (chkAutoApprove.Checked ? "ON" : "OFF"));
            };

            _server.LogEvent += Server_LogEvent;
            _server.StatusChanged += Server_StatusChanged;
            _server.ClientsChanged += Server_ClientsChanged;
            _server.PendingRequestsChanged += Server_PendingRequestsChanged;
        }

        private void btnStartServer_Click(object sender, EventArgs e)
        {
            if (_server.IsRunning)
            {
                MessageBox.Show(this, "The TCP Server is already running.", "Server Running",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int port;
            if (string.IsNullOrWhiteSpace(txtPort.Text) ||
                !int.TryParse(txtPort.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out port) ||
                port < 1 || port > 65535)
            {
                MessageBox.Show(this, "Please enter a valid TCP port number between 1 and 65535.",
                    "Invalid Port", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtPort.Focus();
                return;
            }

            try
            {
                _server.AutoApproveBookings = chkAutoApprove.Checked;
                _server.Start(port);
                UpdateServerStateUi(true);
            }
            catch (Exception ex)
            {
                UpdateServerStateUi(false);
                MessageBox.Show(this, ex.Message, "Server Start Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async void btnStopServer_Click(object sender, EventArgs e)
        {
            btnStopServer.Enabled = false;
            try
            {
                await _server.StopAsync();
            }
            catch (Exception ex)
            {
                AppendLog("Network Error", "Error stopping server: " + ex.Message);
                MessageBox.Show(this, "Error while stopping the server:\n" + ex.Message,
                    "Server Stop Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!IsDisposed)
                {
                    UpdateServerStateUi(_server.IsRunning);
                }
            }
        }

        private async void btnBroadcast_Click(object sender, EventArgs e)
        {
            if (!_server.IsRunning)
            {
                MessageBox.Show(this, "Start the server before sending a broadcast.",
                    "Server Stopped", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string text = txtBroadcast.Text.Trim();
            if (text.Length == 0)
            {
                MessageBox.Show(this, "Please enter a broadcast message.",
                    "Empty Message", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtBroadcast.Focus();
                return;
            }

            if (_server.ConnectedClientCount == 0)
            {
                MessageBox.Show(this, "No clients are currently connected to receive the broadcast.",
                    "No Connected Clients", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            btnBroadcast.Enabled = false;
            try
            {
                await _server.BroadcastNotificationAsync("Clinic Server Broadcast", text);
                txtBroadcast.Clear();
            }
            catch (Exception ex)
            {
                AppendLog("Network Error", "Broadcast error: " + ex.Message);
                MessageBox.Show(this, "Unable to send broadcast:\n" + ex.Message,
                    "Broadcast Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!IsDisposed)
                {
                    btnBroadcast.Enabled = _server.IsRunning;
                }
            }
        }

        private async void btnApproveRequest_Click(object sender, EventArgs e)
        {
            if (dgvPending.CurrentRow == null)
            {
                return;
            }

            string requestId = Convert.ToString(dgvPending.CurrentRow.Cells["colReqId"].Value);
            if (string.IsNullOrEmpty(requestId))
            {
                return;
            }

            btnApproveRequest.Enabled = false;
            btnRejectRequest.Enabled = false;
            try
            {
                await _server.ApprovePendingRequestAsync(requestId);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Unable to approve request:\n" + ex.Message,
                    "Approval Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!IsDisposed)
                {
                    btnApproveRequest.Enabled = _server.IsRunning;
                    btnRejectRequest.Enabled = _server.IsRunning;
                }
            }
        }

        private async void btnRejectRequest_Click(object sender, EventArgs e)
        {
            if (dgvPending.CurrentRow == null)
            {
                return;
            }

            string requestId = Convert.ToString(dgvPending.CurrentRow.Cells["colReqId"].Value);
            if (string.IsNullOrEmpty(requestId))
            {
                return;
            }

            btnApproveRequest.Enabled = false;
            btnRejectRequest.Enabled = false;
            try
            {
                await _server.RejectPendingRequestAsync(requestId, "Rejected by clinic server coordinator.");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Unable to reject request:\n" + ex.Message,
                    "Rejection Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!IsDisposed)
                {
                    btnApproveRequest.Enabled = _server.IsRunning;
                    btnRejectRequest.Enabled = _server.IsRunning;
                }
            }
        }

        private void Server_LogEvent(object sender, NetworkLogEventArgs e)
        {
            if (IsDisposed || Disposing) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() =>
                {
                    if (!IsDisposed && !Disposing)
                    {
                        AppendLog(e.Category, e.Message, e.Timestamp);
                    }
                }));
                return;
            }
            AppendLog(e.Category, e.Message, e.Timestamp);
        }

        private void Server_StatusChanged(object sender, bool running)
        {
            if (IsDisposed || Disposing) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() =>
                {
                    if (!IsDisposed && !Disposing)
                    {
                        UpdateServerStateUi(running);
                    }
                }));
                return;
            }
            UpdateServerStateUi(running);
        }

        private void Server_ClientsChanged(object sender, EventArgs e)
        {
            if (IsDisposed || Disposing) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() =>
                {
                    if (!IsDisposed && !Disposing)
                    {
                        RefreshClientsGrid();
                    }
                }));
                return;
            }
            RefreshClientsGrid();
        }

        private void Server_PendingRequestsChanged(object sender, EventArgs e)
        {
            if (IsDisposed || Disposing) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() =>
                {
                    if (!IsDisposed && !Disposing)
                    {
                        RefreshPendingGrid();
                    }
                }));
                return;
            }
            RefreshPendingGrid();
        }

        private void UpdateServerStateUi(bool running)
        {
            btnStartServer.Enabled = !running;
            btnStopServer.Enabled = running;
            txtPort.Enabled = !running;
            btnBroadcast.Enabled = running;
            btnApproveRequest.Enabled = running;
            btnRejectRequest.Enabled = running;

            if (running)
            {
                lblServerStatus.Text = "LISTENING :" + _server.Port;
                lblServerStatus.BackColor = Color.FromArgb(224, 245, 233);
                lblServerStatus.ForeColor = Color.FromArgb(22, 128, 78);
            }
            else
            {
                lblServerStatus.Text = "STOPPED";
                lblServerStatus.BackColor = Color.FromArgb(248, 226, 226);
                lblServerStatus.ForeColor = Color.FromArgb(165, 36, 36);
            }
        }

        private void RefreshClientsGrid()
        {
            List<ConnectedClientInfo> clients = _server.GetConnectedClientsSnapshot();
            lblClientCount.Text = "Active: " + clients.Count;
            dgvClients.DataSource = null;
            dgvClients.DataSource = clients;
        }

        private void RefreshPendingGrid()
        {
            var pending = _server.GetPendingRequestsSnapshot();
            var rows = new List<object>(pending.Count);
            foreach (PendingBookingRequest p in pending)
            {
                rows.Add(new
                {
                    p.RequestId,
                    p.StationName,
                    p.PatientId,
                    p.DoctorId,
                    DateDisplay = p.AppointmentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    TimeDisplay = DateTime.Today.Add(p.AppointmentTime).ToString("HH:mm", CultureInfo.InvariantCulture)
                });
            }
            dgvPending.DataSource = null;
            dgvPending.DataSource = rows;
        }

        private void AppendLog(string category, string message, DateTime? timestamp = null)
        {
            DateTime time = timestamp ?? DateTime.Now;
            string line = string.Format(CultureInfo.InvariantCulture,
                "[{0:HH:mm:ss}] [{1}] {2}{3}",
                time, category, message, Environment.NewLine);
            txtLogs.AppendText(line);
        }

        protected override async void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_closingConfirmed && _server.IsRunning)
            {
                e.Cancel = true;
                if (_shuttingDown)
                {
                    return;
                }
                _shuttingDown = true;
                Enabled = false;
                try
                {
                    await _server.StopAsync();
                }
                catch
                {
                }
                _closingConfirmed = true;
                Close();
                return;
            }

            _server.LogEvent -= Server_LogEvent;
            _server.StatusChanged -= Server_StatusChanged;
            _server.ClientsChanged -= Server_ClientsChanged;
            _server.PendingRequestsChanged -= Server_PendingRequestsChanged;
            _server.Dispose();
            base.OnFormClosing(e);
        }
    }
}
