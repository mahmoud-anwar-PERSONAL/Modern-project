using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DentalClinic.Shared;

namespace DentalClinicManagementSystem
{
    public partial class ReportsForm : Form
    {
        public Action<string> NavigationRequested { get; set; }

        private PictureBox _sidebarLogo;
        private Button btnPatients;
        private Button btnAppointments;
        private Button btnDoctors;
        private Button btnTreatments;
        private Button btnReports;
        private Button btnCoordination;
        private Button btnClinicServer;
        private Button btnLogout;

        private DateTimePicker dtpFrom;
        private DateTimePicker dtpTo;
        private ComboBox cboDoctor;
        private Button btnApplyFilters;
        private Button btnClearFilters;
        private Label lblFrom;
        private Label lblTo;
        private Label lblDoctorFilter;

        private ProgressBar prgExport;
        private Label lblExportStatus;
        private Button btnExportReport;
        private Button btnCancelExport;
        private Button btnRunAudit;

        private CancellationTokenSource _reportLoadCts;
        private CancellationTokenSource _exportCts;
        private ClinicBackgroundMonitor _auditMonitor;
        private bool _isExporting;
        private bool _uiReady;
        private bool _suppressFilter;

        private readonly BindingSource _monthlySource = new BindingSource();

        private sealed class DoctorOption
        {
            public int? Id { get; set; }
            public string Name { get; set; }

            public override string ToString()
            {
                return Name;
            }
        }

