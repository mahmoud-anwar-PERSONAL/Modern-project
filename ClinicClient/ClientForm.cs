using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Windows.Forms;
using DentalClinic.Shared;
using DentalClinic.Shared.Networking;

namespace ClinicClient
{
    public class ClientForm : Form
    {
        public Action<string> NavigationRequested { get; set; }

        private readonly ClinicTcpClient _client = new ClinicTcpClient();
        private readonly BindingSource _appointmentsSource = new BindingSource();

        private Panel pnlSidebar;
        private Label lblBrand;
        private Label lblBrandSub;
        private Button btnDashboard;
        private Button btnPatients;
        private Button btnAppointments;
        private Button btnDoctors;
        private Button btnTreatments;
        private Button btnReports;
        private Button btnCoordination;
        private Button btnOpenServer;
        private Button btnLogout;

        private Panel pnlMain;
        private Panel pnlHeader;
        private Label lblPageTitle;
        private Label lblPageSubtitle;
        private Label lblConnectionStatus;

        private Panel pnlContent;
        private Panel pnlConnectionCard;
        private Label lblServerIp;
        private TextBox txtServerIp;
        private Label lblPort;
        private TextBox txtPort;
        private Label lblStation;
        private TextBox txtStationName;
        private Button btnConnect;
        private Button btnDisconnect;
        private Button btnReconnect;

        private Panel pnlBookingCard;
        private Label lblBookingTitle;
        private Label lblPatient;
        private ComboBox cboPatient;
        private Label lblDoctor;
        private ComboBox cboDoctor;
        private Label lblTreatment;
        private ComboBox cboTreatment;
        private Label lblDate;
        private DateTimePicker dtpDate;
        private Label lblTime;
        private ComboBox cboTimeSlot;
        private Label lblBookingStatus;
        private ComboBox cboInitialStatus;
        private Button btnSyncCatalog;
        private Button btnCheckSlot;
        private Button btnSendBooking;

        private Panel pnlActionsCard;
        private Label lblActionsTitle;
        private Label lblApptCode;
        private TextBox txtAppointmentCode;
        private Label lblNewStatus;
        private ComboBox cboNewStatus;
        private Button btnUpdateStatus;
        private Label lblMessage;
        private TextBox txtRequestMessage;
        private Button btnSendMessage;
        private Button btnSyncAppointments;

        private Panel pnlGridCard;
        private Label lblGridTitle;
        private DataGridView dgvAppointments;

        private Panel pnlHistoryCard;
        private Label lblHistoryTitle;
        private Button btnClearHistory;
        private TextBox txtHistory;

        private CancellationTokenSource _connectCts;
        private bool _closingConfirmed;
        private bool _shuttingDown;
        private bool _uiBuilt;

        private static readonly string[] TimeSlots = BuildTimeSlots();
        private static readonly string[] InitialStatuses = { "Pending", "Confirmed" };
        private static readonly string[] AllStatuses = { "Confirmed", "Pending", "Completed", "Cancelled" };

        private sealed class CatalogComboItem
        {
            public int Id { get; set; }
            public string Display { get; set; }
            public override string ToString() { return Display; }
        }

        public ClientForm()
        {
            InitializeUi();
            WireEvents();
            UpdateConnectionUi(ClientConnectionState.Disconnected);
        }

        private static string[] BuildTimeSlots()
        {
            List<string> slots = new List<string>();
            for (int hour = 9; hour < 17; hour++)
            {
                slots.Add(hour.ToString("00", CultureInfo.InvariantCulture) + ":00");
                slots.Add(hour.ToString("00", CultureInfo.InvariantCulture) + ":30");
            }
            return slots.ToArray();
        }

