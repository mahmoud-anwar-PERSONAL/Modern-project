/* ============================================================================
   Dental Clinic Management System - CS312
   Script 01: Create the dedicated database.

   Target database : DentalClinicDB_CS312
   Safety          : Non-destructive. Creates the database only if it is
                     missing. The existing DentalClinicDB is never referenced.

   Run order: 01 -> 02 -> 03 -> 04 -> 05
   ============================================================================ */

SET NOCOUNT ON;
GO

IF DB_ID(N'DentalClinicDB_CS312') IS NULL
BEGIN
    PRINT 'Creating database DentalClinicDB_CS312 ...';
    CREATE DATABASE DentalClinicDB_CS312;
    PRINT 'Database DentalClinicDB_CS312 created.';
END
ELSE
BEGIN
    PRINT 'Database DentalClinicDB_CS312 already exists. No action taken.';
END
GO
