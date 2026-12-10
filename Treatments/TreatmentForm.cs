using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DentalClinic.Shared;

namespace dentalclinicprojecttreatments
{
    public partial class TreatmentForm : Form
    {
        public Action<string> NavigationRequested { get; set; }

        private Button btnClearSearch;
        private Label lblTreatmentCount;
        private ComboBox cboTreatmentStatus;
        private Button btnCoordination;
        private Button btnClinicServer;
        private readonly BindingSource _treatmentSource = new BindingSource();
        private bool _uiReady;
        private bool _suppressStatusFilter;

        private static readonly string[] TreatmentStatuses = { "Available", "Unavailable" };

        public TreatmentForm()
        {
            InitializeComponent();
            WireNavigation();
            CreatePageControls();
            WireCrud();
        }

        private void CreatePageControls()
        {
            btnClearSearch = new Button();
            btnClearSearch.Name = "btnClearSearch";
            pnlTreatmentsList.Controls.Add(btnClearSearch);

            lblTreatmentCount = new Label();
            lblTreatmentCount.AutoSize = false;
            pnlTreatmentsList.Controls.Add(lblTreatmentCount);

            cboTreatmentStatus = new ComboBox();
            cboTreatmentStatus.Name = "cboTreatmentStatus";
            pnlTreatmentsList.Controls.Add(cboTreatmentStatus);
        }

