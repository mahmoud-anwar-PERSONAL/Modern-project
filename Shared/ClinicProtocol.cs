using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DentalClinic.Shared.Networking
{
    internal static class ClinicMessageTypes
    {
        public const string Register = "REGISTER";
        public const string RegisterAck = "REGISTER_ACK";

        public const string GetCatalog = "GET_CATALOG";
        public const string CatalogData = "CATALOG_DATA";

        public const string GetAppointments = "GET_APPOINTMENTS";
        public const string AppointmentsData = "APPOINTMENTS_DATA";

        public const string CheckSlot = "CHECK_SLOT";
        public const string SlotResult = "SLOT_RESULT";

        public const string BookRequest = "BOOK_REQUEST";
        public const string RequestReceived = "REQUEST_RECEIVED";
        public const string BookAccepted = "BOOK_ACCEPTED";
        public const string BookRejected = "BOOK_REJECTED";

        public const string UpdateStatus = "UPDATE_STATUS";
        public const string StatusUpdated = "STATUS_UPDATED";

        public const string ClinicMessage = "CLINIC_MESSAGE";
        public const string MessageAck = "MESSAGE_ACK";

        public const string ClinicNotification = "CLINIC_NOTIFICATION";
        public const string Error = "ERROR";
    }

    internal sealed class CatalogEntryDto
    {
        public int Id { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }
        public string Extra { get; set; }
    }

    internal sealed class AppointmentDto
    {
        public int AppointmentId { get; set; }
        public string AppointmentCode { get; set; }
        public int PatientId { get; set; }
        public string PatientName { get; set; }
        public int DoctorId { get; set; }
        public string DoctorName { get; set; }
        public int TreatmentId { get; set; }
        public string TreatmentName { get; set; }
        public string Date { get; set; }
        public string Time { get; set; }
        public string Status { get; set; }
    }

    internal sealed class ClinicMessage
    {
        public string RequestId { get; set; }
        public string Type { get; set; }
        public string Sender { get; set; }
        public string TimestampUtc { get; set; }
        public bool Success { get; set; }
        public string Title { get; set; }
        public string Message { get; set; }

        public int PatientId { get; set; }
        public int DoctorId { get; set; }
        public int TreatmentId { get; set; }
        public string AppointmentCode { get; set; }
        public string Date { get; set; }
        public string Time { get; set; }
        public string Status { get; set; }
        public bool SlotAvailable { get; set; }

        public List<CatalogEntryDto> Patients { get; set; }
        public List<CatalogEntryDto> Doctors { get; set; }
        public List<CatalogEntryDto> Treatments { get; set; }
        public List<AppointmentDto> Appointments { get; set; }

        public static ClinicMessage Create(string type, string sender = null)
        {
            return new ClinicMessage
            {
                RequestId = Guid.NewGuid().ToString("N").Substring(0, 8),
                Type = type,
                Sender = sender ?? "",
                TimestampUtc = DateTime.UtcNow.ToString("O"),
                Success = true
            };
        }
    }

    internal sealed class NetworkLogEventArgs : EventArgs
    {
        public DateTime Timestamp { get; set; }
        public string Category { get; set; }
        public string Message { get; set; }
    }

    internal static class ClinicTcpFraming
    {
        public const int MaxFrameBytes = 2 * 1024 * 1024; // 2 MB safety limit

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        public static async Task SendMessageAsync(
            NetworkStream stream,
            ClinicMessage message,
            SemaphoreSlim writeLock,
            CancellationToken cancellationToken)
        {
            if (stream == null)
            {
                throw new InvalidOperationException("Network stream is not available.");
            }
            if (message == null)
            {
                throw new ArgumentNullException("message");
            }
            if (writeLock == null)
            {
                throw new ArgumentNullException("writeLock");
            }

            string json = JsonSerializer.Serialize(message, JsonOptions);
            byte[] payload = Encoding.UTF8.GetBytes(json);
            if (payload.Length > MaxFrameBytes)
            {
                throw new InvalidDataException("Message exceeds maximum TCP frame size.");
            }

            byte[] frame = new byte[4 + payload.Length];
            int len = payload.Length;
            frame[0] = (byte)((len >> 24) & 0xFF);
            frame[1] = (byte)((len >> 16) & 0xFF);
            frame[2] = (byte)((len >> 8) & 0xFF);
            frame[3] = (byte)(len & 0xFF);
            Buffer.BlockCopy(payload, 0, frame, 4, payload.Length);

            await writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await stream.WriteAsync(frame, 0, frame.Length, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                writeLock.Release();
            }
        }

        public static async Task<ClinicMessage> ReadMessageAsync(
            NetworkStream stream,
            CancellationToken cancellationToken)
        {
            if (stream == null)
            {
                throw new InvalidOperationException("Network stream is not available.");
            }

            byte[] header = new byte[4];
            bool hasHeader = await ReadHeaderAsync(stream, header, cancellationToken).ConfigureAwait(false);
            if (!hasHeader)
            {
                return null; // Clean remote disconnect.
            }

            int payloadLength = (header[0] << 24) | (header[1] << 16) | (header[2] << 8) | header[3];
            if (payloadLength <= 0 || payloadLength > MaxFrameBytes)
            {
                throw new InvalidDataException("Received invalid TCP frame length: " + payloadLength);
            }

            byte[] payload = new byte[payloadLength];
            await ReadExactAsync(stream, payload, payloadLength, cancellationToken).ConfigureAwait(false);

            string json = Encoding.UTF8.GetString(payload, 0, payloadLength);
            ClinicMessage message = JsonSerializer.Deserialize<ClinicMessage>(json, JsonOptions);
            if (message == null)
            {
                throw new InvalidDataException("Received empty or malformed JSON message.");
            }

            return message;
        }

        private static async Task<bool> ReadHeaderAsync(
            NetworkStream stream,
            byte[] header,
            CancellationToken cancellationToken)
        {
            int totalRead = 0;
            while (totalRead < 4)
            {
                int read = await stream.ReadAsync(header, totalRead, 4 - totalRead, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    if (totalRead == 0)
                    {
                        return false;
                    }
                    throw new IOException("Connection closed prematurely while reading message header.");
                }
                totalRead += read;
            }
            return true;
        }

        private static async Task ReadExactAsync(
            NetworkStream stream,
            byte[] buffer,
            int count,
            CancellationToken cancellationToken)
        {
            int totalRead = 0;
            while (totalRead < count)
            {
                int read = await stream.ReadAsync(buffer, totalRead, count - totalRead, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    throw new IOException("Connection closed prematurely while reading message payload.");
                }
                totalRead += read;
            }
        }
    }
}
