using System;
using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("DbTests")]

namespace DentalClinic.Shared
{
    internal sealed class ClinicDataException : Exception
    {
        public ClinicDataException(string message) : base(message) { }

        public ClinicDataException(string message, Exception innerException)
            : base(message, innerException) { }
    }

    internal sealed class PatientData
    {
        public string PatientCode { get; set; }
        public string FullName { get; set; }
        public int Age { get; set; }
        public string Gender { get; set; }
        public string Address { get; set; }
        public string Status { get; set; }
        public DateTime RegistrationDate { get; set; }
    }

    internal sealed class DoctorData
    {
        public string DoctorCode { get; set; }
        public string FullName { get; set; }
        public string Phone { get; set; }
        public int SpecializationId { get; set; }
    }

    internal sealed class TreatmentData
    {
        public string TreatmentCode { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public decimal Price { get; set; }
        public int DurationMinutes { get; set; }
        public string Status { get; set; }
    }

    internal sealed class AppointmentData
    {
        public string AppointmentCode { get; set; }
        public int PatientId { get; set; }
        public int DoctorId { get; set; }
        public int TreatmentId { get; set; }
        public DateTime AppointmentDate { get; set; }
        public TimeSpan AppointmentTime { get; set; }
        public string Status { get; set; }
    }

    internal static partial class SqlClinicStore
    {
        private static readonly object _connLock = new object();
        private static string _resolvedConnectionString;

        public static string ConnectionString
        {
            get
            {
                if (_resolvedConnectionString != null) return _resolvedConnectionString;
                lock (_connLock)
                {
                    if (_resolvedConnectionString == null)
                    {
                        _resolvedConnectionString = ResolveConnectionString();
                    }
                    return _resolvedConnectionString;
                }
            }
        }

        private static string BuildConnectionString(string server, int timeoutSeconds)
        {
            return "Server=" + server +
                   ";Database=DentalClinicDB_CS312;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=" +
                   timeoutSeconds + ";";
        }

        private static string ResolveConnectionString()
        {
            System.Collections.Generic.List<string> candidates = new System.Collections.Generic.List<string>();

            string fromEnvironment = Environment.GetEnvironmentVariable("CLINIC_SQL_SERVER");
            if (!string.IsNullOrWhiteSpace(fromEnvironment))
            {
                candidates.Add(fromEnvironment.Trim());
            }
            candidates.Add("localhost");
            candidates.Add(@".\SQLEXPRESS");
            candidates.Add(@"(localdb)\MSSQLLocalDB");

            foreach (string server in candidates)
            {
                try
                {
                    using (SqlConnection probe = new SqlConnection(BuildConnectionString(server, 2)))
                    {
                        probe.Open();
                    }
                    return BuildConnectionString(server, 15);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine("SQL server candidate '" + server + "' failed: " + ex.Message);
                }
            }

            // Nothing worked: use the first candidate so the user sees a meaningful connection error.
            return BuildConnectionString(candidates[0], 15);
        }

        public static SqlConnection CreateConnection()
        {
            return new SqlConnection(ConnectionString);
        }

        

        /* ------------------------------------------------------------ Reads */

        public static DataTable GetPatients()
        {
            return FillTable(
                @"SELECT PatientId, PatientCode, FullName, Age, Gender, Address, Status, RegistrationDate
                  FROM dbo.Patient
                  ORDER BY PatientCode;",
                null, "load patients");
        }

        public static DataTable GetPatientsByStatus(string status)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                return GetPatients();
            }

            return FillTable(
                @"SELECT PatientId, PatientCode, FullName, Age, Gender, Address, Status, RegistrationDate
                  FROM dbo.Patient
                  WHERE Status = @Status
                  ORDER BY PatientCode;",
                p => p.Add("@Status", SqlDbType.NVarChar, 20).Value = status.Trim(),
                "load patients by status");
        }

        public static DataTable GetSpecializations()
        {
            return FillTable(
                @"SELECT SpecializationId, Name
                  FROM dbo.Specialization
                  ORDER BY Name;",
                null, "load specializations");
        }

        public static DataTable GetDoctors()
        {
            return FillTable(
                @"SELECT d.DoctorId, d.DoctorCode, d.FullName, d.Phone,
                         d.SpecializationId, s.Name AS SpecializationName
                  FROM dbo.Doctor d
                  INNER JOIN dbo.Specialization s ON s.SpecializationId = d.SpecializationId
                  ORDER BY d.DoctorCode;",
                null, "load doctors");
        }