        private void WireCrud()
        {
            btnAddTreatment.Click += (s, e) => AddTreatment();
            btnEditTreatment.Click += (s, e) => EditTreatment();
            btnDeletTreatment.Click += (s, e) => DeleteTreatment();
            btnClearSearch.Click += (s, e) => ClearFilters();
            cboTreatmentStatus.SelectedIndexChanged += (s, e) =>
            {
                if (!_suppressStatusFilter) RefreshTreatments();
            };
            dgvTreatments.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) EditTreatment();
            };
        }

        private void WireNavigation()
        {
            btnPatients.Click += (s, e) => RequestNavigation("Patients");
            btnAppointments.Click += (s, e) => RequestNavigation("Appointments");
            btnTreatments.Click += (s, e) => RequestNavigation("Treatments");
            btnReports.Click += (s, e) => RequestNavigation("Reports");
            btnLogOut.Click += (s, e) => RequestNavigation("Logout");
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
            RefreshTreatments();
            Resize += (s, args) => ApplyPageLayout();
            VisibleChanged += (s, args) =>
            {
                if (!_uiReady || !Visible) return;
                RefreshTreatments();
            };
        }

        private void SetupPageUi()
        {
            if (_uiReady)
            {
                return;
            }

            UiTheme.StyleHeader(pnlHeader);
            UiTheme.StyleCard(pnlTreatmentsList);
            UiTheme.StyleTitle(lblPageTitle);
            UiTheme.StyleSubtitle(lblPageSubTitle);
            UiTheme.StyleSection(lblTreatmentsList);
            UiTheme.StylePrimary(btnAddTreatment, "+ Add Treatment");
            UiTheme.StyleSecondary(btnClearSearch, "Clear");
            UiTheme.StyleAction(btnEditTreatment, "Edit Treatment", Color.Green);
            UiTheme.StyleAction(btnDeletTreatment, "Delete Treatment", Color.Brown);
            UiTheme.StyleSearchBox(txtSearchTreatment, "Search by treatment name");
            txtSearchTreatment.Text = "";
            UiTheme.StyleCombo(cboTreatmentStatus);
            UiTheme.StyleGrid(dgvTreatments);
            UiTheme.AddActionCellColors(dgvTreatments, "colTreatmentStatus");

            PopulateStatusFilter();
            dgvTreatments.AutoGenerateColumns = false;
            dgvTreatments.DataSource = _treatmentSource;

            lblTreatmentCount.Font = UiTheme.SmallFont;
            lblTreatmentCount.ForeColor = UiTheme.TextMuted;
            lblTreatmentCount.TextAlign = ContentAlignment.MiddleLeft;

            pnlcontent.BackColor = UiTheme.Background;
            picTreatmentsContentBackgrounf.Visible = false;

            EnsureTreatmentColumns();
            _uiReady = true;
        }

        private void PopulateStatusFilter()
        {
            _suppressStatusFilter = true;
            cboTreatmentStatus.Items.Clear();
            cboTreatmentStatus.Items.Add("All Statuses");
            cboTreatmentStatus.Items.AddRange(TreatmentStatuses);
            cboTreatmentStatus.SelectedIndex = 0;
            _suppressStatusFilter = false;
        }

        private void EnsureTreatmentColumns()
        {
            if (!dgvTreatments.Columns.Contains("colTreatmentStatus"))
            {
                DataGridViewTextBoxColumn status = new DataGridViewTextBoxColumn();
                status.Name = "colTreatmentStatus";
                status.HeaderText = "Status";
                status.FillWeight = 95F;
                status.MinimumWidth = 8;
                status.ReadOnly = true;
                status.SortMode = DataGridViewColumnSortMode.NotSortable;
                dgvTreatments.Columns.Add(status);
            }

            coTreatmentlID.HeaderText = "ID";
            coTreatmentlID.FillWeight = 60F;
            colTreatmentName.HeaderText = "Treatment Name";
            colTreatmentName.FillWeight = 170F;
            colDescription.HeaderText = "Description";
            colDescription.FillWeight = 250F;
            colPrice.HeaderText = "Price (EGP)";
            colPrice.FillWeight = 95F;
            colDuration.HeaderText = "Duration (Min)";
            colDuration.FillWeight = 100F;
            dgvTreatments.Columns["colTreatmentStatus"].FillWeight = 95F;

            coTreatmentlID.DataPropertyName = "TreatmentCode";
            colTreatmentName.DataPropertyName = "Name";
            colDescription.DataPropertyName = "Description";
            colPrice.DataPropertyName = "Price";
            colPrice.DefaultCellStyle.Format = "N0";
            colDuration.DataPropertyName = "DurationMinutes";
            dgvTreatments.Columns["colTreatmentStatus"].DataPropertyName = "Status";
        }

        private void ClearFilters()
        {
            txtSearchTreatment.Text = "";
            RefreshTreatments();
        }

        private void ApplyPageLayout()
        {
            if (pnlcontent == null || pnlcontent.ClientSize.Width < 480)
            {
                return;
            }

            pnlHeader.Height = 112;
            lblPageTitle.Location = new Point(40, 24);
            lblPageSubTitle.Location = new Point(40, 82);
            btnAddTreatment.SetBounds(pnlHeader.ClientSize.Width - 200, 34, 160, 44);

            pnlTreatmentsList.SetBounds(40, 32, pnlcontent.ClientSize.Width - 80, pnlcontent.ClientSize.Height - 64);

            int cardWidth = pnlTreatmentsList.ClientSize.Width;
            int cardHeight = pnlTreatmentsList.ClientSize.Height;

            lblTreatmentsList.Text = "All Treatments";
            lblTreatmentsList.Location = new Point(24, 20);

            int right = cardWidth - 24;
            btnClearSearch.SetBounds(right - 70, 16, 70, 34);
            txtSearchTreatment.SetBounds(right - 70 - 8 - 220, 18, 220, 32);
            cboTreatmentStatus.SetBounds(right - 70 - 8 - 220 - 8 - 140, 18, 140, 32);

            int actionTop = cardHeight - 56;
            btnDeletTreatment.SetBounds(cardWidth - 174, actionTop, 150, 36);
            btnEditTreatment.SetBounds(btnDeletTreatment.Left - 142, actionTop, 130, 36);
            lblTreatmentCount.SetBounds(24, actionTop + 7, 320, 22);

            dgvTreatments.SetBounds(24, 62, cardWidth - 48, actionTop - 76);

            if (txtSearchTreatment.Text.Length == 0)
            {
                UiTheme.SetPlaceholder(txtSearchTreatment, "Search by treatment name");
            }
        }

        private void RefreshTreatments()
        {
            if (!_uiReady)
            {
                return;
            }

            try
            {
                string filter = txtSearchTreatment.Text.Trim();
                int? selectedId = SelectedTreatmentId();

                string status = cboTreatmentStatus.SelectedIndex > 0
                    ? Convert.ToString(cboTreatmentStatus.SelectedItem)
                    : null;

                DataTable treatments = status == null
                    ? SqlClinicStore.GetTreatments()
                    : SqlClinicStore.GetTreatmentsByStatus(status);

                DataView view = treatments.DefaultView;
                if (filter.Length > 0)
                {
                    string term = EscapeRowFilter(filter);
                    view.RowFilter = string.Format(
                        "Name LIKE '%{0}%' OR Description LIKE '%{0}%'", term);
                }

                _treatmentSource.DataSource = view;

                lblTreatmentCount.Text = string.Format("Showing {0} of {1} treatments",
                    view.Count, treatments.Rows.Count);
                RestoreSelection(selectedId);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "Unable to load treatments from the database.\n" + ex.Message,
                    "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static string EscapeRowFilter(string value)
        {
            return value.Replace("'", "''").Replace("[", "[[]");
        }

        private int? SelectedTreatmentId()
        {
            DataRowView row = _treatmentSource.Current as DataRowView;
            if (row == null)
            {
                return null;
            }
            object value = row["TreatmentId"];
            return value == null || value == DBNull.Value ? (int?)null : Convert.ToInt32(value);
        }

        private void RestoreSelection(int? id)
        {
            if (!id.HasValue) return;
            foreach (DataGridViewRow row in dgvTreatments.Rows)
            {
                DataRowView view = row.DataBoundItem as DataRowView;
                if (view != null && Convert.ToInt32(view["TreatmentId"]) == id.Value)
                {
                    row.Selected = true;
                    dgvTreatments.CurrentCell = row.Cells[0];
                    return;
                }
            }
        }

        private void AddTreatment()
        {
            EditorField[] fields =
            {
                EditorField.Text("Name", "Treatment name", ""),
                EditorField.Text("Description", "Description", ""),
                EditorField.Money("Price", "Price (EGP)", 0m),
                EditorField.Integer("Duration", "Duration (minutes)", 30, 5, 480),
                EditorField.Choice("Status", "Status", TreatmentStatuses, "Available")
            };

            using (RecordEditorForm editor = new RecordEditorForm("Add Treatment", fields,
                values => ValidateTreatment(values, null)))
            {
                if (editor.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    TreatmentData treatment = new TreatmentData
                    {
                        TreatmentCode = SqlClinicStore.GetNextTreatmentCode(),
                        Name = editor.GetText("Name").Trim(),
                        Description = editor.GetText("Description").Trim(),
                        Price = editor.GetMoney("Price"),
                        DurationMinutes = editor.GetInteger("Duration"),
                        Status = editor.GetChoice("Status")
                    };

                    SqlClinicStore.InsertTreatment(treatment);
                    txtSearchTreatment.Text = "";
                    RefreshTreatments();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this,
                        "Unable to add the treatment to the database.\n" + ex.Message,
                        "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void EditTreatment()
        {
            DataRowView row = _treatmentSource.Current as DataRowView;
            if (row == null)
            {
                MessageBox.Show(this, "Please select a treatment to edit.", "Edit Treatment",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int treatmentId = Convert.ToInt32(row["TreatmentId"]);
            string treatmentCode = Convert.ToString(row["TreatmentCode"]);

            EditorField[] fields =
            {
                EditorField.Text("Name", "Treatment name", Convert.ToString(row["Name"])),
                EditorField.Text("Description", "Description",
                    row["Description"] == DBNull.Value ? "" : Convert.ToString(row["Description"])),
                EditorField.Money("Price", "Price (EGP)", Convert.ToDecimal(row["Price"])),
                EditorField.Integer("Duration", "Duration (minutes)", Convert.ToInt32(row["DurationMinutes"]), 5, 480),
                EditorField.Choice("Status", "Status", TreatmentStatuses, Convert.ToString(row["Status"]))
            };

            using (RecordEditorForm editor = new RecordEditorForm("Edit Treatment - " + treatmentCode, fields,
                values => ValidateTreatment(values, treatmentId)))
            {
                if (editor.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    TreatmentData treatment = new TreatmentData
                    {
                        TreatmentCode = treatmentCode,
                        Name = editor.GetText("Name").Trim(),
                        Description = editor.GetText("Description").Trim(),
                        Price = editor.GetMoney("Price"),
                        DurationMinutes = editor.GetInteger("Duration"),
                        Status = editor.GetChoice("Status")
                    };

                    SqlClinicStore.UpdateTreatment(treatmentId, treatment);
                    RefreshTreatments();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this,
                        "Unable to update the treatment.\n" + ex.Message,
                        "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private string ValidateTreatment(Dictionary<string, object> values, int? treatmentId)
        {
            try
            {
                string name = Convert.ToString(values["Name"]).Trim();
                if (SqlClinicStore.TreatmentNameExists(name, treatmentId))
                {
                    return "A treatment with this name already exists.";
                }

                decimal price = 0m;
                object priceValue = values["Price"];
                if (priceValue is decimal)
                {
                    price = (decimal)priceValue;
                }
                else
                {
                    decimal.TryParse(Convert.ToString(priceValue), out price);
                }
                if (price <= 0m)
                {
                    return "Price must be greater than zero.";
                }

                return null;
            }
            catch (Exception ex)
            {
                return "Unable to validate the treatment.\n" + ex.Message;
            }
        }

        private void DeleteTreatment()
        {
            DataRowView row = _treatmentSource.Current as DataRowView;
            if (row == null)
            {
                MessageBox.Show(this, "Please select a treatment to delete.", "Delete Treatment",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int treatmentId = Convert.ToInt32(row["TreatmentId"]);
            string treatmentCode = Convert.ToString(row["TreatmentCode"]);
            string treatmentName = Convert.ToString(row["Name"]);

            try
            {
                int related = SqlClinicStore.GetAppointmentCountForTreatment(treatmentId);
                if (related > 0)
                {
                    MessageBox.Show(this,
                        string.Format("{0} is used by {1} appointment(s). Cancel or reassign those appointments before deleting the treatment.",
                            treatmentName, related),
                        "Treatment is in use", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                DialogResult answer = MessageBox.Show(this,
                    string.Format("Delete treatment {0} - {1}?", treatmentCode, treatmentName),
                    "Delete Treatment", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes)
                {
                    return;
                }

                SqlClinicStore.DeleteTreatment(treatmentId);
                RefreshTreatments();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "Unable to delete the treatment.\n" + ex.Message,
                    "Database Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ApplyUnifiedSidebar()
        {
            pnlSidebar.Width = 240;
            pnlSidebar.BackColor = Color.FromArgb(35, 75, 130);
            button2.Visible = false;

            pictureBox1.BackColor = Color.Transparent;
            pictureBox1.SizeMode = PictureBoxSizeMode.Zoom;
            pictureBox1.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            pictureBox1.SetBounds(20, 12, 120, 120);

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
            StyleNavButton(btnDoctors, "Doctors", 3, false);
            StyleNavButton(btnTreatments, "Treatments", 4, true);
            StyleNavButton(btnReports, "Reports", 5, false);
            StyleNavButton(btnCoordination, "Coordination", 6, false);
            StyleNavButton(btnClinicServer, "Clinic Server", 7, false);
            StyleLogoutButton(btnLogOut);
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

        private void label1_Click(object sender, EventArgs e)
        {

        }

        private void btnDoctors_Click(object sender, EventArgs e)
        {
            RequestNavigation("Doctors");
        }

        private void txtSearchTreatment_TextChanged(object sender, EventArgs e)
        {
            RefreshTreatments();
        }

        private void pnlTreatmentsList_Paint(object sender, PaintEventArgs e)
        {

        }

        private void btnDashboard_Click(object sender, EventArgs e)
        {
            RequestNavigation("Dashboard");
        }
    }
}
