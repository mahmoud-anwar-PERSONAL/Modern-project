/* ============================================================================
   Dental Clinic Management System - CS312
   Script 03: Sample data for DentalClinicDB_CS312.

   Source of truth: Shared\ClinicData.cs -> CreateSeed()
     25 patients, 20 doctors, 25 treatments, 34 appointments.
     8 specializations (the eight values used by the Doctors module).
     1 application user (admin / admin123).

   Idempotent: exits without changes when sample data already exists.
   All inserts run in one transaction and roll back together on failure.

   Run order: 01 -> 02 -> 03 -> 04 -> 05
   ============================================================================ */

SET NOCOUNT ON;
SET XACT_ABORT ON;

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

IF EXISTS (SELECT 1 FROM dbo.Patient) OR EXISTS (SELECT 1 FROM dbo.Appointment)
BEGIN
    PRINT 'Seed skipped: sample data is already present.';
    RETURN;
END

BEGIN TRY
    BEGIN TRANSACTION;

    /* ------------------------------------------------------ Specialization (1..8) */
    SET IDENTITY_INSERT dbo.Specialization ON;
    INSERT INTO dbo.Specialization (SpecializationId, Name)
    VALUES
        (1, N'Orthodontist'),
        (2, N'Pediatric Dentist'),
        (3, N'Oral Surgeon'),
        (4, N'Endodontist'),
        (5, N'General Dentist'),
        (6, N'Periodontist'),
        (7, N'Prosthodontist'),
        (8, N'Cosmetic Dentist');
    SET IDENTITY_INSERT dbo.Specialization OFF;

    /* ------------------------------------------------------------- Patient (1..25) */
    SET IDENTITY_INSERT dbo.Patient ON;
    INSERT INTO dbo.Patient
        (PatientId, PatientCode, FullName, Age, Gender, Address, Status, RegistrationDate)
    VALUES
        ( 1, N'P001', N'Mahmoud Anwar',   34, N'Male',   N'12 Nile Street, Cairo',                 N'Active',    '2024-09-02'),
        ( 2, N'P002', N'Mona Hassan',     29, N'Female', N'8 El Nasr Road, Giza',                  N'Active',    '2024-09-01'),
        ( 3, N'P003', N'Omar Khaled',     41, N'Male',   N'25 Makram Ebeid St, Cairo',             N'Follow-up', '2024-08-30'),
        ( 4, N'P004', N'Salma Adel',      36, N'Female', N'14 Al Ahram St, Giza',                  N'Active',    '2024-08-29'),
        ( 5, N'P005', N'Youssef Ali',     52, N'Male',   N'3 Corniche El Nil, Cairo',              N'Completed', '2024-08-29'),
        ( 6, N'P006', N'Nour Ahmed',      24, N'Female', N'19 Abbas El Akkad, Cairo',              N'Active',    '2024-08-29'),
        ( 7, N'P007', N'Karim Samir',     45, N'Male',   N'7 Tahrir St, Giza',                     N'Follow-up', '2024-08-29'),
        ( 8, N'P008', N'Farah Mohamed',   31, N'Female', N'22 El Merghany St, Cairo',              N'Active',    '2024-08-29'),
        ( 9, N'P009', N'Hana Mostafa',    27, N'Female', N'5 Gameat El Dowal, Giza',               N'Completed', '2024-08-28'),
        (10, N'P010', N'Amr Nabil',       38, N'Male',   N'31 Mohi El Din Abou El Ezz, Cairo',     N'Active',    '2024-08-28'),
        (11, N'P011', N'Dina Ashraf',     22, N'Female', N'9 El Batal Ahmed Abdel Aziz, Giza',     N'Active',    '2026-09-03'),
        (12, N'P012', N'Tarek Sameh',     48, N'Male',   N'16 Sudan St, Cairo',                    N'Follow-up', '2026-09-10'),
        (13, N'P013', N'Rana Fathy',      33, N'Female', N'2 El Thawra St, Cairo',                 N'Active',    '2026-09-18'),
        (14, N'P014', N'Laila Emad',      40, N'Female', N'27 Shehab St, Giza',                    N'Completed', '2026-09-25'),
        (15, N'P015', N'Hossam Wael',     56, N'Male',   N'11 El Haram St, Giza',                  N'Active',    '2026-10-02'),
        (16, N'P016', N'Nadia Ibrahim',   30, N'Female', N'6 Mostafa El Nahas, Cairo',             N'Active',    '2026-10-08'),
        (17, N'P017', N'Mariam Sameh',    19, N'Female', N'18 El Tesaeen St, Cairo',               N'Follow-up', '2026-10-14'),
        (18, N'P018', N'Ali Mahmoud',     12, N'Male',   N'4 El Shorouk St, Cairo',                N'Active',    '2026-10-21'),
        (19, N'P019', N'Sara Khalil',     26, N'Female', N'20 El Rehab St, Cairo',                 N'Active',    '2026-10-29'),
        (20, N'P020', N'Ahmed Nabil',     44, N'Male',   N'13 El Nozha St, Cairo',                 N'Active',    '2026-11-03'),
        (21, N'P021', N'Nourhan Ali',     35, N'Female', N'8 El Salam St, Cairo',                  N'Active',    '2026-11-07'),
        (22, N'P022', N'Salma Hassan',    28, N'Female', N'15 El Gaish St, Cairo',                 N'Follow-up', '2026-11-10'),
        (23, N'P023', N'Omar Adel',       63, N'Male',   N'1 El Azhar St, Cairo',                  N'Active',    '2026-11-14'),
        (24, N'P024', N'Laila Mohamed',    9, N'Female', N'30 El Nasr St, Cairo',                  N'Active',    '2026-11-18'),
        (25, N'P025', N'Mariam Adel',     51, N'Female', N'17 El Horreya St, Giza',                N'Completed', '2026-11-20');
    SET IDENTITY_INSERT dbo.Patient OFF;

    /* -------------------------------------------------------------- Doctor (1..20) */
    SET IDENTITY_INSERT dbo.Doctor ON;
    INSERT INTO dbo.Doctor (DoctorId, DoctorCode, FullName, Phone, SpecializationId)
    VALUES
        ( 1, N'D001', N'Ahmed Mohamed',  N'01012345678', 1),
        ( 2, N'D002', N'Sara Ali',       N'01123456789', 2),
        ( 3, N'D003', N'Omar Hassan',    N'01234567890', 3),
        ( 4, N'D004', N'Mariam Adel',    N'01098765432', 4),
        ( 5, N'D005', N'Youssef Sherif', N'01198765432', 5),
        ( 6, N'D006', N'Nourhan Ali',    N'01298765432', 6),
        ( 7, N'D007', N'Mohamed Samir',  N'01055556666', 7),
        ( 8, N'D008', N'Salma Hassan',   N'01155556666', 8),
        ( 9, N'D009', N'Khaled Ibrahim', N'01255556666', 1),
        (10, N'D010', N'Laila Mostafa',  N'01044445555', 5),
        (11, N'D011', N'Amr Khalil',     N'01144445555', 3),
        (12, N'D012', N'Hana Mahmoud',   N'01244445555', 2),
        (13, N'D013', N'Tarek Adel',     N'01033334444', 4),
        (14, N'D014', N'Farah Samy',     N'01133334444', 8),
        (15, N'D015', N'Mostafa Nabil',  N'01233334444', 6),
        (16, N'D016', N'Rana Ashraf',    N'01022223333', 5),
        (17, N'D017', N'Hossam Fathy',   N'01122223333', 7),
        (18, N'D018', N'Dina Wael',      N'01222223333', 1),
        (19, N'D019', N'Karim Sameh',    N'01011112222', 3),
        (20, N'D020', N'Nadia Emad',     N'01111112222', 2);
    SET IDENTITY_INSERT dbo.Doctor OFF;

    /* ----------------------------------------------------------- Treatment (1..25) */
    SET IDENTITY_INSERT dbo.Treatment ON;
    INSERT INTO dbo.Treatment
        (TreatmentId, TreatmentCode, Name, Description, Price, DurationMinutes, Status)
    VALUES
        ( 1, N'T001', N'Teeth Cleaning',          N'Professional dental cleaning',          500.00,  30, N'Available'),
        ( 2, N'T002', N'Teeth Whitening',         N'Whitening and stain removal',          1500.00,  60, N'Available'),
        ( 3, N'T003', N'Root Canal',              N'Root canal treatment',                 3000.00,  90, N'Available'),
        ( 4, N'T004', N'Dental Filling',          N'Cavity filling treatment',              800.00,  45, N'Available'),
        ( 5, N'T005', N'Tooth Extraction',        N'Tooth removal procedure',              1200.00,  30, N'Unavailable'),
        ( 6, N'T006', N'Braces',                  N'Orthodontic teeth alignment',         12000.00, 120, N'Available'),
        ( 7, N'T007', N'Dental Checkup',          N'General dental examination',            300.00,  20, N'Available'),
        ( 8, N'T008', N'Dental Crown',            N'Dental crown installation',            4000.00,  60, N'Available'),
        ( 9, N'T009', N'Gum Treatment',           N'Treatment for gum inflammation',       1000.00,  45, N'Available'),
        (10, N'T010', N'Dental Implant',          N'Replacement of missing tooth',        15000.00, 120, N'Available'),
        (11, N'T011', N'Fluoride Treatment',      N'Strengthens tooth enamel',              400.00,  20, N'Available'),
        (12, N'T012', N'Wisdom Tooth Removal',    N'Surgical wisdom tooth extraction',     2500.00,  60, N'Available'),
        (13, N'T013', N'Dental Veneers',          N'Cosmetic tooth covering',              5000.00,  60, N'Available'),
        (14, N'T014', N'Pediatric Dentistry',     N'Dental care for children',              600.00,  30, N'Available'),
        (15, N'T015', N'Deep Cleaning',           N'Deep periodontal cleaning',            1800.00,  60, N'Available'),
        (16, N'T016', N'Dental Bridge',           N'Replacement of missing teeth',         6500.00,  90, N'Available'),
        (17, N'T017', N'Night Guard',             N'Custom protective dental guard',       2000.00,  30, N'Available'),
        (18, N'T018', N'Emergency Dental Care',   N'Urgent dental examination',            1000.00,  30, N'Available'),
        (19, N'T019', N'Orthodontic Consultation',N'Braces assessment and consultation',    500.00,  30, N'Available'),
        (20, N'T020', N'Retainer',                N'Custom teeth alignment retainer',      1800.00,  30, N'Available'),
        (21, N'T021', N'Laser Gum Treatment',     N'Laser treatment for gum problems',     3500.00,  60, N'Available'),
        (22, N'T022', N'Dental X-Ray',            N'Dental imaging and diagnosis',          350.00,  15, N'Available'),
        (23, N'T023', N'Pulp Therapy',            N'Treatment of damaged dental pulp',     2200.00,  60, N'Unavailable'),
        (24, N'T024', N'Temporary Filling',       N'Temporary cavity restoration',          400.00,  20, N'Available'),
        (25, N'T025', N'Smile Makeover',          N'Complete cosmetic smile improvement', 20000.00, 180, N'Available');
    SET IDENTITY_INSERT dbo.Treatment OFF;

    /* ------------------------------------------------------------------- AppUser
       PasswordHash format: <saltHex>:<SHA256hex>
       SHA-256 over UTF-8(saltHex + password); password is admin123. */
    INSERT INTO dbo.AppUser (Username, PasswordHash)
    VALUES (N'admin', N'0D160EE094E1C5AB89888567D208B362:2876BF3642DF1A61537BC2A3809E2AD7F50991A7840AD2D51F2924EB23A6B3D0');

    /* --------------------------------------------------------- Appointment (1..34) */
    SET IDENTITY_INSERT dbo.Appointment ON;
    INSERT INTO dbo.Appointment
        (AppointmentId, AppointmentCode, PatientId, DoctorId, TreatmentId,
         AppointmentDate, AppointmentTime, Status)
    VALUES
        ( 1, N'A001',  1,  1,  1, '2026-11-05', '09:00', N'Confirmed'),
        ( 2, N'A002',  2,  2,  2, '2026-11-05', '09:30', N'Pending'),
        ( 3, N'A003',  3,  3,  3, '2026-11-05', '10:00', N'Completed'),
        ( 4, N'A004',  4,  4,  4, '2026-11-05', '10:30', N'Confirmed'),
        ( 5, N'A005',  5,  5,  5, '2026-11-05', '11:00', N'Cancelled'),
        ( 6, N'A006',  6,  6,  7, '2026-11-05', '11:30', N'Confirmed'),
        ( 7, N'A007',  7,  7,  8, '2026-11-05', '12:00', N'Pending'),
        ( 8, N'A008',  8,  8,  2, '2026-11-05', '12:30', N'Confirmed'),
        ( 9, N'A009',  9,  9,  3, '2026-11-05', '13:00', N'Completed'),
        (10, N'A010', 10, 10,  7, '2026-11-05', '13:30', N'Confirmed'),
        (11, N'A011', 11, 11, 12, '2026-11-06', '09:00', N'Pending'),
        (12, N'A012', 12, 12, 14, '2026-11-06', '09:30', N'Confirmed'),
        (13, N'A013', 13, 13, 15, '2026-11-06', '10:00', N'Confirmed'),
        (14, N'A014', 14, 14, 13, '2026-11-06', '10:30', N'Cancelled'),
        (15, N'A015', 15, 15, 20, '2026-11-06', '11:00', N'Confirmed'),
        (16, N'A016', 16, 16, 21, '2026-11-06', '11:30', N'Completed'),
        (17, N'A017', 17, 17, 22, '2026-11-06', '12:00', N'Pending'),
        (18, N'A018', 18, 18,  6, '2026-11-06', '12:30', N'Confirmed'),
        (19, N'A019', 19, 19, 23, '2026-11-06', '13:00', N'Confirmed'),
        (20, N'A020', 20, 20, 25, '2026-11-06', '13:30', N'Pending'),
        (21, N'A021', 11,  1,  1, '2026-09-08', '10:00', N'Completed'),
        (22, N'A022', 12,  4,  4, '2026-09-12', '11:00', N'Completed'),
        (23, N'A023', 13,  7,  8, '2026-09-16', '09:30', N'Completed'),
        (24, N'A024', 14, 10,  7, '2026-09-22', '14:00', N'Completed'),
        (25, N'A025',  9, 13, 15, '2026-09-25', '12:00', N'Cancelled'),
        (26, N'A026', 10, 16, 18, '2026-09-28', '16:00', N'Completed'),
        (27, N'A027', 15,  2,  2, '2026-10-03', '10:30', N'Completed'),
        (28, N'A028', 16,  5,  5, '2026-10-07', '09:00', N'Completed'),
        (29, N'A029', 17,  8, 13, '2026-10-10', '13:00', N'Completed'),
        (30, N'A030', 18, 11, 14, '2026-10-15', '11:30', N'Completed'),
        (31, N'A031', 19, 14, 19, '2026-10-20', '15:00', N'Completed'),
        (32, N'A032', 20, 17, 17, '2026-10-23', '10:00', N'Cancelled'),
        (33, N'A033', 21, 19,  9, '2026-10-27', '12:30', N'Completed'),
        (34, N'A034', 22, 20, 11, '2026-10-30', '14:30', N'Completed');
    SET IDENTITY_INSERT dbo.Appointment OFF;

    COMMIT TRANSACTION;
    PRINT 'Seed data inserted successfully.';
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0
        ROLLBACK TRANSACTION;

    PRINT 'Seed failed: ' + ERROR_MESSAGE();
    THROW;
END CATCH
GO

/* Keep future identity values aligned with the seeded rows. */
DBCC CHECKIDENT (N'dbo.Specialization', RESEED) WITH NO_INFOMSGS;
DBCC CHECKIDENT (N'dbo.Patient', RESEED) WITH NO_INFOMSGS;
DBCC CHECKIDENT (N'dbo.Doctor', RESEED) WITH NO_INFOMSGS;
DBCC CHECKIDENT (N'dbo.Treatment', RESEED) WITH NO_INFOMSGS;
DBCC CHECKIDENT (N'dbo.Appointment', RESEED) WITH NO_INFOMSGS;
GO

PRINT 'Seed script finished.';
GO
