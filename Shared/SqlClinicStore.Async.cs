using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace DentalClinic.Shared
{
    internal sealed class AppointmentRecordResult
    {
        public int AppointmentId { get; set; }
        public string AppointmentCode { get; set; }
        public int PatientId { get; set; }
        public string PatientName { get; set; }
        public int DoctorId { get; set; }
        public string DoctorName { get; set; }
        public int TreatmentId { get; set; }
        public string TreatmentName { get; set; }
        public DateTime AppointmentDate { get; set; }
        public TimeSpan AppointmentTime { get; set; }
        public string Status { get; set; }
    }

    internal static partial class SqlClinicStore
    {
        public static async Task<bool> ValidateLoginAsync(string username, string password,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(username) || password == null)
            {
                return false;
            }

            DataTable users = await FillTableAsync(
                @"SELECT UserId, Username, PasswordHash
                  FROM dbo.AppUser
                  WHERE Username = @Username;",
                p => p.Add("@Username", SqlDbType.NVarChar, 50).Value = username.Trim(),
                "validate the login",
                cancellationToken).ConfigureAwait(false);

            if (users.Rows.Count == 0)
            {
                return false;
            }

            string stored = Convert.ToString(users.Rows[0]["PasswordHash"], CultureInfo.InvariantCulture);
            return VerifyPassword(password, stored);
        }

        public static Task<DataTable> GetPatientsAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            return FillTableAsync(
                @"SELECT PatientId, PatientCode, FullName, Age, Gender, Address, Status, RegistrationDate
                  FROM dbo.Patient
                  ORDER BY PatientCode;",
                null, "load patients", cancellationToken);
        }

        public static Task<DataTable> GetDoctorsAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            return FillTableAsync(
                @"SELECT d.DoctorId, d.DoctorCode, d.FullName, d.Phone,
                         d.SpecializationId, s.Name AS SpecializationName
                  FROM dbo.Doctor d
                  INNER JOIN dbo.Specialization s ON s.SpecializationId = d.SpecializationId
                  ORDER BY d.DoctorCode;",
                null, "load doctors", cancellationToken);
        }

        public static Task<DataTable> GetTreatmentsAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            return FillTableAsync(
                @"SELECT TreatmentId, TreatmentCode, Name, Description, Price, DurationMinutes, Status
                  FROM dbo.Treatment
                  ORDER BY TreatmentCode;",
                null, "load treatments", cancellationToken);
        }

        public static Task<DataTable> GetAppointmentsAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            return FillTableAsync(
                @"SELECT a.AppointmentId, a.AppointmentCode,
                         a.PatientId, p.FullName AS PatientName,
                         a.DoctorId, d.FullName AS DoctorName,
                         a.TreatmentId, t.Name AS TreatmentName,
                         t.Price AS TreatmentPrice,
                         a.AppointmentDate, a.AppointmentTime, a.Status
                  FROM dbo.Appointment a
                  INNER JOIN dbo.Patient p ON p.PatientId = a.PatientId
                  INNER JOIN dbo.Doctor d ON d.DoctorId = a.DoctorId
                  INNER JOIN dbo.Treatment t ON t.TreatmentId = a.TreatmentId
                  ORDER BY a.AppointmentDate DESC, a.AppointmentTime DESC, a.AppointmentCode;",
                null, "load appointments", cancellationToken);
        }

        public static Task<DataTable> GetAppointmentsByDateStatusAsync(DateTime date, string status,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return FillTableAsync(
                @"SELECT a.AppointmentId, a.AppointmentCode,
                         a.PatientId, p.FullName AS PatientName,
                         a.DoctorId, d.FullName AS DoctorName,
                         a.TreatmentId, t.Name AS TreatmentName,
                         t.Price AS TreatmentPrice,
                         a.AppointmentDate, a.AppointmentTime, a.Status
                  FROM dbo.Appointment a
                  INNER JOIN dbo.Patient p ON p.PatientId = a.PatientId
                  INNER JOIN dbo.Doctor d ON d.DoctorId = a.DoctorId
                  INNER JOIN dbo.Treatment t ON t.TreatmentId = a.TreatmentId
                  WHERE a.AppointmentDate = @Date
                    AND (@Status IS NULL OR a.Status = @Status)
                  ORDER BY a.AppointmentTime, a.AppointmentCode;",
                p =>
                {
                    p.Add("@Date", SqlDbType.Date).Value = date.Date;
                    p.Add("@Status", SqlDbType.NVarChar, 20).Value =
                        string.IsNullOrWhiteSpace(status) ? (object)DBNull.Value : status.Trim();
                },
                "load appointments by date and status", cancellationToken);
        }

        public static Task<DataTable> GetAppointmentsInRangeAsync(DateTime from, DateTime to, int? doctorId,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return FillTableAsync(
                @"SELECT a.AppointmentId, a.AppointmentCode,
                         a.PatientId, p.FullName AS PatientName,
                         a.DoctorId, d.FullName AS DoctorName,
                         a.TreatmentId, t.Name AS TreatmentName,
                         t.Price AS TreatmentPrice,
                         t.DurationMinutes AS TreatmentDuration,
                         a.AppointmentDate, a.AppointmentTime, a.Status
                  FROM dbo.Appointment a
                  INNER JOIN dbo.Patient p ON p.PatientId = a.PatientId
                  INNER JOIN dbo.Doctor d ON d.DoctorId = a.DoctorId
                  INNER JOIN dbo.Treatment t ON t.TreatmentId = a.TreatmentId
                  WHERE a.AppointmentDate BETWEEN @From AND @To
                    AND (@DoctorId IS NULL OR a.DoctorId = @DoctorId)
                  ORDER BY a.AppointmentDate, a.AppointmentTime, a.AppointmentCode;",
                p => AddDateRangeAndDoctor(p, from, to, doctorId),
                "load appointments in range", cancellationToken);
        }

        public static Task<DataTable> GetDashboardCountsAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            return FillTableAsync(
                @"SELECT (SELECT COUNT(*) FROM dbo.Patient) AS Patients,
                         (SELECT COUNT(*) FROM dbo.Appointment) AS Appointments,
                         (SELECT COUNT(*) FROM dbo.Treatment) AS Treatments;",
                null, "load the dashboard counts", cancellationToken);
        }

        public static Task<DataTable> GetAppointmentStatusCountsAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            return FillTableAsync(
                @"SELECT Status, COUNT(*) AS Total
                  FROM dbo.Appointment
                  GROUP BY Status;",
                null, "load the appointment status counts", cancellationToken);
        }

        public static Task<DataTable> GetUpcomingAppointmentsAsync(int count, CancellationToken cancellationToken = default(CancellationToken))
        {
            return FillTableAsync(
                @"SELECT TOP (@Count)
                         a.AppointmentId, a.AppointmentCode,
                         a.PatientId, p.FullName AS PatientName,
                         a.DoctorId, d.FullName AS DoctorName,
                         a.TreatmentId, t.Name AS TreatmentName,
                         a.AppointmentDate, a.AppointmentTime, a.Status
                  FROM dbo.Appointment a
                  INNER JOIN dbo.Patient p ON p.PatientId = a.PatientId
                  INNER JOIN dbo.Doctor d ON d.DoctorId = a.DoctorId
                  INNER JOIN dbo.Treatment t ON t.TreatmentId = a.TreatmentId
                  WHERE a.AppointmentDate >= @Today
                  ORDER BY a.AppointmentDate, a.AppointmentTime, a.AppointmentCode;",
                p =>
                {
                    p.Add("@Count", SqlDbType.Int).Value = count;
                    p.Add("@Today", SqlDbType.Date).Value = DateTime.Today;
                },
                "load the upcoming appointments", cancellationToken);
        }

        public static Task<DataTable> GetRecentAppointmentsAsync(int count, CancellationToken cancellationToken = default(CancellationToken))
        {
            return FillTableAsync(
                @"SELECT TOP (@Count)
                         a.AppointmentId, a.AppointmentCode,
                         a.PatientId, p.FullName AS PatientName,
                         a.DoctorId, d.FullName AS DoctorName,
                         a.TreatmentId, t.Name AS TreatmentName,
                         a.AppointmentDate, a.AppointmentTime, a.Status
                  FROM dbo.Appointment a
                  INNER JOIN dbo.Patient p ON p.PatientId = a.PatientId
                  INNER JOIN dbo.Doctor d ON d.DoctorId = a.DoctorId
                  INNER JOIN dbo.Treatment t ON t.TreatmentId = a.TreatmentId
                  ORDER BY a.AppointmentDate DESC, a.AppointmentTime DESC, a.AppointmentCode DESC;",
                p => p.Add("@Count", SqlDbType.Int).Value = count,
                "load the recent appointments", cancellationToken);
        }

        public static Task<DataTable> GetReportSummaryAsync(DateTime from, DateTime to, int? doctorId,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return FillTableAsync(
                @"SELECT COUNT(DISTINCT a.PatientId) AS Patients,
                         COUNT(*) AS Appointments,
                         COUNT(DISTINCT a.TreatmentId) AS Treatments,
                         ISNULL(SUM(CASE WHEN a.Status = N'Completed' THEN t.Price ELSE 0 END), 0) AS Revenue
                  FROM dbo.Appointment a
                  INNER JOIN dbo.Treatment t ON t.TreatmentId = a.TreatmentId
                  WHERE a.AppointmentDate BETWEEN @From AND @To
                    AND (@DoctorId IS NULL OR a.DoctorId = @DoctorId);",
                p => AddDateRangeAndDoctor(p, from, to, doctorId),
                "load the report summary", cancellationToken);
        }

        public static Task<DataTable> GetMonthlySummaryAsync(DateTime from, DateTime to, int? doctorId,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return FillTableAsync(
                @"SELECT YEAR(a.AppointmentDate) AS [Year],
                         MONTH(a.AppointmentDate) AS [Month],
                         COUNT(DISTINCT a.PatientId) AS Patients,
                         COUNT(*) AS Appointments,
                         COUNT(DISTINCT a.TreatmentId) AS Treatments,
                         ISNULL(SUM(CASE WHEN a.Status = N'Completed' THEN t.Price ELSE 0 END), 0) AS Revenue
                  FROM dbo.Appointment a
                  INNER JOIN dbo.Treatment t ON t.TreatmentId = a.TreatmentId
                  WHERE a.AppointmentDate BETWEEN @From AND @To
                    AND (@DoctorId IS NULL OR a.DoctorId = @DoctorId)
                  GROUP BY YEAR(a.AppointmentDate), MONTH(a.AppointmentDate)
                  ORDER BY [Year], [Month];",
                p => AddDateRangeAndDoctor(p, from, to, doctorId),
                "load the monthly summary", cancellationToken);
        }

        public static async Task<bool> AppointmentSlotExistsAsync(int doctorId, DateTime date, TimeSpan time,
            int? excludeAppointmentId = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            int count = await ExecuteScalarIntAsync(
                @"SELECT COUNT(*) FROM dbo.Appointment
                  WHERE DoctorId = @DoctorId
                    AND AppointmentDate = @AppointmentDate
                    AND AppointmentTime = @AppointmentTime
                    AND Status <> N'Cancelled'
                    AND (@ExcludeId IS NULL OR AppointmentId <> @ExcludeId);",
                p =>
                {
                    p.Add("@DoctorId", SqlDbType.Int).Value = doctorId;
                    p.Add("@AppointmentDate", SqlDbType.Date).Value = date.Date;
                    p.Add("@AppointmentTime", SqlDbType.Time).Value = time;
                    AddNullableInt(p, "@ExcludeId", excludeAppointmentId);
                },
                "check the appointment slot",
                cancellationToken).ConfigureAwait(false);
            return count > 0;
        }

        public static async Task<AppointmentRecordResult> BookAppointmentAsync(AppointmentData appointment,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (appointment == null)
            {
                throw new ArgumentNullException("appointment");
            }

            try
            {
                using (SqlConnection connection = CreateConnection())
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

                    using (SqlTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted))
                    {
                        try
                        {
                            using (SqlCommand conflict = new SqlCommand(
                                @"SELECT COUNT(*)
                                  FROM dbo.Appointment WITH (UPDLOCK, HOLDLOCK)
                                  WHERE DoctorId = @DoctorId
                                    AND AppointmentDate = @AppointmentDate
                                    AND AppointmentTime = @AppointmentTime
                                    AND Status <> N'Cancelled';",
                                connection, transaction))
                            {
                                conflict.Parameters.Add("@DoctorId", SqlDbType.Int).Value = appointment.DoctorId;
                                conflict.Parameters.Add("@AppointmentDate", SqlDbType.Date).Value = appointment.AppointmentDate.Date;
                                conflict.Parameters.Add("@AppointmentTime", SqlDbType.Time).Value = appointment.AppointmentTime;

                                object countObj = await conflict.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                                int existing = Convert.ToInt32(countObj, CultureInfo.InvariantCulture);
                                if (existing > 0)
                                {
                                    throw new ClinicDataException(
                                        "The selected doctor already has a non-cancelled appointment at that date and time.");
                                }
                            }

                            string code = string.IsNullOrWhiteSpace(appointment.AppointmentCode)
                                ? await NextCodeAsync(connection, transaction, "dbo.Appointment", "AppointmentCode", "A", cancellationToken).ConfigureAwait(false)
                                : appointment.AppointmentCode.Trim();

                            int newId;
                            using (SqlCommand insert = new SqlCommand(
                                @"INSERT INTO dbo.Appointment
                                      (AppointmentCode, PatientId, DoctorId, TreatmentId,
                                       AppointmentDate, AppointmentTime, Status)
                                  OUTPUT INSERTED.AppointmentId
                                  VALUES
                                      (@AppointmentCode, @PatientId, @DoctorId, @TreatmentId,
                                       @AppointmentDate, @AppointmentTime, @Status);",
                                connection, transaction))
                            {
                                AddAppointmentParameters(insert.Parameters, appointment, code);

                                object insertedId = await insert.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                                if (insertedId == null || insertedId == DBNull.Value)
                                {
                                    throw new ClinicDataException(
                                        "Expected exactly 1 appointment row to be inserted, but no row was returned.");
                                }

                                newId = Convert.ToInt32(insertedId, CultureInfo.InvariantCulture);
                            }

                            using (SqlCommand updatePatient = new SqlCommand(
                                @"UPDATE dbo.Patient
                                  SET Status = CASE WHEN Status = N'Active' THEN N'Follow-up' ELSE Status END
                                  WHERE PatientId = @PatientId;",
                                connection, transaction))
                            {
                                updatePatient.Parameters.Add("@PatientId", SqlDbType.Int).Value = appointment.PatientId;

                                int affected = await updatePatient.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                                if (affected != 1)
                                {
                                    throw new ClinicDataException(string.Format(CultureInfo.InvariantCulture,
                                        "Expected exactly 1 patient row to be updated, but {0} row(s) were affected.", affected));
                                }
                            }

                            AppointmentRecordResult details = await ReadAppointmentByIdAsync(connection, transaction, newId, cancellationToken).ConfigureAwait(false);
                            transaction.Commit();
                            return details;
                        }
                        catch
                        {
                            try
                            {
                                transaction.Rollback();
                            }
                            catch (InvalidOperationException)
                            {
                                // Transaction already completed.
                            }

                            throw;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (SqlException ex)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }
                throw Translate(ex, "book the appointment");
            }
            catch (ClinicDataException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new ClinicDataException("Unexpected error while trying to book the appointment.", ex);
            }
        }

        public static async Task<AppointmentRecordResult> UpdateAppointmentStatusByCodeAsync(
            string appointmentCode, string newStatus, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(appointmentCode))
            {
                throw new ClinicDataException("Appointment code is required.");
            }
            if (string.IsNullOrWhiteSpace(newStatus))
            {
                throw new ClinicDataException("Target status is required.");
            }

            string trimmedCode = appointmentCode.Trim();
            string trimmedStatus = newStatus.Trim();

            try
            {
                using (SqlConnection connection = CreateConnection())
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

                    using (SqlTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted))
                    {
                        try
                        {
                            int appointmentId;
                            using (SqlCommand lookup = new SqlCommand(
                                "SELECT AppointmentId FROM dbo.Appointment WHERE AppointmentCode = @Code;",
                                connection, transaction))
                            {
                                AddString(lookup.Parameters, "@Code", trimmedCode, 10);
                                object found = await lookup.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                                if (found == null || found == DBNull.Value)
                                {
                                    throw new ClinicDataException("Appointment '" + trimmedCode + "' was not found.");
                                }
                                appointmentId = Convert.ToInt32(found, CultureInfo.InvariantCulture);
                            }

                            using (SqlCommand update = new SqlCommand(
                                "UPDATE dbo.Appointment SET Status = @Status WHERE AppointmentId = @Id;",
                                connection, transaction))
                            {
                                AddString(update.Parameters, "@Status", trimmedStatus, 20);
                                update.Parameters.Add("@Id", SqlDbType.Int).Value = appointmentId;

                                int affected = await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                                if (affected != 1)
                                {
                                    throw new ClinicDataException("Unable to update appointment '" + trimmedCode + "'.");
                                }
                            }

                            AppointmentRecordResult details = await ReadAppointmentByIdAsync(connection, transaction, appointmentId, cancellationToken).ConfigureAwait(false);
                            transaction.Commit();
                            return details;
                        }
                        catch
                        {
                            try
                            {
                                transaction.Rollback();
                            }
                            catch (InvalidOperationException)
                            {
                            }
                            throw;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (SqlException ex)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }
                throw Translate(ex, "update the appointment status");
            }
            catch (ClinicDataException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new ClinicDataException("Unexpected error while updating appointment status.", ex);
            }
        }

        private static async Task<AppointmentRecordResult> ReadAppointmentByIdAsync(
            SqlConnection connection, SqlTransaction transaction, int appointmentId, CancellationToken cancellationToken)
        {
            using (SqlCommand cmd = new SqlCommand(
                @"SELECT a.AppointmentId, a.AppointmentCode,
                         a.PatientId, p.FullName AS PatientName,
                         a.DoctorId, d.FullName AS DoctorName,
                         a.TreatmentId, t.Name AS TreatmentName,
                         a.AppointmentDate, a.AppointmentTime, a.Status
                  FROM dbo.Appointment a
                  INNER JOIN dbo.Patient p ON p.PatientId = a.PatientId
                  INNER JOIN dbo.Doctor d ON d.DoctorId = a.DoctorId
                  INNER JOIN dbo.Treatment t ON t.TreatmentId = a.TreatmentId
                  WHERE a.AppointmentId = @Id;",
                connection, transaction))
            {
                cmd.Parameters.Add("@Id", SqlDbType.Int).Value = appointmentId;
                using (SqlDataReader reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                {
                    if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        throw new ClinicDataException("Updated appointment could not be reloaded.");
                    }

                    return new AppointmentRecordResult
                    {
                        AppointmentId = reader.GetInt32(reader.GetOrdinal("AppointmentId")),
                        AppointmentCode = reader.GetString(reader.GetOrdinal("AppointmentCode")),
                        PatientId = reader.GetInt32(reader.GetOrdinal("PatientId")),
                        PatientName = reader.GetString(reader.GetOrdinal("PatientName")),
                        DoctorId = reader.GetInt32(reader.GetOrdinal("DoctorId")),
                        DoctorName = reader.GetString(reader.GetOrdinal("DoctorName")),
                        TreatmentId = reader.GetInt32(reader.GetOrdinal("TreatmentId")),
                        TreatmentName = reader.GetString(reader.GetOrdinal("TreatmentName")),
                        AppointmentDate = reader.GetDateTime(reader.GetOrdinal("AppointmentDate")),
                        AppointmentTime = (TimeSpan)reader.GetValue(reader.GetOrdinal("AppointmentTime")),
                        Status = reader.GetString(reader.GetOrdinal("Status"))
                    };
                }
            }
        }

        private static async Task<DataTable> FillTableAsync(
            string sql, Action<SqlParameterCollection> configureParameters,
            string action, CancellationToken cancellationToken)
        {
            try
            {
                DataTable table = new DataTable();

                using (SqlConnection connection = CreateConnection())
                using (SqlCommand command = new SqlCommand(sql, connection))
                {
                    if (configureParameters != null)
                    {
                        configureParameters(command.Parameters);
                    }

                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    using (SqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                    {
                        table.Load(reader);
                    }
                }

                return table;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (SqlException ex)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }
                throw Translate(ex, action);
            }
            catch (ClinicDataException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new ClinicDataException("Unexpected error while trying to " + action + ".", ex);
            }
        }

        private static async Task<int> ExecuteScalarIntAsync(
            string sql, Action<SqlParameterCollection> configureParameters,
            string action, CancellationToken cancellationToken)
        {
            try
            {
                using (SqlConnection connection = CreateConnection())
                using (SqlCommand command = new SqlCommand(sql, connection))
                {
                    if (configureParameters != null)
                    {
                        configureParameters(command.Parameters);
                    }

                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    object value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                    return value == null || value == DBNull.Value
                        ? 0
                        : Convert.ToInt32(value, CultureInfo.InvariantCulture);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (SqlException ex)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }
                throw Translate(ex, action);
            }
            catch (ClinicDataException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new ClinicDataException("Unexpected error while trying to " + action + ".", ex);
            }
        }

        private static async Task<string> NextCodeAsync(SqlConnection connection, SqlTransaction transaction,
            string table, string column, string prefix, CancellationToken cancellationToken)
        {
            string hint = transaction == null ? "" : " WITH (UPDLOCK, HOLDLOCK)";
            string sql = string.Format(CultureInfo.InvariantCulture,
                @"SELECT ISNULL(MAX(TRY_CONVERT(INT, SUBSTRING({0}, 2, LEN({0})))), 0) + 1
                  FROM {1}{2}
                  WHERE {0} LIKE @Prefix;",
                column, table, hint);

            using (SqlCommand command = new SqlCommand(sql, connection, transaction))
            {
                command.Parameters.Add("@Prefix", SqlDbType.NVarChar, 4).Value = prefix + "%";

                object value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                int next = Convert.ToInt32(value, CultureInfo.InvariantCulture);
                return prefix + next.ToString("D3", CultureInfo.InvariantCulture);
            }
        }
    }
}