        private void InitializeUi()
        {
            Text = "Dental Clinic - Appointment Coordination Client";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(1060, 720);
            ClientSize = new Size(1280, 840);
            Font = UiTheme.BodyFont;
            UiTheme.StylePage(this);

            // Sidebar (visible when integrated with DashboardForm)
            pnlSidebar = new Panel();
            pnlSidebar.Dock = DockStyle.Left;
            pnlSidebar.Width = 240;
            pnlSidebar.BackColor = UiTheme.Navy;
            Controls.Add(pnlSidebar);

            lblBrand = new Label
            {
                AutoSize = true,
                Text = "DENTAL CLINIC",
                Font = new Font("Segoe UI", 16F, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(22, 34)
            };
            pnlSidebar.Controls.Add(lblBrand);

            lblBrandSub = new Label
            {
                AutoSize = true,
                Text = "Coordination Hub",
                Font = UiTheme.SmallFont,
                ForeColor = Color.FromArgb(200, 215, 235),
                Location = new Point(24, 68)
            };
            pnlSidebar.Controls.Add(lblBrandSub);

            btnDashboard = CreateNavButton("Dashboard", () => RequestNavigation("Dashboard"));
            btnPatients = CreateNavButton("Patients", () => RequestNavigation("Patients"));
            btnAppointments = CreateNavButton("Appointments", () => RequestNavigation("Appointments"));
            btnDoctors = CreateNavButton("Doctors", () => RequestNavigation("Doctors"));
            btnTreatments = CreateNavButton("Treatments", () => RequestNavigation("Treatments"));
            btnReports = CreateNavButton("Reports", () => RequestNavigation("Reports"));
            btnCoordination = CreateNavButton("Coordination", () => RequestNavigation("Coordination"));
            btnOpenServer = CreateNavButton("Clinic Server", () => RequestNavigation("ClinicServer"));
            btnLogout = CreateNavButton("Log Out", () => RequestNavigation("Logout"));

            pnlMain = new Panel();
            pnlMain.Dock = DockStyle.Fill;
            pnlMain.BackColor = UiTheme.Background;
            Controls.Add(pnlMain);
            pnlMain.BringToFront();

            pnlHeader = new Panel();
            pnlHeader.Dock = DockStyle.Top;
            pnlHeader.Height = 96;
            UiTheme.StyleHeader(pnlHeader);
            pnlMain.Controls.Add(pnlHeader);

            lblPageTitle = new Label { Text = "Appointment Coordination" };
            UiTheme.StyleTitle(lblPageTitle);
            pnlHeader.Controls.Add(lblPageTitle);

            lblPageSubtitle = new Label { Text = "TCP Client for real-time clinic booking, status updates, and notifications" };
            UiTheme.StyleSubtitle(lblPageSubtitle);
            pnlHeader.Controls.Add(lblPageSubtitle);

            lblConnectionStatus = new Label
            {
                AutoSize = false,
                Font = UiTheme.ButtonFont,
                TextAlign = ContentAlignment.MiddleCenter,
                Text = "DISCONNECTED"
            };
            pnlHeader.Controls.Add(lblConnectionStatus);

            pnlContent = new Panel();
            pnlContent.Dock = DockStyle.Fill;
            pnlContent.BackColor = UiTheme.Background;
            pnlMain.Controls.Add(pnlContent);
            pnlContent.BringToFront();

            // Connection Card
            pnlConnectionCard = new Panel();
            UiTheme.StyleCard(pnlConnectionCard);
            pnlContent.Controls.Add(pnlConnectionCard);

            lblServerIp = MakeLabel("Server IP:");
            pnlConnectionCard.Controls.Add(lblServerIp);
            txtServerIp = new TextBox { Text = "127.0.0.1", MaxLength = 100 };
            UiTheme.StyleTextBox(txtServerIp, "127.0.0.1");
            pnlConnectionCard.Controls.Add(txtServerIp);

            lblPort = MakeLabel("Port:");
            pnlConnectionCard.Controls.Add(lblPort);
            txtPort = new TextBox { Text = "5050", MaxLength = 5 };
            UiTheme.StyleTextBox(txtPort, "5050");
            pnlConnectionCard.Controls.Add(txtPort);

            lblStation = MakeLabel("Station:");
            pnlConnectionCard.Controls.Add(lblStation);
            txtStationName = new TextBox
            {
                Text = "Station-" + (Process.GetCurrentProcess().Id % 1000).ToString(CultureInfo.InvariantCulture),
                MaxLength = 40
            };
            UiTheme.StyleTextBox(txtStationName, "Reception Desk 1");
            pnlConnectionCard.Controls.Add(txtStationName);

            btnConnect = new Button();
            UiTheme.StylePrimary(btnConnect, "Connect");
            pnlConnectionCard.Controls.Add(btnConnect);

            btnDisconnect = new Button();
            UiTheme.StyleAction(btnDisconnect, "Disconnect", Color.FromArgb(185, 48, 48));
            pnlConnectionCard.Controls.Add(btnDisconnect);

            btnReconnect = new Button();
            UiTheme.StyleSecondary(btnReconnect, "Reconnect");
            pnlConnectionCard.Controls.Add(btnReconnect);

            // Booking Request Card
            pnlBookingCard = new Panel();
            UiTheme.StyleCard(pnlBookingCard);
            pnlContent.Controls.Add(pnlBookingCard);

            lblBookingTitle = new Label { Text = "Send Appointment Request" };
            UiTheme.StyleSection(lblBookingTitle);
            pnlBookingCard.Controls.Add(lblBookingTitle);

            lblPatient = MakeLabel("Patient:");
            pnlBookingCard.Controls.Add(lblPatient);
            cboPatient = new ComboBox();
            UiTheme.StyleCombo(cboPatient);
            pnlBookingCard.Controls.Add(cboPatient);

            lblDoctor = MakeLabel("Doctor:");
            pnlBookingCard.Controls.Add(lblDoctor);
            cboDoctor = new ComboBox();
            UiTheme.StyleCombo(cboDoctor);
            pnlBookingCard.Controls.Add(cboDoctor);

            lblTreatment = MakeLabel("Treatment:");
            pnlBookingCard.Controls.Add(lblTreatment);
            cboTreatment = new ComboBox();
            UiTheme.StyleCombo(cboTreatment);
            pnlBookingCard.Controls.Add(cboTreatment);

            lblDate = MakeLabel("Date:");
            pnlBookingCard.Controls.Add(lblDate);
            dtpDate = new DateTimePicker { Value = DateTime.Today };
            UiTheme.StyleDate(dtpDate);
            pnlBookingCard.Controls.Add(dtpDate);

            lblTime = MakeLabel("Time Slot:");
            pnlBookingCard.Controls.Add(lblTime);
            cboTimeSlot = new ComboBox();
            UiTheme.StyleCombo(cboTimeSlot);
            cboTimeSlot.Items.AddRange(TimeSlots);
            cboTimeSlot.SelectedIndex = 0;
            pnlBookingCard.Controls.Add(cboTimeSlot);

            lblBookingStatus = MakeLabel("Status:");
            pnlBookingCard.Controls.Add(lblBookingStatus);
            cboInitialStatus = new ComboBox();
            UiTheme.StyleCombo(cboInitialStatus);
            cboInitialStatus.Items.AddRange(InitialStatuses);
            cboInitialStatus.SelectedIndex = 0;
            pnlBookingCard.Controls.Add(cboInitialStatus);

            btnSyncCatalog = new Button();
            UiTheme.StyleSecondary(btnSyncCatalog, "Sync Lists");
            pnlBookingCard.Controls.Add(btnSyncCatalog);

            btnCheckSlot = new Button();
            UiTheme.StyleSecondary(btnCheckSlot, "Check Slot");
            pnlBookingCard.Controls.Add(btnCheckSlot);

            btnSendBooking = new Button();
            UiTheme.StylePrimary(btnSendBooking, "Book via Server");
            pnlBookingCard.Controls.Add(btnSendBooking);

            // Status Update & Message Card
            pnlActionsCard = new Panel();
            UiTheme.StyleCard(pnlActionsCard);
            pnlContent.Controls.Add(pnlActionsCard);

            lblActionsTitle = new Label { Text = "Status Update & Coordination Message" };
            UiTheme.StyleSection(lblActionsTitle);
            pnlActionsCard.Controls.Add(lblActionsTitle);

            lblApptCode = MakeLabel("Appt Code:");
            pnlActionsCard.Controls.Add(lblApptCode);
            txtAppointmentCode = new TextBox { MaxLength = 10 };
            UiTheme.StyleTextBox(txtAppointmentCode, "e.g. A001");
            pnlActionsCard.Controls.Add(txtAppointmentCode);

            lblNewStatus = MakeLabel("New Status:");
            pnlActionsCard.Controls.Add(lblNewStatus);
            cboNewStatus = new ComboBox();
            UiTheme.StyleCombo(cboNewStatus);
            cboNewStatus.Items.AddRange(AllStatuses);
            cboNewStatus.SelectedIndex = 0;
            pnlActionsCard.Controls.Add(cboNewStatus);

            btnUpdateStatus = new Button();
            UiTheme.StyleAction(btnUpdateStatus, "Update Status", Color.FromArgb(22, 128, 78));
            pnlActionsCard.Controls.Add(btnUpdateStatus);

            lblMessage = MakeLabel("Request Note:");
            pnlActionsCard.Controls.Add(lblMessage);
            txtRequestMessage = new TextBox { MaxLength = 300 };
            UiTheme.StyleTextBox(txtRequestMessage, "Enter coordination message to send over TCP...");
            pnlActionsCard.Controls.Add(txtRequestMessage);

            btnSendMessage = new Button();
            UiTheme.StylePrimary(btnSendMessage, "Send Message");
            pnlActionsCard.Controls.Add(btnSendMessage);

            btnSyncAppointments = new Button();
            UiTheme.StyleSecondary(btnSyncAppointments, "Sync Appointments");
            pnlActionsCard.Controls.Add(btnSyncAppointments);

            // Appointments Grid Card
            pnlGridCard = new Panel();
            UiTheme.StyleCard(pnlGridCard);
            pnlContent.Controls.Add(pnlGridCard);

            lblGridTitle = new Label { Text = "Live Clinic Appointments (From Server)" };
            UiTheme.StyleSection(lblGridTitle);
            pnlGridCard.Controls.Add(lblGridTitle);

            dgvAppointments = new DataGridView();
            UiTheme.StyleGrid(dgvAppointments);
            dgvAppointments.AutoGenerateColumns = false;
            dgvAppointments.DataSource = _appointmentsSource;
            dgvAppointments.Columns.Add(new DataGridViewTextBoxColumn { Name = "colCode", HeaderText = "Code", DataPropertyName = "AppointmentCode", FillWeight = 60 });
            dgvAppointments.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPatient", HeaderText = "Patient", DataPropertyName = "PatientName", FillWeight = 120 });
            dgvAppointments.Columns.Add(new DataGridViewTextBoxColumn { Name = "colDoctor", HeaderText = "Doctor", DataPropertyName = "DoctorName", FillWeight = 120 });
            dgvAppointments.Columns.Add(new DataGridViewTextBoxColumn { Name = "colTreatment", HeaderText = "Treatment", DataPropertyName = "TreatmentName", FillWeight = 115 });
            dgvAppointments.Columns.Add(new DataGridViewTextBoxColumn { Name = "colDate", HeaderText = "Date", DataPropertyName = "Date", FillWeight = 80 });
            dgvAppointments.Columns.Add(new DataGridViewTextBoxColumn { Name = "colTime", HeaderText = "Time", DataPropertyName = "Time", FillWeight = 65 });
            dgvAppointments.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStatus", HeaderText = "Status", DataPropertyName = "Status", FillWeight = 80 });
            UiTheme.AddActionCellColors(dgvAppointments, "colStatus");
            pnlGridCard.Controls.Add(dgvAppointments);

            // Communication History Card
            pnlHistoryCard = new Panel();
            UiTheme.StyleCard(pnlHistoryCard);
            pnlContent.Controls.Add(pnlHistoryCard);

            lblHistoryTitle = new Label { Text = "Communication History & Server Responses" };
            UiTheme.StyleSection(lblHistoryTitle);
            pnlHistoryCard.Controls.Add(lblHistoryTitle);

            btnClearHistory = new Button();
            UiTheme.StyleSecondary(btnClearHistory, "Clear");
            pnlHistoryCard.Controls.Add(btnClearHistory);

            txtHistory = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(248, 250, 252),
                ForeColor = UiTheme.TextPrimary,
                Font = new Font("Consolas", 9.5F, FontStyle.Regular),
                BorderStyle = BorderStyle.FixedSingle
            };
            pnlHistoryCard.Controls.Add(txtHistory);

            _uiBuilt = true;
            Resize += (s, e) => ApplyLayout();
        }

