using Core.Data.Entities;
using Core.Utils;
using Microsoft.Extensions.Logging;
using Service.Services;

namespace Service.Notifications
{
    /// <summary>
    /// ABSTRACTION + INHERITANCE — a notifier that delivers into a person's in-app inbox. Subclasses say who they
    /// deliver to (<see cref="Audience"/>) and what they write for each event (<see cref="Update"/>).
    /// </summary>
    public abstract class InboxNotifier : INotifier
    {
        public abstract string Name { get; }

        /// <summary>"patient" or "doctor" (tblNotification.Audience).</summary>
        protected abstract string Audience { get; }

        /// <summary>"Patient · Ahmed Raza".</summary>
        protected abstract string AudienceName(AppointmentSnapshot a);

        protected virtual string Channel => "App";

        public abstract void Update(AppointmentNews news, ICollection<Notification> deliveries);

        protected Notification Message(AppointmentNews news, string type, string icon, string title, string? body,
            string? channel = null, string? key = null, int? invoiceId = null) => new()
        {
            At = news.At, Type = type, Icon = icon, Title = Cut(title, 200), Body = Cut(body, 300),
            Audience = Audience, AudienceName = AudienceName(news.Appointment), Channel = channel ?? Channel,
            PatientId = news.Appointment.PatientId, DoctorId = news.Appointment.DoctorId, AppointmentId = news.Appointment.Id,
            InvoiceId = invoiceId, Key = key, CreatedOn = news.At, IsActive = true
        };

        /// <summary>"today", "tomorrow" or "on Mon 7 Dec" for a reminder sent by hand.</summary>
        protected static string Day(AppointmentNews news) =>
            news.Appointment.Start.Date == news.At.Date ? "today"
            : news.Appointment.Start.Date == news.At.Date.AddDays(1) ? "tomorrow"
            : "on " + news.Appointment.Start.ToString("ddd d MMM", Fmt.Culture);

