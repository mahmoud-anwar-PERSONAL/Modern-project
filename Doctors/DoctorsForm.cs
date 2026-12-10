using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DentalClinic.Shared;

namespace Dental_Clinic___Doctors_PROJECTMODERN
{
    public partial class DoctorsForm : Form
    {
        public Action<string> NavigationRequested { get; set; }

        private ComboBox cboDoctorFilter;
        private Button btnClearSearch;
        private Label lblDoctorCount;
        private Button btnCoordination;
        private Button btnClinicServer;
        private readonly BindingSource _doctorSource = new BindingSource();
        private DataTable _specializations;
        private bool _uiReady;
        private bool _suppressFilter;

        public DoctorsForm()
        {
            InitializeComponent();
            WireNavigation();
            CreatePageControls();
            WireCrud();
        }

        private void CreatePageControls()
        {
            cboDoctorFilter = new ComboBox();
            cboDoctorFilter.Name = "cboDoctorFilter";
            pnlGDV.Controls.Add(cboDoctorFilter);

            btnClearSearch = new Button();
            btnClearSearch.Name = "btnClearSearch";
            pnlGDV.Controls.Add(btnClearSearch);

            lblDoctorCount = new Label();
            lblDoctorCount.AutoSize = false;
            pnlGDV.Controls.Add(lblDoctorCount);
        }

