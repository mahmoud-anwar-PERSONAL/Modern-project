/* ============================================================================
   Dental Clinic Management System - CS312
   Script 04: Verification for DentalClinicDB_CS312 (read-only).

   Confirms row counts, referential integrity and required sample coverage.
   Run order: 01 -> 02 -> 03 -> 04 -> 05
   ============================================================================ */

SET NOCOUNT ON;
GO

USE DentalClinicDB_CS312;
GO

DECLARE @checks TABLE
(
    CheckName NVARCHAR(90) NOT NULL,
    Expected  NVARCHAR(20) NOT NULL,
    Actual    NVARCHAR(20) NOT NULL,
    Outcome   NVARCHAR(6)  NOT NULL
);

DECLARE @patients     INT = (SELECT COUNT(*) FROM dbo.Patient);
DECLARE @doctors      INT = (SELECT COUNT(*) FROM dbo.Doctor);
DECLARE @treatments   INT = (SELECT COUNT(*) FROM dbo.Treatment);
DECLARE @appointments INT = (SELECT COUNT(*) FROM dbo.Appointment);
DECLARE @users        INT = (SELECT COUNT(*) FROM dbo.AppUser);
DECLARE @specs        INT = (SELECT COUNT(*) FROM dbo.Specialization);

DECLARE @orphanAppointments INT =
(
    SELECT COUNT(*)
    FROM dbo.Appointment a
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Patient   p WHERE p.PatientId   = a.PatientId)
       OR NOT EXISTS (SELECT 1 FROM dbo.Doctor    d WHERE d.DoctorId    = a.DoctorId)
       OR NOT EXISTS (SELECT 1 FROM dbo.Treatment t WHERE t.TreatmentId = a.TreatmentId)
);

DECLARE @orphanDoctors INT =
(
    SELECT COUNT(*)
    FROM dbo.Doctor d
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Specialization s WHERE s.SpecializationId = d.SpecializationId)
);

DECLARE @duplicateSlots INT =
(
    SELECT COUNT(*) FROM
    (
        SELECT d.DoctorId, d.AppointmentDate, d.AppointmentTime
        FROM dbo.Appointment d
        WHERE d.Status <> N'Cancelled'
        GROUP BY d.DoctorId, d.AppointmentDate, d.AppointmentTime
        HAVING COUNT(*) > 1
    ) x
);

DECLARE @distinctStatuses INT =
(
    SELECT COUNT(DISTINCT a.Status) FROM dbo.Appointment a
);

DECLARE @usedSpecializations INT =
(
    SELECT COUNT(DISTINCT d.SpecializationId) FROM dbo.Doctor d
);

INSERT INTO @checks (CheckName, Expected, Actual, Outcome)
VALUES
    (N'Patient rows',                      N'25', CONVERT(NVARCHAR(20), @patients),     CASE WHEN @patients = 25 THEN N'PASS' ELSE N'FAIL' END),
    (N'Doctor rows',                       N'20', CONVERT(NVARCHAR(20), @doctors),      CASE WHEN @doctors = 20 THEN N'PASS' ELSE N'FAIL' END),
    (N'Treatment rows',                    N'25', CONVERT(NVARCHAR(20), @treatments),   CASE WHEN @treatments = 25 THEN N'PASS' ELSE N'FAIL' END),
    (N'Appointment rows',                  N'34', CONVERT(NVARCHAR(20), @appointments), CASE WHEN @appointments = 34 THEN N'PASS' ELSE N'FAIL' END),
    (N'AppUser rows',                      N'1',  CONVERT(NVARCHAR(20), @users),        CASE WHEN @users = 1 THEN N'PASS' ELSE N'FAIL' END),
    (N'Specialization rows',               N'8',  CONVERT(NVARCHAR(20), @specs),        CASE WHEN @specs = 8 THEN N'PASS' ELSE N'FAIL' END),
    (N'Orphan appointments (FK integrity)',N'0',  CONVERT(NVARCHAR(20), @orphanAppointments), CASE WHEN @orphanAppointments = 0 THEN N'PASS' ELSE N'FAIL' END),
    (N'Orphan doctors (FK integrity)',     N'0',  CONVERT(NVARCHAR(20), @orphanDoctors), CASE WHEN @orphanDoctors = 0 THEN N'PASS' ELSE N'FAIL' END),
    (N'Duplicate doctor time slots',       N'0',  CONVERT(NVARCHAR(20), @duplicateSlots), CASE WHEN @duplicateSlots = 0 THEN N'PASS' ELSE N'FAIL' END),
    (N'Distinct appointment statuses',     N'4',  CONVERT(NVARCHAR(20), @distinctStatuses), CASE WHEN @distinctStatuses = 4 THEN N'PASS' ELSE N'FAIL' END),
    (N'Specializations used by doctors',   N'8',  CONVERT(NVARCHAR(20), @usedSpecializations), CASE WHEN @usedSpecializations = 8 THEN N'PASS' ELSE N'FAIL' END);

SELECT CheckName, Expected, Actual, Outcome FROM @checks ORDER BY CheckName;

IF EXISTS (SELECT 1 FROM @checks WHERE Outcome = N'FAIL')
    PRINT 'OVERALL RESULT: FAIL';
ELSE
    PRINT 'OVERALL RESULT: PASS';

PRINT '';

SELECT 'Patient' AS TableName,      COUNT(*) AS [RowCount] FROM dbo.Patient
UNION ALL SELECT 'Doctor',          COUNT(*) FROM dbo.Doctor
UNION ALL SELECT 'Treatment',       COUNT(*) FROM dbo.Treatment
UNION ALL SELECT 'Appointment',     COUNT(*) FROM dbo.Appointment
UNION ALL SELECT 'AppUser',         COUNT(*) FROM dbo.AppUser
UNION ALL SELECT 'Specialization',  COUNT(*) FROM dbo.Specialization
ORDER BY TableName;
GO