        public ReportsForm()
        {
            InitializeComponent();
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
                this.Close();
            }
        }

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyUnifiedSidebar();
            SetupReportsUi();
            ApplyPageLayout();
            ResetDateRange();
            Resize += (s, args) => ApplyPageLayout();
            Activated += async (s, args) =>
            {
                if (!_uiReady) return;
                BuildDoctorFilter();
                await RefreshReportAsync();
            };
            await RefreshReportAsync();
        }

        private void SetupReportsUi()
        {
            if (_uiReady)
            {
                return;
            }

            UiTheme.StyleHeader(pnlHeader);
            UiTheme.StyleTitle(lblPageTitle);
            UiTheme.StyleSubtitle(lblPageSubtitle);
            UiTheme.StyleCard(pnlMonthlySummary);
            UiTheme.StyleSection(lblMonthlySummary);
            UiTheme.StyleGrid(dgvMonthlySummary);

            StyleStatCard(pnlPatients, lblPatientsValue, lblPatientsTitle);
            StyleStatCard(pnlAppointments, lblAppointmentsValue, lblAppointmentsTitle);
            StyleStatCard(pnlTreatments, lblTreatmentsValue, lblTreatmentsTitle);
            StyleStatCard(pnlRevenue, lblRevenueValue, lblRevenueTitle);
            lblPatientsTitle.Text = "Patients (filtered)";
            lblAppointmentsTitle.Text = "Appointments (filtered)";
            lblTreatmentsTitle.Text = "Treatments Used";
            lblRevenueTitle.Text = "Revenue (EGP)";

            lblFrom = MakeFilterLabel("From");
            lblTo = MakeFilterLabel("To");
            lblDoctorFilter = MakeFilterLabel("Doctor");
            pnlMonthlySummary.Controls.Add(lblFrom);
            pnlMonthlySummary.Controls.Add(lblTo);
            pnlMonthlySummary.Controls.Add(lblDoctorFilter);

            dtpFrom = new DateTimePicker();
            UiTheme.StyleDate(dtpFrom);
            pnlMonthlySummary.Controls.Add(dtpFrom);

            dtpTo = new DateTimePicker();
            UiTheme.StyleDate(dtpTo);
            pnlMonthlySummary.Controls.Add(dtpTo);

            cboDoctor = new ComboBox();
            UiTheme.StyleCombo(cboDoctor);
            cboDoctor.SelectedIndexChanged += async (s, e) =>
            {
                if (!_suppressFilter) await RefreshReportAsync();
            };
            pnlMonthlySummary.Controls.Add(cboDoctor);

            btnApplyFilters = new Button();
            UiTheme.StylePrimary(btnApplyFilters, "Apply");
            btnApplyFilters.Click += async (s, e) => await RefreshReportAsync();
            pnlMonthlySummary.Controls.Add(btnApplyFilters);

            btnClearFilters = new Button();
            UiTheme.StyleSecondary(btnClearFilters, "Clear");
            btnClearFilters.Click += async (s, e) => await ClearFiltersAsync();
            pnlMonthlySummary.Controls.Add(btnClearFilters);

            prgExport = new ProgressBar();
            prgExport.Minimum = 0;
            prgExport.Maximum = 100;
            prgExport.Value = 0;
            pnlMonthlySummary.Controls.Add(prgExport);

            lblExportStatus = new Label();
            lblExportStatus.AutoSize = false;
            lblExportStatus.Font = UiTheme.SmallFont;
            lblExportStatus.ForeColor = UiTheme.TextMuted;
            lblExportStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblExportStatus.Text = "Ready: export filtered report or run background audit.";
            pnlMonthlySummary.Controls.Add(lblExportStatus);

            btnExportReport = new Button();
            UiTheme.StylePrimary(btnExportReport, "Export Report (CSV)");
            btnExportReport.Click += btnExportReport_Click;
            pnlMonthlySummary.Controls.Add(btnExportReport);

            btnCancelExport = new Button();
            UiTheme.StyleAction(btnCancelExport, "Cancel", Color.FromArgb(185, 48, 48));
            btnCancelExport.Enabled = false;
            btnCancelExport.Click += btnCancelExport_Click;
            pnlMonthlySummary.Controls.Add(btnCancelExport);

            btnRunAudit = new Button();
            UiTheme.StyleSecondary(btnRunAudit, "Run Audit Thread");
            btnRunAudit.Click += btnRunAudit_Click;
            pnlMonthlySummary.Controls.Add(btnRunAudit);

            _auditMonitor = new ClinicBackgroundMonitor();
            _auditMonitor.AuditUpdated += AuditMonitor_AuditUpdated;

            dgvMonthlySummary.AutoGenerateColumns = false;
            dgvMonthlySummary.DataSource = _monthlySource;

            colMonth.HeaderText = "Month";
            colMonth.FillWeight = 140F;
            colMonth.DataPropertyName = "MonthLabel";
            colPatients.HeaderText = "Patients";
            colPatients.FillWeight = 100F;
            colPatients.DataPropertyName = "Patients";
            colAppointments.HeaderText = "Appointments";
            colAppointments.FillWeight = 120F;
            colAppointments.DataPropertyName = "Appointments";
            colTreatments.HeaderText = "Treatments Used";
            colTreatments.FillWeight = 115F;
            colTreatments.DataPropertyName = "Treatments";
            colRevenue.HeaderText = "Revenue (EGP)";
            colRevenue.FillWeight = 120F;
            colRevenue.DataPropertyName = "Revenue";
            colRevenue.DefaultCellStyle.Format = "N0";

            BuildDoctorFilter();
            _uiReady = true;
        }

        private static Label MakeFilterLabel(string text)
        {
            Label label = new Label();
            label.AutoSize = true;
            label.Text = text;
            label.Font = UiTheme.SmallBoldFont;
            label.ForeColor = UiTheme.TextPrimary;
            label.BackColor = Color.Transparent;
            return label;
        }

        private static void StyleStatCard(Panel card, Label value, Label title)
        {
            value.AutoSize = true;
            value.Location = new Point(24, 40);
            value.Font = new Font("Segoe UI", 20F, FontStyle.Bold);
            value.ForeColor = Color.White;
            title.AutoSize = true;
            title.Location = new Point(24, 98);
            title.Font = new Font("Segoe UI", 10F, FontStyle.Regular);
            title.ForeColor = Color.White;
        }

        private void BuildDoctorFilter()
        {
            DoctorOption selected = cboDoctor.SelectedItem as DoctorOption;
            int? selectedId = selected != null ? selected.Id : null;

            _suppressFilter = true;
            try
            {
                cboDoctor.Items.Clear();
                cboDoctor.Items.Add(new DoctorOption { Id = null, Name = "All Doctors" });

                foreach (DataRow row in SqlClinicStore.GetDoctors().Rows)
                {
                    cboDoctor.Items.Add(new DoctorOption
                    {
                        Id = Convert.ToInt32(row["DoctorId"], CultureInfo.InvariantCulture),
                        Name = Convert.ToString(row["FullName"], CultureInfo.InvariantCulture)
                    });
                }

                int index = 0;
                if (selectedId.HasValue)
                {
                    for (int i = 1; i < cboDoctor.Items.Count; i++)
                    {
                        DoctorOption option = (DoctorOption)cboDoctor.Items[i];
                        if (option.Id == selectedId)
                        {
                            index = i;
                            break;
                        }
                    }
                }
                cboDoctor.SelectedIndex = index;
            }
            catch (Exception ex)
            {
                cboDoctor.Items.Clear();
                cboDoctor.Items.Add(new DoctorOption { Id = null, Name = "All Doctors" });
                cboDoctor.SelectedIndex = 0;
                MessageBox.Show(this, "Unable to load the doctor filter.\n\n" + ex.Message,
                    "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _suppressFilter = false;
            }
        }

        private void ResetDateRange()
        {
            DateTime from = DateTime.Today;
            DateTime to = DateTime.Today;

            try
            {
                DataTable range = SqlClinicStore.GetAppointmentDateRange();
                if (range.Rows.Count > 0)
                {
                    DataRow row = range.Rows[0];
                    if (row["MinDate"] != DBNull.Value)
                    {
                        from = Convert.ToDateTime(row["MinDate"], CultureInfo.InvariantCulture);
                    }
                    if (row["MaxDate"] != DBNull.Value)
                    {
                        to = Convert.ToDateTime(row["MaxDate"], CultureInfo.InvariantCulture);
                    }
                }
            }
            catch (Exception)
            {
                from = DateTime.Today;
                to = DateTime.Today;
            }

            dtpFrom.Value = from;
            dtpTo.Value = to;
        }

        private async Task ClearFiltersAsync()
        {
            _suppressFilter = true;
            cboDoctor.SelectedIndex = 0;
            _suppressFilter = false;
            ResetDateRange();
            await RefreshReportAsync();
        }

        private void ApplyPageLayout()
        {
            if (pnlContent == null || pnlContent.ClientSize.Width < 480 || !_uiReady)
            {
                return;
            }

            pnlHeader.Height = 112;
            lblPageTitle.Location = new Point(40, 24);
            lblPageSubtitle.Location = new Point(40, 82);

            int contentWidth = pnlContent.ClientSize.Width;
            int contentHeight = pnlContent.ClientSize.Height;

            int gap = 20;
            int cardWidth = (contentWidth - 80 - gap * 3) / 4;
            Panel[] cards = { pnlPatients, pnlAppointments, pnlTreatments, pnlRevenue };
            for (int i = 0; i < cards.Length; i++)
            {
                cards[i].SetBounds(40 + (i * (cardWidth + gap)), 24, cardWidth, 132);
            }

            pnlMonthlySummary.SetBounds(40, 176, contentWidth - 80, contentHeight - 200);

            lblMonthlySummary.Location = new Point(24, 20);

            int filterTop = 56;
            lblFrom.Location = new Point(24, filterTop + 8);
            dtpFrom.SetBounds(68, filterTop, 130, 30);
            lblTo.Location = new Point(214, filterTop + 8);
            dtpTo.SetBounds(244, filterTop, 130, 30);
            lblDoctorFilter.Location = new Point(390, filterTop + 8);
            cboDoctor.SetBounds(444, filterTop, 180, 30);

            int right = pnlMonthlySummary.ClientSize.Width - 24;
            btnClearFilters.SetBounds(right - 80, filterTop - 2, 80, 34);
            btnApplyFilters.SetBounds(right - 80 - 8 - 90, filterTop - 2, 90, 34);

            int footerTop = pnlMonthlySummary.ClientSize.Height - 54;
            dgvMonthlySummary.SetBounds(24, 104,
                pnlMonthlySummary.ClientSize.Width - 48,
                Math.Max(120, footerTop - 116));

            btnRunAudit.SetBounds(right - 146, footerTop, 146, 36);
            btnCancelExport.SetBounds(btnRunAudit.Left - 8 - 90, footerTop, 90, 36);
            btnExportReport.SetBounds(btnCancelExport.Left - 8 - 170, footerTop, 170, 36);

            int progLeft = 24;
            int progWidth = Math.Max(140, Math.Min(220, btnExportReport.Left - progLeft - 14));
            prgExport.SetBounds(progLeft, footerTop + 2, progWidth, 14);
            lblExportStatus.SetBounds(progLeft, footerTop + 18, Math.Max(160, btnExportReport.Left - progLeft - 12), 22);
        }

        private async Task RefreshReportAsync()
        {
            if (!_uiReady || IsDisposed)
            {
                return;
            }

            DateTime from = dtpFrom.Value.Date;
            DateTime to = dtpTo.Value.Date;
            if (from > to)
            {
                MessageBox.Show(this, "The From date must be on or before the To date.",
                    "Invalid date range", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            DoctorOption option = cboDoctor.SelectedItem as DoctorOption;
            int? doctorId = option != null ? option.Id : null;

            _reportLoadCts?.Cancel();
            _reportLoadCts?.Dispose();
            _reportLoadCts = new CancellationTokenSource();
            CancellationToken token = _reportLoadCts.Token;

            try
            {
                Task<DataTable> summaryTask = SqlClinicStore.GetReportSummaryAsync(from, to, doctorId, token);
                Task<DataTable> monthlyTask = SqlClinicStore.GetMonthlySummaryAsync(from, to, doctorId, token);

                await Task.WhenAll(summaryTask, monthlyTask);
                if (token.IsCancellationRequested || IsDisposed)
                {
                    return;
                }

                DataTable summary = summaryTask.Result;
                if (summary.Rows.Count > 0)
                {
                    DataRow row = summary.Rows[0];
                    lblPatientsValue.Text = Convert.ToInt32(row["Patients"], CultureInfo.InvariantCulture).ToString("N0");
                    lblAppointmentsValue.Text = Convert.ToInt32(row["Appointments"], CultureInfo.InvariantCulture).ToString("N0");
                    lblTreatmentsValue.Text = Convert.ToInt32(row["Treatments"], CultureInfo.InvariantCulture).ToString("N0");
                    lblRevenueValue.Text = Convert.ToDecimal(row["Revenue"], CultureInfo.InvariantCulture).ToString("N0");
                }
                else
                {
                    lblPatientsValue.Text = "0";
                    lblAppointmentsValue.Text = "0";
                    lblTreatmentsValue.Text = "0";
                    lblRevenueValue.Text = "0";
                }

                DataTable monthly = monthlyTask.Result;
                CultureInfo culture = CultureInfo.GetCultureInfo("en-US");

                DataTable display = new DataTable();
                display.Columns.Add("MonthLabel", typeof(string));
                display.Columns.Add("Patients", typeof(int));
                display.Columns.Add("Appointments", typeof(int));
                display.Columns.Add("Treatments", typeof(int));
                display.Columns.Add("Revenue", typeof(decimal));

                foreach (DataRow row in monthly.Rows)
                {
                    int year = Convert.ToInt32(row["Year"], CultureInfo.InvariantCulture);
                    int month = Convert.ToInt32(row["Month"], CultureInfo.InvariantCulture);
                    string label = new DateTime(year, month, 1).ToString("MMMM yyyy", culture);

                    display.Rows.Add(
                        label,
                        Convert.ToInt32(row["Patients"], CultureInfo.InvariantCulture),
                        Convert.ToInt32(row["Appointments"], CultureInfo.InvariantCulture),
                        Convert.ToInt32(row["Treatments"], CultureInfo.InvariantCulture),
                        Convert.ToDecimal(row["Revenue"], CultureInfo.InvariantCulture));
                }

                _monthlySource.DataSource = display;
            }
            catch (OperationCanceledException)
            {
                // Superseded by newer filter selection or closing.
            }
            catch (ClinicDataException ex)
            {
                if (!IsDisposed)
                {
                    MessageBox.Show(this, ex.Message, "Database Error",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    MessageBox.Show(this, "Unable to build the report.\n\n" + ex.Message,
                        "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private async void btnExportReport_Click(object sender, EventArgs e)
        {
            if (_isExporting)
            {
                return;
            }

            DateTime from = dtpFrom.Value.Date;
            DateTime to = dtpTo.Value.Date;
            if (from > to)
            {
                MessageBox.Show(this, "The From date must be on or before the To date.",
                    "Invalid date range", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string defaultFile = string.Format(CultureInfo.InvariantCulture,
                "DentalClinic_Report_{0:yyyyMMdd}_{1:yyyyMMdd}.csv", from, to);

            string outputPath;
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Export Dental Clinic Report";
                dialog.Filter = "CSV Files (*.csv)|*.csv|All Files (*.*)|*.*";
                dialog.FileName = defaultFile;
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }
                outputPath = dialog.FileName;
            }

            DoctorOption option = cboDoctor.SelectedItem as DoctorOption;
            int? doctorId = option != null ? option.Id : null;

            _isExporting = true;
            btnExportReport.Enabled = false;
            btnCancelExport.Enabled = true;
            btnApplyFilters.Enabled = false;
            btnClearFilters.Enabled = false;
            prgExport.Value = 0;
            lblExportStatus.ForeColor = UiTheme.Primary;
            lblExportStatus.Text = "Processing: starting export...";

            _exportCts?.Dispose();
            _exportCts = new CancellationTokenSource();

            IProgress<ReportExportProgress> progress = new Progress<ReportExportProgress>(report =>
            {
                if (IsDisposed) return;
                prgExport.Value = Math.Max(prgExport.Minimum, Math.Min(prgExport.Maximum, report.Percentage));
                lblExportStatus.Text = report.StatusText;
                if (report.State == ReportExportState.Completed)
                {
                    lblExportStatus.ForeColor = Color.FromArgb(22, 128, 78);
                }
                else if (report.State == ReportExportState.Cancelled)
                {
                    lblExportStatus.ForeColor = Color.FromArgb(176, 106, 7);
                }
                else if (report.State == ReportExportState.Failed)
                {
                    lblExportStatus.ForeColor = Color.FromArgb(190, 48, 48);
                }
            });

            try
            {
                ReportExportSummary summary = await ClinicReportService.ExportClinicReportAsync(
                    from, to, doctorId, outputPath, progress, _exportCts.Token);

                if (!IsDisposed)
                {
                    MessageBox.Show(this,
                        string.Format(CultureInfo.InvariantCulture,
                            "Report exported successfully!\n\nAppointments: {0}\nDoctors: {1}\nCompleted Revenue: {2:N2} EGP\nFile: {3}",
                            summary.TotalAppointments, summary.DoctorsProcessed, summary.TotalRevenue, summary.OutputPath),
                        "Export Completed", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed)
                {
                    prgExport.Value = 0;
                    lblExportStatus.ForeColor = Color.FromArgb(176, 106, 7);
                    lblExportStatus.Text = "Cancelled: export stopped safely. Ready to restart.";
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    prgExport.Value = 0;
                    lblExportStatus.ForeColor = Color.FromArgb(190, 48, 48);
                    lblExportStatus.Text = "Failed: " + ex.Message;
                    MessageBox.Show(this, "Report export failed:\n\n" + ex.Message,
                        "Export Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            finally
            {
                _isExporting = false;
                if (!IsDisposed)
                {
                    btnExportReport.Enabled = true;
                    btnCancelExport.Enabled = false;
                    btnApplyFilters.Enabled = true;
                    btnClearFilters.Enabled = true;
                }
            }
        }

        private void btnCancelExport_Click(object sender, EventArgs e)
        {
            if (_exportCts != null)
            {
                btnCancelExport.Enabled = false;
                lblExportStatus.Text = "Cancelling export...";
                try
                {
                    _exportCts.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }

        private void btnRunAudit_Click(object sender, EventArgs e)
        {
            if (_auditMonitor == null || _auditMonitor.IsRunning)
            {
                return;
            }

            btnRunAudit.Enabled = false;
            lblExportStatus.ForeColor = UiTheme.Primary;
            lblExportStatus.Text = "Background worker thread running clinic integrity audit...";
            _auditMonitor.RunSingleAuditInThread();
        }

        private void AuditMonitor_AuditUpdated(ClinicAuditSnapshot snapshot)
        {
            if (IsDisposed || Disposing)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(new Action(() =>
                {
                    if (!IsDisposed && !Disposing)
                    {
                        ApplyAuditSnapshot(snapshot);
                    }
                }));
                return;
            }

            ApplyAuditSnapshot(snapshot);
        }

        private void ApplyAuditSnapshot(ClinicAuditSnapshot snapshot)
        {
            btnRunAudit.Enabled = true;
            if (snapshot == null)
            {
                return;
            }

            if (!string.IsNullOrEmpty(snapshot.ErrorMessage))
            {
                lblExportStatus.ForeColor = Color.FromArgb(190, 48, 48);
                lblExportStatus.Text = snapshot.SummaryText;
                return;
            }

            lblExportStatus.ForeColor = Color.FromArgb(22, 128, 78);
            lblExportStatus.Text = snapshot.SummaryText;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try { _reportLoadCts?.Cancel(); } catch (ObjectDisposedException) { }
            try { _exportCts?.Cancel(); } catch (ObjectDisposedException) { }
            if (_auditMonitor != null)
            {
                _auditMonitor.AuditUpdated -= AuditMonitor_AuditUpdated;
                _auditMonitor.Dispose();
                _auditMonitor = null;
            }
            _reportLoadCts?.Dispose();
            _exportCts?.Dispose();
            base.OnFormClosing(e);
        }

        private void ApplyUnifiedSidebar()
        {
            pnlSidebar.Width = 240;
            pnlSidebar.BackColor = Color.FromArgb(35, 75, 130);
            lblBrand.Visible = false;
            lblBrandSub.Visible = false;

            if (_sidebarLogo == null)
            {
                _sidebarLogo = new PictureBox();
                _sidebarLogo.Name = "picSidebarLogo";
                _sidebarLogo.BackColor = Color.Transparent;
                _sidebarLogo.SizeMode = PictureBoxSizeMode.Zoom;
                _sidebarLogo.Image = (Image)new ComponentResourceManager(typeof(DashboardForm)).GetObject("pictlogo.Image");
                pnlSidebar.Controls.Add(_sidebarLogo);
            }
            _sidebarLogo.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            _sidebarLogo.SetBounds(20, 12, 120, 120);

            if (btnPatients == null)
            {
                btnPatients = CreateNavButton("btnPatients", "Patients", () => RequestNavigation("Patients"));
                btnAppointments = CreateNavButton("btnAppointments", "Appointments", () => RequestNavigation("Appointments"));
                btnDoctors = CreateNavButton("btnDoctors", "Doctors", () => RequestNavigation("Doctors"));
                btnTreatments = CreateNavButton("btnTreatments", "Treatments", () => RequestNavigation("Treatments"));
                btnReports = CreateNavButton("btnReports", "Reports", () => RequestNavigation("Reports"));
                btnCoordination = CreateNavButton("btnCoordination", "Coordination", () => RequestNavigation("Coordination"));
                btnClinicServer = CreateNavButton("btnClinicServer", "Clinic Server", () => RequestNavigation("ClinicServer"));
                btnLogout = CreateLogoutButton();
            }

            StyleNavButton(btnDashboard, "Dashboard", 0, false);
            StyleNavButton(btnPatients, "Patients", 1, false);
            StyleNavButton(btnAppointments, "Appointments", 2, false);
            StyleNavButton(btnDoctors, "Doctors", 3, false);
            StyleNavButton(btnTreatments, "Treatments", 4, false);
            StyleNavButton(btnReports, "Reports", 5, true);
            StyleNavButton(btnCoordination, "Coordination", 6, false);
            StyleNavButton(btnClinicServer, "Clinic Server", 7, false);
            StyleLogoutButton(btnLogout);
        }

        private Button CreateNavButton(string name, string text, Action navigate)
        {
            Button button = new Button();
            button.Name = name;
            button.Text = text;
            button.Click += (s, e) => navigate();
            pnlSidebar.Controls.Add(button);
            return button;
        }

        private Button CreateLogoutButton()
        {
            Button button = new Button();
            button.Name = "btnLogout";
            button.Text = "Log Out";
            button.Click += (s, e) => RequestNavigation("Logout");
            pnlSidebar.Controls.Add(button);
            return button;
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
            button.BackColor = active ? Color.FromArgb(38, 95, 155) : Color.FromArgb(35, 75, 130);
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = active ? Color.FromArgb(38, 95, 155) : Color.FromArgb(55, 105, 170);
            button.FlatAppearance.MouseDownBackColor = active ? Color.FromArgb(38, 95, 155) : Color.FromArgb(31, 78, 134);
            button.UseVisualStyleBackColor = false;
            button.Cursor = Cursors.Hand;
            button.Visible = true;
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
            button.BackColor = Color.FromArgb(35, 75, 130);
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(55, 105, 170);
            button.FlatAppearance.MouseDownBackColor = Color.FromArgb(31, 78, 134);
            button.UseVisualStyleBackColor = false;
            button.Cursor = Cursors.Hand;
            button.Visible = true;
        }

        private void btnDashboard_Click(object sender, EventArgs e)
        {
            RequestNavigation("Dashboard");
        }
    }
}