        private Button CreateNavButton(string text, Action onClick)
        {
            Button btn = new Button { Text = text };
            btn.Click += (s, e) => onClick();
            pnlSidebar.Controls.Add(btn);
            return btn;
        }

        private static Label MakeLabel(string text)
        {
            return new Label
            {
                AutoSize = true,
                Text = text,
                Font = UiTheme.SmallBoldFont,
                ForeColor = UiTheme.TextPrimary,
                BackColor = Color.Transparent
            };
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            bool embedded = NavigationRequested != null;
            pnlSidebar.Visible = embedded;
            if (embedded)
            {
                WindowState = FormWindowState.Maximized;
                ApplySidebar();
            }
            ApplyLayout();
        }

        private void ApplySidebar()
        {
            StyleNavButton(btnDashboard, "Dashboard", 0, false);
            StyleNavButton(btnPatients, "Patients", 1, false);
            StyleNavButton(btnAppointments, "Appointments", 2, false);
            StyleNavButton(btnDoctors, "Doctors", 3, false);
            StyleNavButton(btnTreatments, "Treatments", 4, false);
            StyleNavButton(btnReports, "Reports", 5, false);
            StyleNavButton(btnCoordination, "Coordination", 6, true);
            StyleNavButton(btnOpenServer, "Clinic Server", 7, false);
            StyleLogoutButton(btnLogout);
        }

