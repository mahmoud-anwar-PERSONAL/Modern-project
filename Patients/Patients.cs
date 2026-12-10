using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DentalClinic.Shared;
using System.Data;

namespace WinFormsApp2
{
    public partial class MainForm : Form
    {
        public Action<string> NavigationRequested { get; set; }

        private TextBox txtSearchPatients;
        private Button btnClearSearch;
        private Label lblPatientsSubtitle;
        private Label lblPatientCount;
        private ComboBox cboPatientStatus;
        private Button btnCoordination;
        private Button btnClinicServer;
        private readonly BindingSource _patientsSource = new BindingSource();
        private bool _uiReady;
        private bool _suppressStatusFilter;

        private static readonly string[] PatientStatuses = { "Active", "Follow-up", "Completed" };

        public MainForm()
        {
            InitializeComponent();
            WireNavigation();
            CreatePageControls();
            WireCrud();
        }

        private void CreatePageControls()
        {
            lblPatientsSubtitle = new Label();
            lblPatientsSubtitle.AutoSize = true;
            lblPatientsSubtitle.Text = "Manage patient records and contact details";
            pnlHeader.Controls.Add(lblPatientsSubtitle);

            txtSearchPatients = new TextBox();
            txtSearchPatients.Name = "txtSearchPatients";
            panel1.Controls.Add(txtSearchPatients);

            btnClearSearch = new Button();
            btnClearSearch.Name = "btnClearSearch";
            panel1.Controls.Add(btnClearSearch);

            lblPatientCount = new Label();
            lblPatientCount.AutoSize = false;
            panel1.Controls.Add(lblPatientCount);

            cboPatientStatus = new ComboBox();
            cboPatientStatus.Name = "cboPatientStatus";
            panel1.Controls.Add(cboPatientStatus);
        }

