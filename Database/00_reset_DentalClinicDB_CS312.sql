/* ============================================================================
   Dental Clinic Management System - CS312
   Script 00: DESTRUCTIVE reset for DentalClinicDB_CS312 ONLY.

   THIS SCRIPT IS NEVER RUN AUTOMATICALLY AND MUST NOT BE RUN WITHOUT
   EXPLICIT APPROVAL.

   It is disabled by default. To enable it a person must deliberately edit
   @ApproveReset to 1 below. While it is 0, SET NOEXEC ON suppresses every
   following batch, so nothing is dropped.

   Scope: drops the six CS312 tables. It does NOT drop the database and it
   NEVER touches the original DentalClinicDB.

   After a reset, re-run 02_schema.sql and 03_seed_data.sql.
   ============================================================================ */

SET NOCOUNT ON;
GO

IF DB_ID(N'DentalClinicDB_CS312') IS NULL
BEGIN
    PRINT 'DentalClinicDB_CS312 does not exist. Nothing to reset.';
    RETURN;
END
GO

USE DentalClinicDB_CS312;
GO

DECLARE @ApproveReset BIT = 0;   /* change to 1 only with explicit approval */

IF @ApproveReset = 0
BEGIN
    RAISERROR(N'Reset blocked: set @ApproveReset = 1 only after explicit approval.', 16, 1);
    SET NOEXEC ON;
END
GO

/* Drop children before parents to satisfy foreign keys. */
DROP TABLE IF EXISTS dbo.Appointment;
DROP TABLE IF EXISTS dbo.Doctor;
DROP TABLE IF EXISTS dbo.Patient;
DROP TABLE IF EXISTS dbo.Treatment;
DROP TABLE IF EXISTS dbo.AppUser;
DROP TABLE IF EXISTS dbo.Specialization;
GO

PRINT 'All CS312 tables dropped. Re-run 02_schema.sql and 03_seed_data.sql.';
GO