        private void StyleNavButton(Button button, string text, int index, bool active)
        {
            button.Text = text;
            button.AutoSize = false;
            button.Dock = DockStyle.None;
            button.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            button.SetBounds(0, 144 + (index * 46), 240, 44);
            button.Margin = Padding.Empty;
            button.Padding = new Padding(24, 0, 0, 0);
            button.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
            button.TextAlign = ContentAlignment.MiddleLeft;
            button.ForeColor = Color.White;
            button.BackColor = active ? UiTheme.NavyActive : UiTheme.Navy;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = active ? UiTheme.NavyActive : Color.FromArgb(55, 105, 170);
            button.FlatAppearance.MouseDownBackColor = active ? UiTheme.NavyActive : Color.FromArgb(31, 78, 134);
            button.UseVisualStyleBackColor = false;
            button.Cursor = Cursors.Hand;
        }

        private void StyleLogoutButton(Button button)
        {
            button.Text = "Log Out";
            button.AutoSize = false;
            button.Dock = DockStyle.None;
            button.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            button.SetBounds(0, pnlSidebar.ClientSize.Height - 64, 240, 48);
            button.Margin = Padding.Empty;
            button.Padding = new Padding(24, 0, 0, 0);
            button.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
            button.TextAlign = ContentAlignment.MiddleLeft;
            button.ForeColor = Color.White;
            button.BackColor = UiTheme.Navy;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(55, 105, 170);
            button.FlatAppearance.MouseDownBackColor = Color.FromArgb(31, 78, 134);
            button.UseVisualStyleBackColor = false;
            button.Cursor = Cursors.Hand;
        }