        private void WireCrud()
        {
            btnAddPatient.Click += btnAddPatient_Click;
            button8.Click += (s, e) => EditPatient();
            button9.Click += (s, e) => DeletePatient();
            button10.Click += (s, e) => RefreshPatients();
            btnClearSearch.Click += (s, e) =>
            {
                txtSearchPatients.Text = "";
                RefreshPatients();
            };
            txtSearchPatients.TextChanged += (s, e) => RefreshPatients();
            cboPatientStatus.SelectedIndexChanged += (s, e) =>
            {
                if (!_suppressStatusFilter) RefreshPatients();
            };
            dgvPatients.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) EditPatient();
            };
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyUnifiedSidebar();
            SetupPageUi();
            ApplyPageLayout();
            RefreshPatients();
            Resize += (s, args) => ApplyPageLayout();
            VisibleChanged += (s, args) =>
            {
                if (!_uiReady || !Visible) return;
                RefreshPatients();
            };
        }

        private void SetupPageUi()
        {
            if (_uiReady)
            {
                return;
            }

            UiTheme.StyleHeader(pnlHeader);
            UiTheme.StyleCard(panel1);
            UiTheme.StyleTitle(lblTitle);
            UiTheme.StyleSubtitle(lblPatientsSubtitle);
            UiTheme.StyleSection(label1);
            UiTheme.StylePrimary(btnAddPatient, "+ Add Patient");
            UiTheme.StylePrimary(button10, "Search");
            UiTheme.StyleSecondary(btnClearSearch, "Clear");
            UiTheme.StyleAction(button8, "Edit", Color.Green);
            UiTheme.StyleAction(button9, "Delete", Color.Red);
            UiTheme.StyleSearchBox(txtSearchPatients, "Search by patient ID or name");
            UiTheme.StyleCombo(cboPatientStatus);
            UiTheme.StyleGrid(dgvPatients);
            UiTheme.AddActionCellColors(dgvPatients, "colStatus");

            PopulateStatusFilter();
            dgvPatients.AutoGenerateColumns = false;
            dgvPatients.DataSource = _patientsSource;

            lblPatientCount.Font = UiTheme.SmallFont;
            lblPatientCount.ForeColor = UiTheme.TextMuted;
            lblPatientCount.TextAlign = ContentAlignment.MiddleLeft;

            pnlContent.BackColor = UiTheme.Background;
            pictureBox1.Visible = false;

            EnsurePatientColumns();

            _uiReady = true;
        }

        private void PopulateStatusFilter()
        {
            _suppressStatusFilter = true;
            cboPatientStatus.Items.Clear();
            cboPatientStatus.Items.Add("All Statuses");
            cboPatientStatus.Items.AddRange(PatientStatuses);
            cboPatientStatus.SelectedIndex = 0;
            _suppressStatusFilter = false;
        }

        private void EnsurePatientColumns()
        {
            RemoveColumn("colTreatment");
            RemoveColumn("colInsurance");
            RemoveColumn("colRoom");

            if (!dgvPatients.Columns.Contains("colPatientId"))
            {
                dgvPatients.Columns.Insert(0, MakeColumn("colPatientId", "Patient ID", 60));
            }
            if (!dgvPatients.Columns.Contains("colAge"))
            {
                dgvPatients.Columns.Insert(3, MakeColumn("colAge", "Age", 55));
            }
            if (!dgvPatients.Columns.Contains("colGender"))
            {
                dgvPatients.Columns.Insert(4, MakeColumn("colGender", "Gender", 75));
            }
            if (!dgvPatients.Columns.Contains("colAddress"))
            {
                dgvPatients.Columns.Insert(5, MakeColumn("colAddress", "Address", 230));
            }

            colName.FillWeight = 150F;
            colDate.FillWeight = 105F;
            colStatus.FillWeight = 95F;
            dgvPatients.Columns["colPatientId"].FillWeight = 62F;
            dgvPatients.Columns["colAge"].FillWeight = 55F;
            dgvPatients.Columns["colGender"].FillWeight = 75F;
            dgvPatients.Columns["colAddress"].FillWeight = 230F;

            dgvPatients.Columns["colPatientId"].DataPropertyName = "PatientCode";
            dgvPatients.Columns["colName"].DataPropertyName = "FullName";
            dgvPatients.Columns["colDate"].DataPropertyName = "RegistrationDate";
            dgvPatients.Columns["colDate"].DefaultCellStyle.Format = "dd MMM yyyy";
            dgvPatients.Columns["colAge"].DataPropertyName = "Age";
            dgvPatients.Columns["colGender"].DataPropertyName = "Gender";
            dgvPatients.Columns["colAddress"].DataPropertyName = "Address";
            dgvPatients.Columns["colStatus"].DataPropertyName = "Status";
        }

        private void RemoveColumn(string name)
        {
            if (dgvPatients.Columns.Contains(name))
            {
                dgvPatients.Columns.Remove(name);
            }
        }

        private static DataGridViewTextBoxColumn MakeColumn(string name, string header, float weight)
        {
            DataGridViewTextBoxColumn column = new DataGridViewTextBoxColumn();
            column.Name = name;
            column.HeaderText = header;
            column.FillWeight = weight;
            column.MinimumWidth = 8;
            column.ReadOnly = true;
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
            column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            return column;
        }

        private void ApplyPageLayout()
        {
            if (pnlContent == null || pnlContent.ClientSize.Width < 480)
            {
                return;
            }

            pnlHeader.Height = 112;
            lblTitle.Location = new Point(40, 24);
            lblPatientsSubtitle.Location = new Point(40, 82);

            btnAddPatient.SetBounds(pnlHeader.ClientSize.Width - 200, 34, 160, 44);

            int contentWidth = pnlContent.ClientSize.Width;
            int contentHeight = pnlContent.ClientSize.Height;
            int contentTop = pnlHeader.Height;
            panel1.SetBounds(40, contentTop + 32, contentWidth - 80, contentHeight - contentTop - 64);

            int cardWidth = panel1.ClientSize.Width;
            int cardHeight = panel1.ClientSize.Height;

            label1.Text = "All Patients";
            label1.Location = new Point(24, 20);

            int right = cardWidth - 24;
            button10.SetBounds(right - 100, 16, 100, 34);
            btnClearSearch.SetBounds(right - 100 - 8 - 76, 16, 76, 34);
            txtSearchPatients.SetBounds(right - 100 - 8 - 76 - 8 - 220, 18, 220, 32);
            cboPatientStatus.SetBounds(right - 100 - 8 - 76 - 8 - 220 - 8 - 140, 18, 140, 32);

            int actionTop = cardHeight - 56;
            button9.SetBounds(cardWidth - 144, actionTop, 120, 36);
            button8.SetBounds(button9.Left - 122, actionTop, 110, 36);
            lblPatientCount.SetBounds(24, actionTop + 7, 320, 22);

            dgvPatients.SetBounds(24, 64, cardWidth - 48, actionTop - 78);
        }


        private void RefreshPatients()
        {
            if (dgvPatients == null || !_uiReady)
            {
                return;
            }

            try
            {
                string filter = txtSearchPatients == null
                    ? ""
                    : txtSearchPatients.Text.Trim();
                int? selectedId = SelectedPatientId();

                string status = cboPatientStatus.SelectedIndex > 0
                    ? Convert.ToString(cboPatientStatus.SelectedItem)
                    : null;

                DataTable patients = status == null
                    ? SqlClinicStore.GetPatients()
                    : SqlClinicStore.GetPatientsByStatus(status);

                DataView view = patients.DefaultView;
                if (filter.Length > 0)
                {
                    string term = EscapeRowFilter(filter);
                    view.RowFilter = string.Format(
                        "PatientCode LIKE '%{0}%' OR FullName LIKE '%{0}%'", term);
                }

                _patientsSource.DataSource = view;

                lblPatientCount.Text = string.Format(
                    "Showing {0} of {1} patients",
                    view.Count,
                    patients.Rows.Count
                );

                RestoreSelection(selectedId);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this,
                    "Unable to load patients from the database.\n" + ex.Message,
                    "Database Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
            }
        }

        private static string EscapeRowFilter(string value)
        {
            return value.Replace("'", "''").Replace("[", "[[]");
        }

        private int? SelectedPatientId()
        {
            DataRowView row = _patientsSource.Current as DataRowView;
            if (row == null)
            {
                return null;
            }
            object value = row["PatientId"];
            return value == null || value == DBNull.Value
                ? (int?)null
                : Convert.ToInt32(value);
        }

        private void RestoreSelection(int? id)
        {
            if (!id.HasValue)
            {
                return;
            }
            foreach (DataGridViewRow row in dgvPatients.Rows)
            {
                DataRowView view = row.DataBoundItem as DataRowView;
                if (view != null && Convert.ToInt32(view["PatientId"]) == id.Value)
                {
                    row.Selected = true;
                    dgvPatients.CurrentCell = row.Cells[0];
                    return;
                }
            }
        }

        private void btnAddPatient_Click(object sender, EventArgs e)
        {
            AddPatient();
        }

        private void AddPatient()
        {
            EditorField[] fields =
            {
                EditorField.Text("Name", "Full name", ""),
                EditorField.Date("Date", "Registration date", DateTime.Today),
                EditorField.Integer("Age", "Age", 30, 0, 120),
                EditorField.Choice("Gender", "Gender", new[] { "Male", "Female", "Other" }, null),
                EditorField.Text("Address", "Address", ""),
                EditorField.Choice("Status", "Status", PatientStatuses, "Active")
            };

            using (RecordEditorForm editor = new RecordEditorForm("Add Patient", fields, ValidateNewPatient))
            {
                if (editor.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    PatientData patient = new PatientData
                    {
                        PatientCode = SqlClinicStore.GetNextPatientCode(),
                        FullName = editor.GetText("Name").Trim(),
                        Age = editor.GetInteger("Age"),
                        Gender = editor.GetChoice("Gender"),
                        Address = editor.GetText("Address").Trim(),
                        Status = editor.GetChoice("Status"),
                        RegistrationDate = editor.GetDate("Date")
                    };

                    SqlClinicStore.InsertPatient(patient);

                    MessageBox.Show(
                        this,
                        "Patient added successfully!",
                        "Success",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information
                    );

                    txtSearchPatients.Text = "";
                    RefreshPatients();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        this,
                        "Unable to add patient to the database.\n" + ex.Message,
                        "Database Error",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error
                    );
                }
            }
        }

        private string ValidateNewPatient(System.Collections.Generic.Dictionary<string, object> values)
        {
            try
            {
                string name = Convert.ToString(values["Name"]).Trim();
                return SqlClinicStore.PatientNameExists(name)
                    ? "A patient with this name already exists. Please check the existing record."
                    : null;
            }
            catch (Exception ex)
            {
                return "Unable to validate the patient name.\n" + ex.Message;
            }
        }

        private void EditPatient()
        {
            DataRowView row = _patientsSource.Current as DataRowView;
            if (row == null)
            {
                MessageBox.Show(this, "Please select a patient to edit.", "Edit Patient",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int patientId = Convert.ToInt32(row["PatientId"]);
            string patientCode = Convert.ToString(row["PatientCode"]);

            EditorField[] fields =
            {
                EditorField.Text("Name", "Full name", Convert.ToString(row["FullName"])),
                EditorField.Date("Date", "Registration date", Convert.ToDateTime(row["RegistrationDate"])),
                EditorField.Integer("Age", "Age", Convert.ToInt32(row["Age"]), 0, 120),
                EditorField.Choice("Gender", "Gender", new[] { "Male", "Female", "Other" },
                    Convert.ToString(row["Gender"])),
                EditorField.Text("Address", "Address",
                    row["Address"] == DBNull.Value ? "" : Convert.ToString(row["Address"])),
                EditorField.Choice("Status", "Status", PatientStatuses, Convert.ToString(row["Status"]))
            };

            using (RecordEditorForm editor = new RecordEditorForm("Edit Patient - " + patientCode, fields,
                values => ValidateEditedPatient(values, patientId)))
            {
                if (editor.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    PatientData patient = new PatientData
                    {
                        PatientCode = patientCode,
                        FullName = editor.GetText("Name").Trim(),
                        Age = editor.GetInteger("Age"),
                        Gender = editor.GetChoice("Gender"),
                        Address = editor.GetText("Address").Trim(),
                        Status = editor.GetChoice("Status"),
                        RegistrationDate = editor.GetDate("Date")
                    };

                    SqlClinicStore.UpdatePatient(patientId, patient);
                    RefreshPatients();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this,
                        "Unable to update the patient.\n" + ex.Message,
                        "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private string ValidateEditedPatient(System.Collections.Generic.Dictionary<string, object> values, int patientId)
        {
            try
            {
                string name = Convert.ToString(values["Name"]).Trim();
                return SqlClinicStore.PatientNameExists(name, patientId)
                    ? "Another patient already uses this name."
                    : null;
            }
            catch (Exception ex)
            {
                return "Unable to validate the patient name.\n" + ex.Message;
            }
        }

        private void DeletePatient()
        {
            DataRowView row = _patientsSource.Current as DataRowView;
            if (row == null)
            {
                MessageBox.Show(this, "Please select a patient to delete.", "Delete Patient",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int patientId = Convert.ToInt32(row["PatientId"]);
            string patientCode = Convert.ToString(row["PatientCode"]);
            string patientName = Convert.ToString(row["FullName"]);

            try
            {
                int related = SqlClinicStore.GetAppointmentCountForPatient(patientId);
                if (related > 0)
                {
                    MessageBox.Show(this,
                        string.Format("{0} has {1} appointment(s). Cancel or reassign those appointments before deleting the patient.",
                            patientName, related),
                        "Patient is in use", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                DialogResult answer = MessageBox.Show(this,
                    string.Format("Delete patient {0} - {1}? This cannot be undone.", patientCode, patientName),
                    "Delete Patient", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes)
                {
                    return;
                }

                SqlClinicStore.DeletePatient(patientId);
                RefreshPatients();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "Unable to delete the patient.\n" + ex.Message,
                    "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ApplyUnifiedSidebar()
        {
            panelSidebar.Width = 240;
            panelSidebar.BackColor = Color.FromArgb(35, 75, 130);
            pnlSeparator.Visible = false;

            picLogo.BackColor = Color.Transparent;
            picLogo.SizeMode = PictureBoxSizeMode.Zoom;
            picLogo.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            picLogo.SetBounds(20, 12, 120, 120);

            if (btnCoordination == null)
            {
                btnCoordination = new Button { Name = "btnCoordination", Text = "Coordination" };
                btnCoordination.Click += (s, e) => RequestNavigation("Coordination");
                panelSidebar.Controls.Add(btnCoordination);
            }
            if (btnClinicServer == null)
            {
                btnClinicServer = new Button { Name = "btnClinicServer", Text = "Clinic Server" };
                btnClinicServer.Click += (s, e) => RequestNavigation("ClinicServer");
                panelSidebar.Controls.Add(btnClinicServer);
            }

            StyleNavButton(button1, "Dashboard", 0, false);
            StyleNavButton(button2, "Patients", 1, true);
            StyleNavButton(button3, "Appointments", 2, false);
            StyleNavButton(button4, "Doctors", 3, false);
            StyleNavButton(button5, "Treatments", 4, false);
            StyleNavButton(button6, "Reports", 5, false);
            StyleNavButton(btnCoordination, "Coordination", 6, false);
            StyleNavButton(btnClinicServer, "Clinic Server", 7, false);
            StyleLogoutButton(button7);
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
            button.SetBounds(0, panelSidebar.ClientSize.Height - 64, 240, 48);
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

        private void WireNavigation()
        {
            button1.Click += (s, e) => RequestNavigation("Dashboard");
            button2.Click += (s, e) => RequestNavigation("Patients");
            button3.Click += (s, e) => RequestNavigation("Appointments");
            button4.Click += (s, e) => RequestNavigation("Doctors");
            button5.Click += (s, e) => RequestNavigation("Treatments");
            button6.Click += (s, e) => RequestNavigation("Reports");
            button7.Click += (s, e) => RequestNavigation("Logout");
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

        private void button5_Click(object sender, EventArgs e)
        {
            RequestNavigation("Treatments");
        }

        private void button2_Click(object sender, EventArgs e)
        {
            RequestNavigation("Patients");
        }

        private void button3_Click(object sender, EventArgs e)
        {
            RequestNavigation("Appointments");
        }

        private void lblTitle_Click(object sender, EventArgs e)
        {
        }

        private void pnlHeader_Paint(object sender, PaintEventArgs e)
        {
        }

        private void button1_Click(object sender, EventArgs e)
        {
            RequestNavigation("Dashboard");
        }

        private void button4_Click(object sender, EventArgs e)
        {
            RequestNavigation("Doctors");
        }

        private void panelSidebar_Paint(object sender, PaintEventArgs e)
        {

        }
    }
}
