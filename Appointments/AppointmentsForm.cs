using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using DentalClinic.Shared;

namespace AppointmentsForm
{
    public partial class AppointmentsForm : Form
    {
        public Action<string> NavigationRequested { get; set; }

        private Panel pnlTopBand;
        private Panel pnlTableCard;
        private Label lblSubtitle;
        private Label lblAllAppointments;
        private Label lblAppointmentCount;
        private TextBox txtSearchAppointments;
        private Button btnClearSearch;
        private Button btnEditAppointment;
        private Button btnDeleteAppointment;
        private ComboBox cboAppointmentStatus;
        private DateTimePicker dtpAppointmentDate;
        private Button btnCoordination;
        private Button btnClinicServer;
        private bool _uiReady;
        private bool _suppressFilter;

        private readonly BindingSource _appointmentSource = new BindingSource();

        private static readonly string[] TimeSlots = BuildTimeSlots();
        private static readonly string[] TimeDisplays = TimeSlots.Select(DisplaySlot).ToArray();
        private static readonly string[] Statuses = { "Confirmed", "Pending", "Completed", "Cancelled" };
        private const string SearchHint = "Search by code, patient, doctor or treatment";

        private static string DisplaySlot(string slot)
        {
            TimeSpan time = TimeSpan.Parse(slot, CultureInfo.InvariantCulture);
            return DateTime.Today.Add(time).ToString("hh:mm tt", CultureInfo.InvariantCulture);
        }

        private static string DisplayAppointmentTime(TimeSpan time)
        {
            return DateTime.Today.Add(time).ToString("hh:mm tt", CultureInfo.InvariantCulture);
        }

        private static string DisplayAppointmentDate(DateTime date)
        {
            return date.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
        }

        public AppointmentsForm()
        {
            InitializeComponent();
            WireNavigation();
        }

        private static string[] BuildTimeSlots()
        {
            List<string> slots = new List<string>();
            for (int hour = 9; hour < 17; hour++)
            {
                slots.Add(hour.ToString("00") + ":00");
                slots.Add(hour.ToString("00") + ":30");
            }
            return slots.ToArray();
        }