        private void ApplyLayout()
        {
            if (!_uiBuilt || pnlContent == null || pnlContent.ClientSize.Width < 500)
            {
                return;
            }

            lblPageTitle.Location = new Point(24, 14);
            lblPageSubtitle.Location = new Point(26, 62);
            lblConnectionStatus.SetBounds(pnlHeader.ClientSize.Width - 260, 26, 236, 40);

            int w = pnlContent.ClientSize.Width;
            int h = pnlContent.ClientSize.Height;
            int margin = 20;
            int gap = 14;

            // Connection card
            int connH = 56;
            pnlConnectionCard.SetBounds(margin, 14, w - margin * 2, connH);
            lblServerIp.Location = new Point(16, 18);
            txtServerIp.SetBounds(88, 13, 140, 30);
            lblPort.Location = new Point(240, 18);
            txtPort.SetBounds(280, 13, 72, 30);
            lblStation.Location = new Point(366, 18);
            txtStationName.SetBounds(424, 13, 170, 30);

            int right = pnlConnectionCard.ClientSize.Width - 16;
            btnReconnect.SetBounds(right - 108, 11, 108, 34);
            btnDisconnect.SetBounds(btnReconnect.Left - 114, 11, 106, 34);
            btnConnect.SetBounds(btnDisconnect.Left - 114, 11, 106, 34);

            // Top row: Booking Card (left) + Actions Card (right)
            int topRowY = 14 + connH + gap;
            int topRowH = 224;
            int leftW = (w - margin * 2 - gap) / 2;
            int rightW = w - margin * 2 - gap - leftW;

            pnlBookingCard.SetBounds(margin, topRowY, leftW, topRowH);
            lblBookingTitle.Location = new Point(16, 12);

            int col1Lbl = 16;
            int col1In = 96;
            int col2Lbl = leftW / 2 + 6;
            int col2In = col2Lbl + 78;
            int inW1 = Math.Max(110, col2Lbl - col1In - 14);
            int inW2 = Math.Max(110, leftW - col2In - 16);

            lblPatient.Location = new Point(col1Lbl, 52);
            cboPatient.SetBounds(col1In, 47, inW1, 28);
            lblDoctor.Location = new Point(col1Lbl, 90);
            cboDoctor.SetBounds(col1In, 85, inW1, 28);
            lblTreatment.Location = new Point(col1Lbl, 128);
            cboTreatment.SetBounds(col1In, 123, inW1, 28);

            lblDate.Location = new Point(col2Lbl, 52);
            dtpDate.SetBounds(col2In, 47, inW2, 28);
            lblTime.Location = new Point(col2Lbl, 90);
            cboTimeSlot.SetBounds(col2In, 85, inW2, 28);
            lblBookingStatus.Location = new Point(col2Lbl, 128);
            cboInitialStatus.SetBounds(col2In, 123, inW2, 28);

            int bBtnY = 172;
            btnSendBooking.SetBounds(leftW - 156, bBtnY, 140, 34);
            btnCheckSlot.SetBounds(btnSendBooking.Left - 114, bBtnY, 106, 34);
            btnSyncCatalog.SetBounds(btnCheckSlot.Left - 114, bBtnY, 106, 34);

            pnlActionsCard.SetBounds(margin + leftW + gap, topRowY, rightW, topRowH);
            lblActionsTitle.Location = new Point(16, 12);
            lblApptCode.Location = new Point(16, 54);
            txtAppointmentCode.SetBounds(100, 49, 100, 30);
            lblNewStatus.Location = new Point(214, 54);
            cboNewStatus.SetBounds(298, 49, Math.Max(100, rightW - 298 - 140 - 16), 28);
            btnUpdateStatus.SetBounds(rightW - 144, 47, 128, 34);

            lblMessage.Location = new Point(16, 104);
            txtRequestMessage.SetBounds(118, 99, rightW - 134, 30);

            btnSendMessage.SetBounds(rightW - 148, 172, 132, 34);
            btnSyncAppointments.SetBounds(btnSendMessage.Left - 164, 172, 156, 34);

            // Bottom row: Grid (left) + History (right)
            int botY = topRowY + topRowH + gap;
            int botH = Math.Max(200, h - botY - margin);

            pnlGridCard.SetBounds(margin, botY, leftW, botH);
            lblGridTitle.Location = new Point(16, 12);
            dgvAppointments.SetBounds(16, 46, leftW - 32, botH - 60);

            pnlHistoryCard.SetBounds(margin + leftW + gap, botY, rightW, botH);
            lblHistoryTitle.Location = new Point(16, 12);
            btnClearHistory.SetBounds(rightW - 96, 10, 80, 30);
            txtHistory.SetBounds(16, 46, rightW - 32, botH - 60);
        }