        public static DataTable GetDoctorsBySpecialization(int specializationId)
        {
            return FillTable(
                @"SELECT d.DoctorId, d.DoctorCode, d.FullName, d.Phone,
                         d.SpecializationId, s.Name AS SpecializationName
                  FROM dbo.Doctor d
                  INNER JOIN dbo.Specialization s ON s.SpecializationId = d.SpecializationId
                  WHERE d.SpecializationId = @SpecializationId
                  ORDER BY d.DoctorCode;",
                p => p.Add("@SpecializationId", SqlDbType.Int).Value = specializationId,
                "load doctors by specialization");
        }

        public static DataTable GetTreatments()
        {
            return FillTable(
                @"SELECT TreatmentId, TreatmentCode, Name, Description, Price, DurationMinutes, Status
                  FROM dbo.Treatment
                  ORDER BY TreatmentCode;",
                null, "load treatments");
        }

        public static DataTable GetTreatmentsByStatus(string status)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                return GetTreatments();
            }

            return FillTable(
                @"SELECT TreatmentId, TreatmentCode, Name, Description, Price, DurationMinutes, Status
                  FROM dbo.Treatment
                  WHERE Status = @Status
                  ORDER BY TreatmentCode;",
                p => p.Add("@Status", SqlDbType.NVarChar, 20).Value = status.Trim(),
                "load treatments by status");
        }

        public static DataTable GetAppointments()
        {
            return FillTable(
                @"SELECT a.AppointmentId, a.AppointmentCode,
                         a.PatientId, p.FullName AS PatientName,
                         a.DoctorId, d.FullName AS DoctorName,
                         a.TreatmentId, t.Name AS TreatmentName,
                         a.AppointmentDate, a.AppointmentTime, a.Status
                  FROM dbo.Appointment a
                  INNER JOIN dbo.Patient p ON p.PatientId = a.PatientId
                  INNER JOIN dbo.Doctor d ON d.DoctorId = a.DoctorId
                  INNER JOIN dbo.Treatment t ON t.TreatmentId = a.TreatmentId
                  ORDER BY a.AppointmentDate DESC, a.AppointmentTime DESC, a.AppointmentCode;",
                null, "load appointments");
        }

        public static DataTable GetAppointmentsByStatus(string status)
        {
            return FillTable(
                @"SELECT a.AppointmentId, a.AppointmentCode,
                         a.PatientId, p.FullName AS PatientName,
                         a.DoctorId, d.FullName AS DoctorName,
                         a.TreatmentId, t.Name AS TreatmentName,
                         a.AppointmentDate, a.AppointmentTime, a.Status
                  FROM dbo.Appointment a
                  INNER JOIN dbo.Patient p ON p.PatientId = a.PatientId
                  INNER JOIN dbo.Doctor d ON d.DoctorId = a.DoctorId
                  INNER JOIN dbo.Treatment t ON t.TreatmentId = a.TreatmentId
                  WHERE (@Status IS NULL OR a.Status = @Status)
                  ORDER BY a.AppointmentDate DESC, a.AppointmentTime DESC, a.AppointmentCode;",
                p => p.Add("@Status", SqlDbType.NVarChar, 20).Value =
                    string.IsNullOrWhiteSpace(status) ? (object)DBNull.Value : status.Trim(),
                "load appointments by status");
        }

        public static DataTable GetAppointmentsByDateStatus(DateTime date, string status)
        {
            return FillTable(
                @"SELECT a.AppointmentId, a.AppointmentCode,
                         a.PatientId, p.FullName AS PatientName,
                         a.DoctorId, d.FullName AS DoctorName,
                         a.TreatmentId, t.Name AS TreatmentName,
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
                "load appointments by date and status");
        }

        /* ------------------------------------ Dashboard and report queries */

        public static DataTable GetDashboardCounts()
        {
            return FillTable(
                @"SELECT (SELECT COUNT(*) FROM dbo.Patient) AS Patients,
                         (SELECT COUNT(*) FROM dbo.Appointment) AS Appointments,
                         (SELECT COUNT(*) FROM dbo.Treatment) AS Treatments;",
                null, "load the dashboard counts");
        }

        public static DataTable GetAppointmentStatusCounts()
        {
            return FillTable(
                @"SELECT Status, COUNT(*) AS Total
                  FROM dbo.Appointment
                  GROUP BY Status;",
                null, "load the appointment status counts");
        }

        public static DataTable GetUpcomingAppointments(int count)
        {
            return FillTable(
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
                "load the upcoming appointments");
        }

        public static DataTable GetRecentAppointments(int count)
        {
            return FillTable(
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
                "load the recent appointments");
        }

        public static DataTable GetAppointmentDateRange()
        {
            return FillTable(
                @"SELECT MIN(AppointmentDate) AS MinDate,
                         MAX(AppointmentDate) AS MaxDate
                  FROM dbo.Appointment;",
                null, "load the appointment date range");
        }

        public static DataTable GetReportSummary(DateTime from, DateTime to, int? doctorId)
        {
            return FillTable(
                @"SELECT COUNT(DISTINCT a.PatientId) AS Patients,
                         COUNT(*) AS Appointments,
                         COUNT(DISTINCT a.TreatmentId) AS Treatments,
                         ISNULL(SUM(CASE WHEN a.Status = N'Completed' THEN t.Price ELSE 0 END), 0) AS Revenue
                  FROM dbo.Appointment a
                  INNER JOIN dbo.Treatment t ON t.TreatmentId = a.TreatmentId
                  WHERE a.AppointmentDate BETWEEN @From AND @To
                    AND (@DoctorId IS NULL OR a.DoctorId = @DoctorId);",
                p => AddDateRangeAndDoctor(p, from, to, doctorId),
                "load the report summary");
        }

        public static DataTable GetMonthlySummary(DateTime from, DateTime to, int? doctorId)
        {
            return FillTable(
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
                "load the monthly summary");
        }

        /* ------------------------------------------------------------ Login */

        public static bool ValidateLogin(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || password == null)
            {
                return false;
            }

            DataTable users = FillTable(
                @"SELECT UserId, Username, PasswordHash
                  FROM dbo.AppUser
                  WHERE Username = @Username;",
                p => p.Add("@Username", SqlDbType.NVarChar, 50).Value = username.Trim(),
                "validate the login");

            if (users.Rows.Count == 0)
            {
                return false;
            }

            string stored = Convert.ToString(users.Rows[0]["PasswordHash"]);
            return VerifyPassword(password, stored);
        }

        /* ----------------------------------------------- Patient persistence */

        public static void InsertPatient(PatientData patient)
        {
            ExecuteNonQueryChecked(
                @"INSERT INTO dbo.Patient
                      (PatientCode, FullName, Age, Gender, Address, Status, RegistrationDate)
                  VALUES
                      (@PatientCode, @FullName, @Age, @Gender, @Address, @Status, @RegistrationDate);",
                p =>
                {
                    AddString(p, "@PatientCode", patient.PatientCode, 10);
                    AddString(p, "@FullName", patient.FullName, 100);
                    p.Add("@Age", SqlDbType.Int).Value = patient.Age;
                    AddString(p, "@Gender", patient.Gender, 10);
                    AddNullableString(p, "@Address", patient.Address, 250);
                    AddString(p, "@Status", patient.Status, 20);
                    p.Add("@RegistrationDate", SqlDbType.Date).Value = patient.RegistrationDate.Date;
                },
                "add the patient");
        }

        public static void UpdatePatient(int patientId, PatientData patient)
        {
            ExecuteNonQueryChecked(
                @"UPDATE dbo.Patient
                  SET PatientCode = @PatientCode,
                      FullName = @FullName,
                      Age = @Age,
                      Gender = @Gender,
                      Address = @Address,
                      Status = @Status,
                      RegistrationDate = @RegistrationDate
                  WHERE PatientId = @PatientId;",
                p =>
                {
                    p.Add("@PatientId", SqlDbType.Int).Value = patientId;
                    AddString(p, "@PatientCode", patient.PatientCode, 10);
                    AddString(p, "@FullName", patient.FullName, 100);
                    p.Add("@Age", SqlDbType.Int).Value = patient.Age;
                    AddString(p, "@Gender", patient.Gender, 10);
                    AddNullableString(p, "@Address", patient.Address, 250);
                    AddString(p, "@Status", patient.Status, 20);
                    p.Add("@RegistrationDate", SqlDbType.Date).Value = patient.RegistrationDate.Date;
                },
                "update the patient");
        }

        public static void DeletePatient(int patientId)
        {
            ExecuteNonQueryChecked(
                "DELETE FROM dbo.Patient WHERE PatientId = @PatientId;",
                p => p.Add("@PatientId", SqlDbType.Int).Value = patientId,
                "delete the patient");
        }

        /* ------------------------------------------------ Doctor persistence */

        public static void InsertDoctor(DoctorData doctor)
        {
            ExecuteNonQueryChecked(
                @"INSERT INTO dbo.Doctor (DoctorCode, FullName, Phone, SpecializationId)
                  VALUES (@DoctorCode, @FullName, @Phone, @SpecializationId);",
                p =>
                {
                    AddString(p, "@DoctorCode", doctor.DoctorCode, 10);
                    AddString(p, "@FullName", doctor.FullName, 100);
                    AddString(p, "@Phone", doctor.Phone, 20);
                    p.Add("@SpecializationId", SqlDbType.Int).Value = doctor.SpecializationId;
                },
                "add the doctor");
        }

        public static void UpdateDoctor(int doctorId, DoctorData doctor)
        {
            ExecuteNonQueryChecked(
                @"UPDATE dbo.Doctor
                  SET DoctorCode = @DoctorCode,
                      FullName = @FullName,
                      Phone = @Phone,
                      SpecializationId = @SpecializationId
                  WHERE DoctorId = @DoctorId;",
                p =>
                {
                    p.Add("@DoctorId", SqlDbType.Int).Value = doctorId;
                    AddString(p, "@DoctorCode", doctor.DoctorCode, 10);
                    AddString(p, "@FullName", doctor.FullName, 100);
                    AddString(p, "@Phone", doctor.Phone, 20);
                    p.Add("@SpecializationId", SqlDbType.Int).Value = doctor.SpecializationId;
                },
                "update the doctor");
        }

        public static void DeleteDoctor(int doctorId)
        {
            ExecuteNonQueryChecked(
                "DELETE FROM dbo.Doctor WHERE DoctorId = @DoctorId;",
                p => p.Add("@DoctorId", SqlDbType.Int).Value = doctorId,
                "delete the doctor");
        }

        /* --------------------------------------------- Treatment persistence */

        public static void InsertTreatment(TreatmentData treatment)
        {
            ExecuteNonQueryChecked(
                @"INSERT INTO dbo.Treatment
                      (TreatmentCode, Name, Description, Price, DurationMinutes, Status)
                  VALUES
                      (@TreatmentCode, @Name, @Description, @Price, @DurationMinutes, @Status);",
                p =>
                {
                    AddString(p, "@TreatmentCode", treatment.TreatmentCode, 10);
                    AddString(p, "@Name", treatment.Name, 100);
                    AddNullableString(p, "@Description", treatment.Description, 250);
                    AddDecimal(p, "@Price", treatment.Price);
                    p.Add("@DurationMinutes", SqlDbType.Int).Value = treatment.DurationMinutes;
                    AddString(p, "@Status", treatment.Status, 20);
                },
                "add the treatment");
        }

        public static void UpdateTreatment(int treatmentId, TreatmentData treatment)
        {
            ExecuteNonQueryChecked(
                @"UPDATE dbo.Treatment
                  SET TreatmentCode = @TreatmentCode,
                      Name = @Name,
                      Description = @Description,
                      Price = @Price,
                      DurationMinutes = @DurationMinutes,
                      Status = @Status
                  WHERE TreatmentId = @TreatmentId;",
                p =>
                {
                    p.Add("@TreatmentId", SqlDbType.Int).Value = treatmentId;
                    AddString(p, "@TreatmentCode", treatment.TreatmentCode, 10);
                    AddString(p, "@Name", treatment.Name, 100);
                    AddNullableString(p, "@Description", treatment.Description, 250);
                    AddDecimal(p, "@Price", treatment.Price);
                    p.Add("@DurationMinutes", SqlDbType.Int).Value = treatment.DurationMinutes;
                    AddString(p, "@Status", treatment.Status, 20);
                },
                "update the treatment");
        }

        public static void DeleteTreatment(int treatmentId)
        {
            ExecuteNonQueryChecked(
                "DELETE FROM dbo.Treatment WHERE TreatmentId = @TreatmentId;",
                p => p.Add("@TreatmentId", SqlDbType.Int).Value = treatmentId,
                "delete the treatment");
        }

        /* ------------------------------------------- Appointment persistence */

        public static void InsertAppointment(AppointmentData appointment)
        {
            ExecuteNonQueryChecked(
                @"INSERT INTO dbo.Appointment
                      (AppointmentCode, PatientId, DoctorId, TreatmentId,
                       AppointmentDate, AppointmentTime, Status)
                  VALUES
                      (@AppointmentCode, @PatientId, @DoctorId, @TreatmentId,
                       @AppointmentDate, @AppointmentTime, @Status);",
                p => AddAppointmentParameters(p, appointment),
                "add the appointment");
        }

        public static void UpdateAppointment(int appointmentId, AppointmentData appointment)
        {
            ExecuteNonQueryChecked(
                @"UPDATE dbo.Appointment
                  SET AppointmentCode = @AppointmentCode,
                      PatientId = @PatientId,
                      DoctorId = @DoctorId,
                      TreatmentId = @TreatmentId,
                      AppointmentDate = @AppointmentDate,
                      AppointmentTime = @AppointmentTime,
                      Status = @Status
                  WHERE AppointmentId = @AppointmentId;",
                p =>
                {
                    p.Add("@AppointmentId", SqlDbType.Int).Value = appointmentId;
                    AddAppointmentParameters(p, appointment);
                },
                "update the appointment");
        }

        public static void DeleteAppointment(int appointmentId)
        {
            ExecuteNonQueryChecked(
                "DELETE FROM dbo.Appointment WHERE AppointmentId = @AppointmentId;",
                p => p.Add("@AppointmentId", SqlDbType.Int).Value = appointmentId,
                "delete the appointment");
        }

        /* ------------------------------------------------- Validation guards */

        public static bool PatientNameExists(string name, int? excludePatientId = null)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            return ExecuteScalarInt(
                @"SELECT COUNT(*) FROM dbo.Patient
                  WHERE LOWER(FullName) = LOWER(@FullName)
                    AND (@ExcludeId IS NULL OR PatientId <> @ExcludeId);",
                p =>
                {
                    p.Add("@FullName", SqlDbType.NVarChar, 100).Value = name.Trim();
                    AddNullableInt(p, "@ExcludeId", excludePatientId);
                },
                "check the patient name") > 0;
        }

        public static bool DoctorNameExists(string name, int? excludeDoctorId = null)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            return ExecuteScalarInt(
                @"SELECT COUNT(*) FROM dbo.Doctor
                  WHERE LOWER(FullName) = LOWER(@FullName)
                    AND (@ExcludeId IS NULL OR DoctorId <> @ExcludeId);",
                p =>
                {
                    p.Add("@FullName", SqlDbType.NVarChar, 100).Value = name.Trim();
                    AddNullableInt(p, "@ExcludeId", excludeDoctorId);
                },
                "check the doctor name") > 0;
        }

        public static bool TreatmentNameExists(string name, int? excludeTreatmentId = null)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            return ExecuteScalarInt(
                @"SELECT COUNT(*) FROM dbo.Treatment
                  WHERE LOWER(Name) = LOWER(@Name)
                    AND (@ExcludeId IS NULL OR TreatmentId <> @ExcludeId);",
                p =>
                {
                    p.Add("@Name", SqlDbType.NVarChar, 100).Value = name.Trim();
                    AddNullableInt(p, "@ExcludeId", excludeTreatmentId);
                },
                "check the treatment name") > 0;
        }

        public static bool AppointmentSlotExists(int doctorId, DateTime date, TimeSpan time,
            int? excludeAppointmentId = null)
        {
            return ExecuteScalarInt(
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
                "check the appointment slot") > 0;
        }

        public static int GetAppointmentCountForPatient(int patientId)
        {
            return ExecuteScalarInt(
                "SELECT COUNT(*) FROM dbo.Appointment WHERE PatientId = @Id;",
                p => p.Add("@Id", SqlDbType.Int).Value = patientId,
                "count the patient appointments");
        }

        public static int GetAppointmentCountForDoctor(int doctorId)
        {
            return ExecuteScalarInt(
                "SELECT COUNT(*) FROM dbo.Appointment WHERE DoctorId = @Id;",
                p => p.Add("@Id", SqlDbType.Int).Value = doctorId,
                "count the doctor appointments");
        }

        public static int GetAppointmentCountForTreatment(int treatmentId)
        {
            return ExecuteScalarInt(
                "SELECT COUNT(*) FROM dbo.Appointment WHERE TreatmentId = @Id;",
                p => p.Add("@Id", SqlDbType.Int).Value = treatmentId,
                "count the treatment appointments");
        }

        /* ------------------------------------------------- Code generation */

        public static string GetNextPatientCode()
        {
            return GetNextCode("dbo.Patient", "PatientCode", "P");
        }

        public static string GetNextDoctorCode()
        {
            return GetNextCode("dbo.Doctor", "DoctorCode", "D");
        }

        public static string GetNextTreatmentCode()
        {
            return GetNextCode("dbo.Treatment", "TreatmentCode", "T");
        }

        public static string GetNextAppointmentCode()
        {
            return GetNextCode("dbo.Appointment", "AppointmentCode", "A");
        }

        /* --------------------------------------------------- Transaction */

        public static int BookAppointment(AppointmentData appointment)
        {
            return BookAppointment(appointment, null);
        }

        // postInsertStep runs after the INSERT and before COMMIT. Automated tests
        // use it to simulate a mid-transaction failure and prove the rollback path.
        public static int BookAppointment(AppointmentData appointment, Action<SqlTransaction> postInsertStep)
        {
            if (appointment == null)
            {
                throw new ArgumentNullException("appointment");
            }

            try
            {
                using (SqlConnection connection = CreateConnection())
                {
                    connection.Open();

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

                                int existing = Convert.ToInt32(conflict.ExecuteScalar(), CultureInfo.InvariantCulture);
                                if (existing > 0)
                                {
                                    throw new ClinicDataException(
                                        "The selected doctor already has a non-cancelled appointment at that date and time.");
                                }
                            }

                            string code = string.IsNullOrWhiteSpace(appointment.AppointmentCode)
                                ? NextCode(connection, transaction, "dbo.Appointment", "AppointmentCode", "A")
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

                                object insertedId = insert.ExecuteScalar();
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

                                int affected = updatePatient.ExecuteNonQuery();
                                if (affected != 1)
                                {
                                    throw new ClinicDataException(string.Format(CultureInfo.InvariantCulture,
                                        "Expected exactly 1 patient row to be updated, but {0} row(s) were affected.", affected));
                                }
                            }

                            if (postInsertStep != null)
                            {
                                postInsertStep(transaction);
                            }

                            transaction.Commit();
                            return newId;
                        }
                        catch
                        {
                            try
                            {
                                transaction.Rollback();
                            }
                            catch (InvalidOperationException)
                            {
                                // The transaction already completed; nothing to roll back.
                            }

                            throw;
                        }
                    }
                }
            }
            catch (SqlException ex)
            {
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

        /* ------------------------------------------------------ Internals */

        private static DataTable FillTable(string sql, Action<SqlParameterCollection> configureParameters, string action)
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

                    using (SqlDataAdapter adapter = new SqlDataAdapter(command))
                    {
                        adapter.Fill(table);
                    }
                }

                return table;
            }
            catch (SqlException ex)
            {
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

        private static void ExecuteNonQueryChecked(string sql, Action<SqlParameterCollection> configureParameters, string action)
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

                    connection.Open();

                    int affected = command.ExecuteNonQuery();
                    if (affected != 1)
                    {
                        throw new ClinicDataException(string.Format(CultureInfo.InvariantCulture,
                            "Expected exactly 1 row to be affected while trying to {0}, but {1} row(s) were affected.",
                            action, affected));
                    }
                }
            }
            catch (SqlException ex)
            {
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

        private static int ExecuteScalarInt(string sql, Action<SqlParameterCollection> configureParameters, string action)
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

                    connection.Open();

                    object value = command.ExecuteScalar();
                    return value == null || value == DBNull.Value
                        ? 0
                        : Convert.ToInt32(value, CultureInfo.InvariantCulture);
                }
            }
            catch (SqlException ex)
            {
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

        private static void AddDateRangeAndDoctor(SqlParameterCollection parameters,
            DateTime from, DateTime to, int? doctorId)
        {
            parameters.Add("@From", SqlDbType.Date).Value = from.Date;
            parameters.Add("@To", SqlDbType.Date).Value = to.Date;
            AddNullableInt(parameters, "@DoctorId", doctorId);
        }

        private static void AddNullableInt(SqlParameterCollection parameters, string name, int? value)
        {
            parameters.Add(name, SqlDbType.Int).Value =
                value.HasValue ? (object)value.Value : DBNull.Value;
        }

        private static string GetNextCode(string table, string column, string prefix)
        {
            try
            {
                using (SqlConnection connection = CreateConnection())
                {
                    connection.Open();
                    return NextCode(connection, null, table, column, prefix);
                }
            }
            catch (SqlException ex)
            {
                throw Translate(ex, "generate the next " + prefix + " code");
            }
            catch (ClinicDataException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new ClinicDataException("Unexpected error while generating the next code.", ex);
            }
        }

        private static string NextCode(SqlConnection connection, SqlTransaction transaction,
            string table, string column, string prefix)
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

                int next = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
                return prefix + next.ToString("D3", CultureInfo.InvariantCulture);
            }
        }

        private static void AddAppointmentParameters(SqlParameterCollection parameters, AppointmentData appointment,
            string appointmentCode = null)
        {
            AddString(parameters, "@AppointmentCode",
                string.IsNullOrEmpty(appointmentCode) ? appointment.AppointmentCode : appointmentCode, 10);
            parameters.Add("@PatientId", SqlDbType.Int).Value = appointment.PatientId;
            parameters.Add("@DoctorId", SqlDbType.Int).Value = appointment.DoctorId;
            parameters.Add("@TreatmentId", SqlDbType.Int).Value = appointment.TreatmentId;
            parameters.Add("@AppointmentDate", SqlDbType.Date).Value = appointment.AppointmentDate.Date;
            parameters.Add("@AppointmentTime", SqlDbType.Time).Value = appointment.AppointmentTime;
            AddString(parameters, "@Status", appointment.Status, 20);
        }

        private static void AddString(SqlParameterCollection parameters, string name, string value, int size)
        {
            parameters.Add(name, SqlDbType.NVarChar, size).Value = value ?? (object)DBNull.Value;
        }

        private static void AddNullableString(SqlParameterCollection parameters, string name, string value, int size)
        {
            parameters.Add(name, SqlDbType.NVarChar, size).Value =
                string.IsNullOrWhiteSpace(value) ? (object)DBNull.Value : value.Trim();
        }

        private static void AddDecimal(SqlParameterCollection parameters, string name, decimal value)
        {
            SqlParameter parameter = parameters.Add(name, SqlDbType.Decimal);
            parameter.Precision = 10;
            parameter.Scale = 2;
            parameter.Value = value;
        }

        private static ClinicDataException Translate(SqlException ex, string action)
        {
            string friendly;

            switch (ex.Number)
            {
                case 2627:
                case 2601:
                    friendly = "A record with the same unique value already exists.";
                    break;
                case 547:
                    friendly = "The operation violates a database rule or a related-record constraint.";
                    break;
                case 515:
                    friendly = "A required value was missing.";
                    break;
                case 4060:
                    friendly = "The database could not be opened.";
                    break;
                case 18456:
                    friendly = "SQL Server rejected the login.";
                    break;
                default:
                    friendly = "SQL Server reported an error.";
                    break;
            }

            return new ClinicDataException(string.Format(CultureInfo.InvariantCulture,
                "{0} (while trying to {1}; SQL error {2}: {3})",
                friendly, action, ex.Number, ex.Message), ex);
        }

        private static bool VerifyPassword(string password, string stored)
        {
            if (string.IsNullOrWhiteSpace(stored))
            {
                return false;
            }

            int separator = stored.IndexOf(':');
            if (separator <= 0)
            {
                return false;
            }

            string salt = stored.Substring(0, separator);
            string expected = stored.Substring(separator + 1);

            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(salt + password);
                string actual = ToHex(sha.ComputeHash(bytes));
                return FixedTimeEquals(actual, expected);
            }
        }

        private static string ToHex(byte[] data)
        {
            StringBuilder builder = new StringBuilder(data.Length * 2);
            foreach (byte value in data)
            {
                builder.Append(value.ToString("X2", CultureInfo.InvariantCulture));
            }
            return builder.ToString();
        }

        private static bool FixedTimeEquals(string left, string right)
        {
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }

            int difference = 0;
            for (int i = 0; i < left.Length; i++)
            {
                difference |= char.ToUpperInvariant(left[i]) ^ char.ToUpperInvariant(right[i]);
            }

            return difference == 0;
        }
    }
}
