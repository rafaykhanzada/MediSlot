using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Core.Domain.Factories;
using Core.Domain.People;
using Core.Domain.States;
using Core.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Service.Notifications;

namespace MediSlot.Tests.Modules
{
    /// <summary>
    /// The assignment's OOP pillars (encapsulation, inheritance + polymorphism, abstraction) and design patterns
    /// (Observer, State, Factory), and the demo: book → confirm → remind → check-in → complete, then an illegal move.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class M14_OopAndPatternsTests(MediSlotApp app)
    {
        // ------------------------------------------------------------------ Encapsulation

        [Theory]
        [InlineData("3520212345671", "35202-1234567-1")]
        [InlineData("35202-1234567-1", "35202-1234567-1")]
        [InlineData(" 35202 1234567 1 ", "35202-1234567-1")]
        public void Cnic_accepts_13_digits_and_always_prints_the_standard_format(string input, string expected) =>
            Assert.Equal(expected, Cnic.Parse(input).ToString());

        [Theory]
        [InlineData("")]
        [InlineData("35202-123456-1")]      // 12 digits
        [InlineData("35202-12345A7-1")]     // a letter
        [InlineData("35202/1234567/1")]     // wrong separator
        public void Invalid_cnic_is_refused(string input)
        {
            Assert.False(Cnic.TryParse(input, out var cnic));
            Assert.Null(cnic);
            Assert.Throws<FormatException>(() => Cnic.Parse(input));
        }

        [Theory]
        [InlineData("03001234567")]
        [InlineData("3001234567")]
        [InlineData("923001234567")]
        [InlineData("+92 300 1234567")]
        [InlineData("0300-1234567")]
        public void Mobile_numbers_are_normalised(string input) =>
            Assert.Equal("+92 300 1234567", PhoneNumber.Parse(input).ToString());

        [Theory]
        [InlineData("0211234567")]          // Karachi landline, not a mobile
        [InlineData("0300123456")]          // too short
        [InlineData("0300 12345 67x")]
        public void Invalid_mobile_is_refused(string input) => Assert.False(PhoneNumber.IsValid(input));

        private static DateTime Monday(int hour, int minute) => new DateTime(2026, 12, 7, hour, minute, 0);   // 7 Dec 2026 is a Monday

        [Fact]
        public void Slot_time_accepts_a_slot_on_its_boundary_inside_clinic_hours()
        {
            var slot = SlotTime.Create(Monday(10, 20), 20);
            Assert.Equal(Monday(10, 40), slot.End);
            Assert.True(slot.Overlaps(Monday(10, 30), Monday(10, 50)));
            Assert.False(slot.Overlaps(SlotTime.Create(Monday(10, 40), 20)));
        }

        [Theory]
        [InlineData(13, 0, 20, "outside clinic hours")]     // lunch break
        [InlineData(20, 0, 20, "outside clinic hours")]     // after closing
        [InlineData(10, 10, 20, "slot boundary")]           // not on :00 / :20 / :40
        [InlineData(10, 0, 45, "10, 12, 15, 20, 30 or 60")] // length doesn't divide the hour
        public void Slot_time_refuses_invalid_slots(int hour, int minute, int length, string why)
        {
            Assert.False(SlotTime.TryCreate(Monday(hour, minute), length, out var slot, out var error));
            Assert.Null(slot);
            Assert.Contains(why, error);
        }

        [Fact]
        public void Slot_time_refuses_sunday() =>
            Assert.Throws<ArgumentException>(() => SlotTime.Create(new DateTime(2026, 12, 6, 10, 0, 0), 30));

        // ------------------------------------------------------------------ Inheritance, polymorphism, abstraction

        private static List<Person> People() =>
        [
            new Patient { FullName = "Ahmed Raza" },
            new Doctor { FullName = "Ayesha Khan", Room = "Room 4" },
            UserFactory.CreateStaffMember(UserFactory.CreateAccount(AccountKind.Receptionist, "rabia", "Rabia Saleem", desk: "Counter 2 · East wing"), [ApplicationRole.Receptionist]),
            UserFactory.CreateStaffMember(UserFactory.CreateAccount(AccountKind.Admin, "kashif", "Kashif Mahmood"), [ApplicationRole.Admin])
        ];

        [Fact]
        public void Person_and_staff_are_abstract_and_every_role_inherits_from_person()
        {
            Assert.True(typeof(Person).IsAbstract);
            Assert.True(typeof(Staff).IsAbstract);
            Assert.True(typeof(Patient).IsSubclassOf(typeof(Person)));
            Assert.True(typeof(Doctor).IsSubclassOf(typeof(Staff)));
            Assert.True(typeof(Receptionist).IsSubclassOf(typeof(Staff)));
            Assert.True(typeof(Administrator).IsSubclassOf(typeof(Staff)));
        }

        [Fact]
        public void Overridden_members_give_each_role_its_own_behaviour()
        {
            var people = People();
            Assert.Equal(["Patient", "Doctor", "Receptionist", "Admin"], people.Select(p => p.RoleName));
            Assert.Equal(["Patient · Ahmed Raza", "Doctor · Dr. Ayesha Khan", "Receptionist · Rabia Saleem", "Admin · Kashif Mahmood"],
                people.Select(p => p.AudienceLabel));
            Assert.Equal(["Dr. Ayesha Khan · Room 4", "Rabia Saleem · Counter 2", "Kashif Mahmood · Admin"],
                people.OfType<Staff>().Select(s => s.ActivityName));
        }

        [Theory]
        [InlineData("Patient", AppointmentStatus.Requested, AppointmentStatus.Cancelled, true)]
        [InlineData("Patient", AppointmentStatus.CheckedIn, AppointmentStatus.Cancelled, false)]
        [InlineData("Patient", AppointmentStatus.Requested, AppointmentStatus.Confirmed, false)]
        [InlineData("Doctor", AppointmentStatus.CheckedIn, AppointmentStatus.Completed, true)]
        [InlineData("Doctor", AppointmentStatus.Requested, AppointmentStatus.Confirmed, false)]
        [InlineData("Receptionist", AppointmentStatus.Requested, AppointmentStatus.Confirmed, true)]
        [InlineData("Admin", AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn, true)]
        public void Who_may_change_an_appointment_is_decided_by_the_person(string role, string current, string to, bool allowed)
        {
            var person = People().Single(p => p.RoleName == role);
            Assert.Equal(allowed, person.CanPerform(to, AppointmentStates.For(current)));
        }

        // ------------------------------------------------------------------ State pattern

        [Fact]
        public void Every_status_is_its_own_state_class()
        {
            Assert.IsType<RequestedState>(AppointmentStates.For(AppointmentStatus.Requested));
            Assert.IsType<ConfirmedState>(AppointmentStates.For(AppointmentStatus.Confirmed));
            Assert.IsType<CheckedInState>(AppointmentStates.For(AppointmentStatus.CheckedIn));
            Assert.IsType<InConsultationState>(AppointmentStates.For(AppointmentStatus.InConsultation));
            Assert.IsType<CompletedState>(AppointmentStates.For(AppointmentStatus.Completed));
            Assert.IsType<CancelledState>(AppointmentStates.For(AppointmentStatus.Cancelled));
            Assert.IsType<NoShowState>(AppointmentStates.For(AppointmentStatus.NoShow));
            Assert.All(AppointmentStates.All, s => Assert.True(s.GetType().IsSubclassOf(typeof(AppointmentState))));
        }

        /// <summary>The state diagram in the documentation: exactly these arrows.</summary>
        [Theory]
        [InlineData(AppointmentStatus.Requested, "confirmed,cancelled")]
        [InlineData(AppointmentStatus.Confirmed, "checkedin,cancelled,noshow")]
        [InlineData(AppointmentStatus.CheckedIn, "inconsultation,completed,cancelled,noshow")]
        [InlineData(AppointmentStatus.InConsultation, "completed")]
        [InlineData(AppointmentStatus.Completed, "")]
        [InlineData(AppointmentStatus.Cancelled, "")]
        [InlineData(AppointmentStatus.NoShow, "")]
        public void Each_state_allows_only_its_own_moves(string state, string allowed)
        {
            var s = AppointmentStates.For(state);
            Assert.Equal(allowed, string.Join(",", s.AllowedNext));
            Assert.Equal(allowed == "", s.IsFinal);
        }

        [Fact]
        public void The_happy_path_walks_through_the_states()
        {
            var end = AppointmentStates.Requested.Confirm().CheckIn().StartVisit().Complete();
            Assert.IsType<CompletedState>(end);
        }

        [Fact]
        public void A_cancelled_appointment_cannot_be_completed()
        {
            var ex = Assert.Throws<IllegalTransitionException>(() => AppointmentStates.Cancelled.Complete());
            Assert.Equal("Cannot move a Cancelled appointment to Completed.", ex.Message);
            Assert.IsType<CancelledState>(ex.From);

            var appt = new Appointment { Status = AppointmentStatus.Cancelled };
            Assert.Throws<IllegalTransitionException>(() => appt.MoveTo(AppointmentStatus.Completed));
            Assert.Equal(AppointmentStatus.Cancelled, appt.Status);
        }

        // ------------------------------------------------------------------ Factory pattern

        [Fact]
        public void Appointment_types_come_from_the_factory_and_pick_their_own_fee()
        {
            Assert.IsType<OpdAppointment>(AppointmentFactory.Kind(AppointmentType.Opd));
            Assert.IsType<FollowUpAppointment>(AppointmentFactory.Kind(AppointmentType.FollowUp));
            Assert.IsType<EmergencyAppointment>(AppointmentFactory.Kind(AppointmentType.Emergency));
            Assert.Equal(2000, AppointmentFactory.Kind(AppointmentType.Opd).FeeFrom(2000, 1000, 4000));
            Assert.Equal(1000, AppointmentFactory.Kind(AppointmentType.FollowUp).FeeFrom(2000, 1000, 4000));
            Assert.Null(AppointmentFactory.Kind(AppointmentType.Emergency).FeeFrom(2000, 1000, null));    // no emergency cover
            Assert.False(AppointmentFactory.Kind(AppointmentType.Emergency).BookableOnline);
            Assert.Throws<ArgumentException>(() => AppointmentFactory.Kind("teleport"));
        }

        [Fact]
        public void The_factory_creates_a_requested_appointment_for_a_valid_slot()
        {
            var a = AppointmentFactory.Create(AppointmentFactory.Kind(AppointmentType.FollowUp), 5, 7, SlotTime.Create(Monday(16, 30), 30), 1000, " Review ECG ");
            Assert.Equal(AppointmentStatus.Requested, a.Status);
            Assert.IsType<RequestedState>(a.State);
            Assert.IsType<FollowUpAppointment>(a.Kind);
            Assert.Equal(Monday(17, 0), a.End);
            Assert.Equal("Review ECG", a.Note);
        }

        [Fact]
        public void The_user_factory_gives_each_account_kind_its_defaults()
        {
            var doctor = UserFactory.CreateAccount(AccountKind.Doctor, "sana.ali", "Sana Ali", "sana@aims.edu.pk", "0300 1234567", desk: "ignored");
            Assert.Equal("Dr. Sana Ali", doctor.Name);
            Assert.Equal("+92 300 1234567", doctor.PhoneNumber);
            Assert.Null(doctor.Desk);

            var receptionist = UserFactory.CreateAccount(AccountKind.Receptionist, "asma", "Asma Javed", desk: "Counter 2");
            Assert.Equal("Counter 2", receptionist.Desk);

            var patient = UserFactory.CreateAccount(AccountKind.Patient, "mr-2026-00001", "Hira Nawaz");
            Assert.Equal("mr-2026-00001@" + UserFactory.PatientEmailDomain, patient.Email);
            Assert.True(patient.IsActive);

            Assert.IsType<Administrator>(UserFactory.CreateStaffMember(patient, [ApplicationRole.Admin]));
            Assert.IsType<Receptionist>(UserFactory.CreateStaffMember(patient, [ApplicationRole.Receptionist]));
        }

        /// <summary>"Not with 'new' scattered across the code": appointments and accounts are only created in the factories.</summary>
        private static DirectoryInfo SolutionRoot([CallerFilePath] string thisFile = "")
        {
            var dir = new FileInfo(thisFile).Directory;
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MediSlot.sln"))) dir = dir.Parent;
            return dir ?? throw new InvalidOperationException("MediSlot.sln not found above " + thisFile);
        }

        [Fact]
        public void Appointments_and_users_are_only_created_in_the_factories()
        {
            var root = SolutionRoot();
            var pattern = new Regex(@"\bnew\s+(Appointment|User)\s*(\(|\{|$)", RegexOptions.Multiline);
            var offenders = new[] { "Core", "Repository", "UnitofWork", "Service", "MediSlot" }
                .SelectMany(d => Directory.EnumerateFiles(Path.Combine(root.FullName, d), "*.cs", SearchOption.AllDirectories))
                .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                         && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                         && !f.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}")
                         && !f.Contains($"Domain{Path.DirectorySeparatorChar}Factories"))
                .Where(f => pattern.IsMatch(File.ReadAllText(f)))
                .Select(f => Path.GetRelativePath(root.FullName, f))
                .ToList();
            Assert.Empty(offenders);
            // The scan really looked: the factory itself is the one place that says "new Appointment".
            Assert.Matches(pattern, File.ReadAllText(Path.Combine(root.FullName, "Core", "Domain", "Factories", "AppointmentFactory.cs")));
        }

        // ------------------------------------------------------------------ Observer pattern

        private sealed class Spy : INotifier
        {
            public List<AppointmentNews> Heard { get; } = [];
            public string Name => "Spy";
            public void Update(AppointmentNews news, ICollection<Notification> deliveries) => Heard.Add(news);
        }

        [Fact]
        public void Patients_doctors_and_the_console_log_are_subscribed()
        {
            using var scope = app.Services.CreateScope();
            var publisher = scope.ServiceProvider.GetRequiredService<IAppointmentEventPublisher>();
            Assert.Collection(publisher.Subscribers,
                s => Assert.IsType<PatientNotifier>(s),
                s => Assert.IsType<DoctorNotifier>(s),
                s => Assert.IsType<ConsoleLogNotifier>(s));
        }

        [Fact]
        public async Task Subscribers_hear_every_event_until_they_unsubscribe()
        {
            using var scope = app.Services.CreateScope();
            var publisher = new AppointmentEventPublisher(scope.ServiceProvider.GetRequiredService<UnitofWork.IUnitOfWork>(), NullLogger<AppointmentEventPublisher>.Instance);
            var spy = new Spy();
            publisher.Subscribe(spy);
            var news = new AppointmentNews { Kind = NewsKind.StatusChanged, Appointment = new AppointmentSnapshot { Id = 1 }, From = "requested", To = "confirmed" };
            await publisher.PublishAsync(news);
            Assert.Same(news, Assert.Single(spy.Heard));

            publisher.Unsubscribe(spy);
            await publisher.PublishAsync(news);
            Assert.Single(spy.Heard);
        }

        [Fact]
        public void Patient_and_doctor_notifiers_each_deliver_their_own_reminder()
        {
            var a = new AppointmentSnapshot { Id = 9, Number = 2417, Start = Monday(16, 30), Type = AppointmentType.Opd, Patient = "Ahmed Raza", Doctor = "Dr. Ayesha Khan", PatientId = 1, DoctorId = 2 };
            var news = new AppointmentNews { Kind = NewsKind.ReminderNow, Appointment = a, At = Monday(14, 0) };
            var deliveries = new List<Notification>();
            new PatientNotifier().Update(news, deliveries);
            new DoctorNotifier().Update(news, deliveries);
            Assert.Collection(deliveries,
                n => { Assert.Equal("patient", n.Audience); Assert.Equal("Reminder: Appointment with Dr. Ayesha today at 4:30 PM", n.Title); },
                n => { Assert.Equal("doctor", n.Audience); Assert.Equal("Reminder: Ahmed Raza (OPD) today at 4:30 PM", n.Title); });
        }

        private sealed class ListLogger<T> : ILogger<T>
        {
            public List<string> Lines { get; } = [];
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                Lines.Add(formatter(state, exception));
        }

        [Fact]
        public void The_console_notifier_writes_the_reminder_to_the_log()
        {
            var log = new ListLogger<ConsoleLogNotifier>();
            var a = new AppointmentSnapshot { Number = 2417, Start = Monday(16, 30), Patient = "Ahmed Raza", Doctor = "Dr. Ayesha Khan" };
            new ConsoleLogNotifier(log).Update(new AppointmentNews { Kind = NewsKind.ReminderNow, Appointment = a }, []);
            Assert.Equal("[AIMS] Reminder → Ahmed Raza and Dr. Ayesha Khan · APT-2417 · Mon 7 Dec, 4:30 PM", Assert.Single(log.Lines));
        }

        // ------------------------------------------------------------------ The demo

        [Fact]
        public async Task Demo_book_confirm_remind_check_in_complete_then_an_illegal_move_is_blocked()
        {
            // Book
            var appt = await app.NewAppointmentAsync();
            Assert.Equal(AppointmentStatus.Requested, appt.Status);
            var day = appt.Start.AddMinutes(-90);

            // Confirm
            Assert.True((await app.MoveAsync(appt.Id, AppointmentStatus.Confirmed, day)).Success);

            // Remind (Observer: the patient and the doctor each get a reminder)
            await using (var s = app.Scope())
            {
                var r = await s.Get<INotificationService>().SendReminderNowAsync(appt.Id, day);
                Assert.True(r.Success, r.Message);
                Assert.Equal(2, r.Data);
            }
            await using (var db = app.NewDbContext())
            {
                var reminders = await db.Notification.Where(n => n.AppointmentId == appt.Id && n.Type == NotificationType.Reminder)
                    .Select(n => n.Audience).OrderBy(x => x).ToListAsync();
                Assert.Equal(["doctor", "patient"], reminders);
            }

            // Check in and complete (State: each move goes through the current state)
            Assert.True((await app.MoveAsync(appt.Id, AppointmentStatus.CheckedIn, appt.Start.AddMinutes(-10))).Success);
            Assert.True((await app.MoveAsync(appt.Id, AppointmentStatus.Completed, appt.Start.AddMinutes(15))).Success);
            Assert.Equal(AppointmentStatus.Completed, (await app.AppointmentAsync(appt.Id)).Status);

            // Illegal: a Completed appointment can't be cancelled
            var illegal = await app.MoveAsync(appt.Id, AppointmentStatus.Cancelled, appt.Start.AddMinutes(20), reason: "Patient request");
            Assert.False(illegal.Success);
            Assert.Equal("Cannot cancel a Completed appointment. Allowed transitions from Completed: none.", illegal.Message);
            Assert.Equal(AppointmentStatus.Completed, (await app.AppointmentAsync(appt.Id)).Status);
        }

        [Fact]
        public async Task Reception_sends_a_reminder_from_the_appointment_page()
        {
            var appt = await app.NewAppointmentAsync();
            using var s = await WebSession.StaffAsync(app, "rabia.saleem");
            var page = $"/appointment/details?id={appt.Id}";
            Assert.Contains("Send reminder now", await s.HtmlAsync(page));
            ResponseAssert.Redirects(await s.PostAsync("/appointment/remind", page, ("id", appt.Id.ToString())), page);
            var html = await s.HtmlAsync(page);
            Assert.Contains("<strong class=\"ms-toast__title\">Reminder sent</strong>", html);
        }

        [Fact]
        public async Task Doctors_cannot_send_reminders_by_hand()
        {
            var appt = await app.NewAppointmentAsync("ayesha.khan");
            using var s = await WebSession.StaffAsync(app, "ayesha.khan");
            var page = $"/appointment/details?id={appt.Id}";
            Assert.DoesNotContain("Send reminder now", await s.HtmlAsync(page));
        }

        // ------------------------------------------------------------------ The person hierarchy didn't change the database

        [Fact]
        public async Task The_database_model_has_no_pending_changes()
        {
            await using var db = app.NewDbContext();
            var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot!.Model;
            if (snapshot is IMutableModel mutable) snapshot = mutable.FinalizeModel();
            snapshot = db.GetService<IModelRuntimeInitializer>().Initialize(snapshot);
            var differences = db.GetService<IMigrationsModelDiffer>().GetDifferences(
                snapshot.GetRelationalModel(), db.GetService<IDesignTimeModel>().Model.GetRelationalModel());
            Assert.Empty(differences);
        }
    }
}
