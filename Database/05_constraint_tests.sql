/* ============================================================================
   Dental Clinic Management System - CS312
   Script 05: Constraint enforcement tests (safe - every test rolls back).

   Proves that the database itself rejects invalid data even if an
   application bypasses UI validation:
     1. Duplicate unique code            -> error 2627
     2. CHECK: patient age out of range  -> error 547
     3. CHECK: invalid patient gender    -> error 547
     4. CHECK: treatment price <= 0      -> error 547
     5. FK: appointment with unknown patient -> error 547
     6. Unique filtered index: doctor double-booked -> error 2601
     7. Positive control: a valid insert followed by ROLLBACK leaves no row

   No row is committed by this script. Run order: 01 -> 02 -> 03 -> 04 -> 05
   ============================================================================ */

SET NOCOUNT ON;
SET XACT_ABORT OFF;

/* Required for writing to a table that has a filtered index. */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
GO

USE DentalClinicDB_CS312;
GO

DECLARE @Results TABLE
(
    Seq           INT IDENTITY(1,1) NOT NULL,
    TestName      NVARCHAR(100) NOT NULL,
    ExpectedError INT NOT NULL,
    ActualError   INT NOT NULL,
    Outcome       NVARCHAR(10) NOT NULL
);

DECLARE @err INT;

/* 1. Duplicate PatientCode (P001 already exists). */
BEGIN TRY
    BEGIN TRANSACTION;
    INSERT INTO dbo.Patient (PatientCode, FullName, Age, Gender, Address, Status, RegistrationDate)
    VALUES (N'P001', N'Duplicate Code Probe', 30, N'Male', NULL, N'Active', '2024-01-01');
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    INSERT INTO @Results VALUES (N'1. Duplicate PatientCode rejected', 2627, 0, N'FAIL');
END TRY
BEGIN CATCH
    SET @err = ERROR_NUMBER();
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    INSERT INTO @Results VALUES (N'1. Duplicate PatientCode rejected', 2627, @err,
        CASE WHEN @err = 2627 THEN N'PASS' ELSE N'FAIL' END);
END CATCH;

/* 2. CHECK constraint: age outside 0..120. */
BEGIN TRY
    BEGIN TRANSACTION;
    INSERT INTO dbo.Patient (PatientCode, FullName, Age, Gender, Address, Status, RegistrationDate)
    VALUES (N'P900', N'Age Range Probe', 200, N'Male', NULL, N'Active', '2024-01-01');
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    INSERT INTO @Results VALUES (N'2. Invalid age rejected', 547, 0, N'FAIL');
END TRY
BEGIN CATCH
    SET @err = ERROR_NUMBER();
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    INSERT INTO @Results VALUES (N'2. Invalid age rejected', 547, @err,
        CASE WHEN @err = 547 THEN N'PASS' ELSE N'FAIL' END);
END CATCH;

/* 3. CHECK constraint: gender not in the allowed list. */
BEGIN TRY
    BEGIN TRANSACTION;
    INSERT INTO dbo.Patient (PatientCode, FullName, Age, Gender, Address, Status, RegistrationDate)
    VALUES (N'P901', N'Gender Probe', 30, N'Unknown', NULL, N'Active', '2024-01-01');
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    INSERT INTO @Results VALUES (N'3. Invalid gender rejected', 547, 0, N'FAIL');
END TRY
BEGIN CATCH
    SET @err = ERROR_NUMBER();
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    INSERT INTO @Results VALUES (N'3. Invalid gender rejected', 547, @err,
        CASE WHEN @err = 547 THEN N'PASS' ELSE N'FAIL' END);
END CATCH;

/* 4. CHECK constraint: non-positive treatment price. */
BEGIN TRY
    BEGIN TRANSACTION;
    INSERT INTO dbo.Treatment (TreatmentCode, Name, Description, Price, DurationMinutes, Status)
    VALUES (N'T900', N'Zero Price Probe', NULL, 0.00, 30, N'Available');
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    INSERT INTO @Results VALUES (N'4. Non-positive price rejected', 547, 0, N'FAIL');
END TRY
BEGIN CATCH
    SET @err = ERROR_NUMBER();
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    INSERT INTO @Results VALUES (N'4. Non-positive price rejected', 547, @err,
        CASE WHEN @err = 547 THEN N'PASS' ELSE N'FAIL' END);
END CATCH;

/* 5. Foreign key: appointment references a patient that does not exist. */
BEGIN TRY
    BEGIN TRANSACTION;
    INSERT INTO dbo.Appointment
        (AppointmentCode, PatientId, DoctorId, TreatmentId, AppointmentDate, AppointmentTime, Status)
    VALUES (N'A900', 999999, 1, 1, '2027-02-01', '09:00', N'Confirmed');
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    INSERT INTO @Results VALUES (N'5. Missing patient FK rejected', 547, 0, N'FAIL');
END TRY
BEGIN CATCH
    SET @err = ERROR_NUMBER();
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    INSERT INTO @Results VALUES (N'5. Missing patient FK rejected', 547, @err,
        CASE WHEN @err = 547 THEN N'PASS' ELSE N'FAIL' END);
END CATCH;

/* 6. Filtered unique index: same doctor, date and time (non-cancelled).
      A001 is Doctor 1 at 2026-11-05 09:00 and is Confirmed. */
BEGIN TRY
    BEGIN TRANSACTION;
    INSERT INTO dbo.Appointment
        (AppointmentCode, PatientId, DoctorId, TreatmentId, AppointmentDate, AppointmentTime, Status)
    VALUES (N'A901', 2, 1, 1, '2026-11-05', '09:00', N'Confirmed');
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    INSERT INTO @Results VALUES (N'6. Double-booked doctor slot rejected', 2601, 0, N'FAIL');
END TRY
BEGIN CATCH
    SET @err = ERROR_NUMBER();
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    INSERT INTO @Results VALUES (N'6. Double-booked doctor slot rejected', 2601, @err,
        CASE WHEN @err = 2601 THEN N'PASS' ELSE N'FAIL' END);
END CATCH;

/* 7. Positive control: a valid insert inside a transaction is removed by ROLLBACK. */
DECLARE @before INT = (SELECT COUNT(*) FROM dbo.Appointment);

BEGIN TRY
    BEGIN TRANSACTION;
    INSERT INTO dbo.Appointment
        (AppointmentCode, PatientId, DoctorId, TreatmentId, AppointmentDate, AppointmentTime, Status)
    VALUES (N'A902', 2, 2, 2, '2027-03-01', '10:00', N'Pending');
    ROLLBACK TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
END CATCH;

DECLARE @after INT = (SELECT COUNT(*) FROM dbo.Appointment);

INSERT INTO @Results VALUES
    (N'7. Rollback leaves no committed row', 1,
     CASE WHEN @after = @before THEN 1 ELSE 0 END,
     CASE WHEN @after = @before THEN N'PASS' ELSE N'FAIL' END);

SELECT Seq, TestName, ExpectedError, ActualError, Outcome
FROM @Results
ORDER BY Seq;

IF EXISTS (SELECT 1 FROM @Results WHERE Outcome = N'FAIL')
    PRINT 'OVERALL RESULT: FAIL';
ELSE
    PRINT 'OVERALL RESULT: PASS';
GO