        private void WireEvents()
        {
            btnConnect.Click += btnConnect_Click;
            btnDisconnect.Click += btnDisconnect_Click;
            btnReconnect.Click += btnReconnect_Click;
            btnSyncCatalog.Click += btnSyncCatalog_Click;
            btnCheckSlot.Click += btnCheckSlot_Click;
            btnSendBooking.Click += btnSendBooking_Click;
            btnUpdateStatus.Click += btnUpdateStatus_Click;
            btnSendMessage.Click += btnSendMessage_Click;
            btnSyncAppointments.Click += btnSyncAppointments_Click;
            btnClearHistory.Click += (s, e) => txtHistory.Clear();

            dgvAppointments.SelectionChanged += (s, e) =>
            {
                AppointmentDto dto = dgvAppointments.CurrentRow?.DataBoundItem as AppointmentDto;
                if (dto != null)
                {
                    txtAppointmentCode.Text = dto.AppointmentCode;
                }
            };

            _client.ConnectionStateChanged += Client_ConnectionStateChanged;
            _client.MessageReceived += Client_MessageReceived;
            _client.LogEvent += Client_LogEvent;
        }

        private void RequestNavigation(string page)
        {
            Action<string> handler = NavigationRequested;
            if (handler != null)
            {
                handler(page);
                return;
            }

            if (page == "Dashboard" || page == "Logout")
            {
                Close();
            }
        }

