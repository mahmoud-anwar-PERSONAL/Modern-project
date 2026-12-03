
using System;
using System.Data;
using Microsoft.Data.SqlClient;

namespace DentalClinic.Shared
{
    public class DatabaseConnection
    {
        private static readonly string connectionString =
            @"Server=localhost;Database=DentalClinicDB_CS312;Integrated Security=True;TrustServerCertificate=True;";

        // Create database connection
        public static SqlConnection GetConnection()
        {
            return new SqlConnection(connectionString);
        }

        // Test database connection
        public static bool TestConnection()
        {
            using (SqlConnection connection = GetConnection())
            {
                connection.Open();
                return true;
            }
        }

        // Get total number of patients
        public static int GetPatientsCount()
        {
            using (SqlConnection connection = GetConnection())
            {
                connection.Open();

                string query = "SELECT COUNT(*) FROM Patient";

                using (SqlCommand command = new SqlCommand(query, connection))
                {
                    return Convert.ToInt32(command.ExecuteScalar());
                }
            }
        }

        // Get all patients
        public static DataTable GetAllPatients()
        {
            DataTable patientsTable = new DataTable();

            using (SqlConnection connection = GetConnection())
            {
                connection.Open();

                string query = @"
                    SELECT
                        PatientId,
                        PatientCode,
                        FullName,
                        Age,
                        Gender,
                        Address,
                        Status,
                        RegistrationDate
                    FROM Patient";

                using (SqlCommand command = new SqlCommand(query, connection))
                {
                    using (SqlDataReader reader = command.ExecuteReader())
                    {
                        patientsTable.Load(reader);
                    }
                }
            }

            return patientsTable;
        }


        public static void AddPatient(
            string patientCode,
            string fullName,
            int age,
            string gender,
            string address,
            string status,
            DateTime registrationDate)
        {
            using (SqlConnection connection = GetConnection())
            {
                connection.Open();

                string query = @"
            INSERT INTO Patient
            (
                PatientCode,
                FullName,
                Age,
                Gender,
                Address,
                Status,
                RegistrationDate
            )
            VALUES
            (
                @PatientCode,
                @FullName,
                @Age,
                @Gender,
                @Address,
                @Status,
                @RegistrationDate
            )";

                using (SqlCommand command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@PatientCode", patientCode);
                    command.Parameters.AddWithValue("@FullName", fullName);
                    command.Parameters.AddWithValue("@Age", age);
                    command.Parameters.AddWithValue("@Gender", gender);
                    command.Parameters.AddWithValue(
                        "@Address",
                        string.IsNullOrWhiteSpace(address) ? (object)DBNull.Value : address
                    );
                    command.Parameters.AddWithValue("@Status", status);
                    command.Parameters.AddWithValue("@RegistrationDate", registrationDate.Date);

                    command.ExecuteNonQuery();
                }
            }
        }


        public static string GetNextPatientCode()
        {
            using (SqlConnection connection = GetConnection())
            {
                connection.Open();

                string query = @"
            SELECT ISNULL(
                MAX(TRY_CONVERT(INT, SUBSTRING(PatientCode, 2, LEN(PatientCode)))),
                0
            ) + 1
            FROM Patient
            WHERE PatientCode LIKE 'P%'";

                using (SqlCommand command = new SqlCommand(query, connection))
                {
                    int nextNumber = Convert.ToInt32(command.ExecuteScalar());

                    return "P" + nextNumber.ToString("D3");
                }
            }
        }


        public static bool PatientNameExists(string name)
        {
            using (SqlConnection connection = GetConnection())
            {
                connection.Open();

                string query = @"
            SELECT COUNT(*)
            FROM Patient
            WHERE LOWER(FullName) = LOWER(@FullName)";

                using (SqlCommand command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@FullName", name.Trim());

                    int count = Convert.ToInt32(command.ExecuteScalar());

                    return count > 0;
                }
            }
        }



    }
}