        [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(s))]
        private static string? Cut(string? s, int max) => s == null || s.Length <= max ? s : s[..(max - 1)] + "…";
    }

    /// <summary>OBSERVER — patients subscribe through this notifier: booking, confirmation, cancellation, completion with the bill, reschedules, payments and reminders.</summary>
    public sealed class PatientNotifier : InboxNotifier
    {
        public override string Name => "Patients";
        protected override string Audience => NotificationAudience.Patient;
        protected override string AudienceName(AppointmentSnapshot a) => "Patient · " + a.Patient;
        protected override string Channel => "SMS + App";

        public override void Update(AppointmentNews news, ICollection<Notification> deliveries)
        {
            var a = news.Appointment;
            switch (news.Kind)
            {
                case NewsKind.Booked:
                    deliveries.Add(Message(news, NotificationType.Status, "booked", $"Appointment requested with {a.DoctorShort} · {a.When}",
                        $"{a.TypeLabel}{(a.Spec == null ? "" : " · " + a.Spec)} · {a.Where}. You'll get a confirmation shortly."));
                    break;
                case NewsKind.StatusChanged when news.To == AppointmentStatus.Confirmed:
                    deliveries.Add(Message(news, NotificationType.Status, "confirm", $"Appointment confirmed · {a.DoctorShort}, {a.When}",
                        $"{a.Where}. Reminders 1 day and 1 hour before."));
                    break;
                case NewsKind.StatusChanged when news.To == AppointmentStatus.Cancelled:
                    var reason = string.IsNullOrEmpty(a.CancelReason) ? "" : $"Reason: {a.CancelReason.TrimEnd('.')}. ";
                    var refund = news.From is AppointmentStatus.CheckedIn or AppointmentStatus.InConsultation ? " Fee paid at check-in will be refunded." : "";
                    deliveries.Add(Message(news, NotificationType.Status, "cancel", $"{a.Patient}’s {Fmt.Time(a.Start)} appointment cancelled",
                        $"{reason}Slot released for {a.Doctor}.{refund}", "SMS"));
                    break;
                case NewsKind.StatusChanged when news.To == AppointmentStatus.Completed:
                    deliveries.Add(Message(news, NotificationType.Status, "done",
                        news.Bill == null ? "Visit completed" : $"Visit completed · bill {Fmt.Money(news.Bill.Total)} generated",
                        $"{a.Patient} · {a.Doctor}{(a.Spec == null ? "" : $" ({a.Spec})")} {a.TypeLabel.ToLowerInvariant()}.", invoiceId: news.Bill?.Id));
                    break;
                case NewsKind.Rescheduled when news.PreviousStart is DateTime was:
                    deliveries.Add(Message(news, NotificationType.Status, "resched", $"Appointment moved to {a.When}",
                        $"With {a.Doctor} · was {was.ToString("ddd d MMM", Fmt.Culture)}, {Fmt.Time(was)}. {a.Where}."));
                    break;
                case NewsKind.PaymentReceived when news.Bill is { } bill:
                    deliveries.Add(Message(news, NotificationType.Status, "paid",
                        bill.PaidInFull ? $"Payment received · {bill.Number} paid in full" : $"Payment received · {bill.Number}",
                        $"{Fmt.Money(bill.Amount)} by {PaymentMethod.Label(bill.Method).ToLowerInvariant()} · {a.Doctor}, {a.Start.ToString("d MMM", Fmt.Culture)}. Thank you.",
                        invoiceId: bill.Id));
                    break;
                case NewsKind.ReminderHourBefore:
                    deliveries.Add(Message(news, NotificationType.Reminder, "reminder", $"Reminder: Appointment with {a.DoctorShort} at {Fmt.Time(a.Start)} in 1 hour",
                        $"Sent to {a.Patient} · {a.Where}.", key: news.Key));
                    break;
                case NewsKind.ReminderDayBefore:
                    deliveries.Add(Message(news, NotificationType.Reminder, "reminder", $"Reminder: Appointment with {a.DoctorShort} tomorrow at {Fmt.Time(a.Start)}",
                        $"Sent to {a.Patient} · {a.Where}.", key: news.Key));
                    break;
                case NewsKind.ReminderNow:
                    deliveries.Add(Message(news, NotificationType.Reminder, "reminder", $"Reminder: Appointment with {a.DoctorShort} {Day(news)} at {Fmt.Time(a.Start)}",
                        $"Sent to {a.Patient} · {a.Where}.", key: news.Key));
                    break;
            }
        }
    }

    /// <summary>OBSERVER — doctors subscribe through this notifier: new bookings, check-ins, cancellations, No-shows, reschedules and reminders.</summary>
    public sealed class DoctorNotifier : InboxNotifier
    {
        public override string Name => "Doctors";
        protected override string Audience => NotificationAudience.Doctor;
        protected override string AudienceName(AppointmentSnapshot a) => "Doctor · " + a.Doctor;

        public override void Update(AppointmentNews news, ICollection<Notification> deliveries)
        {
            var a = news.Appointment;
            switch (news.Kind)
            {
                case NewsKind.Booked:
                    deliveries.Add(Message(news, NotificationType.Status, "booked", $"New booking: {a.Patient} ({a.TypeLabel}) · {a.When}",
                        $"Booked by {a.ActorName}{(string.IsNullOrEmpty(a.Note) ? "" : " · " + a.Note)}."));
                    break;
                case NewsKind.StatusChanged when news.To == AppointmentStatus.CheckedIn:
                    deliveries.Add(Message(news, NotificationType.Status, "checkin", $"{a.Patient} checked in · {AppointmentService.StatusLabel(news.From)} → Checked-in",
                        $"Added to {a.Doctor}’s queue{(a.QueueNumber is int q ? $" at position {q}" : "")} · by {a.ActorName}."));
                    break;
                case NewsKind.StatusChanged when news.To == AppointmentStatus.Cancelled:
                    var reason = string.IsNullOrEmpty(a.CancelReason) ? "" : $"Reason: {a.CancelReason.TrimEnd('.')}. ";
                    deliveries.Add(Message(news, NotificationType.Status, "cancel", $"{a.Patient}’s {Fmt.Time(a.Start)} appointment cancelled",
                        $"{reason}{a.When} · by {a.ActorName}."));
                    break;
                case NewsKind.StatusChanged when news.To == AppointmentStatus.NoShow:
                    deliveries.Add(Message(news, NotificationType.Status, "noshow", $"{a.Patient} marked No-show",
                        news.From == AppointmentStatus.CheckedIn
                            ? $"{Fmt.Time(a.Start)} {a.TypeLabel.ToLowerInvariant()} with {a.Doctor} · called, but the patient had left."
                            : $"{Fmt.Time(a.Start)} {a.TypeLabel.ToLowerInvariant()} with {a.Doctor} · 15 min grace period passed."));
                    break;
                case NewsKind.Rescheduled when news.PreviousStart is DateTime was:
                    deliveries.Add(Message(news, NotificationType.Status, "resched", $"{a.Patient} moved to {a.When}",
                        $"Was {was.ToString("ddd d MMM", Fmt.Culture)}, {Fmt.Time(was)} · by {a.ActorName}."));
                    break;
                case NewsKind.ReminderHourBefore:
                    deliveries.Add(Message(news, NotificationType.Reminder, "reminder", $"Reminder: {a.Patient} ({a.TypeLabel}) at {Fmt.Time(a.Start)} in 1 hour",
                        $"{(string.IsNullOrEmpty(a.Note) ? "No booking note" : a.Note)}. {(news.BookedAfter == 0 ? "Last booking of the day." : $"{news.BookedAfter} more booked after {Fmt.Time(a.Start)}.")}",
                        key: news.Key == null ? null : news.Key + ":d"));
                    break;
                case NewsKind.ReminderNow:
                    deliveries.Add(Message(news, NotificationType.Reminder, "reminder", $"Reminder: {a.Patient} ({a.TypeLabel}) {Day(news)} at {Fmt.Time(a.Start)}",
                        string.IsNullOrEmpty(a.Note) ? "No booking note." : a.Note + ".", key: news.Key == null ? null : news.Key + ":d"));
                    break;
            }
        }
    }

    /// <summary>
    /// OBSERVER — writes every appointment event to the application log (the console when running), e.g.
    /// <c>[AIMS] Reminder → Ahmed Raza and Dr. Ayesha Khan · APT-2417 · Mon 7 Dec, 4:30 PM</c>.
    /// </summary>
    public sealed class ConsoleLogNotifier(ILogger<ConsoleLogNotifier> logger) : INotifier
    {
        public string Name => "Console log";

        public void Update(AppointmentNews news, ICollection<Notification> deliveries)
        {
            var a = news.Appointment;
            var what = news.Kind switch
            {
                NewsKind.Booked => $"Booked → {a.Patient} and {a.Doctor}",
                NewsKind.StatusChanged => $"{AppointmentService.StatusLabel(news.From)} → {AppointmentService.StatusLabel(news.To)} → {a.Patient} and {a.Doctor}",
                NewsKind.Rescheduled => $"Rescheduled → {a.Patient} and {a.Doctor}",
                NewsKind.PaymentReceived => $"Payment {Fmt.Money(news.Bill?.Amount ?? 0)} → {a.Patient}",
                NewsKind.ReminderDayBefore => $"Reminder (day before) → {a.Patient}",
                _ => $"Reminder → {a.Patient} and {a.Doctor}"
            };
            logger.LogInformation("[{Brand}] {What} · {Code} · {When}", Brand.Short, what, a.Code, a.When);
        }
    }
}