        private async void btnConnect_Click(object sender, EventArgs e)
        {
            if (_client.IsConnected)
            {
                MessageBox.Show(this, "Client is already connected to the server.",
                    "Already Connected", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string host;
            int port;
            try
            {
                ClinicTcpClient.ValidateEndpoint(txtServerIp.Text, txtPort.Text, out host, out port);
            }
            catch (ArgumentException ex)
            {
                MessageBox.Show(this, ex.Message, "Invalid Connection Settings",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string station = string.IsNullOrWhiteSpace(txtStationName.Text)
                ? "Clinic Station"
                : txtStationName.Text.Trim();

            _connectCts?.Dispose();
            _connectCts = new CancellationTokenSource();

            btnConnect.Enabled = false;
            try
            {
                await _client.ConnectAsync(host, port, station, _connectCts.Token);
                await RequestInitialSyncAsync();
            }
            catch (OperationCanceledException)
            {
                AppendHistory("Info", "Connection cancelled.");
            }
            catch (Exception ex) when (ex is IOException || ex is SocketException)
            {
                AppendHistory("Error", ex.Message);
                MessageBox.Show(this, ex.Message, "Connection Failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                AppendHistory("Error", ex.Message);
                MessageBox.Show(this, "Unable to connect:\n" + ex.Message, "Connection Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!IsDisposed)
                {
                    UpdateConnectionUi(_client.ConnectionState);
                }
            }
        }

        private async void btnDisconnect_Click(object sender, EventArgs e)
        {
            try
            {
                _connectCts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            btnDisconnect.Enabled = false;
            try
            {
                await _client.DisconnectAsync();
            }
            catch (Exception ex)
            {
                AppendHistory("Error", "Disconnect error: " + ex.Message);
            }
            finally
            {
                if (!IsDisposed)
                {
                    UpdateConnectionUi(_client.ConnectionState);
                }
            }
        }

        private async void btnReconnect_Click(object sender, EventArgs e)
        {
            string host;
            int port;
            try
            {
                ClinicTcpClient.ValidateEndpoint(txtServerIp.Text, txtPort.Text, out host, out port);
            }
            catch (ArgumentException ex)
            {
                MessageBox.Show(this, ex.Message, "Invalid Connection Settings",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string station = string.IsNullOrWhiteSpace(txtStationName.Text)
                ? "Clinic Station"
                : txtStationName.Text.Trim();

            _connectCts?.Dispose();
            _connectCts = new CancellationTokenSource();

            btnReconnect.Enabled = false;
            btnConnect.Enabled = false;
            try
            {
                await _client.ReconnectAsync(host, port, station, _connectCts.Token);
                await RequestInitialSyncAsync();
            }
            catch (OperationCanceledException)
            {
                AppendHistory("Info", "Reconnect cancelled.");
            }
            catch (Exception ex)
            {
                AppendHistory("Error", "Reconnect failed: " + ex.Message);
                MessageBox.Show(this, "Reconnect failed:\n" + ex.Message,
                    "Reconnect Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!IsDisposed)
                {
                    UpdateConnectionUi(_client.ConnectionState);
                }
            }
        }

        private async System.Threading.Tasks.Task RequestInitialSyncAsync()
        {
            if (!_client.IsConnected)
            {
                return;
            }
            await _client.SendAsync(ClinicMessage.Create(ClinicMessageTypes.GetCatalog, _client.StationName));
            await _client.SendAsync(ClinicMessage.Create(ClinicMessageTypes.GetAppointments, _client.StationName));
        }

        private async void btnSyncCatalog_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected()) return;
            await SendSafeAsync(ClinicMessage.Create(ClinicMessageTypes.GetCatalog, _client.StationName));
        }

        private async void btnSyncAppointments_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected()) return;
            await SendSafeAsync(ClinicMessage.Create(ClinicMessageTypes.GetAppointments, _client.StationName));
        }

        private async void btnCheckSlot_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected()) return;

            CatalogComboItem doctor = cboDoctor.SelectedItem as CatalogComboItem;
            if (doctor == null)
            {
                MessageBox.Show(this, "Please sync lists and select a doctor first.",
                    "Doctor Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            ClinicMessage req = ClinicMessage.Create(ClinicMessageTypes.CheckSlot, _client.StationName);
            req.DoctorId = doctor.Id;
            req.Date = dtpDate.Value.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            req.Time = Convert.ToString(cboTimeSlot.SelectedItem, CultureInfo.InvariantCulture);
            req.Message = string.Format(CultureInfo.InvariantCulture,
                "Check slot for {0} on {1} at {2}", doctor.Display, req.Date, req.Time);

            await SendSafeAsync(req);
        }

        private async void btnSendBooking_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected()) return;

            CatalogComboItem patient = cboPatient.SelectedItem as CatalogComboItem;
            CatalogComboItem doctor = cboDoctor.SelectedItem as CatalogComboItem;
            CatalogComboItem treatment = cboTreatment.SelectedItem as CatalogComboItem;

            if (patient == null || doctor == null || treatment == null)
            {
                MessageBox.Show(this, "Please sync lists and select a Patient, Doctor, and Treatment.",
                    "Selection Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (dtpDate.Value.Date < DateTime.Today)
            {
                MessageBox.Show(this, "Appointment date cannot be in the past.",
                    "Invalid Date", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            ClinicMessage req = ClinicMessage.Create(ClinicMessageTypes.BookRequest, _client.StationName);
            req.PatientId = patient.Id;
            req.DoctorId = doctor.Id;
            req.TreatmentId = treatment.Id;
            req.Date = dtpDate.Value.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            req.Time = Convert.ToString(cboTimeSlot.SelectedItem, CultureInfo.InvariantCulture);
            req.Status = Convert.ToString(cboInitialStatus.SelectedItem, CultureInfo.InvariantCulture);
            req.Message = string.Format(CultureInfo.InvariantCulture,
                "Book {0} with {1} ({2}) on {3} at {4}",
                patient.Display, doctor.Display, treatment.Display, req.Date, req.Time);

            await SendSafeAsync(req);
        }

        private async void btnUpdateStatus_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected()) return;

            string code = txtAppointmentCode.Text.Trim();
            if (code.Length == 0)
            {
                MessageBox.Show(this, "Enter or select an Appointment Code (for example A001).",
                    "Appointment Code Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtAppointmentCode.Focus();
                return;
            }

            ClinicMessage req = ClinicMessage.Create(ClinicMessageTypes.UpdateStatus, _client.StationName);
            req.AppointmentCode = code;
            req.Status = Convert.ToString(cboNewStatus.SelectedItem, CultureInfo.InvariantCulture);
            req.Message = string.Format(CultureInfo.InvariantCulture,
                "Set {0} status -> {1}", code, req.Status);

            await SendSafeAsync(req);
        }

        private async void btnSendMessage_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected()) return;

            string text = txtRequestMessage.Text.Trim();
            if (text.Length == 0)
            {
                MessageBox.Show(this, "Please enter a coordination message before sending.",
                    "Empty Message", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtRequestMessage.Focus();
                return;
            }

            ClinicMessage req = ClinicMessage.Create(ClinicMessageTypes.ClinicMessage, _client.StationName);
            req.Message = text;

            if (await SendSafeAsync(req))
            {
                txtRequestMessage.Clear();
            }
        }

        private bool EnsureConnected()
        {
            if (_client.IsConnected)
            {
                return true;
            }

            MessageBox.Show(this, "Connect to the Dental Clinic Server before sending requests.",
                "Not Connected", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        private async System.Threading.Tasks.Task<bool> SendSafeAsync(ClinicMessage message)
        {
            try
            {
                await _client.SendAsync(message);
                return true;
            }
            catch (Exception ex)
            {
                AppendHistory("Send Error", ex.Message);
                MessageBox.Show(this, "Failed to send request:\n" + ex.Message,
                    "Network Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                UpdateConnectionUi(_client.ConnectionState);
                return false;
            }
        }

        private void Client_ConnectionStateChanged(object sender, ClientConnectionState state)
        {
            if (IsDisposed || Disposing) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() =>
                {
                    if (!IsDisposed && !Disposing)
                    {
                        UpdateConnectionUi(state);
                    }
                }));
                return;
            }
            UpdateConnectionUi(state);
        }

        private void Client_LogEvent(object sender, NetworkLogEventArgs e)
        {
            if (IsDisposed || Disposing) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() =>
                {
                    if (!IsDisposed && !Disposing)
                    {
                        AppendHistory(e.Category, e.Message, e.Timestamp);
                    }
                }));
                return;
            }
            AppendHistory(e.Category, e.Message, e.Timestamp);
        }

        private void Client_MessageReceived(object sender, ClinicMessage message)
        {
            if (IsDisposed || Disposing) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() =>
                {
                    if (!IsDisposed && !Disposing)
                    {
                        HandleServerMessage(message);
                    }
                }));
                return;
            }
            HandleServerMessage(message);
        }