        private void WireCrud()
        {
            btnNewAppointment.Click += (s, e) => AddAppointment();
            btnEditAppointment.Click += (s, e) => EditAppointment();
            btnDeleteAppointment.Click += (s, e) => DeleteAppointment();
            btnClearSearch.Click += (s, e) => ClearFilters();
            txtSearchAppointments.TextChanged += (s, e) => RefreshAppointments();
            dgvAppointments.CellFormatting += dgvAppointments_CellFormatting;
            dgvAppointments.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) EditAppointment();
            };
        }

        private void dgvAppointments_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0)
            {
                return;
            }
            if (dgvAppointments.Columns[e.ColumnIndex].Name != "Time")
            {
                return;
            }
            if (e.Value is TimeSpan)
            {
                e.Value = DisplayAppointmentTime((TimeSpan)e.Value);
                e.FormattingApplied = true;
            }
        }

        private void WireNavigation()
        {
            btnPatients.Click += (s, e) => RequestNavigation("Patients");
            btnAppointments.Click += (s, e) => RequestNavigation("Appointments");
            btnTreatments.Click += (s, e) => RequestNavigation("Treatments");
            btnReports.Click += (s, e) => RequestNavigation("Reports");
            btnLogout.Click += (s, e) => RequestNavigation("Logout");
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

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            WindowState = FormWindowState.Maximized;
            ApplyUnifiedSidebar();
            SetupPageUi();
            ApplyPageLayout();
            RefreshAppointments();
            Resize += (s, args) => ApplyPageLayout();
            VisibleChanged += (s, args) =>
            {
                if (!_uiReady || !Visible) return;
                RefreshAppointments();
            };
        }

        private void EnsureLayoutPanels()
        {
            if (pnlTopBand != null)
            {
                return;
            }

            pnlTopBand = new Panel();
            pnlTopBand.Name = "pnlTopBand";
            pnlTopBand.Dock = DockStyle.Top;
            pnlTopBand.BackColor = Color.White;
            pnlMain.Controls.Add(pnlTopBand);
            pnlTopBand.BringToFront();
            pnlTopBand.Controls.Add(lblTitle);
            pnlTopBand.Controls.Add(btnNewAppointment);

            lblSubtitle = new Label();
            lblSubtitle.AutoSize = true;
            lblSubtitle.Text = "Manage patient appointments and schedules";
            pnlTopBand.Controls.Add(lblSubtitle);

            pnlTableCard = new Panel();
            pnlTableCard.Name = "pnlTableCard";
            pnlTableCard.BackColor = Color.White;
            pnlMain.Controls.Add(pnlTableCard);
            pnlTableCard.BringToFront();
            pnlTableCard.Controls.Add(dgvAppointments);

            lblAllAppointments = new Label();
            lblAllAppointments.AutoSize = true;
            lblAllAppointments.Text = "All Appointments";
            pnlTableCard.Controls.Add(lblAllAppointments);

            txtSearchAppointments = new TextBox();
            txtSearchAppointments.Name = "txtSearchAppointments";
            pnlTableCard.Controls.Add(txtSearchAppointments);

            btnClearSearch = new Button();
            btnClearSearch.Name = "btnClearSearch";
            pnlTableCard.Controls.Add(btnClearSearch);

            btnEditAppointment = new Button();
            btnEditAppointment.Name = "btnEditAppointment";
            pnlTableCard.Controls.Add(btnEditAppointment);

            btnDeleteAppointment = new Button();
            btnDeleteAppointment.Name = "btnDeleteAppointment";
            pnlTableCard.Controls.Add(btnDeleteAppointment);

            cboAppointmentStatus = new ComboBox();
            cboAppointmentStatus.Name = "cboAppointmentStatus";
            cboAppointmentStatus.DropDownStyle = ComboBoxStyle.DropDownList;
            cboAppointmentStatus.SelectedIndexChanged += (s, e) =>
            {
                if (!_suppressFilter) RefreshAppointments();
            };
            pnlTableCard.Controls.Add(cboAppointmentStatus);

            dtpAppointmentDate = new DateTimePicker();
            dtpAppointmentDate.Name = "dtpAppointmentDate";
            dtpAppointmentDate.Format = DateTimePickerFormat.Short;
            dtpAppointmentDate.ShowCheckBox = true;
            dtpAppointmentDate.Checked = false;
            dtpAppointmentDate.Value = DateTime.Today;
            dtpAppointmentDate.ValueChanged += (s, e) =>
            {
                if (!_suppressFilter) RefreshAppointments();
            };
            pnlTableCard.Controls.Add(dtpAppointmentDate);

            lblAppointmentCount = new Label();
            lblAppointmentCount.AutoSize = false;
            pnlTableCard.Controls.Add(lblAppointmentCount);
        }

        private void SetupPageUi()
        {
            if (_uiReady)
            {
                return;
            }

            EnsureLayoutPanels();
            WireCrud();
            label1.Visible = false;
            pictureBox1.Visible = false;
            pnlMain.BackColor = UiTheme.Background;

            UiTheme.StyleHeader(pnlTopBand);
            UiTheme.StyleCard(pnlTableCard);
            UiTheme.StyleTitle(lblTitle);
            UiTheme.StyleSubtitle(lblSubtitle);
            UiTheme.StyleSection(lblAllAppointments);
            UiTheme.StylePrimary(btnNewAppointment, "+ New Appointment");
            UiTheme.StyleSecondary(btnClearSearch, "Clear");
            UiTheme.StyleAction(btnEditAppointment, "Edit", Color.Green);
            UiTheme.StyleAction(btnDeleteAppointment, "Delete", Color.Red);
            UiTheme.StyleSearchBox(txtSearchAppointments, SearchHint);
            UiTheme.StyleGrid(dgvAppointments);
            UiTheme.StyleCombo(cboAppointmentStatus);
            UiTheme.StyleDate(dtpAppointmentDate);
            UiTheme.AddActionCellColors(dgvAppointments, "Status");

            lblAppointmentCount.Font = UiTheme.SmallFont;
            lblAppointmentCount.ForeColor = UiTheme.TextMuted;
            lblAppointmentCount.TextAlign = ContentAlignment.MiddleLeft;

            dgvAppointments.AutoGenerateColumns = false;
            dgvAppointments.DataSource = _appointmentSource;
            EnsureAppointmentColumns();
            PopulateStatusFilter();
            _uiReady = true;
        }

        private void PopulateStatusFilter()
        {
            _suppressFilter = true;
            cboAppointmentStatus.Items.Clear();
            cboAppointmentStatus.Items.Add("All Statuses");
            foreach (string status in Statuses)
            {
                cboAppointmentStatus.Items.Add(status);
            }
            cboAppointmentStatus.SelectedIndex = 0;
            _suppressFilter = false;
        }

        private void EnsureAppointmentColumns()
        {
            if (!dgvAppointments.Columns.Contains("Treatment"))
            {
                DataGridViewTextBoxColumn treatment = new DataGridViewTextBoxColumn();
                treatment.Name = "Treatment";
                treatment.HeaderText = "Treatment";
                treatment.ReadOnly = true;
                treatment.MinimumWidth = 8;
                treatment.SortMode = DataGridViewColumnSortMode.NotSortable;
                dgvAppointments.Columns.Insert(3, treatment);
            }

            ID.HeaderText = "ID";
            ID.FillWeight = 50F;
            ID.DataPropertyName = "AppointmentCode";
            Patient.HeaderText = "Patient";
            Patient.FillWeight = 145F;
            Patient.DataPropertyName = "PatientName";
            Doctor.HeaderText = "Doctor";
            Doctor.FillWeight = 135F;
            Doctor.DataPropertyName = "DoctorName";
            dgvAppointments.Columns["Treatment"].FillWeight = 135F;
            dgvAppointments.Columns["Treatment"].DataPropertyName = "TreatmentName";
            Date.HeaderText = "Date";
            Date.FillWeight = 95F;
            Date.DataPropertyName = "AppointmentDate";
            Date.DefaultCellStyle.Format = "dd/MM/yyyy";
            Time.HeaderText = "Time";
            Time.FillWeight = 80F;
            Time.DataPropertyName = "AppointmentTime";
            Status.HeaderText = "Status";
            Status.FillWeight = 90F;
            Status.DataPropertyName = "Status";
        }

        private void ClearFilters()
        {
            _suppressFilter = true;
            txtSearchAppointments.Text = "";
            if (cboAppointmentStatus.Items.Count > 0)
            {
                cboAppointmentStatus.SelectedIndex = 0;
            }
            dtpAppointmentDate.Checked = false;
            _suppressFilter = false;
            RefreshAppointments();
        }

        private void ApplyPageLayout()
        {
            if (pnlMain == null || pnlMain.ClientSize.Width < 480 || pnlTopBand == null)
            {
                return;
            }

            pnlTopBand.Height = 112;
            lblTitle.Location = new Point(40, 24);
            lblSubtitle.Location = new Point(40, 82);
            btnNewAppointment.SetBounds(pnlTopBand.ClientSize.Width - 214, 34, 190, 44);

            pnlTableCard.SetBounds(40, 144, pnlMain.ClientSize.Width - 80, pnlMain.ClientSize.Height - 184);

            int cardWidth = pnlTableCard.ClientSize.Width;
            int cardHeight = pnlTableCard.ClientSize.Height;

            lblAllAppointments.Location = new Point(24, 20);

            int right = cardWidth - 24;
            btnClearSearch.SetBounds(right - 70, 16, 70, 34);
            txtSearchAppointments.SetBounds(right - 70 - 8 - 220, 18, 220, 32);
            cboAppointmentStatus.SetBounds(txtSearchAppointments.Left - 8 - 150, 18, 150, 32);
            dtpAppointmentDate.SetBounds(cboAppointmentStatus.Left - 8 - 140, 18, 140, 32);

            int actionTop = cardHeight - 56;
            btnDeleteAppointment.SetBounds(cardWidth - 134, actionTop, 110, 36);
            btnEditAppointment.SetBounds(btnDeleteAppointment.Left - 122, actionTop, 110, 36);
            lblAppointmentCount.SetBounds(24, actionTop + 7, 360, 22);

            dgvAppointments.SetBounds(24, 62, cardWidth - 48, actionTop - 76);

            if (txtSearchAppointments.Text.Length == 0)
            {
                UiTheme.SetPlaceholder(txtSearchAppointments, SearchHint);
            }
        }

        private void RefreshAppointments()
        {
            if (!_uiReady)
            {
                return;
            }

            try
            {
                string filter = txtSearchAppointments.Text.Trim();
                int? selectedId = SelectedAppointmentId();
                string status = cboAppointmentStatus.SelectedIndex > 0
                    ? Convert.ToString(cboAppointmentStatus.SelectedItem)
                    : null;

                DataTable table = dtpAppointmentDate.Checked
                    ? SqlClinicStore.GetAppointmentsByDateStatus(dtpAppointmentDate.Value.Date, status)
                    : SqlClinicStore.GetAppointmentsByStatus(status);

                DataView view = table.DefaultView;
                if (filter.Length > 0)
                {
                    string term = EscapeRowFilter(filter);
                    view.RowFilter = string.Format(
                        "AppointmentCode LIKE '%{0}%' OR PatientName LIKE '%{0}%' OR " +
                        "DoctorName LIKE '%{0}%' OR TreatmentName LIKE '%{0}%' OR Status LIKE '%{0}%'",
                        term);
                }

                _appointmentSource.DataSource = view;
                lblAppointmentCount.Text = string.Format("Showing {0} of {1} appointments",
                    view.Count, table.Rows.Count);
                RestoreSelection(selectedId);
            }
            catch (ClinicDataException ex)
            {
                MessageBox.Show(this, ex.Message, "Database Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Unable to load the appointments.\n\n" + ex.Message,
                    "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static string EscapeRowFilter(string value)
        {
            return value.Replace("'", "''").Replace("[", "[[]");
        }

        private int? SelectedAppointmentId()
        {
            DataRowView row = _appointmentSource.Current as DataRowView;
            if (row == null || row.Row.Table.Columns.Contains("AppointmentId") == false)
            {
                return null;
            }
            return Convert.ToInt32(row["AppointmentId"]);
        }

        private void RestoreSelection(int? id)
        {
            if (!id.HasValue) return;
            foreach (DataGridViewRow row in dgvAppointments.Rows)
            {
                DataRowView bound = row.DataBoundItem as DataRowView;
                if (bound != null && Convert.ToInt32(bound["AppointmentId"]) == id.Value)
                {
                    row.Selected = true;
                    dgvAppointments.CurrentCell = row.Cells[0];
                    return;
                }
            }
        }

        private static string[] BuildChoiceOptions(DataTable table, string idColumn, string nameColumn)
        {
            return table.Rows.Cast<DataRow>()
                .Select(row => Convert.ToInt32(row[idColumn], CultureInfo.InvariantCulture)
                    + " - " + Convert.ToString(row[nameColumn], CultureInfo.InvariantCulture))
                .ToArray();
        }

        private static int ExtractId(string choice)
        {
            if (string.IsNullOrEmpty(choice)) return 0;
            int index = choice.IndexOf(" - ", StringComparison.Ordinal);
            string value = index > 0 ? choice.Substring(0, index) : choice;
            int id;
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out id) ? id : 0;
        }

        private void AddAppointment()
        {
            try
            {
                DataTable patients = SqlClinicStore.GetPatients();
                DataTable doctors = SqlClinicStore.GetDoctors();
                DataTable treatments = SqlClinicStore.GetTreatments();
                if (patients.Rows.Count == 0 || doctors.Rows.Count == 0 || treatments.Rows.Count == 0)
                {
                    MessageBox.Show(this,
                        "Add at least one patient, doctor and treatment before creating an appointment.",
                        "Cannot Add Appointment", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                string[] patientOptions = BuildChoiceOptions(patients, "PatientId", "FullName");
                string[] doctorOptions = BuildChoiceOptions(doctors, "DoctorId", "FullName");
                string[] treatmentOptions = BuildChoiceOptions(treatments, "TreatmentId", "Name");

                EditorField[] fields =
                {
                    EditorField.Choice("Patient", "Patient", patientOptions, null),
                    EditorField.Choice("Doctor", "Doctor", doctorOptions, null),
                    EditorField.Choice("Treatment", "Treatment", treatmentOptions, null),
                    EditorField.Date("Date", "Appointment date", DateTime.Today),
                    EditorField.Choice("Time", "Time", TimeDisplays, TimeDisplays[0]),
                    EditorField.Choice("Status", "Status", Statuses, "Confirmed")
                };

                using (RecordEditorForm editor = new RecordEditorForm("New Appointment", fields,
                    values => ValidateAppointment(values, null, true)))
                {
                    if (editor.ShowDialog(this) != DialogResult.OK)
                    {
                        return;
                    }

                    AppointmentData appointment = new AppointmentData();
                    appointment.PatientId = ExtractId(editor.GetChoice("Patient"));
                    appointment.DoctorId = ExtractId(editor.GetChoice("Doctor"));
                    appointment.TreatmentId = ExtractId(editor.GetChoice("Treatment"));
                    appointment.AppointmentDate = editor.GetDate("Date").Date;
                    appointment.AppointmentTime = ResolveTime(editor.GetChoice("Time"));
                    appointment.Status = editor.GetChoice("Status");

                    SqlClinicStore.BookAppointment(appointment);
                    txtSearchAppointments.Text = "";
                    RefreshAppointments();
                }
            }
            catch (ClinicDataException ex)
            {
                MessageBox.Show(this, ex.Message, "Database Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Unable to add the appointment.\n\n" + ex.Message,
                    "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void EditAppointment()
        {
            DataRowView row = _appointmentSource.Current as DataRowView;
            if (row == null)
            {
                MessageBox.Show(this, "Please select an appointment to edit.", "Edit Appointment",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                int appointmentId = Convert.ToInt32(row["AppointmentId"], CultureInfo.InvariantCulture);
                DataTable patients = SqlClinicStore.GetPatients();
                DataTable doctors = SqlClinicStore.GetDoctors();
                DataTable treatments = SqlClinicStore.GetTreatments();

                string[] patientOptions = BuildChoiceOptions(patients, "PatientId", "FullName");
                string[] doctorOptions = BuildChoiceOptions(doctors, "DoctorId", "FullName");
                string[] treatmentOptions = BuildChoiceOptions(treatments, "TreatmentId", "Name");

                List<string> timeOptions = TimeDisplays.ToList();
                string currentTime = DisplayAppointmentTime((TimeSpan)row["AppointmentTime"]);
                if (!timeOptions.Contains(currentTime))
                {
                    timeOptions.Add(currentTime);
                }

                EditorField[] fields =
                {
                    EditorField.Choice("Patient", "Patient", patientOptions,
                        row["PatientId"] + " - " + row["PatientName"]),
                    EditorField.Choice("Doctor", "Doctor", doctorOptions,
                        row["DoctorId"] + " - " + row["DoctorName"]),
                    EditorField.Choice("Treatment", "Treatment", treatmentOptions,
                        row["TreatmentId"] + " - " + row["TreatmentName"]),
                    EditorField.Date("Date", "Appointment date", Convert.ToDateTime(row["AppointmentDate"])),
                    EditorField.Choice("Time", "Time", timeOptions.ToArray(), currentTime),
                    EditorField.Choice("Status", "Status", Statuses, Convert.ToString(row["Status"]))
                };

                using (RecordEditorForm editor = new RecordEditorForm(
                    "Edit Appointment - " + Convert.ToString(row["AppointmentCode"]), fields,
                    values => ValidateAppointment(values, appointmentId, false)))
                {
                    if (editor.ShowDialog(this) != DialogResult.OK)
                    {
                        return;
                    }

                    AppointmentData appointment = new AppointmentData();
                    appointment.AppointmentCode = Convert.ToString(row["AppointmentCode"]);
                    appointment.PatientId = ExtractId(editor.GetChoice("Patient"));
                    appointment.DoctorId = ExtractId(editor.GetChoice("Doctor"));
                    appointment.TreatmentId = ExtractId(editor.GetChoice("Treatment"));
                    appointment.AppointmentDate = editor.GetDate("Date").Date;
                    appointment.AppointmentTime = ResolveTime(editor.GetChoice("Time"));
                    appointment.Status = editor.GetChoice("Status");

                    SqlClinicStore.UpdateAppointment(appointmentId, appointment);
                    RefreshAppointments();
                }
            }
            catch (ClinicDataException ex)
            {
                MessageBox.Show(this, ex.Message, "Database Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Unable to update the appointment.\n\n" + ex.Message,
                    "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static TimeSpan ResolveTime(string display)
        {
            int index = Array.IndexOf(TimeDisplays, display);
            if (index >= 0)
            {
                return TimeSpan.Parse(TimeSlots[index], CultureInfo.InvariantCulture);
            }

            DateTime parsed;
            if (DateTime.TryParseExact(display, "hh:mm tt", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out parsed))
            {
                return parsed.TimeOfDay;
            }
            return TimeSpan.Zero;
        }

        private string ValidateAppointment(Dictionary<string, object> values, int? appointmentId, bool isNew)
        {
            DateTime date;
            try
            {
                date = Convert.ToDateTime(values["Date"], CultureInfo.InvariantCulture).Date;
            }
            catch
            {
                return "Please select a valid appointment date.";
            }

            if (isNew && date < DateTime.Today)
            {
                return "Appointment date cannot be in the past.";
            }

            int doctorId = ExtractId(Convert.ToString(values["Doctor"]));
            TimeSpan time = ResolveTime(Convert.ToString(values["Time"]));
            if (doctorId <= 0)
            {
                return "Please select a doctor.";
            }

            try
            {
                if (SqlClinicStore.AppointmentSlotExists(doctorId, date, time, appointmentId))
                {
                    return "This doctor already has an appointment on " +
                        DisplayAppointmentDate(date) + " at " +
                        DisplayAppointmentTime(time) + ".";
                }
            }
            catch (Exception ex)
            {
                return "Unable to verify the appointment slot: " + ex.Message;
            }

            return null;
        }

        private void DeleteAppointment()
        {
            DataRowView row = _appointmentSource.Current as DataRowView;
            if (row == null)
            {
                MessageBox.Show(this, "Please select an appointment to delete.", "Delete Appointment",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int appointmentId = Convert.ToInt32(row["AppointmentId"], CultureInfo.InvariantCulture);
            string summary = string.Format("{0} - {1} with {2} on {3} at {4}",
                Convert.ToString(row["AppointmentCode"]),
                Convert.ToString(row["PatientName"]),
                Convert.ToString(row["DoctorName"]),
                DisplayAppointmentDate(Convert.ToDateTime(row["AppointmentDate"])),
                DisplayAppointmentTime((TimeSpan)row["AppointmentTime"]));

            DialogResult answer = MessageBox.Show(this,
                "Delete this appointment?\n\n" + summary,
                "Delete Appointment", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes)
            {
                return;
            }

            try
            {
                SqlClinicStore.DeleteAppointment(appointmentId);
                RefreshAppointments();
            }
            catch (ClinicDataException ex)
            {
                MessageBox.Show(this, ex.Message, "Database Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Unable to delete the appointment.\n\n" + ex.Message,
                    "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ApplyUnifiedSidebar()
        {
            pnlSidebar.Width = 240;
            pnlSidebar.BackColor = Color.FromArgb(35, 75, 130);

            picLogo.BackColor = Color.Transparent;
            picLogo.SizeMode = PictureBoxSizeMode.Zoom;
            picLogo.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            picLogo.SetBounds(20, 12, 120, 120);

            if (btnCoordination == null)
            {
                btnCoordination = new Button { Name = "btnCoordination", Text = "Coordination" };
                btnCoordination.Click += (s, e) => RequestNavigation("Coordination");
                pnlSidebar.Controls.Add(btnCoordination);
            }
            if (btnClinicServer == null)
            {
                btnClinicServer = new Button { Name = "btnClinicServer", Text = "Clinic Server" };
                btnClinicServer.Click += (s, e) => RequestNavigation("ClinicServer");
                pnlSidebar.Controls.Add(btnClinicServer);
            }

            StyleNavButton(btnDashboard, "Dashboard", 0, false);
            StyleNavButton(btnPatients, "Patients", 1, false);
            StyleNavButton(btnAppointments, "Appointments", 2, true);
            StyleNavButton(btnDoctors, "Doctors", 3, false);
            StyleNavButton(btnTreatments, "Treatments", 4, false);
            StyleNavButton(btnReports, "Reports", 5, false);
            StyleNavButton(btnCoordination, "Coordination", 6, false);
            StyleNavButton(btnClinicServer, "Clinic Server", 7, false);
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

        private void panel1_Paint(object sender, PaintEventArgs e)
        {

        }

        private void button3_Click(object sender, EventArgs e)
        {
            RequestNavigation("Doctors");
        }

        private void button5_Click(object sender, EventArgs e)
        {
            RequestNavigation("Logout");
        }

        private void lblTitle_Click(object sender, EventArgs e)
        {

        }

        private void dgvAppointments_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {

        }

        private void AppointmentsForm_Load(object sender, EventArgs e)
        {

        }

        private void pnlMain_Paint(object sender, PaintEventArgs e)
        {

        }

        private void btnDashboard_Click(object sender, EventArgs e)
        {
            RequestNavigation("Dashboard");
        }
    }
}
