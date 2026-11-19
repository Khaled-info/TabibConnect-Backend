namespace TabibConnect.Api.Models
{
    public class LoginRequest
    {
        public string Phone { get; set; }
        public string Password { get; set; }
    }

    public class RegisterRequest
    {
        public string FullName { get; set; }
        public string Phone { get; set; }
        public string Password { get; set; }
        public string Role { get; set; }
        public string Governorate { get; set; }
        public string Delegation { get; set; }
        public string Gender { get; set; }
        public string BirthDate { get; set; }
        public string SpecialtyName { get; set; }
        public string OrderNumber { get; set; }
    }

    public class BookRequest
    {
        public string PatientId { get; set; }
        public string PatientName { get; set; }
        public string DoctorId { get; set; }
        public string DoctorName { get; set; }
        public string SpecialtyName { get; set; }
        public string Date { get; set; }
        public string TimeSlot { get; set; }
        public string Motif { get; set; }
        public string Beneficiary { get; set; }
        public int? PriceDt { get; set; }
        public string PaymentMethod { get; set; }
    }

    public class AddRelativeRequest
    {
        public string PatientId { get; set; }
        public string Name { get; set; }
        public string Relation { get; set; }
    }

    public class AddHealthMetricRequest
    {
        public string PatientId { get; set; }
        public string MetricType { get; set; }
        public float MetricValue { get; set; }
        public float? SecondaryValue { get; set; }
        public string RecordedDate { get; set; }
        public string Notes { get; set; }
        public string DiseaseName { get; set; }
    }

    public class UpdateDoctorRequest
    {
        public string DoctorId { get; set; }
        public string UserId { get; set; }
        public int PriceDt { get; set; }
        public string Bio { get; set; }
        public bool OffersTeleconsultation { get; set; } = true;
        public bool OffersInPerson { get; set; } = true;
        public string SubscriptionExpiryDate { get; set; } = "02/11/2027";
    }

    public class DoctorScheduleItemRequest
    {
        public string DayNameFr { get; set; }
        public bool IsOpen { get; set; }
        public string StartTime { get; set; }
        public string EndTime { get; set; }
        public int SlotDurationMinutes { get; set; } = 30;
    }

    public class SaveDoctorScheduleRequest
    {
        public string DoctorId { get; set; }
        public System.Collections.Generic.List<DoctorScheduleItemRequest> Schedules { get; set; }
    }

    public class AddVacationRequest
    {
        public string DoctorId { get; set; }
        public string VacationDate { get; set; }
        public string Reason { get; set; }
    }

    public class DeleteVacationRequest
    {
        public string VacationId { get; set; }
    }

    public class UpdateAppointmentStatusRequest
    {
        public string AppointmentId { get; set; }
        public string Status { get; set; }
        public string Date { get; set; }
        public string TimeSlot { get; set; }
        public string Reason { get; set; }
    }

    public class MarkNotificationReadRequest
    {
        public string NotificationId { get; set; }
        public string UserId { get; set; }
        public bool MarkAll { get; set; }
    }

    public class DeleteNotificationRequest
    {
        public string NotificationId { get; set; }
        public string UserId { get; set; }
        public bool ClearAll { get; set; }
    }

    public class SendChatMessageRequest
    {
        public string SenderId { get; set; }
        public string SenderName { get; set; }
        public string ReceiverId { get; set; }
        public string ReceiverName { get; set; }
        public bool IsDoctor { get; set; }
        public string Text { get; set; }
        public string Timestamp { get; set; }
    }

    public class MarkChatReadRequest
    {
        public string UserId { get; set; }
        public string PartnerId { get; set; }
    }

    public class AddMedicalDocumentRequest
    {
        public string PatientId { get; set; }
        public string Title { get; set; }
        public string Category { get; set; }
        public string DateAdded { get; set; }
        public string FileSize { get; set; }
        public string FileUrl { get; set; }
        public string Notes { get; set; }
    }

    public class ShareDocumentRequest
    {
        public string DocumentId { get; set; }
        public string DoctorId { get; set; }
        public string DoctorName { get; set; }
        public int Days { get; set; } = 7;
        public string Title { get; set; }
        public string Category { get; set; }
        public string Notes { get; set; }
        public string PatientId { get; set; }
    }

    public class UpdateDocumentRemarkRequest
    {
        public string ShareId { get; set; }
        public string DocumentId { get; set; }
        public string DoctorRemark { get; set; }
    }

    public class RevokeDocumentShareRequest
    {
        public string DocumentId { get; set; }
        public string ShareId { get; set; }
    }

    public class SaveConsultationResultRequest
    {
        public string AppointmentId { get; set; }
        public string DoctorId { get; set; }
        public string DoctorName { get; set; }
        public string PatientId { get; set; }
        public string PatientName { get; set; }
        public string SpecialtyName { get; set; }
        public string Diagnosis { get; set; }
        public string Recommendations { get; set; }
        public System.Collections.Generic.List<string> Medications { get; set; }
    }

    public class AttachDocumentRequest
    {
        public string DocumentId { get; set; }
        public string AppointmentId { get; set; }
        public string DoctorId { get; set; }
        public string DoctorName { get; set; }
        public int Days { get; set; } = 30;
    }
}