        private async void HandleServerMessage(ClinicMessage message)
        {
            if (message == null)
            {
                return;
            }

            switch (message.Type)
            {
                case ClinicMessageTypes.CatalogData:
                    PopulateCombo(cboPatient, message.Patients);
                    PopulateCombo(cboDoctor, message.Doctors);
                    PopulateCombo(cboTreatment, message.Treatments);
                    break;

                case ClinicMessageTypes.AppointmentsData:
                    _appointmentsSource.DataSource = message.Appointments ?? new List<AppointmentDto>();
                    break;

                case ClinicMessageTypes.BookAccepted:
                case ClinicMessageTypes.StatusUpdated:
                    if (_client.IsConnected)
                    {
                        try
                        {
                            await _client.SendAsync(ClinicMessage.Create(ClinicMessageTypes.GetAppointments, _client.StationName));
                        }
                        catch
                        {
                        }
                    }
                    break;

                case ClinicMessageTypes.ClinicNotification:
                    AppendHistory("BROADCAST: " + (message.Title ?? "Notification"), message.Message);
                    if (_client.IsConnected &&
                        (message.Title ?? "").IndexOf("Appointment", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        try
                        {
                            await _client.SendAsync(ClinicMessage.Create(ClinicMessageTypes.GetAppointments, _client.StationName));
                        }
                        catch
                        {
                        }
                    }
                    break;
            }
        }

        private static void PopulateCombo(ComboBox combo, List<CatalogEntryDto> entries)
        {
            combo.Items.Clear();
            if (entries == null)
            {
                return;
            }

            foreach (CatalogEntryDto entry in entries)
            {
                combo.Items.Add(new CatalogComboItem
                {
                    Id = entry.Id,
                    Display = string.Format(CultureInfo.InvariantCulture,
                        "{0} - {1}", entry.Code, entry.Name)
                });
            }

            if (combo.Items.Count > 0)
            {
                combo.SelectedIndex = 0;
            }
        }

        private void UpdateConnectionUi(ClientConnectionState state)
        {
            bool connected = state == ClientConnectionState.Connected;
            bool busy = state == ClientConnectionState.Connecting || state == ClientConnectionState.Reconnecting;

            btnConnect.Enabled = state == ClientConnectionState.Disconnected;
            btnDisconnect.Enabled = connected || busy;
            btnReconnect.Enabled = !busy;
            txtServerIp.Enabled = state == ClientConnectionState.Disconnected;
            txtPort.Enabled = state == ClientConnectionState.Disconnected;
            txtStationName.Enabled = state == ClientConnectionState.Disconnected;

            btnSyncCatalog.Enabled = connected;
            btnCheckSlot.Enabled = connected;
            btnSendBooking.Enabled = connected;
            btnUpdateStatus.Enabled = connected;
            btnSendMessage.Enabled = connected;
            btnSyncAppointments.Enabled = connected;

            switch (state)
            {
                case ClientConnectionState.Connected:
                    lblConnectionStatus.Text = string.Format(CultureInfo.InvariantCulture,
                        "CONNECTED ({0}:{1})", _client.LastHost, _client.LastPort);
                    lblConnectionStatus.BackColor = Color.FromArgb(224, 245, 233);
                    lblConnectionStatus.ForeColor = Color.FromArgb(22, 128, 78);
                    break;
                case ClientConnectionState.Connecting:
                    lblConnectionStatus.Text = "CONNECTING...";
                    lblConnectionStatus.BackColor = Color.FromArgb(255, 244, 219);
                    lblConnectionStatus.ForeColor = Color.FromArgb(176, 106, 7);
                    break;
                case ClientConnectionState.Reconnecting:
                    lblConnectionStatus.Text = "RECONNECTING...";
                    lblConnectionStatus.BackColor = Color.FromArgb(255, 244, 219);
                    lblConnectionStatus.ForeColor = Color.FromArgb(176, 106, 7);
                    break;
                default:
                    lblConnectionStatus.Text = "DISCONNECTED";
                    lblConnectionStatus.BackColor = Color.FromArgb(248, 226, 226);
                    lblConnectionStatus.ForeColor = Color.FromArgb(165, 36, 36);
                    break;
            }
        }

        private void AppendHistory(string category, string message, DateTime? timestamp = null)
        {
            DateTime time = timestamp ?? DateTime.Now;
            string line = string.Format(CultureInfo.InvariantCulture,
                "[{0:HH:mm:ss}] [{1}] {2}{3}",
                time, category, message, Environment.NewLine);
            txtHistory.AppendText(line);
        }

        protected override async void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_closingConfirmed && _client.IsConnected)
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
                    _connectCts?.Cancel();
                    await _client.DisconnectAsync();
                }
                catch
                {
                }
                _closingConfirmed = true;
                Close();
                return;
            }

            _client.ConnectionStateChanged -= Client_ConnectionStateChanged;
            _client.MessageReceived -= Client_MessageReceived;
            _client.LogEvent -= Client_LogEvent;
            _connectCts?.Dispose();
            _client.Dispose();
            base.OnFormClosing(e);
        }
    }
}
