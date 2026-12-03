# Database setup - CS312

This folder contains the SQL Server artifacts for the Dental Clinic Management System.
All scripts target a dedicated database named `DentalClinicDB_CS312`.

The original `DentalClinicDB` database is **never** referenced, modified, or dropped by these scripts.

## Files and run order

| Order | File | Purpose | Safety |
|-------|------|---------|--------|
| 1 | `01_create_database.sql` | Creates `DentalClinicDB_CS312` if missing | Non-destructive |
| 2 | `02_schema.sql` | Tables, PK/FK/UNIQUE/CHECK constraints, indexes | Idempotent |
| 3 | `03_seed_data.sql` | Sample data (25 patients, 20 doctors, 25 treatments, 34 appointments, 8 specializations, 1 user) | Idempotent, transactional |
| 4 | `04_verify.sql` | Row counts and integrity checks | Read-only |
| 5 | `05_constraint_tests.sql` | Proves constraints reject invalid data | Every test rolls back |
| - | `00_reset_DentalClinicDB_CS312.sql` | Drops the six CS312 tables | **Destructive, disabled by default, never run automatically** |

## Prerequisites

- SQL Server 2016 or newer (tested against SQL Server 2025 Developer Edition, instance `localhost`, Windows authentication).
- `sqlcmd` available on the command line.

## Setup commands

```bat
sqlcmd -S localhost -E -C -i "01_create_database.sql"
sqlcmd -S localhost -E -C -i "02_schema.sql"
sqlcmd -S localhost -E -C -i "03_seed_data.sql"
sqlcmd -S localhost -E -C -i "04_verify.sql"
sqlcmd -S localhost -E -C -i "05_constraint_tests.sql"
```

Run them from inside this `Database` folder. `04_verify.sql` must print `OVERALL RESULT: PASS`;
`05_constraint_tests.sql` must print `OVERALL RESULT: PASS` with seven `PASS` rows.

## Connection string used by the application

```
Server=localhost;Database=DentalClinicDB_CS312;Integrated Security=True;TrustServerCertificate=True;
```

## Application credentials

| Username | Password |
|----------|----------|
| `admin`  | `admin123` |

The password is stored as `<saltHex>:<SHA256hex>`, where the hash is SHA-256 over the
UTF-8 bytes of `saltHex + password`.

## Reset policy

`00_reset_DentalClinicDB_CS312.sql` is intentionally disabled: it declares
`@ApproveReset = 0` and then sets `NOEXEC ON`, so no table is dropped. It may only be
enabled and executed after explicit approval. The script drops the six CS312 tables; it
does not drop the database, and it cannot affect `DentalClinicDB`.

After an approved reset, re-run `02_schema.sql` and `03_seed_data.sql`.

## Idempotency

- `02_schema.sql` creates each object only when absent.
- `03_seed_data.sql` exits immediately if `Patient` or `Appointment` already contains rows.
- `04_verify.sql` and `05_constraint_tests.sql` are safe to run repeatedly.