        private void WireCrud()
        {
            btnEditDoctor.Click += (s, e) => EditDoctor();
            btnDeleteDoctor.Click += (s, e) => DeleteDoctor();
            btnClearSearch.Click += (s, e) => ClearFilters();
            txtSearchDoctor.TextChanged += (s, e) => RefreshDoctors();
            cboDoctorFilter.SelectedIndexChanged += (s, e) =>
            {
                if (!_suppressFilter) RefreshDoctors();
            };
            dgvDoctors.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) EditDoctor();
            };
        }

        private void WireNavigation()
        {
            btnPatients.Click += (s, e) => RequestNavigation("Patients");
            btnAppointments.Click += (s, e) => RequestNavigation("Appointments");
            btnDoctors.Click += (s, e) => RequestNavigation("Doctors");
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
            ApplyUnifiedSidebar();
            SetupPageUi();
            ApplyPageLayout();
            RefreshDoctors();
            Resize += (s, args) => ApplyPageLayout();
            VisibleChanged += (s, args) =>
            {
                if (!_uiReady || !Visible) return;
                BuildDoctorFilter();
                RefreshDoctors();
            };
        }

        private void SetupPageUi()
        {
            if (_uiReady)
            {
                return;
            }

            UiTheme.StyleHeader(pnlHeader);
            UiTheme.StyleCard(pnlGDV);
            UiTheme.StyleTitle(lblTitle);
            UiTheme.StyleSubtitle(label1);
            UiTheme.StyleSection(lblDoctorslist);
            UiTheme.StylePrimary(btnAddDoctor, "+ Add Doctor");
            UiTheme.StyleSecondary(btnClearSearch, "Clear");
            UiTheme.StyleAction(btnEditDoctor, "Edit Doctor", Color.Green);
            UiTheme.StyleAction(btnDeleteDoctor, "Delete Doctor", Color.Brown);
            UiTheme.StyleCombo(cboDoctorFilter);
            UiTheme.StyleSearchBox(txtSearchDoctor, "Search name or phone");
            txtSearchDoctor.Text = "";
            UiTheme.StyleGrid(dgvDoctors);
            UiTheme.AddActionCellColors(dgvDoctors, "colSpec");

            dgvDoctors.AutoGenerateColumns = false;
            dgvDoctors.Columns["colID"].DataPropertyName = "DoctorCode";
            dgvDoctors.Columns["colName"].DataPropertyName = "FullName";
            dgvDoctors.Columns["colSpec"].DataPropertyName = "SpecializationName";
            dgvDoctors.Columns["colPhone"].DataPropertyName = "Phone";
            dgvDoctors.DataSource = _doctorSource;

            lblDoctorCount.Font = UiTheme.SmallFont;
            lblDoctorCount.ForeColor = UiTheme.TextMuted;
            lblDoctorCount.TextAlign = ContentAlignment.MiddleLeft;

            pnlContent.BackColor = UiTheme.Background;
            pictureBox2.Visible = false;

            BuildDoctorFilter();
            _uiReady = true;
        }

        private void BuildDoctorFilter()
        {
            string selected = cboDoctorFilter.SelectedIndex > 0
                ? Convert.ToString(cboDoctorFilter.SelectedItem)
                : null;

            try
            {
                _specializations = SqlClinicStore.GetSpecializations();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "Unable to load specializations from the database.\n" + ex.Message,
                    "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            _suppressFilter = true;
            cboDoctorFilter.Items.Clear();
            cboDoctorFilter.Items.Add("All Specializations");
            foreach (DataRow specialization in _specializations.Rows)
            {
                cboDoctorFilter.Items.Add(Convert.ToString(specialization["Name"]));
            }

            int index = 0;
            if (!string.IsNullOrEmpty(selected))
            {
                int found = cboDoctorFilter.Items.IndexOf(selected);
                if (found > 0) index = found;
            }
            cboDoctorFilter.SelectedIndex = index;
            _suppressFilter = false;
        }

        private void ClearFilters()
        {
            _suppressFilter = true;
            txtSearchDoctor.Text = "";
            cboDoctorFilter.SelectedIndex = 0;
            _suppressFilter = false;
            RefreshDoctors();
        }

        private void ApplyPageLayout()
        {
            if (pnlContent == null || pnlContent.ClientSize.Width < 480)
            {
                return;
            }

            pnlHeader.Height = 112;
            lblTitle.Location = new Point(40, 24);
            label1.Location = new Point(40, 82);
            btnAddDoctor.SetBounds(pnlHeader.ClientSize.Width - 200, 34, 160, 44);

            pnlGDV.SetBounds(40, 32, pnlContent.ClientSize.Width - 80, pnlContent.ClientSize.Height - 64);

            int cardWidth = pnlGDV.ClientSize.Width;
            int cardHeight = pnlGDV.ClientSize.Height;

            lblDoctorslist.Text = "All Doctors";
            lblDoctorslist.Location = new Point(24, 20);

            int right = cardWidth - 24;
            btnClearSearch.SetBounds(right - 70, 16, 70, 34);
            txtSearchDoctor.SetBounds(right - 70 - 8 - 190, 18, 190, 32);
            cboDoctorFilter.SetBounds(right - 70 - 8 - 190 - 8 - 170, 18, 170, 32);

            StyleSearchCue();

            int actionTop = cardHeight - 56;
            btnDeleteDoctor.SetBounds(cardWidth - 164, actionTop, 140, 36);
            btnEditDoctor.SetBounds(btnDeleteDoctor.Left - 142, actionTop, 130, 36);
            lblDoctorCount.SetBounds(24, actionTop + 7, 320, 22);

            dgvDoctors.SetBounds(24, 62, cardWidth - 48, actionTop - 76);
        }

        private void StyleSearchCue()
        {
            if (txtSearchDoctor.Text.Length == 0)
            {
                UiTheme.SetPlaceholder(txtSearchDoctor, "Search name or phone");
            }
        }

        private void RefreshDoctors()
        {
            if (!_uiReady)
            {
                return;
            }

            try
            {
                string filter = txtSearchDoctor.Text.Trim();
                string specialization = cboDoctorFilter.SelectedIndex > 0
                    ? Convert.ToString(cboDoctorFilter.SelectedItem)
                    : null;
                int? selectedId = SelectedDoctorId();

                DataTable doctors;
                if (specialization == null)
                {
                    doctors = SqlClinicStore.GetDoctors();
                }
                else
                {
                    int specializationId = FindSpecializationId(specialization);
                    doctors = specializationId > 0
                        ? SqlClinicStore.GetDoctorsBySpecialization(specializationId)
                        : SqlClinicStore.GetDoctors();
                }

                DataView view = doctors.DefaultView;
                if (filter.Length > 0)
                {
                    string term = EscapeRowFilter(filter);
                    view.RowFilter = string.Format(
                        "DoctorCode LIKE '%{0}%' OR FullName LIKE '%{0}%' OR SpecializationName LIKE '%{0}%' OR Phone LIKE '%{0}%'",
                        term);
                }

                _doctorSource.DataSource = view;

                lblDoctorCount.Text = string.Format("Showing {0} of {1} doctors",
                    view.Count, doctors.Rows.Count);
                RestoreSelection(selectedId);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "Unable to load doctors from the database.\n" + ex.Message,
                    "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static string EscapeRowFilter(string value)
        {
            return value.Replace("'", "''").Replace("[", "[[]");
        }

        private int FindSpecializationId(string name)
        {
            if (_specializations == null)
            {
                return 0;
            }
            foreach (DataRow row in _specializations.Rows)
            {
                if (string.Equals(Convert.ToString(row["Name"]), name, StringComparison.OrdinalIgnoreCase))
                {
                    return Convert.ToInt32(row["SpecializationId"]);
                }
            }
            return 0;
        }

        private string[] SpecializationNames()
        {
            if (_specializations == null)
            {
                _specializations = SqlClinicStore.GetSpecializations();
            }

            List<string> names = new List<string>();
            foreach (DataRow row in _specializations.Rows)
            {
                names.Add(Convert.ToString(row["Name"]));
            }
            return names.ToArray();
        }

        private int? SelectedDoctorId()
        {
            DataRowView row = _doctorSource.Current as DataRowView;
            if (row == null)
            {
                return null;
            }
            object value = row["DoctorId"];
            return value == null || value == DBNull.Value ? (int?)null : Convert.ToInt32(value);
        }

        private void RestoreSelection(int? id)
        {
            if (!id.HasValue) return;
            foreach (DataGridViewRow row in dgvDoctors.Rows)
            {
                DataRowView view = row.DataBoundItem as DataRowView;
                if (view != null && Convert.ToInt32(view["DoctorId"]) == id.Value)
                {
                    row.Selected = true;
                    dgvDoctors.CurrentCell = row.Cells[0];
                    return;
                }
            }
        }

        private void btnAddDoctor_Click(object sender, EventArgs e)
        {
            AddDoctor();
        }

        private void AddDoctor()
        {
            string[] specializations;
            try
            {
                specializations = SpecializationNames();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "Unable to load specializations from the database.\n" + ex.Message,
                    "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            string defaultSpecialization = specializations.Contains("General Dentist")
                ? "General Dentist"
                : (specializations.Length > 0 ? specializations[0] : null);

            EditorField[] fields =
            {
                EditorField.Text("Name", "Full name", ""),
                EditorField.Choice("Specialization", "Specialization", specializations, defaultSpecialization),
                EditorField.Text("Phone", "Phone (7-15 digits)", "")
            };

            using (RecordEditorForm editor = new RecordEditorForm("Add Doctor", fields,
                values => ValidateDoctor(values, null)))
            {
                if (editor.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    DoctorData doctor = new DoctorData
                    {
                        DoctorCode = SqlClinicStore.GetNextDoctorCode(),
                        FullName = editor.GetText("Name").Trim(),
                        Phone = NormalizePhone(editor.GetText("Phone")),
                        SpecializationId = FindSpecializationId(editor.GetChoice("Specialization"))
                    };

                    SqlClinicStore.InsertDoctor(doctor);
                    BuildDoctorFilter();
                    ClearFilters();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this,
                        "Unable to add the doctor to the database.\n" + ex.Message,
                        "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void EditDoctor()
        {
            DataRowView row = _doctorSource.Current as DataRowView;
            if (row == null)
            {
                MessageBox.Show(this, "Please select a doctor to edit.", "Edit Doctor",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int doctorId = Convert.ToInt32(row["DoctorId"]);
            string doctorCode = Convert.ToString(row["DoctorCode"]);

            string[] specializations;
            try
            {
                specializations = SpecializationNames();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "Unable to load specializations from the database.\n" + ex.Message,
                    "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            EditorField[] fields =
            {
                EditorField.Text("Name", "Full name", Convert.ToString(row["FullName"])),
                EditorField.Choice("Specialization", "Specialization", specializations,
                    Convert.ToString(row["SpecializationName"])),
                EditorField.Text("Phone", "Phone (7-15 digits)", Convert.ToString(row["Phone"]))
            };

            using (RecordEditorForm editor = new RecordEditorForm("Edit Doctor - " + doctorCode, fields,
                values => ValidateDoctor(values, doctorId)))
            {
                if (editor.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    DoctorData doctor = new DoctorData
                    {
                        DoctorCode = doctorCode,
                        FullName = editor.GetText("Name").Trim(),
                        Phone = NormalizePhone(editor.GetText("Phone")),
                        SpecializationId = FindSpecializationId(editor.GetChoice("Specialization"))
                    };

                    SqlClinicStore.UpdateDoctor(doctorId, doctor);
                    BuildDoctorFilter();
                    RefreshDoctors();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this,
                        "Unable to update the doctor.\n" + ex.Message,
                        "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private string ValidateDoctor(Dictionary<string, object> values, int? doctorId)
        {
            try
            {
                string name = Convert.ToString(values["Name"]).Trim();
                if (SqlClinicStore.DoctorNameExists(name, doctorId))
                {
                    return "A doctor with this name already exists.";
                }

                string phone = NormalizePhone(Convert.ToString(values["Phone"]));
                int digits = 0;
                foreach (char c in phone)
                {
                    if (char.IsDigit(c)) digits++;
                    else if (c != ' ' && c != '+' && c != '-' && c != '(' && c != ')')
                    {
                        return "Phone may contain digits, spaces, +, - and parentheses only.";
                    }
                }
                if (digits < 7 || digits > 15)
                {
                    return "Phone must contain between 7 and 15 digits.";
                }

                foreach (string specialization in SpecializationNames())
                {
                    if (string.Equals(specialization, Convert.ToString(values["Specialization"]),
                        StringComparison.OrdinalIgnoreCase))
                    {
                        return null;
                    }
                }

                return "Please select a valid specialization.";
            }
            catch (Exception ex)
            {
                return "Unable to validate the doctor.\n" + ex.Message;
            }
        }

        private static string NormalizePhone(string phone)
        {
            return (phone ?? "").Trim();
        }

        private void DeleteDoctor()
        {
            DataRowView row = _doctorSource.Current as DataRowView;
            if (row == null)
            {
                MessageBox.Show(this, "Please select a doctor to delete.", "Delete Doctor",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int doctorId = Convert.ToInt32(row["DoctorId"]);
            string doctorCode = Convert.ToString(row["DoctorCode"]);
            string doctorName = Convert.ToString(row["FullName"]);

            try
            {
                int related = SqlClinicStore.GetAppointmentCountForDoctor(doctorId);
                if (related > 0)
                {
                    MessageBox.Show(this,
                        string.Format("{0} has {1} appointment(s). Cancel or reassign those appointments before deleting the doctor.",
                            doctorName, related),
                        "Doctor is in use", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                DialogResult answer = MessageBox.Show(this,
                    string.Format("Delete doctor {0} - {1}?", doctorCode, doctorName),
                    "Delete Doctor", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes)
                {
                    return;
                }

                SqlClinicStore.DeleteDoctor(doctorId);
                BuildDoctorFilter();
                RefreshDoctors();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "Unable to delete the doctor.\n" + ex.Message,
                    "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ApplyUnifiedSidebar()
        {
            pnlSidebar.Width = 240;
            pnlSidebar.BackColor = Color.FromArgb(35, 75, 130);
            pictureBox1.Visible = false;

            pbLogo.BackColor = Color.Transparent;
            pbLogo.SizeMode = PictureBoxSizeMode.Zoom;
            pbLogo.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            pbLogo.SetBounds(20, 12, 120, 120);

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
            StyleNavButton(btnAppointments, "Appointments", 2, false);
            StyleNavButton(btnDoctors, "Doctors", 3, true);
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

        private void Form1_Load(object sender, EventArgs e)
        {
        }

        private void dgvDoctors_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {
        }

        private void btnDashboard_Click(object sender, EventArgs e)
        {
            RequestNavigation("Dashboard");
        }
    }
}
