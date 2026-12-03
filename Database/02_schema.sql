/* ============================================================================
   Dental Clinic Management System - CS312
   Script 02: Schema for DentalClinicDB_CS312.

   Design notes (agreed design - do not change without approval):
     - Patient stores Age (0..120), not DateOfBirth.
     - Appointment stores AppointmentDate + AppointmentTime (single time slot).
     - No billing tables, no price snapshot, no StartTime/EndTime.
     - Surrogate INT identity primary keys + unique human-readable codes.
     - AppUser stores Username + PasswordHash (salted SHA-256).

   Idempotent: every object is created only when it does not already exist.
   Run order: 01 -> 02 -> 03 -> 04 -> 05
   ============================================================================ */

SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

USE DentalClinicDB_CS312;
GO

/* Filtered indexes require these session options at creation time. */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
GO

/* ---------------------------------------------------------------- Specialization */
IF OBJECT_ID(N'dbo.Specialization', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Specialization
    (
        SpecializationId INT IDENTITY(1,1) NOT NULL,
        Name             NVARCHAR(60)     NOT NULL,
        CONSTRAINT PK_Specialization PRIMARY KEY CLUSTERED (SpecializationId),
        CONSTRAINT UQ_Specialization_Name UNIQUE (Name)
    );
    PRINT 'Created dbo.Specialization';
END
GO

/* ------------------------------------------------------------------------ Patient */
IF OBJECT_ID(N'dbo.Patient', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Patient
    (
        PatientId        INT IDENTITY(1,1) NOT NULL,
        PatientCode      NVARCHAR(10)      NOT NULL,
        FullName         NVARCHAR(100)     NOT NULL,
        Age              INT               NOT NULL,
        Gender           NVARCHAR(10)      NOT NULL,
        Address          NVARCHAR(250)     NULL,
        Status           NVARCHAR(20)      NOT NULL,
        RegistrationDate DATE              NOT NULL,
        CONSTRAINT PK_Patient PRIMARY KEY CLUSTERED (PatientId),
        CONSTRAINT UQ_Patient_PatientCode UNIQUE (PatientCode),
        CONSTRAINT CK_Patient_Age CHECK (Age BETWEEN 0 AND 120),
        CONSTRAINT CK_Patient_Gender CHECK (Gender IN (N'Male', N'Female', N'Other')),
        CONSTRAINT CK_Patient_Status CHECK (Status IN (N'Active', N'Follow-up', N'Completed'))
    );
    PRINT 'Created dbo.Patient';
END
GO

/* ------------------------------------------------------------------------- Doctor */
IF OBJECT_ID(N'dbo.Doctor', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Doctor
    (
        DoctorId         INT IDENTITY(1,1) NOT NULL,
        DoctorCode       NVARCHAR(10)      NOT NULL,
        FullName         NVARCHAR(100)     NOT NULL,
        Phone            NVARCHAR(20)      NOT NULL,
        SpecializationId INT               NOT NULL,
        CONSTRAINT PK_Doctor PRIMARY KEY CLUSTERED (DoctorId),
        CONSTRAINT UQ_Doctor_DoctorCode UNIQUE (DoctorCode),
        CONSTRAINT CK_Doctor_Phone CHECK (LEN(LTRIM(RTRIM(Phone))) BETWEEN 7 AND 20),
        CONSTRAINT FK_Doctor_Specialization FOREIGN KEY (SpecializationId)
            REFERENCES dbo.Specialization (SpecializationId)
    );
    PRINT 'Created dbo.Doctor';
END
GO

/* ---------------------------------------------------------------------- Treatment */
IF OBJECT_ID(N'dbo.Treatment', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Treatment
    (
        TreatmentId     INT IDENTITY(1,1) NOT NULL,
        TreatmentCode   NVARCHAR(10)      NOT NULL,
        Name            NVARCHAR(100)     NOT NULL,
        Description     NVARCHAR(250)     NULL,
        Price           DECIMAL(10,2)     NOT NULL,
        DurationMinutes INT               NOT NULL,
        Status          NVARCHAR(20)      NOT NULL,
        CONSTRAINT PK_Treatment PRIMARY KEY CLUSTERED (TreatmentId),
        CONSTRAINT UQ_Treatment_TreatmentCode UNIQUE (TreatmentCode),
        CONSTRAINT UQ_Treatment_Name UNIQUE (Name),
        CONSTRAINT CK_Treatment_Price CHECK (Price > 0),
        CONSTRAINT CK_Treatment_Duration CHECK (DurationMinutes BETWEEN 5 AND 480),
        CONSTRAINT CK_Treatment_Status CHECK (Status IN (N'Available', N'Unavailable'))
    );
    PRINT 'Created dbo.Treatment';
END
GO

/* -------------------------------------------------------------------- Appointment */
IF OBJECT_ID(N'dbo.Appointment', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Appointment
    (
        AppointmentId   INT IDENTITY(1,1) NOT NULL,
        AppointmentCode NVARCHAR(10)      NOT NULL,
        PatientId       INT               NOT NULL,
        DoctorId        INT               NOT NULL,
        TreatmentId     INT               NOT NULL,
        AppointmentDate DATE              NOT NULL,
        AppointmentTime TIME              NOT NULL,
        Status          NVARCHAR(20)      NOT NULL,
        CONSTRAINT PK_Appointment PRIMARY KEY CLUSTERED (AppointmentId),
        CONSTRAINT UQ_Appointment_AppointmentCode UNIQUE (AppointmentCode),
        CONSTRAINT CK_Appointment_Status CHECK (Status IN (N'Confirmed', N'Pending', N'Completed', N'Cancelled')),
        CONSTRAINT FK_Appointment_Patient FOREIGN KEY (PatientId)
            REFERENCES dbo.Patient (PatientId),
        CONSTRAINT FK_Appointment_Doctor FOREIGN KEY (DoctorId)
            REFERENCES dbo.Doctor (DoctorId),
        CONSTRAINT FK_Appointment_Treatment FOREIGN KEY (TreatmentId)
            REFERENCES dbo.Treatment (TreatmentId)
    );
    PRINT 'Created dbo.Appointment';
END
GO

/* ------------------------------------------------------------------------ AppUser */
IF OBJECT_ID(N'dbo.AppUser', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AppUser
    (
        UserId       INT IDENTITY(1,1) NOT NULL,
        Username     NVARCHAR(50)      NOT NULL,
        PasswordHash NVARCHAR(255)     NOT NULL,
        CONSTRAINT PK_AppUser PRIMARY KEY CLUSTERED (UserId),
        CONSTRAINT UQ_AppUser_Username UNIQUE (Username)
    );
    PRINT 'Created dbo.AppUser';
END
GO

/* ------------------------------------------------------------------------ Indexes */
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_Patient_Status' AND object_id = OBJECT_ID(N'dbo.Patient'))
    CREATE INDEX IX_Patient_Status ON dbo.Patient (Status);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_Doctor_SpecializationId' AND object_id = OBJECT_ID(N'dbo.Doctor'))
    CREATE INDEX IX_Doctor_SpecializationId ON dbo.Doctor (SpecializationId);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_Treatment_Status' AND object_id = OBJECT_ID(N'dbo.Treatment'))
    CREATE INDEX IX_Treatment_Status ON dbo.Treatment (Status);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_Appointment_PatientId' AND object_id = OBJECT_ID(N'dbo.Appointment'))
    CREATE INDEX IX_Appointment_PatientId ON dbo.Appointment (PatientId);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_Appointment_DoctorId' AND object_id = OBJECT_ID(N'dbo.Appointment'))
    CREATE INDEX IX_Appointment_DoctorId ON dbo.Appointment (DoctorId);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_Appointment_TreatmentId' AND object_id = OBJECT_ID(N'dbo.Appointment'))
    CREATE INDEX IX_Appointment_TreatmentId ON dbo.Appointment (TreatmentId);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_Appointment_Date_Status' AND object_id = OBJECT_ID(N'dbo.Appointment'))
    CREATE INDEX IX_Appointment_Date_Status ON dbo.Appointment (AppointmentDate, Status);
GO

/* Business rule already enforced by the application: one non-cancelled
   appointment per doctor, date and time slot. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'UX_Appointment_DoctorSlot' AND object_id = OBJECT_ID(N'dbo.Appointment'))
    CREATE UNIQUE INDEX UX_Appointment_DoctorSlot
        ON dbo.Appointment (DoctorId, AppointmentDate, AppointmentTime)
        WHERE Status <> N'Cancelled';
GO

PRINT 'Schema script finished.';
GO
