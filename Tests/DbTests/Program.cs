using System;
using System.Data;
using DentalClinic.Shared;
using Microsoft.Data.SqlClient;

namespace DentalClinicTests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Console.WriteLine("DentalClinic DB tests - database DentalClinicDB_CS312");
            Console.WriteLine("====================================================");

            CleanupTestData();

            Run("T01 adapter fill returns seeded rows", TestSeededCounts);
            Run("T02 filter patients by status", TestPatientsByStatus);
            Run("T03 filter doctors by specialization", TestDoctorsBySpecialization);
            Run("T04 filter treatments by status", TestTreatmentsByStatus);
            Run("T05 filter appointments by date and status", TestAppointmentsByDateStatus);
            Run("T06 patient insert/update/delete by PK", TestPatientCrud);
            Run("T07 duplicate patient code rejected", TestDuplicatePatientCode);
            Run("T08 update with missing PK reports zero rows", TestMissingPatientRow);
            Run("T09 doctor insert/update/delete by PK", TestDoctorCrud);
            Run("T10 treatment insert/update/delete by PK", TestTreatmentCrud);
            Run("T11 treatment CHECK constraint rejected", TestTreatmentCheck);
            Run("T12 login validates salted hash", TestLogin);
            Run("T13 transaction commit (insert + patient update)", TestTransactionCommit);
            Run("T14 transaction rollback (simulated failure)", TestTransactionRollback);
            Run("T15 doctor double-booking blocked", TestDoubleBooking);

            CleanupTestData();
            Run("T16 cleanup restored seeded row counts", TestSeededCounts);
            Run("T17 dashboard counts and status chart", TestDashboardQueries);
            Run("T18 report summary, monthly rows and date range", TestReportQueries);
            Run("T19 appointment update by PK", TestAppointmentUpdate);
            Run("T20 validation guards and appointment counts", TestValidationGuards);
            Run("T21 appointment slot availability", TestSlotAvailability);
            Run("T22 appointments by status", TestAppointmentsByStatus);

            CleanupTestData();
            Run("T23 cleanup restored seeded row counts", TestSeededCounts);

            Console.WriteLine("====================================================");
            Console.WriteLine(string.Format("PASSED: {0}   FAILED: {1}", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        /* ------------------------------------------------------------- Tests */

        private static void TestSeededCounts()
        {
            Assert(SqlClinicStore.GetPatients().Rows.Count == 25, "Expected 25 patients.");
            Assert(SqlClinicStore.GetDoctors().Rows.Count == 20, "Expected 20 doctors.");
            Assert(SqlClinicStore.GetTreatments().Rows.Count == 25, "Expected 25 treatments.");
            Assert(SqlClinicStore.GetSpecializations().Rows.Count == 8, "Expected 8 specializations.");

            DataTable appointments = SqlClinicStore.GetAppointments();
            Assert(appointments.Rows.Count == 34, "Expected 34 appointments.");
            Assert(appointments.Columns.Contains("PatientName"), "Appointment query is missing joined columns.");
        }

        private static void TestPatientsByStatus()
        {
            DataTable active = SqlClinicStore.GetPatientsByStatus("Active");
            Assert(active.Rows.Count == 16, "Expected 16 active patients, got " + active.Rows.Count + ".");

            foreach (DataRow row in active.Rows)
            {
                Assert(Convert.ToString(row["Status"]) == "Active", "A non-active patient row was returned.");
            }
        }

        private static void TestDoctorsBySpecialization()
        {
            DataTable orthodontists = SqlClinicStore.GetDoctorsBySpecialization(1);
            Assert(orthodontists.Rows.Count == 3, "Expected 3 orthodontists, got " + orthodontists.Rows.Count + ".");

            foreach (DataRow row in orthodontists.Rows)
            {
                Assert(Convert.ToInt32(row["SpecializationId"]) == 1, "A doctor outside the filter was returned.");
            }
        }

        private static void TestTreatmentsByStatus()
        {
            DataTable unavailable = SqlClinicStore.GetTreatmentsByStatus("Unavailable");
            Assert(unavailable.Rows.Count == 2, "Expected 2 unavailable treatments, got " + unavailable.Rows.Count + ".");
        }

        private static void TestAppointmentsByDateStatus()
        {
            DateTime date = new DateTime(2026, 11, 5);

            DataTable confirmed = SqlClinicStore.GetAppointmentsByDateStatus(date, "Confirmed");
            Assert(confirmed.Rows.Count == 5, "Expected 5 confirmed appointments, got " + confirmed.Rows.Count + ".");

            foreach (DataRow row in confirmed.Rows)
            {
                Assert(Convert.ToDateTime(row["AppointmentDate"]).Date == date, "Wrong date returned.");
                Assert(Convert.ToString(row["Status"]) == "Confirmed", "Wrong status returned.");
            }

            Assert(SqlClinicStore.GetAppointmentsByDateStatus(date, null).Rows.Count == 10,
                "Expected 10 appointments on the date across all statuses.");
        }

        private static void TestPatientCrud()
        {
            CleanupTestData();

            PatientData patient = NewPatient("P999");
            SqlClinicStore.InsertPatient(patient);

            int patientId = FindPatientId("P999");
            DataRow inserted = FindRow(SqlClinicStore.GetPatients(), "PatientId", patientId);
            Assert(inserted != null, "Inserted patient was not found.");
            Assert(Convert.ToString(inserted["FullName"]) == "Automation Patient P999", "Full name was not stored.");

            patient.FullName = "Automation Patient Updated";
            patient.Age = 31;
            patient.Status = "Follow-up";
            patient.Address = "Updated Address";
            SqlClinicStore.UpdatePatient(patientId, patient);

            DataRow updated = FindRow(SqlClinicStore.GetPatients(), "PatientId", patientId);
            Assert(Convert.ToString(updated["FullName"]) == "Automation Patient Updated", "Update did not change the name.");
            Assert(Convert.ToInt32(updated["Age"]) == 31, "Update did not change the age.");
            Assert(Convert.ToString(updated["Status"]) == "Follow-up", "Update did not change the status.");

            SqlClinicStore.DeletePatient(patientId);
            Assert(FindRow(SqlClinicStore.GetPatients(), "PatientCode", "P999") == null, "Delete did not remove the patient.");
        }

        private static void TestDuplicatePatientCode()
        {
            CleanupTestData();

            PatientData patient = NewPatient("P999");
            SqlClinicStore.InsertPatient(patient);

            ExpectClinicError(delegate { SqlClinicStore.InsertPatient(patient); }, "same unique value");
        }

        private static void TestMissingPatientRow()
        {
            ExpectClinicError(
                delegate { SqlClinicStore.UpdatePatient(999999, NewPatient("P996")); },
                "0 row(s) were affected");
        }

        private static void TestDoctorCrud()
        {
            CleanupTestData();

            SqlClinicStore.InsertDoctor(new DoctorData
            {
                DoctorCode = "D999",
                FullName = "Automation Doctor",
                Phone = "01000000000",
                SpecializationId = 1
            });

            int doctorId = FindDoctorId("D999");

            SqlClinicStore.UpdateDoctor(doctorId, new DoctorData
            {
                DoctorCode = "D999",
                FullName = "Automation Doctor Updated",
                Phone = "01000000001",
                SpecializationId = 2
            });

            DataRow updated = FindRow(SqlClinicStore.GetDoctors(), "DoctorId", doctorId);
            Assert(Convert.ToString(updated["FullName"]) == "Automation Doctor Updated", "Doctor name was not updated.");
            Assert(Convert.ToInt32(updated["SpecializationId"]) == 2, "Doctor specialization was not updated.");

            SqlClinicStore.DeleteDoctor(doctorId);
            Assert(FindRow(SqlClinicStore.GetDoctors(), "DoctorCode", "D999") == null, "Doctor was not deleted.");
        }

        private static void TestTreatmentCrud()
        {
            CleanupTestData();

            SqlClinicStore.InsertTreatment(new TreatmentData
            {
                TreatmentCode = "T999",
                Name = "Automation Treatment",
                Description = "Created by DbTests",
                Price = 100m,
                DurationMinutes = 30,
                Status = "Available"
            });

            int treatmentId = FindTreatmentId("T999");

            SqlClinicStore.UpdateTreatment(treatmentId, new TreatmentData
            {
                TreatmentCode = "T999",
                Name = "Automation Treatment Updated",
                Description = "Updated by DbTests",
                Price = 250m,
                DurationMinutes = 45,
                Status = "Unavailable"
            });

            DataRow updated = FindRow(SqlClinicStore.GetTreatments(), "TreatmentId", treatmentId);
            Assert(Convert.ToString(updated["Name"]) == "Automation Treatment Updated", "Treatment name was not updated.");
            Assert(Convert.ToDecimal(updated["Price"]) == 250m, "Treatment price was not updated.");

            SqlClinicStore.DeleteTreatment(treatmentId);
            Assert(FindRow(SqlClinicStore.GetTreatments(), "TreatmentCode", "T999") == null, "Treatment was not deleted.");
        }

        private static void TestTreatmentCheck()
        {
            ExpectClinicError(delegate
            {
                SqlClinicStore.InsertTreatment(new TreatmentData
                {
                    TreatmentCode = "T998",
                    Name = "Invalid Price Treatment",
                    Description = null,
                    Price = 0m,
                    DurationMinutes = 30,
                    Status = "Available"
                });
            }, "database rule");
        }

        private static void TestLogin()
        {
            Assert(SqlClinicStore.ValidateLogin("admin", "admin123"), "Seeded admin login should succeed.");
            Assert(!SqlClinicStore.ValidateLogin("admin", "wrong-password"), "Wrong password should fail.");
            Assert(!SqlClinicStore.ValidateLogin("missing-user", "admin123"), "Unknown user should fail.");
        }

        private static void TestTransactionCommit()
        {
            int patientId = CreateTestPatient("P998");

            int appointmentId = SqlClinicStore.BookAppointment(
                NewAppointment(patientId, 1, 1, new DateTime(2027, 6, 1), new TimeSpan(10, 0, 0), "Confirmed"));

            Assert(appointmentId > 0, "BookAppointment did not return a generated identity.");

            DataTable booked = SqlClinicStore.GetAppointmentsByDateStatus(new DateTime(2027, 6, 1), "Confirmed");
            Assert(booked.Rows.Count == 1, "Committed appointment was not found.");
            Assert(Convert.ToInt32(booked.Rows[0]["AppointmentId"]) == appointmentId, "Wrong appointment was committed.");

            DataRow patient = FindRow(SqlClinicStore.GetPatients(), "PatientId", patientId);
            Assert(Convert.ToString(patient["Status"]) == "Follow-up", "Patient status was not updated in the transaction.");

            SqlClinicStore.DeleteAppointment(appointmentId);
        }

        private static void TestTransactionRollback()
        {
            int patientId = CreateTestPatient("P997");

            ExpectClinicError(delegate
            {
                SqlClinicStore.BookAppointment(
                    NewAppointment(patientId, 2, 1, new DateTime(2027, 6, 2), new TimeSpan(11, 0, 0), "Pending"),
                    delegate(SqlTransaction transaction)
                    {
                        throw new InvalidOperationException("Simulated failure after INSERT.");
                    });
            }, "Unexpected error while trying to book");

            DataTable rows = SqlClinicStore.GetAppointmentsByDateStatus(new DateTime(2027, 6, 2), null);
            Assert(rows.Rows.Count == 0, "Rollback left " + rows.Rows.Count + " appointment row(s) behind.");

            DataRow patient = FindRow(SqlClinicStore.GetPatients(), "PatientId", patientId);
            Assert(Convert.ToString(patient["Status"]) == "Active", "Patient status changed despite the rollback.");
        }

        private static void TestDoubleBooking()
        {
            int firstPatientId = FindPatientId("P998");
            int secondPatientId = FindPatientId("P997");
            DateTime date = new DateTime(2027, 6, 3);

            int appointmentId = SqlClinicStore.BookAppointment(
                NewAppointment(firstPatientId, 3, 1, date, new TimeSpan(9, 0, 0), "Confirmed"));

            ExpectClinicError(delegate
            {
                SqlClinicStore.BookAppointment(
                    NewAppointment(secondPatientId, 3, 1, date, new TimeSpan(9, 0, 0), "Pending"));
            }, "already has a non-cancelled appointment");

            SqlClinicStore.DeleteAppointment(appointmentId);
        }

        private static void TestDashboardQueries()
        {
            DataTable counts = SqlClinicStore.GetDashboardCounts();
            Assert(counts.Rows.Count == 1, "Dashboard counts should return exactly one row.");
            DataRow row = counts.Rows[0];
            Assert(Convert.ToInt32(row["Patients"]) == 25, "Dashboard patient count mismatch.");
            Assert(Convert.ToInt32(row["Appointments"]) == 34, "Dashboard appointment count mismatch.");
            Assert(Convert.ToInt32(row["Treatments"]) == 25, "Dashboard treatment count mismatch.");

            int statusTotal = 0;
            DataTable statuses = SqlClinicStore.GetAppointmentStatusCounts();
            foreach (DataRow statusRow in statuses.Rows)
            {
                statusTotal += Convert.ToInt32(statusRow["Total"]);
            }
            Assert(statusTotal == 34, "Status chart totals do not match the appointment count.");

            DataTable upcoming = SqlClinicStore.GetUpcomingAppointments(5);
            Assert(upcoming.Rows.Count <= 5, "Upcoming query returned more rows than requested.");
            foreach (DataRow upcomingRow in upcoming.Rows)
            {
                Assert(Convert.ToDateTime(upcomingRow["AppointmentDate"]).Date >= DateTime.Today,
                    "Upcoming query returned a past appointment.");
            }

            Assert(SqlClinicStore.GetRecentAppointments(5).Rows.Count == 5,
                "Recent query should return five seeded appointments.");
        }

        private static void TestReportQueries()
        {
            DataTable range = SqlClinicStore.GetAppointmentDateRange();
            Assert(range.Rows.Count == 1, "Date range should return one row.");
            Assert(range.Rows[0]["MinDate"] != DBNull.Value && range.Rows[0]["MaxDate"] != DBNull.Value,
                "Date range returned no dates.");

            DateTime from = Convert.ToDateTime(range.Rows[0]["MinDate"]);
            DateTime to = Convert.ToDateTime(range.Rows[0]["MaxDate"]);
            Assert(from <= to, "Date range minimum is after the maximum.");

            DataTable summary = SqlClinicStore.GetReportSummary(from, to, null);
            Assert(summary.Rows.Count == 1, "Report summary should return one row.");
            Assert(Convert.ToInt32(summary.Rows[0]["Appointments"]) == 34,
                "Report summary appointment count mismatch.");
            Assert(Convert.ToDecimal(summary.Rows[0]["Revenue"]) >= 0m, "Report revenue cannot be negative.");

            DataTable monthly = SqlClinicStore.GetMonthlySummary(from, to, null);
            Assert(monthly.Rows.Count > 0, "Monthly summary returned no rows.");

            int monthlyAppointments = 0;
            int lastKey = 0;
            foreach (DataRow monthRow in monthly.Rows)
            {
                int year = Convert.ToInt32(monthRow["Year"]);
                int month = Convert.ToInt32(monthRow["Month"]);
                int key = (year * 100) + month;
                Assert(key > lastKey, "Monthly rows are not in ascending order.");
                lastKey = key;
                monthlyAppointments += Convert.ToInt32(monthRow["Appointments"]);
            }
            Assert(monthlyAppointments == 34, "Monthly appointment totals do not match the summary.");
        }

        private static void TestAppointmentUpdate()
        {
            CleanupTestData();

            int patientId = CreateTestPatient("P998");
            DateTime date = new DateTime(2027, 6, 10);
            int appointmentId = SqlClinicStore.BookAppointment(
                NewAppointment(patientId, 1, 1, date, new TimeSpan(9, 0, 0), "Confirmed"));

            DataRow inserted = FindRow(SqlClinicStore.GetAppointments(), "AppointmentId", appointmentId);
            string code = Convert.ToString(inserted["AppointmentCode"]);

            AppointmentData update = NewAppointment(patientId, 2, 3,
                new DateTime(2027, 6, 11), new TimeSpan(10, 30, 0), "Pending");
            update.AppointmentCode = code;
            SqlClinicStore.UpdateAppointment(appointmentId, update);

            DataRow updated = FindRow(SqlClinicStore.GetAppointments(), "AppointmentId", appointmentId);
            Assert(Convert.ToString(updated["AppointmentCode"]) == code, "Update changed the appointment code.");
            Assert(Convert.ToInt32(updated["DoctorId"]) == 2, "Update did not change the doctor.");
            Assert(Convert.ToInt32(updated["TreatmentId"]) == 3, "Update did not change the treatment.");
            Assert(Convert.ToDateTime(updated["AppointmentDate"]) == new DateTime(2027, 6, 11),
                "Update did not change the date.");
            Assert((TimeSpan)updated["AppointmentTime"] == new TimeSpan(10, 30, 0),
                "Update did not change the time.");
            Assert(Convert.ToString(updated["Status"]) == "Pending", "Update did not change the status.");

            SqlClinicStore.DeleteAppointment(appointmentId);
            Assert(FindRow(SqlClinicStore.GetAppointments(), "AppointmentId", appointmentId) == null,
                "Appointment was not deleted by PK.");
        }

        private static void TestValidationGuards()
        {
            CleanupTestData();
            int patientId = CreateTestPatient("P998");

            Assert(SqlClinicStore.PatientNameExists("Automation Patient P998"),
                "Existing patient name was not detected.");
            Assert(!SqlClinicStore.PatientNameExists("Automation Patient P998", patientId),
                "Exclude id should suppress the patient name match.");
            Assert(!SqlClinicStore.PatientNameExists("Automation Patient Nobody"),
                "Missing patient name should not match.");

            DataTable doctors = SqlClinicStore.GetDoctors();
            string doctorName = Convert.ToString(doctors.Rows[0]["FullName"]);
            int doctorId = Convert.ToInt32(doctors.Rows[0]["DoctorId"]);
            Assert(SqlClinicStore.DoctorNameExists(doctorName), "Existing doctor name was not detected.");
            Assert(!SqlClinicStore.DoctorNameExists(doctorName, doctorId),
                "Exclude id should suppress the doctor name match.");

            DataTable treatments = SqlClinicStore.GetTreatments();
            string treatmentName = Convert.ToString(treatments.Rows[0]["Name"]);
            int treatmentId = Convert.ToInt32(treatments.Rows[0]["TreatmentId"]);
            Assert(SqlClinicStore.TreatmentNameExists(treatmentName), "Existing treatment name was not detected.");
            Assert(!SqlClinicStore.TreatmentNameExists(treatmentName, treatmentId),
                "Exclude id should suppress the treatment name match.");

            Assert(SqlClinicStore.GetAppointmentCountForPatient(patientId) == 0,
                "New patient should have no appointments.");
            Assert(SqlClinicStore.GetAppointmentCountForDoctor(doctorId) >= 1,
                "Seeded doctor should have appointments.");
            Assert(SqlClinicStore.GetAppointmentCountForTreatment(treatmentId) >= 1,
                "Seeded treatment should have appointments.");
        }

        private static void TestSlotAvailability()
        {
            CleanupTestData();

            int patientId = CreateTestPatient("P998");
            DateTime date = new DateTime(2027, 6, 12);
            TimeSpan time = new TimeSpan(9, 30, 0);
            int appointmentId = SqlClinicStore.BookAppointment(
                NewAppointment(patientId, 1, 1, date, time, "Confirmed"));

            Assert(SqlClinicStore.AppointmentSlotExists(1, date, time),
                "Booked slot should be reported as taken.");
            Assert(!SqlClinicStore.AppointmentSlotExists(1, date, time, appointmentId),
                "Exclude id should release the slot for the edited appointment.");
            Assert(!SqlClinicStore.AppointmentSlotExists(1, date, new TimeSpan(9, 0, 0)),
                "An unused time slot should be available.");

            SqlClinicStore.DeleteAppointment(appointmentId);
        }

        private static void TestAppointmentsByStatus()
        {
            DataTable all = SqlClinicStore.GetAppointments();
            DataTable confirmed = SqlClinicStore.GetAppointmentsByStatus("Confirmed");

            int expected = 0;
            foreach (DataRow row in all.Rows)
            {
                if (string.Equals(Convert.ToString(row["Status"]), "Confirmed", StringComparison.OrdinalIgnoreCase))
                {
                    expected++;
                }
            }

            Assert(confirmed.Rows.Count == expected, "Status filter count mismatch.");
            foreach (DataRow row in confirmed.Rows)
            {
                Assert(string.Equals(Convert.ToString(row["Status"]), "Confirmed", StringComparison.OrdinalIgnoreCase),
                    "Status filter returned a row with a different status.");
            }

            Assert(SqlClinicStore.GetAppointmentsByStatus(null).Rows.Count == all.Rows.Count,
                "Null status should return every appointment.");
        }

        /* ----------------------------------------------------------- Helpers */

        private static PatientData NewPatient(string code)
        {
            return new PatientData
            {
                PatientCode = code,
                FullName = "Automation Patient " + code,
                Age = 30,
                Gender = "Male",
                Address = null,
                Status = "Active",
                RegistrationDate = new DateTime(2026, 12, 1)
            };
        }

        private static AppointmentData NewAppointment(int patientId, int doctorId, int treatmentId,
            DateTime date, TimeSpan time, string status)
        {
            return new AppointmentData
            {
                PatientId = patientId,
                DoctorId = doctorId,
                TreatmentId = treatmentId,
                AppointmentDate = date,
                AppointmentTime = time,
                Status = status
            };
        }

        private static int CreateTestPatient(string code)
        {
            SqlClinicStore.InsertPatient(NewPatient(code));
            return FindPatientId(code);
        }

        private static int FindPatientId(string code)
        {
            DataRow row = FindRow(SqlClinicStore.GetPatients(), "PatientCode", code);
            Assert(row != null, "Patient " + code + " was not found.");
            return Convert.ToInt32(row["PatientId"]);
        }

        private static int FindDoctorId(string code)
        {
            DataRow row = FindRow(SqlClinicStore.GetDoctors(), "DoctorCode", code);
            Assert(row != null, "Doctor " + code + " was not found.");
            return Convert.ToInt32(row["DoctorId"]);
        }

        private static int FindTreatmentId(string code)
        {
            DataRow row = FindRow(SqlClinicStore.GetTreatments(), "TreatmentCode", code);
            Assert(row != null, "Treatment " + code + " was not found.");
            return Convert.ToInt32(row["TreatmentId"]);
        }

        private static DataRow FindRow(DataTable table, string column, object value)
        {
            string expected = Convert.ToString(value);

            foreach (DataRow row in table.Rows)
            {
                if (string.Equals(Convert.ToString(row[column]), expected, StringComparison.Ordinal))
                {
                    return row;
                }
            }

            return null;
        }

        private static void CleanupTestData()
        {
            using (SqlConnection connection = SqlClinicStore.CreateConnection())
            {
                connection.Open();

                using (SqlCommand command = new SqlCommand(
                    @"DELETE FROM dbo.Appointment
                      WHERE PatientId IN (SELECT PatientId FROM dbo.Patient WHERE PatientCode IN (N'P997', N'P998', N'P999'))
                         OR DoctorId IN (SELECT DoctorId FROM dbo.Doctor WHERE DoctorCode = N'D999')
                         OR TreatmentId IN (SELECT TreatmentId FROM dbo.Treatment WHERE TreatmentCode = N'T999');
                      DELETE FROM dbo.Patient WHERE PatientCode IN (N'P997', N'P998', N'P999');
                      DELETE FROM dbo.Doctor WHERE DoctorCode = N'D999';
                      DELETE FROM dbo.Treatment WHERE TreatmentCode = N'T999';",
                    connection))
                {
                    command.ExecuteNonQuery();
                }
            }
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name + " -> " + ex.GetType().Name + ": " + ex.Message);
                for (Exception inner = ex.InnerException; inner != null; inner = inner.InnerException)
                {
                    Console.WriteLine("        inner -> " + inner.GetType().Name + ": " + inner.Message);
                }
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        private static void ExpectClinicError(Action action, string expectedFragment)
        {
            try
            {
                action();
            }
            catch (ClinicDataException ex)
            {
                Assert(ex.Message.IndexOf(expectedFragment, StringComparison.OrdinalIgnoreCase) >= 0,
                    "Unexpected error message: " + ex.Message);
                return;
            }

            throw new InvalidOperationException("Expected a ClinicDataException, but no exception was thrown.");
        }
    }
}
