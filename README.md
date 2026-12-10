# Dental Clinic Management System

**CS312 Course Project - Final Phase: Multithreading, Asynchronous Programming & Network Application Development**

A Windows Forms (.NET Framework 4.7.2) desktop application for managing a dental clinic. It is backed by SQL Server (`DentalClinicDB_CS312`) and includes CRUD modules, reports with GDI+ charts, asynchronous / multithreaded background operations, and a multi-client **TCP Appointment Coordination System** (Server + Client) integrated into the main application.

- **Group:** `<Group Number>`
- **Members:** `<Name 1 - ID>`, `<Name 2 - ID>`, `<Name 3 - ID>`, ...
- **Course:** CS312

---

## Table of Contents

1. [Features Overview](#1-features-overview)
2. [Solution Structure](#2-solution-structure)
3. [Prerequisites](#3-prerequisites)
4. [Database Setup](#4-database-setup)
5. [Build Instructions](#5-build-instructions)
6. [Running the Application](#6-running-the-application)
7. [TCP Server and Client Guide](#7-tcp-server-and-client-guide)
8. [Multithreading and Asynchronous Programming](#8-multithreading-and-asynchronous-programming)
9. [Network Application Features](#9-network-application-features)
10. [Requirements Coverage Map](#10-requirements-coverage-map)
11. [Automated Tests](#11-automated-tests)
12. [Troubleshooting](#12-troubleshooting)

---

## 1. Features Overview

**Core application (previous phases)**
- Login with salted SHA-256 password hashing.
- Dashboard with live statistics and a GDI+ rounded gradient bar chart.
- Full CRUD for Patients, Doctors, Appointments and Treatments, with search, filtering, input validation and `DataGridView` data binding.
- Appointment booking inside a database **transaction**, with a filtered unique index that prevents double-booking a doctor slot.
- Reports and statistics (summary, monthly breakdown, doctor revenue) and CSV export.

**Final phase additions**
- Genuine `async` / `await` ADO.NET data access with `CancellationToken` support.
- Parallel report export with real progress reporting, cancellation, and thread-safe UI updates.
- A dedicated background worker thread that audits clinic data integrity.
- A TCP Client/Server module (multi-client, length-prefixed framing, broadcast, graceful shutdown) used to coordinate appointment booking between reception stations.

---

## 2. Solution Structure

Open `DentalClinic_Combined.sln`. It contains seven Windows Forms projects plus two test projects.

| Project | Folder | Purpose |
|---|---|---|
| **DentalClinicManagementSystem** (startup) | `LoginDashboard\` | `LoginForm`, `DashboardForm`, `ReportsForm`, sidebar navigation |
| **Patients** | `Patients\` | Patient CRUD, status filter, live search |
| **DentalClinicDoctors** | `Doctors\` | Doctor CRUD, specialization filter, phone validation |
| **Appointments** | `Appointments\` | Appointment CRUD, slot-conflict prevention, status and date filters |
| **Treatments** | `Treatments\` | Treatment CRUD, price and duration validation |
| **ClinicServer** | `ClinicServer\` | `ServerForm` - multi-client TCP server GUI |
| **ClinicClient** | `ClinicClient\` | `ClientForm` - TCP client GUI (standalone or embedded in the dashboard) |
| **DbTests** | `Tests\DbTests\` | SQL Server integration and transaction tests |
| **CoordinationTests** | `Tests\CoordinationTests\` | Multithreading, async, cancellation, framing and 2-client TCP tests |

```
DentalClinic_Combined.sln
|-- Database/            SQL scripts (00-05) and database README
|-- Shared/              Source files linked into the projects
|   |-- SqlClinicStore.cs         Synchronous data access, validation, login, booking transaction
|   |-- SqlClinicStore.Async.cs   Async ADO.NET methods with CancellationToken
|   |-- ClinicReportService.cs    Parallel CSV export, progress, background monitor thread
|   |-- ClinicProtocol.cs         Message DTOs and length-prefixed TCP framing
|   |-- ClinicTcpServer.cs        Multi-client TcpListener engine
|   |-- ClinicTcpClient.cs        TcpClient engine with async receive loop
|   |-- UiTheme.cs, BarChartPanel.cs, RecordEditorForm.cs, ClinicData.cs
|-- LoginDashboard/  Patients/  Doctors/  Appointments/  Treatments/
|-- ClinicServer/    ClinicClient/
|-- Tests/
```

---

## 3. Prerequisites

- Windows 10 / 11
- Visual Studio 2022 or later with the **.NET desktop development** workload (includes the .NET Framework 4.7.2 targeting pack)
- SQL Server 2016 or later (Express edition is fine) and **SQL Server Management Studio (SSMS)** or `sqlcmd`
- Internet access on first build so NuGet can restore packages (`Microsoft.Data.SqlClient` 8.0.0, `System.Text.Json`, etc.)

---

## 4. Database Setup

All scripts are in the `Database\` folder. Run them **in order**.

### Option A - SSMS
1. Connect to your SQL Server instance (Windows Authentication, tick *Trust server certificate*).
2. Use **File > Open > File** to open each script and press **Execute (F5)**:
   1. `01_create_database.sql`
   2. `02_schema.sql`
   3. `03_seed_data.sql`
   4. `04_verify.sql` (optional, read-only integrity checks)
   5. `05_constraint_tests.sql` (optional, rolled-back constraint tests)

### Option B - command line
Replace the server name with yours (`localhost`, `.\SQLEXPRESS`, ...):

```bat
cd Database
sqlcmd -S .\SQLEXPRESS -E -C -i "01_create_database.sql"
sqlcmd -S .\SQLEXPRESS -E -C -i "02_schema.sql"
sqlcmd -S .\SQLEXPRESS -E -C -i "03_seed_data.sql"
sqlcmd -S .\SQLEXPRESS -E -C -i "04_verify.sql"
sqlcmd -S .\SQLEXPRESS -E -C -i "05_constraint_tests.sql"
```

| Script | Purpose |
|---|---|
| `00_reset_DentalClinicDB_CS312.sql` | Safety script, disabled by default (`NOEXEC ON`) |
| `01_create_database.sql` | Creates `DentalClinicDB_CS312` if it does not exist |
| `02_schema.sql` | Tables `Specialization`, `Patient`, `Doctor`, `Treatment`, `Appointment`, `AppUser`, constraints, and the filtered unique index `UX_Appointment_DoctorSlot` |
| `03_seed_data.sql` | Sample data: 25 patients, 20 doctors, 25 treatments, 34 appointments, 8 specializations, 1 admin user |
| `04_verify.sql` | Row counts and foreign key / slot integrity checks |
| `05_constraint_tests.sql` | Transactional constraint tests (rolled back) |

### Quick check
Run this in SSMS - it must return `admin`:

```sql
SELECT Username FROM DentalClinicDB_CS312.dbo.AppUser;
```

### Connection string (automatic server detection)
The application does **not** require editing the server name. On first use, `SqlClinicStore.ConnectionString` probes these servers in order and uses the first one that opens successfully:

1. The server named in the environment variable `CLINIC_SQL_SERVER` (if set)
2. `localhost`
3. `.\SQLEXPRESS`
4. `(localdb)\MSSQLLocalDB`

It uses Windows Integrated Security and `TrustServerCertificate=True`. If your instance has a different name, set the variable and restart Visual Studio:

```bat
setx CLINIC_SQL_SERVER "MYPC\MYINSTANCE"
```

> The database scripts must be executed once on each machine that runs the application.

### Demo login
| Username | Password |
|---|---|
| `admin` | `admin123` |

This is the seeded demo account of the course project (stored as a salted SHA-256 hash). It is not a private credential.

---

## 5. Build Instructions

1. Open `DentalClinic_Combined.sln` in Visual Studio.
2. Right-click the solution > **Restore NuGet Packages** (happens automatically on build when internet is available).
3. **Build > Rebuild Solution** (Debug or Release).

Command line alternative:

```bat
MSBuild DentalClinic_Combined.sln /t:Restore;Build /p:Configuration=Debug /nr:false
```

Startup project: **DentalClinicManagementSystem** (`LoginDashboard`). To launch the server, the main app, and a second client together, use *Solution Properties > Startup Project > Multiple startup projects* and set `ClinicServer`, `DentalClinicManagementSystem` and `ClinicClient` to **Start**.

---

## 6. Running the Application

1. Make sure the database is set up (section 4).
2. Run `DentalClinicManagementSystem` (press **F5**).
3. Log in with `admin` / `admin123`.
4. Use the sidebar to open Patients, Doctors, Appointments, Treatments, Reports, **Coordination** (TCP client) and **Clinic Server** (TCP server).

The individual executables are also in each project's `bin\Debug` folder (for example `ClinicServer\bin\Debug\ClinicServer.exe`).

---

## 7. TCP Server and Client Guide

### IP address and port
| Setting | Value |
|---|---|
| Server listens on | `0.0.0.0:5050` (all network interfaces) |
| Client default target | `127.0.0.1` port `5050` |
| Port range | 1 - 65535, editable in both GUIs |

### Start the server
1. Run `ClinicServer.exe` (or click **Clinic Server** in the dashboard sidebar).
2. Keep port `5050` (or change it) and click **Start Server**.
3. The status changes to `LISTENING :5050` and the log shows *Server Started*.

### Connect the clients (test with two simultaneous clients)
1. **Client 1 (inside the main app):** log in, click **Coordination**, enter a station name (e.g. `Reception Desk 1`), server IP `127.0.0.1`, port `5050`, click **Connect**.
2. **Client 2 (standalone):** run `ClinicClient.exe`, enter a different station name (e.g. `Dr. Ahmed Station`), IP `127.0.0.1`, port `5050`, click **Connect**.
3. The server's **Connected Clients** grid now shows two stations.

### Suggested test scenario
1. On Client 1 choose a patient, doctor, treatment, a future date and time slot, then click **Check Slot** and **Book via Server**. Client 1 receives `BOOK_ACCEPTED` with the appointment code.
2. Client 2 immediately receives a `CLINIC_NOTIFICATION` broadcast and refreshes its appointments grid.
3. On Client 2 try to book the same doctor, date and time: the server replies `BOOK_REJECTED` (double booking prevented).
4. Update an appointment status or send a coordination message: every other client receives the broadcast.
5. Use the server's **Broadcast** box to push a message to all clients.
6. Click **Disconnect** on Client 1: the server shows one active client and Client 2 keeps working.
7. Click **Stop Server**, then **Start Server**, then **Reconnect** on Client 2 to verify restart and reconnection.

### Using two different computers
1. On the server computer find its IPv4 address with `ipconfig`.
2. Allow inbound TCP on the chosen port in Windows Defender Firewall.
3. On the client computer enter that IPv4 address and the port. Both computers must be on the same network.

---

## 8. Multithreading and Asynchronous Programming

### Asynchronous data access
`SqlClinicStore.Async.cs` uses real asynchronous ADO.NET (`OpenAsync`, `ExecuteReaderAsync`, `ExecuteScalarAsync`, `ExecuteNonQueryAsync`) with `CancellationToken`. Login, dashboard, reports and the network forms use `async` event handlers with `await`, so the UI never blocks on database or network I/O. The code does not use `Thread.Sleep()`, `.Wait()` or blocking `.Result` on the UI thread (`.Result` is only read after `await Task.WhenAll(...)` has completed).

### Parallel report export (`ReportsForm` + `ClinicReportService.ExportClinicReportAsync`)
1. Loads appointments, doctors and patients concurrently with `Task.WhenAll` over async SQL calls.
2. Splits the rows across worker tasks (`Task.Run`) to aggregate doctor revenue and counts and to format the CSV lines.
3. Writes the CSV asynchronously (`FileStream` with `useAsync: true`, `StreamWriter.WriteLineAsync`).
4. Reports **real progress** (0-100 %) through `IProgress<ReportExportProgress>` / `Progress<T>` to a `ProgressBar` and a status label with states: Ready, Loading Data, Processing, Writing File, Completed, Cancelled, Failed.
5. Supports **cooperative cancellation** with `CancellationTokenSource` and a **Cancel** button (`ThrowIfCancellationRequested`, `OperationCanceledException`). Temporary files are cleaned up, controls are restored, and the export can be started again.

### Dedicated worker thread (`ClinicBackgroundMonitor`)
Runs a clinic integrity and slot-conflict audit on an explicit `System.Threading.Thread` (`IsBackground = true`). Results are marshalled back to `ReportsForm` with `InvokeRequired` / `BeginInvoke`.

### Synchronization
| Shared resource | Mechanism |
|---|---|
| Doctor metrics, status counts, revenue totals, CSV lines (`ClinicReportAccumulator`) | `lock (_sync)` |
| Audit snapshot and worker lifecycle (`ClinicBackgroundMonitor`) | `lock (_stateLock)` |
| Connected-client dictionary and client task list (`ClinicTcpServer`) | `lock (_clientsLock)` |
| Pending booking requests (manual approval mode) | `lock (_requestsLock)` |
| Server start/stop state | `lock (_lifecycleLock)` |
| Writes to one client's `NetworkStream` | per-client `SemaphoreSlim(1, 1)` so concurrent sends and broadcasts never interleave bytes |

### Thread-safe GUI updates
Background code never touches controls directly. Updates go through `InvokeRequired` + `BeginInvoke`, or through `Progress<T>` (which captures the UI `SynchronizationContext`). `CheckForIllegalCrossThreadCalls` is never disabled.

### Exception handling
Background and async operations use `try / catch / finally`, handle `OperationCanceledException` separately from real errors, show status messages, restore the GUI in `finally`, and release resources.

---

## 9. Network Application Features

**Purpose:** coordinate appointment booking between several reception / doctor stations through one central server that owns the database access, so two stations can never book the same doctor slot.

### Architecture
- **Server (`ClinicTcpServer`, `ServerForm`)**: `TcpListener` on `IPAddress.Any`; an accept loop using `AcceptTcpClientAsync`; one independent `Task` per client; a registry of connected clients protected by `lock`; SQL Server integration for catalog, appointments, slot checks, booking and status updates; broadcast to all clients; optional **manual approval** mode with Approve / Reject buttons.
- **Client (`ClinicTcpClient`, `ClientForm`)**: `TcpClient.ConnectAsync`, `GetStream()`, a continuous asynchronous receive loop, disconnect and reconnect support, connection state events.

### Message framing (`ClinicTcpFraming`)
TCP is a byte stream, so every message is length-prefixed:

```
[ 4 bytes: int32 payload length, big-endian ][ N bytes: UTF-8 JSON (ClinicMessage) ]
```

`ReadAsync` is looped until the full header and full payload arrive, so partial reads and back-to-back messages are handled correctly. Frames larger than 2 MB or with an invalid length are rejected with `InvalidDataException`. Text is encoded with `Encoding.UTF8.GetBytes` / `GetString`.

### Message types
| Type | Direction | Meaning |
|---|---|---|
| `REGISTER` / `REGISTER_ACK` | C -> S -> C | Station registration, assigns client id (C001, C002, ...) |
| `GET_CATALOG` / `CATALOG_DATA` | C -> S -> C | Patients, doctors and treatments from SQL Server |
| `GET_APPOINTMENTS` / `APPOINTMENTS_DATA` | C -> S -> C | Appointment list |
| `CHECK_SLOT` / `SLOT_RESULT` | C -> S -> C | Real-time slot availability |
| `BOOK_REQUEST` / `REQUEST_RECEIVED` / `BOOK_ACCEPTED` / `BOOK_REJECTED` | C <-> S | Transactional booking (auto or manual approval) |
| `UPDATE_STATUS` / `STATUS_UPDATED` | C -> S -> C | Change appointment status in the database |
| `CLINIC_MESSAGE` / `MESSAGE_ACK` | C -> S -> C | Coordination note between stations |
| `CLINIC_NOTIFICATION` | S -> all C | Broadcast (new booking, status change, note, server message) |
| `ERROR` | S -> C | Structured validation or processing error |

### Server GUI
Start / Stop, port field, status (`LISTENING :5050`), connected-clients grid (ID, station, endpoint, messages received / sent), pending-requests grid with Approve / Reject, activity log (Server Started, Client Connected, Message Received, Message Sent, Client Disconnected, Network Error, Server Stopped), and a broadcast box.

### Client GUI
Server address, port and station name fields; Connect, Disconnect and Reconnect buttons; catalog and appointment grids; slot check, booking, status update and message sending; connection state label; communication history. Buttons are enabled or disabled according to the connection state.

### Validation and error handling
- Validated before any network action: empty server address, invalid address, port outside 1-65535, empty message, sending while disconnected, starting a server that is already running, connecting a client that is already connected.
- Handled without crashing: `SocketException` (server not running, wrong address or port, port already in use, connection reset), `IOException` (unexpected disconnection), `OperationCanceledException` (cancel / shutdown), `InvalidDataException` (bad frames), and SQL errors (`ClinicDataException`). The GUI and connection state are restored after each failure.
- **Graceful shutdown:** closing a form stops the receive loops, cancels pending operations, closes streams and sockets, and stops the listener. Closing the server while clients are connected disconnects them cleanly; the server can be restarted and clients can reconnect.

---

## 10. Requirements Coverage Map

| Requirement | Where it is implemented |
|---|---|
| Background work with `Task.Run` / `Thread` | `ClinicReportService.cs` (`ExportClinicReportAsync`, `ClinicBackgroundMonitor`) |
| `async` / `await` | `SqlClinicStore.Async.cs`, `LoginForm`, `DashboardForm`, `ReportsForm`, `ServerForm`, `ClientForm`, TCP classes |
| Responsive GUI | All long operations are awaited; the UI stays interactive |
| Thread-safe GUI updates | `InvokeRequired` / `BeginInvoke`, `Progress<T>` in `ReportsForm`, `ServerForm`, `ClientForm` |
| Progress reporting | `ReportsForm` progress bar + status label via `IProgress<ReportExportProgress>` |
| Cancellation | `CancellationTokenSource` in `ReportsForm`, server and client lifecycles |
| Synchronization | `lock` and `SemaphoreSlim` (see table in section 8) |
| Exception handling | `try / catch / finally` throughout; cancellation handled separately |
| TCP client/server | `ClinicTcpServer.cs`, `ClinicTcpClient.cs`, `ServerForm.cs`, `ClientForm.cs` |
| NetworkStream, UTF-8, framing | `ClinicProtocol.cs` |
| Bidirectional and continuous communication | Async receive loops on both sides |
| Multi-client server | One task per client, `lock`-protected registry |
| Broadcast / response | `BroadcastNotificationAsync`, `BOOK_*`, `*_ACK` replies |
| Logging | `NetworkLogEventArgs` events shown in the server log and the client history |
| Graceful shutdown | `OnFormClosing` in `ServerForm` and `ClientForm`, `StopAsync`, `DisconnectAsync` |
| Network input validation | `ServerForm`, `ClientForm`, `ClinicTcpClient.ConnectAsync` |
| Database, ADO.NET, CRUD, transactions | `SqlClinicStore.cs`, `Database\` scripts |
| GDI+ visualization | `BarChartPanel.cs`, dashboard and reports |

---

## 11. Automated Tests

```bat
MSBuild Tests\CoordinationTests\CoordinationTests.csproj /t:Build /p:Configuration=Debug /nr:false
Tests\CoordinationTests\bin\Debug\CoordinationTests.exe

MSBuild Tests\DbTests\DbTests.csproj /t:Build /p:Configuration=Debug /nr:false
Tests\DbTests\bin\Debug\DbTests.exe
```

- **DbTests** - SQL Server integration and transaction tests (the database must be set up first).
- **CoordinationTests** - multithreading, async, progress, cancellation, partial-read framing, and two-client TCP coordination.

---

## 12. Troubleshooting

| Symptom | Cause and fix |
|---|---|
| Login shows *SQL Server reported an error* with `SQL error -1` / `error 53` | The server was not found. Check the instance name in SSMS, make sure the SQL Server service is running, or set `CLINIC_SQL_SERVER`. For SQL Express, enable **TCP/IP** in *SQL Server Configuration Manager* and restart the service. |
| `Cannot open database "DentalClinicDB_CS312"` (error 4060) | Run `01_create_database.sql`. |
| `Invalid object name 'dbo.AppUser'` (error 208) | Run `02_schema.sql` and `03_seed_data.sql`. |
| *Incorrect username or password* | Run `03_seed_data.sql`; the demo account is `admin` / `admin123`. |
| Build errors about missing packages | Right-click the solution > **Restore NuGet Packages**, then Rebuild. Install the .NET Framework 4.7.2 targeting pack if missing. |
| *Port already in use* when starting the server | Another program (or another server instance) uses that port. Choose a different port in both the server and the client. |
| Client cannot connect (*connection refused* / timeout) | Start the server first, check IP and port, and on another computer allow the port in Windows Firewall. |
| Client lost connection unexpectedly | The server was stopped or the network dropped. Restart the server and press **Reconnect**. |
| Treatments or other pages cannot reach the database | Make sure every project links the shared `SqlClinicStore.cs` (they use the same automatic connection detection). |

---

## Notes

- `bin\`, `obj\`, `.vs\` and `packages\` are generated and are not part of the repository; Visual Studio recreates them on build.
- No private credentials are stored in the repository; the only account is the seeded demo admin used to log in.
