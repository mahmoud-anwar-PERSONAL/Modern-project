using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DentalClinic.Shared
{
    internal enum ReportExportState
    {
        Idle,
        LoadingData,
        Processing,
        WritingFile,
        Completed,
        Cancelled,
        Failed
    }

    internal sealed class ReportExportProgress
    {
        public ReportExportState State { get; set; }
        public int Percentage { get; set; }
        public int ProcessedItems { get; set; }
        public int TotalItems { get; set; }
        public string StatusText { get; set; }
    }

    internal sealed class ReportExportSummary
    {
        public string OutputPath { get; set; }
        public int TotalAppointments { get; set; }
        public int CompletedAppointments { get; set; }
        public int PendingAppointments { get; set; }
        public int ConfirmedAppointments { get; set; }
        public int CancelledAppointments { get; set; }
        public decimal TotalRevenue { get; set; }
        public int DoctorsProcessed { get; set; }
        public TimeSpan Elapsed { get; set; }
    }

    internal sealed class DoctorWorkloadMetric
    {
        public string DoctorName { get; set; }
        public int AppointmentCount { get; set; }
        public int CompletedCount { get; set; }
        public decimal Revenue { get; set; }
    }

    internal sealed class ClinicAuditSnapshot
    {
        public int RunNumber { get; set; }
        public DateTime CheckedAt { get; set; }
        public int TotalPatients { get; set; }
        public int TotalDoctors { get; set; }
        public int TotalAppointments { get; set; }
        public int PendingAppointments { get; set; }
        public int UpcomingAppointments { get; set; }
        public int DuplicateDoctorSlots { get; set; }
        public string SummaryText { get; set; }
        public string ErrorMessage { get; set; }
    }

    /// <summary>
    /// Thread-safe shared accumulator protected by lock(_sync) across concurrent worker tasks.
    /// </summary>
    internal sealed class ClinicReportAccumulator
    {
        private readonly object _sync = new object();
        private readonly Dictionary<string, DoctorWorkloadMetric> _doctorMetrics =
            new Dictionary<string, DoctorWorkloadMetric>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _statusCounts =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _csvAppointmentLines = new List<string>();
        private decimal _totalRevenue;
        private int _processedCount;

        public int AddProcessedRow(
            string doctorName,
            string status,
            decimal price,
            string csvLine)
        {
            lock (_sync)
            {
                _processedCount++;

                int existingStatusCount;
                _statusCounts.TryGetValue(status, out existingStatusCount);
                _statusCounts[status] = existingStatusCount + 1;

                DoctorWorkloadMetric metric;
                if (!_doctorMetrics.TryGetValue(doctorName, out metric))
                {
                    metric = new DoctorWorkloadMetric { DoctorName = doctorName };
                    _doctorMetrics[doctorName] = metric;
                }

                metric.AppointmentCount++;
                if (string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase))
                {
                    metric.CompletedCount++;
                    metric.Revenue += price;
                    _totalRevenue += price;
                }

                _csvAppointmentLines.Add(csvLine);
                return _processedCount;
            }
        }

        public void GetSnapshot(
            out List<DoctorWorkloadMetric> doctors,
            out Dictionary<string, int> statuses,
            out List<string> csvLines,
            out decimal revenue,
            out int processed)
        {
            lock (_sync)
            {
                doctors = _doctorMetrics.Values
                    .OrderByDescending(d => d.Revenue)
                    .ThenBy(d => d.DoctorName, StringComparer.OrdinalIgnoreCase)
                    .Select(d => new DoctorWorkloadMetric
                    {
                        DoctorName = d.DoctorName,
                        AppointmentCount = d.AppointmentCount,
                        CompletedCount = d.CompletedCount,
                        Revenue = d.Revenue
                    })
                    .ToList();

                statuses = new Dictionary<string, int>(_statusCounts, StringComparer.OrdinalIgnoreCase);
                csvLines = new List<string>(_csvAppointmentLines);
                revenue = _totalRevenue;
                processed = _processedCount;
            }
        }
    }

    internal static class ClinicReportService
    {
        public static async Task<ReportExportSummary> ExportClinicReportAsync(
            DateTime from,
            DateTime to,
            int? doctorId,
            string outputPath,
            IProgress<ReportExportProgress> progress,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(outputPath))
            {
                throw new ArgumentException("Output file path is required.", "outputPath");
            }

            DateTime startedAt = DateTime.UtcNow;
            string tempPath = outputPath + ".tmp";

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                Report(progress, ReportExportState.LoadingData, 2, 0, 0,
                    "Loading clinic records from SQL Server...");

                Task<DataTable> appointmentsTask = SqlClinicStore.GetAppointmentsInRangeAsync(from, to, doctorId, cancellationToken);
                Task<DataTable> doctorsTask = SqlClinicStore.GetDoctorsAsync(cancellationToken);
                Task<DataTable> patientsTask = SqlClinicStore.GetPatientsAsync(cancellationToken);

                await Task.WhenAll(appointmentsTask, doctorsTask, patientsTask).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();

                DataTable appointmentsTable = appointmentsTask.Result;
                DataTable doctorsTable = doctorsTask.Result;
                DataTable patientsTable = patientsTask.Result;

                int totalRows = appointmentsTable.Rows.Count;
                Report(progress, ReportExportState.Processing, 15, 0, totalRows,
                    string.Format(CultureInfo.InvariantCulture,
                        "Loaded {0} appointments, {1} doctors, {2} patients. Processing...",
                        totalRows, doctorsTable.Rows.Count, patientsTable.Rows.Count));

                ClinicReportAccumulator accumulator = new ClinicReportAccumulator();

                if (totalRows > 0)
                {
                    List<DataRow> rows = appointmentsTable.Rows.Cast<DataRow>().ToList();
                    int workerCount = Math.Min(4, Math.Max(1, rows.Count / 5));
                    if (workerCount < 2 && rows.Count >= 2)
                    {
                        workerCount = 2;
                    }

                    int chunkSize = (rows.Count + workerCount - 1) / workerCount;
                    List<Task> workerTasks = new List<Task>(workerCount);

                    for (int w = 0; w < workerCount; w++)
                    {
                        int start = w * chunkSize;
                        if (start >= rows.Count)
                        {
                            break;
                        }
                        int count = Math.Min(chunkSize, rows.Count - start);
                        List<DataRow> slice = rows.GetRange(start, count);

                        workerTasks.Add(Task.Run(() =>
                        {
                            foreach (DataRow row in slice)
                            {
                                cancellationToken.ThrowIfCancellationRequested();

                                string code = Convert.ToString(row["AppointmentCode"], CultureInfo.InvariantCulture);
                                string patient = Convert.ToString(row["PatientName"], CultureInfo.InvariantCulture);
                                string doctor = Convert.ToString(row["DoctorName"], CultureInfo.InvariantCulture);
                                string treatment = Convert.ToString(row["TreatmentName"], CultureInfo.InvariantCulture);
                                decimal price = row["TreatmentPrice"] == DBNull.Value
                                    ? 0m
                                    : Convert.ToDecimal(row["TreatmentPrice"], CultureInfo.InvariantCulture);
                                int duration = row["TreatmentDuration"] == DBNull.Value
                                    ? 0
                                    : Convert.ToInt32(row["TreatmentDuration"], CultureInfo.InvariantCulture);
                                DateTime apptDate = Convert.ToDateTime(row["AppointmentDate"], CultureInfo.InvariantCulture);
                                TimeSpan apptTime = (TimeSpan)row["AppointmentTime"];
                                string status = Convert.ToString(row["Status"], CultureInfo.InvariantCulture);

                                string csvLine = string.Join(",",
                                    Csv(code),
                                    Csv(apptDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                                    Csv(DateTime.Today.Add(apptTime).ToString("HH:mm", CultureInfo.InvariantCulture)),
                                    Csv(patient),
                                    Csv(doctor),
                                    Csv(treatment),
                                    price.ToString("0.00", CultureInfo.InvariantCulture),
                                    duration.ToString(CultureInfo.InvariantCulture),
                                    Csv(status));

                                int done = accumulator.AddProcessedRow(doctor, status, price, csvLine);
                                int pct = 15 + (int)Math.Round((done * 60.0) / totalRows);
                                Report(progress, ReportExportState.Processing, pct, done, totalRows,
                                    string.Format(CultureInfo.InvariantCulture,
                                        "Processing appointment {0} of {1} ({2}%)...", done, totalRows, pct));
                            }
                        }, cancellationToken));
                    }

                    await Task.WhenAll(workerTasks).ConfigureAwait(false);
                }

                cancellationToken.ThrowIfCancellationRequested();

                List<DoctorWorkloadMetric> doctorMetrics;
                Dictionary<string, int> statusCounts;
                List<string> appointmentCsvLines;
                decimal totalRevenue;
                int processedCount;
                accumulator.GetSnapshot(out doctorMetrics, out statusCounts, out appointmentCsvLines,
                    out totalRevenue, out processedCount);

                List<string> allLines = new List<string>();
                allLines.Add("DENTAL CLINIC MANAGEMENT SYSTEM - AUDIT & REVENUE REPORT");
                allLines.Add(string.Format(CultureInfo.InvariantCulture,
                    "Date Range,{0:yyyy-MM-dd},to,{1:yyyy-MM-dd}", from.Date, to.Date));
                allLines.Add(string.Format(CultureInfo.InvariantCulture,
                    "Generated At,{0:yyyy-MM-dd HH:mm:ss}", DateTime.Now));
                allLines.Add(string.Format(CultureInfo.InvariantCulture,
                    "Total Registered Patients,{0}", patientsTable.Rows.Count));
                allLines.Add(string.Format(CultureInfo.InvariantCulture,
                    "Total Registered Doctors,{0}", doctorsTable.Rows.Count));
                allLines.Add(string.Format(CultureInfo.InvariantCulture,
                    "Filtered Appointments,{0}", processedCount));
                allLines.Add(string.Format(CultureInfo.InvariantCulture,
                    "Completed Revenue (EGP),{0:0.00}", totalRevenue));
                allLines.Add("");
                allLines.Add("DOCTOR WORKLOAD SUMMARY");
                allLines.Add("Doctor,Appointments,Completed,Revenue (EGP)");
                foreach (DoctorWorkloadMetric doc in doctorMetrics)
                {
                    allLines.Add(string.Join(",",
                        Csv(doc.DoctorName),
                        doc.AppointmentCount.ToString(CultureInfo.InvariantCulture),
                        doc.CompletedCount.ToString(CultureInfo.InvariantCulture),
                        doc.Revenue.ToString("0.00", CultureInfo.InvariantCulture)));
                }
                allLines.Add("");
                allLines.Add("APPOINTMENT DETAILS");
                allLines.Add("Code,Date,Time,Patient,Doctor,Treatment,Price (EGP),Duration (Min),Status");
                allLines.AddRange(appointmentCsvLines);

                string directory = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                int totalLines = allLines.Count;
                using (FileStream fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
                using (StreamWriter writer = new StreamWriter(fs, new UTF8Encoding(true)))
                {
                    for (int i = 0; i < totalLines; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        await writer.WriteLineAsync(allLines[i]).ConfigureAwait(false);

                        if (i == totalLines - 1 || i % 10 == 0)
                        {
                            int written = i + 1;
                            int pct = 75 + (int)Math.Round((written * 25.0) / totalLines);
                            Report(progress, ReportExportState.WritingFile, pct, written, totalLines,
                                string.Format(CultureInfo.InvariantCulture,
                                    "Writing CSV line {0} of {1} ({2}%)...", written, totalLines, pct));
                        }
                    }

                    await writer.FlushAsync().ConfigureAwait(false);
                }

                cancellationToken.ThrowIfCancellationRequested();

                if (File.Exists(outputPath))
                {
                    File.Delete(outputPath);
                }
                File.Move(tempPath, outputPath);

                Report(progress, ReportExportState.Completed, 100, processedCount, totalRows,
                    string.Format(CultureInfo.InvariantCulture,
                        "Completed: exported {0} appointment(s) to {1}.",
                        processedCount, Path.GetFileName(outputPath)));

                return new ReportExportSummary
                {
                    OutputPath = outputPath,
                    TotalAppointments = processedCount,
                    CompletedAppointments = GetCount(statusCounts, "Completed"),
                    PendingAppointments = GetCount(statusCounts, "Pending"),
                    ConfirmedAppointments = GetCount(statusCounts, "Confirmed"),
                    CancelledAppointments = GetCount(statusCounts, "Cancelled"),
                    TotalRevenue = totalRevenue,
                    DoctorsProcessed = doctorMetrics.Count,
                    Elapsed = DateTime.UtcNow - startedAt
                };
            }
            catch (OperationCanceledException)
            {
                Report(progress, ReportExportState.Cancelled, 0, 0, 0, "Cancelled by user.");
                throw;
            }
            catch (Exception ex)
            {
                Report(progress, ReportExportState.Failed, 0, 0, 0, "Failed: " + ex.Message);
                throw;
            }
            finally
            {
                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch (IOException)
                {
                    // Best-effort cleanup of temp export file.
                }
                catch (UnauthorizedAccessException)
                {
                    // Best-effort cleanup of temp export file.
                }
            }
        }

        private static int GetCount(Dictionary<string, int> counts, string key)
        {
            int val;
            return counts.TryGetValue(key, out val) ? val : 0;
        }

        private static string Csv(string value)
        {
            string s = value ?? "";
            if (s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
            {
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            }
            return s;
        }

        private static void Report(
            IProgress<ReportExportProgress> progress,
            ReportExportState state,
            int percentage,
            int processed,
            int total,
            string statusText)
        {
            if (progress == null)
            {
                return;
            }

            if (percentage < 0) percentage = 0;
            if (percentage > 100) percentage = 100;

            progress.Report(new ReportExportProgress
            {
                State = state,
                Percentage = percentage,
                ProcessedItems = processed,
                TotalItems = total,
                StatusText = statusText
            });
        }
    }

    /// <summary>
    /// Dedicated background System.Threading.Thread worker that audits clinic data
    /// and invokes callbacks from the worker thread (requiring InvokeRequired/BeginInvoke on UI).
    /// </summary>
    internal sealed class ClinicBackgroundMonitor : IDisposable
    {
        private readonly object _stateLock = new object();
        private CancellationTokenSource _cts;
        private Thread _workerThread;
        private ClinicAuditSnapshot _latestSnapshot;
        private int _runCount;
        private bool _disposed;

        public event Action<ClinicAuditSnapshot> AuditUpdated;

        public bool IsRunning
        {
            get
            {
                lock (_stateLock)
                {
                    return _workerThread != null && _workerThread.IsAlive;
                }
            }
        }

        public ClinicAuditSnapshot LatestSnapshot
        {
            get
            {
                lock (_stateLock)
                {
                    return _latestSnapshot;
                }
            }
        }

        public void RunSingleAuditInThread()
        {
            lock (_stateLock)
            {
                if (_disposed)
                {
                    throw new ObjectDisposedException("ClinicBackgroundMonitor");
                }

                if (_workerThread != null && _workerThread.IsAlive)
                {
                    return;
                }

                _cts?.Dispose();
                _cts = new CancellationTokenSource();
                CancellationToken token = _cts.Token;

                _workerThread = new Thread(() => ExecuteAuditPass(token))
                {
                    IsBackground = true,
                    Name = "ClinicAuditWorkerThread"
                };
                _workerThread.Start();
            }
        }

        public void Cancel()
        {
            CancellationTokenSource cts;
            lock (_stateLock)
            {
                cts = _cts;
            }
            if (cts != null)
            {
                try
                {
                    cts.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }

        private void ExecuteAuditPass(CancellationToken token)
        {
            ClinicAuditSnapshot snapshot = new ClinicAuditSnapshot
            {
                CheckedAt = DateTime.Now
            };

            try
            {
                token.ThrowIfCancellationRequested();

                DataTable patients = SqlClinicStore.GetPatients();
                token.ThrowIfCancellationRequested();

                DataTable doctors = SqlClinicStore.GetDoctors();
                token.ThrowIfCancellationRequested();

                DataTable appointments = SqlClinicStore.GetAppointments();
                token.ThrowIfCancellationRequested();

                int pending = 0;
                int upcoming = 0;
                int duplicates = 0;
                HashSet<string> activeSlots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (DataRow row in appointments.Rows)
                {
                    token.ThrowIfCancellationRequested();

                    string status = Convert.ToString(row["Status"], CultureInfo.InvariantCulture);
                    DateTime date = Convert.ToDateTime(row["AppointmentDate"], CultureInfo.InvariantCulture).Date;
                    TimeSpan time = (TimeSpan)row["AppointmentTime"];
                    int doctorId = Convert.ToInt32(row["DoctorId"], CultureInfo.InvariantCulture);

                    if (string.Equals(status, "Pending", StringComparison.OrdinalIgnoreCase))
                    {
                        pending++;
                    }
                    if (date >= DateTime.Today && !string.Equals(status, "Cancelled", StringComparison.OrdinalIgnoreCase))
                    {
                        upcoming++;
                    }
                    if (!string.Equals(status, "Cancelled", StringComparison.OrdinalIgnoreCase))
                    {
                        string key = string.Format(CultureInfo.InvariantCulture,
                            "{0}|{1:yyyy-MM-dd}|{2}", doctorId, date, time);
                        if (!activeSlots.Add(key))
                        {
                            duplicates++;
                        }
                    }
                }

                lock (_stateLock)
                {
                    _runCount++;
                    snapshot.RunNumber = _runCount;
                    snapshot.TotalPatients = patients.Rows.Count;
                    snapshot.TotalDoctors = doctors.Rows.Count;
                    snapshot.TotalAppointments = appointments.Rows.Count;
                    snapshot.PendingAppointments = pending;
                    snapshot.UpcomingAppointments = upcoming;
                    snapshot.DuplicateDoctorSlots = duplicates;
                    snapshot.SummaryText = string.Format(CultureInfo.InvariantCulture,
                        "Audit #{0} ({1:HH:mm:ss}): {2} patients, {3} doctors, {4} appointments ({5} pending, {6} upcoming, {7} slot conflicts).",
                        snapshot.RunNumber,
                        snapshot.CheckedAt,
                        snapshot.TotalPatients,
                        snapshot.TotalDoctors,
                        snapshot.TotalAppointments,
                        snapshot.PendingAppointments,
                        snapshot.UpcomingAppointments,
                        snapshot.DuplicateDoctorSlots);
                    _latestSnapshot = snapshot;
                }
            }
            catch (OperationCanceledException)
            {
                lock (_stateLock)
                {
                    _runCount++;
                    snapshot.RunNumber = _runCount;
                    snapshot.SummaryText = "Clinic audit cancelled.";
                    _latestSnapshot = snapshot;
                }
            }
            catch (Exception ex)
            {
                lock (_stateLock)
                {
                    _runCount++;
                    snapshot.RunNumber = _runCount;
                    snapshot.ErrorMessage = ex.Message;
                    snapshot.SummaryText = "Clinic audit failed: " + ex.Message;
                    _latestSnapshot = snapshot;
                }
            }

            Action<ClinicAuditSnapshot> handler = AuditUpdated;
            if (handler != null)
            {
                handler(snapshot);
            }
        }

        public void Dispose()
        {
            Thread threadToWait = null;
            CancellationTokenSource ctsToDispose = null;

            lock (_stateLock)
            {
                if (_disposed)
                {
                    return;
                }
                _disposed = true;
                ctsToDispose = _cts;
                _cts = null;
                threadToWait = _workerThread;
            }

            if (ctsToDispose != null)
            {
                try { ctsToDispose.Cancel(); } catch (ObjectDisposedException) { }
            }

            if (threadToWait != null && threadToWait.IsAlive && threadToWait != Thread.CurrentThread)
            {
                threadToWait.Join(1500);
            }

            if (ctsToDispose != null)
            {
                ctsToDispose.Dispose();
            }
        }
    }
}
