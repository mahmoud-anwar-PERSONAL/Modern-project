using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DentalClinic.Shared;
using DentalClinic.Shared.Networking;
using Microsoft.Data.SqlClient;

namespace CoordinationTests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static async Task<int> Main()
        {
            Console.WriteLine("DentalClinic Multithreading & TCP Coordination Tests");
            Console.WriteLine("====================================================");

            CleanupTestPatient();

            await RunAsync("C01 Async SQL queries and login validation", TestAsyncSqlAsync);
            await RunAsync("C02 Report export with real progress and lock aggregation", TestReportExportAsync);
            await RunAsync("C03 Report export cancellation and restart", TestReportCancellationAsync);
            await RunAsync("C04 Dedicated Thread background audit monitor", TestBackgroundThreadMonitorAsync);
            await RunAsync("C05 TCP partial-read and multi-message framing", TestTcpFramingPartialAndConcatAsync);
            await RunAsync("C06 Network validation and error handling", TestNetworkValidationAndErrorsAsync);
            await RunAsync("C07 Multi-client TCP server (2 simultaneous clients + DB booking + broadcast + disconnect + restart)", TestMultiClientServerAsync);

            CleanupTestPatient();

            Console.WriteLine("====================================================");
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "PASSED: {0}   FAILED: {1}", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static async Task TestAsyncSqlAsync()
        {
            Assert(await SqlClinicStore.ValidateLoginAsync("admin", "admin123"), "Async login should succeed for admin.");
            Assert(!await SqlClinicStore.ValidateLoginAsync("admin", "bad-pass"), "Async login should reject invalid password.");

            DataTable counts = await SqlClinicStore.GetDashboardCountsAsync();
            Assert(counts.Rows.Count == 1, "Dashboard counts should return 1 row.");
            Assert(Convert.ToInt32(counts.Rows[0]["Patients"]) >= 25, "Expected >= 25 patients.");

            DataTable statusCounts = await SqlClinicStore.GetAppointmentStatusCountsAsync();
            Assert(statusCounts.Rows.Count >= 1, "Status counts should return rows.");

            DataTable monthly = await SqlClinicStore.GetMonthlySummaryAsync(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31), null);
            Assert(monthly.Rows.Count >= 1, "Monthly summary should return rows.");
        }

        private static async Task TestReportExportAsync()
        {
            string tempCsv = Path.Combine(Path.GetTempPath(), "dc_export_test_" + Guid.NewGuid().ToString("N") + ".csv");
            List<ReportExportProgress> updates = new List<ReportExportProgress>();
            object lockObj = new object();

            IProgress<ReportExportProgress> progress = new Progress<ReportExportProgress>(p =>
            {
                lock (lockObj)
                {
                    updates.Add(p);
                }
            });

            try
            {
                ReportExportSummary summary = await ClinicReportService.ExportClinicReportAsync(
                    new DateTime(2026, 1, 1),
                    new DateTime(2026, 12, 31),
                    null,
                    tempCsv,
                    progress,
                    CancellationToken.None);

                await Task.Delay(50); // Allow Progress<T> SynchronizationContext callbacks if any.

                Assert(File.Exists(tempCsv), "Exported CSV file was not created.");
                Assert(summary.TotalAppointments >= 34, "Expected at least 34 exported appointments.");
                Assert(summary.DoctorsProcessed >= 1, "Expected processed doctors >= 1.");
                Assert(summary.TotalRevenue > 0m, "Expected positive revenue.");

                string content = File.ReadAllText(tempCsv);
                Assert(content.Contains("DOCTOR WORKLOAD SUMMARY"), "Missing doctor workload section.");
                Assert(content.Contains("APPOINTMENT DETAILS"), "Missing appointment details section.");

                lock (lockObj)
                {
                    Assert(updates.Count >= 3, "Expected multiple real progress updates.");
                    Assert(updates.Any(u => u.State == ReportExportState.Completed && u.Percentage == 100),
                        "Expected final 100% Completed progress report.");
                }
            }
            finally
            {
                if (File.Exists(tempCsv)) File.Delete(tempCsv);
            }
        }

        private static async Task TestReportCancellationAsync()
        {
            string tempCsv = Path.Combine(Path.GetTempPath(), "dc_cancel_test_" + Guid.NewGuid().ToString("N") + ".csv");
            try
            {
                using (CancellationTokenSource cts = new CancellationTokenSource())
                {
                    cts.Cancel();
                    bool cancelled = false;
                    try
                    {
                        await ClinicReportService.ExportClinicReportAsync(
                            new DateTime(2026, 1, 1),
                            new DateTime(2026, 12, 31),
                            null,
                            tempCsv,
                            null,
                            cts.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        cancelled = true;
                    }

                    Assert(cancelled, "Expected OperationCanceledException on cancelled export.");
                    Assert(!File.Exists(tempCsv), "Cancelled export should not leave output file.");
                    Assert(!File.Exists(tempCsv + ".tmp"), "Cancelled export should clean up temp file.");
                }

                // Verify operation can be started again after cancellation.
                ReportExportSummary rerun = await ClinicReportService.ExportClinicReportAsync(
                    new DateTime(2026, 1, 1),
                    new DateTime(2026, 12, 31),
                    null,
                    tempCsv,
                    null,
                    CancellationToken.None);
                Assert(File.Exists(tempCsv) && rerun.TotalAppointments >= 34, "Restart after cancellation failed.");
            }
            finally
            {
                if (File.Exists(tempCsv)) File.Delete(tempCsv);
                if (File.Exists(tempCsv + ".tmp")) File.Delete(tempCsv + ".tmp");
            }
        }

        private static async Task TestBackgroundThreadMonitorAsync()
        {
            using (ClinicBackgroundMonitor monitor = new ClinicBackgroundMonitor())
            {
                TaskCompletionSource<ClinicAuditSnapshot> tcs = new TaskCompletionSource<ClinicAuditSnapshot>();
                monitor.AuditUpdated += snap => tcs.TrySetResult(snap);
                monitor.RunSingleAuditInThread();

                Task completed = await Task.WhenAny(tcs.Task, Task.Delay(5000));
                Assert(completed == tcs.Task, "Background audit thread timed out.");

                ClinicAuditSnapshot result = await tcs.Task;
                Assert(string.IsNullOrEmpty(result.ErrorMessage), "Audit returned error: " + result.ErrorMessage);
                Assert(result.TotalPatients >= 25, "Audit patient count mismatch.");
                Assert(result.TotalDoctors >= 20, "Audit doctor count mismatch.");
                Assert(result.DuplicateDoctorSlots == 0, "Expected 0 duplicate doctor slots.");
            }
        }

        private static async Task TestTcpFramingPartialAndConcatAsync()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;

            try
            {
                Task<TcpClient> acceptTask = listener.AcceptTcpClientAsync();
                using (TcpClient senderClient = new TcpClient())
                {
                    await senderClient.ConnectAsync(IPAddress.Loopback, port);
                    using (TcpClient receiverClient = await acceptTask)
                    using (NetworkStream sendStream = senderClient.GetStream())
                    using (NetworkStream recvStream = receiverClient.GetStream())
                    {
                        byte[] frame1 = BuildFrame(ClinicMessage.Create(ClinicMessageTypes.ClinicMessage, "TestA"));
                        byte[] frame2 = BuildFrame(ClinicMessage.Create(ClinicMessageTypes.GetAppointments, "TestB"));

                        // Send frame1 split into 1-byte chunks to force partial reads,
                        // and frame2 concatenated with the last bytes of frame1!
                        for (int i = 0; i < frame1.Length - 2; i++)
                        {
                            await sendStream.WriteAsync(frame1, i, 1);
                            await sendStream.FlushAsync();
                        }

                        byte[] combinedTailAndFrame2 = new byte[2 + frame2.Length];
                        Buffer.BlockCopy(frame1, frame1.Length - 2, combinedTailAndFrame2, 0, 2);
                        Buffer.BlockCopy(frame2, 0, combinedTailAndFrame2, 2, frame2.Length);
                        await sendStream.WriteAsync(combinedTailAndFrame2, 0, combinedTailAndFrame2.Length);
                        await sendStream.FlushAsync();

                        ClinicMessage m1 = await ClinicTcpFraming.ReadMessageAsync(recvStream, CancellationToken.None);
                        ClinicMessage m2 = await ClinicTcpFraming.ReadMessageAsync(recvStream, CancellationToken.None);

                        Assert(m1 != null && m1.Type == ClinicMessageTypes.ClinicMessage && m1.Sender == "TestA",
                            "Partial read reassembly failed for message 1.");
                        Assert(m2 != null && m2.Type == ClinicMessageTypes.GetAppointments && m2.Sender == "TestB",
                            "Back-to-back multi-message framing failed for message 2.");
                    }
                }
            }
            finally
            {
                listener.Stop();
            }
        }

        private static byte[] BuildFrame(ClinicMessage msg)
        {
            byte[] payload = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(msg));
            byte[] frame = new byte[4 + payload.Length];
            int len = payload.Length;
            frame[0] = (byte)((len >> 24) & 0xFF);
            frame[1] = (byte)((len >> 16) & 0xFF);
            frame[2] = (byte)((len >> 8) & 0xFF);
            frame[3] = (byte)(len & 0xFF);
            Buffer.BlockCopy(payload, 0, frame, 4, payload.Length);
            return frame;
        }

        private static async Task TestNetworkValidationAndErrorsAsync()
        {
            string h;
            int p;
            ExpectThrows<ArgumentException>(() => ClinicTcpClient.ValidateEndpoint("", "5050", out h, out p));
            ExpectThrows<ArgumentException>(() => ClinicTcpClient.ValidateEndpoint("bad host name!", "5050", out h, out p));
            ExpectThrows<ArgumentException>(() => ClinicTcpClient.ValidateEndpoint("127.0.0.1", "0", out h, out p));
            ExpectThrows<ArgumentException>(() => ClinicTcpClient.ValidateEndpoint("127.0.0.1", "70000", out h, out p));

            using (ClinicTcpClient client = new ClinicTcpClient())
            {
                bool sendBlocked = false;
                try
                {
                    await client.SendAsync(ClinicMessage.Create(ClinicMessageTypes.GetAppointments, "X"));
                }
                catch (InvalidOperationException)
                {
                    sendBlocked = true;
                }
                Assert(sendBlocked, "Sending while disconnected should throw InvalidOperationException.");

                bool refused = false;
                try
                {
                    await client.ConnectAsync("127.0.0.1", 59999, "Test");
                }
                catch (IOException)
                {
                    refused = true;
                }
                Assert(refused, "Connecting to unused port should throw IOException.");
            }
        }

        private static async Task TestMultiClientServerAsync()
        {
            CleanupTestPatient();
            SqlClinicStore.InsertPatient(new PatientData
            {
                PatientCode = "P996",
                FullName = "Network Coordination Test Patient",
                Age = 32,
                Gender = "Male",
                Address = "Test Street",
                Status = "Active",
                RegistrationDate = new DateTime(2026, 12, 1)
            });

            int patientId = Convert.ToInt32(
                SqlClinicStore.GetPatients().Rows.Cast<DataRow>()
                    .First(r => Convert.ToString(r["PatientCode"]) == "P996")["PatientId"],
                CultureInfo.InvariantCulture);

            const int port = 55055;
            using (ClinicTcpServer server = new ClinicTcpServer())
            using (ClinicTcpClient client1 = new ClinicTcpClient())
            using (ClinicTcpClient client2 = new ClinicTcpClient())
            {
                ConcurrentQueue<ClinicMessage> c1Messages = new ConcurrentQueue<ClinicMessage>();
                ConcurrentQueue<ClinicMessage> c2Messages = new ConcurrentQueue<ClinicMessage>();
                client1.MessageReceived += (s, m) => c1Messages.Enqueue(m);
                client2.MessageReceived += (s, m) => c2Messages.Enqueue(m);

                server.Start(port);
                Assert(server.IsRunning, "Server should be running.");

                // Duplicate start rejected.
                ExpectThrows<InvalidOperationException>(() => server.Start(port));

                // Port already in use rejected by second server.
                using (ClinicTcpServer conflictServer = new ClinicTcpServer())
                {
                    ExpectThrows<InvalidOperationException>(() => conflictServer.Start(port));
                }

                await client1.ConnectAsync("127.0.0.1", port, "Desk-1");
                await client2.ConnectAsync("127.0.0.1", port, "Desk-2");

                await WaitUntilAsync(() => server.ConnectedClientCount == 2, 3000,
                    "Expected 2 simultaneous connected clients.");

                // Wait for REGISTER_ACK on both clients.
                ClinicMessage ack1 = await WaitMessageAsync(c1Messages, m => m.Type == ClinicMessageTypes.RegisterAck, 3000);
                ClinicMessage ack2 = await WaitMessageAsync(c2Messages, m => m.Type == ClinicMessageTypes.RegisterAck, 3000);
                Assert(ack1 != null && ack2 != null, "Both clients should receive REGISTER_ACK.");

                // Client 1 requests catalog; Client 2 requests appointments.
                await client1.SendAsync(ClinicMessage.Create(ClinicMessageTypes.GetCatalog, "Desk-1"));
                await client2.SendAsync(ClinicMessage.Create(ClinicMessageTypes.GetAppointments, "Desk-2"));

                ClinicMessage cat = await WaitMessageAsync(c1Messages, m => m.Type == ClinicMessageTypes.CatalogData, 3000);
                ClinicMessage appts = await WaitMessageAsync(c2Messages, m => m.Type == ClinicMessageTypes.AppointmentsData, 3000);
                Assert(cat != null && cat.Patients.Count >= 26 && cat.Doctors.Count >= 20, "Catalog response invalid.");
                Assert(appts != null && appts.Appointments.Count >= 34, "Appointments response invalid.");

                // Client 1 checks slot, then books appointment on 2028-05-10 10:00.
                ClinicMessage check = ClinicMessage.Create(ClinicMessageTypes.CheckSlot, "Desk-1");
                check.DoctorId = 1;
                check.Date = "2028-05-10";
                check.Time = "10:00";
                await client1.SendAsync(check);

                ClinicMessage slotRes = await WaitMessageAsync(c1Messages, m => m.Type == ClinicMessageTypes.SlotResult, 3000);
                Assert(slotRes != null && slotRes.SlotAvailable, "Test slot should be available.");

                ClinicMessage book = ClinicMessage.Create(ClinicMessageTypes.BookRequest, "Desk-1");
                book.PatientId = patientId;
                book.DoctorId = 1;
                book.TreatmentId = 1;
                book.Date = "2028-05-10";
                book.Time = "10:00";
                book.Status = "Confirmed";
                await client1.SendAsync(book);

                ClinicMessage accepted = await WaitMessageAsync(c1Messages, m => m.Type == ClinicMessageTypes.BookAccepted, 3000);
                Assert(accepted != null && !string.IsNullOrEmpty(accepted.AppointmentCode), "Booking should be accepted.");

                // Client 2 must receive broadcast notification of the new booking.
                ClinicMessage notify2 = await WaitMessageAsync(c2Messages, m => m.Type == ClinicMessageTypes.ClinicNotification, 3000);
                Assert(notify2 != null && notify2.Message.Contains(accepted.AppointmentCode),
                    "Client 2 should receive booking broadcast.");

                // Client 2 tries to double-book the exact same slot -> must be rejected.
                ClinicMessage conflictBook = ClinicMessage.Create(ClinicMessageTypes.BookRequest, "Desk-2");
                conflictBook.PatientId = patientId;
                conflictBook.DoctorId = 1;
                conflictBook.TreatmentId = 1;
                conflictBook.Date = "2028-05-10";
                conflictBook.Time = "10:00";
                conflictBook.Status = "Pending";
                await client2.SendAsync(conflictBook);

                ClinicMessage rejected = await WaitMessageAsync(c2Messages, m => m.Type == ClinicMessageTypes.BookRejected, 3000);
                Assert(rejected != null && !rejected.Success, "Double-booking should be rejected.");

                // Client 2 updates status of the booked appointment.
                ClinicMessage upd = ClinicMessage.Create(ClinicMessageTypes.UpdateStatus, "Desk-2");
                upd.AppointmentCode = accepted.AppointmentCode;
                upd.Status = "Completed";
                await client2.SendAsync(upd);

                ClinicMessage updRes = await WaitMessageAsync(c2Messages, m => m.Type == ClinicMessageTypes.StatusUpdated, 3000);
                Assert(updRes != null && updRes.Status == "Completed", "Status update failed.");

                // Server broadcast reaches both clients.
                await server.BroadcastNotificationAsync("Test Broadcast", "Clinic announcement test");
                ClinicMessage b1 = await WaitMessageAsync(c1Messages, m => m.Type == ClinicMessageTypes.ClinicNotification && m.Message.Contains("Clinic announcement"), 3000);
                ClinicMessage b2 = await WaitMessageAsync(c2Messages, m => m.Type == ClinicMessageTypes.ClinicNotification && m.Message.Contains("Clinic announcement"), 3000);
                Assert(b1 != null && b2 != null, "Server broadcast should reach both clients.");

                // Disconnect Client 1 -> Client 2 must continue working normally.
                await client1.DisconnectAsync();
                await WaitUntilAsync(() => server.ConnectedClientCount == 1, 3000,
                    "Server should report 1 connected client after Client 1 disconnects.");

                await client2.SendAsync(ClinicMessage.Create(ClinicMessageTypes.ClinicMessage, "Desk-2"));
                // Wait: empty message should be rejected with ERROR, non-empty should ack!
                ClinicMessage err = await WaitMessageAsync(c2Messages, m => m.Type == ClinicMessageTypes.Error, 3000);
                Assert(err != null, "Empty ClinicMessage should return ERROR.");

                ClinicMessage validMsg = ClinicMessage.Create(ClinicMessageTypes.ClinicMessage, "Desk-2");
                validMsg.Message = "Desk 2 still active";
                await client2.SendAsync(validMsg);
                ClinicMessage msgAck = await WaitMessageAsync(c2Messages, m => m.Type == ClinicMessageTypes.MessageAck, 3000);
                Assert(msgAck != null, "Client 2 should still receive MESSAGE_ACK after Client 1 disconnected.");

                // Stop server -> Client 2 sees disconnect.
                await server.StopAsync();
                await WaitUntilAsync(() => !server.IsRunning && !client2.IsConnected, 3000,
                    "Client 2 should transition to disconnected when server stops.");

                // Restart server and reconnect Client 2.
                server.Start(port);
                await client2.ReconnectAsync("127.0.0.1", port, "Desk-2-Reconnected");
                await WaitUntilAsync(() => server.ConnectedClientCount == 1 && client2.IsConnected, 3000,
                    "Client 2 should reconnect after server restart.");

                await server.StopAsync();
            }

            CleanupTestPatient();
        }

        private static async Task<ClinicMessage> WaitMessageAsync(
            ConcurrentQueue<ClinicMessage> queue, Func<ClinicMessage, bool> predicate, int timeoutMs)
        {
            List<ClinicMessage> unmatched = new List<ClinicMessage>();
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);

            while (DateTime.UtcNow < deadline)
            {
                ClinicMessage item;
                while (queue.TryDequeue(out item))
                {
                    if (predicate(item))
                    {
                        foreach (ClinicMessage other in unmatched)
                        {
                            queue.Enqueue(other);
                        }
                        return item;
                    }
                    unmatched.Add(item);
                }
                await Task.Delay(25);
            }

            foreach (ClinicMessage other in unmatched)
            {
                queue.Enqueue(other);
            }
            return null;
        }

        private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs, string failureMessage)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                if (condition())
                {
                    return;
                }
                await Task.Delay(25);
            }
            Assert(condition(), failureMessage);
        }

        private static void CleanupTestPatient()
        {
            using (SqlConnection connection = SqlClinicStore.CreateConnection())
            {
                connection.Open();
                using (SqlCommand command = new SqlCommand(
                    @"DELETE FROM dbo.Appointment
                      WHERE PatientId IN (SELECT PatientId FROM dbo.Patient WHERE PatientCode = N'P996');
                      DELETE FROM dbo.Patient WHERE PatientCode = N'P996';",
                    connection))
                {
                    command.ExecuteNonQuery();
                }
            }
        }

        private static async Task RunAsync(string name, Func<Task> test)
        {
            try
            {
                await test();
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

        private static void ExpectThrows<TException>(Action action) where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }
            throw new InvalidOperationException("Expected " + typeof(TException).Name + " but none was thrown.");
        }
    }
}
