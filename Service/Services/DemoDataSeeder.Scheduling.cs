using Core.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Service.Services
{
    public partial class DemoDataSeeder
    {
        // Weekly hours per doctor (day 1 = Monday … 6 = Saturday; hours are 24-hour starts).
        private static readonly int[] Morning = [9, 10, 11, 12];
        private static readonly int[] Evening = [15, 16, 17, 18, 19];

        private static readonly Dictionary<string, (int[] Days, int[] Hours)[]> SeedHours = new()
        {
            ["ayesha.khan"] = [([1, 2, 3, 4, 5], Evening), ([2, 4, 6], Morning)],
            ["fatima.malik"] = [([1, 2, 3, 4, 5, 6], Morning), ([1, 3], [17, 18, 19])],
            ["usman.tariq"] = [([1, 2, 3, 4, 5, 6], Morning), ([1, 2, 3, 4, 5], [15, 16, 17])],
            ["bilal.hussain"] = [([1, 2, 3, 4, 5, 6], Morning), ([1, 2, 3, 4, 5, 6], Evening)],
            ["hamza.sheikh"] = [([1, 2, 3, 4, 5, 6], Morning), ([1, 2, 3, 4, 5, 6], [15])],
            ["sana.iqbal"] = [([1, 3, 5], [15, 16, 17, 18])],
            ["owais.qureshi"] = [([2, 4, 6], [17, 18, 19])]
        };

        private static readonly string[] VisitReasons =
        [
            "Fever and cough for 3 days", "BP review", "Chest pain on exertion", "Follow-up of lab results", "Back pain",
            "Routine check-up", "Sugar level review", "Knee pain after fall", "Skin rash", "Headache and dizziness",
            "Antenatal visit", "Vaccination", "Shortness of breath", "Stomach ache", "Medication review"
        ];

        private static readonly string[] CancelReasons = ["Patient request", "Doctor unavailable", "Duplicate booking", "Patient request"];

        private async Task SeedSchedulingAsync()
        {
            var doctors = await _db.Doctor
                .Where(d => d.DeletedOn == null && d.UserId != null)
                .Join(_db.Users, d => d.UserId, u => u.Id, (d, u) => new { Doctor = d, u.UserName })
                .ToListAsync();
            if (doctors.Count == 0) return;

            if (!await _db.DoctorSchedule.AnyAsync())
            {
                foreach (var d in doctors)
                {
                    if (d.UserName == null || !SeedHours.TryGetValue(d.UserName, out var blocks)) continue;
                    foreach (var (days, hours) in blocks)
                        foreach (var day in days)
                            foreach (var hour in hours)
                                _db.DoctorSchedule.Add(new DoctorSchedule { DoctorId = d.Doctor.Id, Day = day, Hour = hour });
                }
                await _db.SaveChangesAsync();
                _logger.LogInformation("Seeded doctor schedules.");
            }

            if (await _db.Appointment.AnyAsync()) return;

            var now = DateTime.Now;
            var today = now.Date;
            var schedule = (await _db.DoctorSchedule.ToListAsync()).GroupBy(s => s.DoctorId)
                .ToDictionary(g => g.Key, g => g.Select(s => (s.Day, s.Hour)).ToHashSet());
            var specs = await _db.DoctorSpecialization.Where(x => x.IsPrimary).Include(x => x.Specialization)
                .ToDictionaryAsync(x => x.DoctorId, x => x.Specialization!.Name);
            var patients = await _db.Patient.Where(p => p.DeletedOn == null).OrderBy(p => p.Id).Select(p => new { p.Id, p.FullName, p.Sex, p.DateOfBirth }).ToListAsync();
            if (patients.Count == 0) return;
            var designPatients = patients.Take(10).ToList();
            var busy = new HashSet<(int PatientId, DateTime Start)>();
            var list = new List<Appointment>();

            string Reception() => _rng.NextDouble() < 0.6 ? "Rabia Saleem · Reception" : "Asma Javed · Counter 2";

            // The two appointments the design walks through, if their times are still ahead today.
            var ayesha = doctors.FirstOrDefault(d => d.UserName == "ayesha.khan")?.Doctor;
            var ahmed = patients.FirstOrDefault(p => p.FullName == "Ahmed Raza");
            var imran = patients.FirstOrDefault(p => p.FullName == "Imran Siddiqui");

            foreach (var entry in doctors)
            {
                var doc = entry.Doctor;
                if (!schedule.TryGetValue(doc.Id, out var hours) || entry.UserName == "owais.qureshi") continue;
                var step = doc.SlotMinutes is 15 or 20 or 30 ? doc.SlotMinutes : 30;
                var spec = specs.GetValueOrDefault(doc.Id) ?? "";
                var docActor = $"{doc.FullName} · {spec}";
                var busyFactor = step == 15 ? 0.6 : 1.0;
                var inConsultation = false;
                // Keep pairings believable: gynecology sees women, pediatrics sees children, others see adults.
                var child = today.AddYears(-16);
                bool Fits(DateTime? dob, string sex) => spec switch
                {
                    "Gynecology" or "Obstetrics" => sex == "F" && (dob == null || dob < child),
                    "Pediatrics" => dob != null && dob >= child,
                    _ => dob == null || dob < child
                };
                var docDesign = designPatients.Where(x => Fits(x.DateOfBirth, x.Sex)).ToList();
                var docAll = patients.Where(x => Fits(x.DateOfBirth, x.Sex)).ToList();
                if (docAll.Count == 0) docAll = patients;
                if (docDesign.Count == 0) docDesign = docAll;

                for (var date = today.AddDays(-70); date <= today.AddDays(6); date = date.AddDays(1))
                {
                    if (date.DayOfWeek == DayOfWeek.Sunday) continue;
                    if (doc.IsOnLeave && date >= today.AddDays(-3)) continue;
                    var day = (int)date.DayOfWeek;
                    var ahead = (date - today).Days;
                    var p = (ahead < 0 ? 0.2 : ahead == 0 ? 0.55 : Math.Max(0.12, 0.45 - 0.05 * ahead)) * busyFactor;

                    foreach (var hour in ClinicHours.Hours.Where(h => hours.Contains((day, h))))
                    {
                        for (var m = 0; m < 60; m += step)
                        {
                            var start = date.AddHours(hour).AddMinutes(m);
                            var end = start.AddMinutes(step);

                            int patientId;
                            var forced = false;
                            if (doc == ayesha && date == today && start > now && hour == 16 && m == 30 && ahmed != null) { patientId = ahmed.Id; forced = true; }
                            else if (doc == ayesha && date == today && start > now && hour == 17 && m == 0 && imran != null) { patientId = imran.Id; forced = true; }
                            else
                            {
                                if (_rng.NextDouble() >= p) continue;
                                var pick = _rng.NextDouble() < 0.4 ? docDesign[_rng.Next(docDesign.Count)] : docAll[_rng.Next(docAll.Count)];
                                patientId = pick.Id;
                            }
                            if (!busy.Add((patientId, start))) continue;

                            var type = _rng.NextDouble() switch { < 0.72 => AppointmentType.Opd, < 0.9 => AppointmentType.FollowUp, _ => AppointmentType.Emergency };
                            if (type == AppointmentType.Emergency && doc.FeeEmergency == null) type = AppointmentType.Opd;
                            if (forced) type = AppointmentType.Opd;
                            var fee = type switch { AppointmentType.Emergency => doc.FeeEmergency!.Value, AppointmentType.FollowUp => doc.FeeFollowUp, _ => doc.FeeOpd };

                            var portal = !forced && _rng.NextDouble() < 0.15;
                            var created = start.AddDays(-_rng.Next(0, 9)).Date.AddHours(9).AddMinutes(_rng.Next(0, 480));
                            if (created > now) created = now.AddMinutes(-_rng.Next(30, 300));
                            if (created > start) created = start.AddHours(-2);

                            var a = new Appointment
                            {
                                PatientId = patientId,
                                DoctorId = doc.Id,
                                Start = start,
                                End = end,
                                Type = type,
                                Fee = fee,
                                Note = _rng.NextDouble() < 0.55 ? VisitReasons[_rng.Next(VisitReasons.Length)] : null,
                                Source = portal ? "portal" : "desk",
                                RemindHourBefore = true,
                                RemindDayBefore = created.Date < start.Date,
                                CreatedOn = created,
                                IsActive = true
                            };
                            var patientName = patients.First(x => x.Id == patientId).FullName;
                            a.Events.Add(new AppointmentEvent
                            {
                                At = created,
                                ToStatus = AppointmentStatus.Requested,
                                Title = "Requested",
                                Actor = portal ? $"{patientName} · Patient portal" : Reception(),
                                Note = $"{(portal ? "Requested from the patient portal" : "Booked at front desk")} · {AppointmentType.Label(type)} · {doc.FullName} · {start:h:mm tt}"
                            });

                            // Decide how far this appointment got.
                            string status;
                            var r = _rng.NextDouble();
                            if (forced) status = patientId == ahmed?.Id ? AppointmentStatus.Requested : AppointmentStatus.CheckedIn;
                            else if (end <= now) status = r < 0.82 ? AppointmentStatus.Completed : r < 0.89 ? AppointmentStatus.NoShow : AppointmentStatus.Cancelled;
                            else if (start <= now) status = inConsultation ? AppointmentStatus.CheckedIn : AppointmentStatus.InConsultation;
                            else if (date == today && start <= now.AddMinutes(90)) status = r < 0.4 ? AppointmentStatus.CheckedIn : AppointmentStatus.Confirmed;
                            else status = r < 0.6 ? AppointmentStatus.Confirmed : r < 0.95 ? AppointmentStatus.Requested : AppointmentStatus.Cancelled;
                            if (status == AppointmentStatus.InConsultation) inConsultation = true;

                            if (status is AppointmentStatus.Cancelled)
                            {
                                a.CancelledAt = Clamp(created.AddHours(_rng.Next(1, 30)), created, start.AddMinutes(-10), now);
                                a.CancelReason = CancelReasons[_rng.Next(CancelReasons.Length)];
                                a.Events.Add(new AppointmentEvent { At = a.CancelledAt.Value, ToStatus = status, Title = "Cancelled", Actor = Reception(), Note = $"Reason: {a.CancelReason} · slot released" });
                            }
                            else if (status != AppointmentStatus.Requested)
                            {
                                a.ConfirmedAt = Clamp(created.AddMinutes(_rng.Next(5, 240)), created, start.AddMinutes(-30), now);
                                a.Events.Add(new AppointmentEvent { At = a.ConfirmedAt.Value, ToStatus = AppointmentStatus.Confirmed, Title = "Confirmed", Actor = Reception(), Note = "Confirmed with patient by phone · reminders scheduled" });

                                if (status == AppointmentStatus.NoShow)
                                {
                                    var at = start.AddMinutes(15);
                                    a.Events.Add(new AppointmentEvent { At = at, ToStatus = status, Title = "No-show", Actor = Reception(), Note = "15-minute grace period passed · patient did not arrive" });
                                }
                                else if (status != AppointmentStatus.Confirmed)
                                {
                                    a.CheckedInAt = Clamp(start.AddMinutes(-_rng.Next(5, 30)), a.ConfirmedAt.Value, start.AddMinutes(10), now);
                                    a.Events.Add(new AppointmentEvent { At = a.CheckedInAt.Value, ToStatus = AppointmentStatus.CheckedIn, Title = "Checked-in", Actor = Reception(), Note = $"Arrived at front desk · fee PKR {fee:#,0} collected" });
                                    if (status is AppointmentStatus.InConsultation or AppointmentStatus.Completed)
                                    {
                                        a.ConsultStartedAt = Clamp(start.AddMinutes(_rng.Next(0, 8)), a.CheckedInAt.Value, end, now);
                                        a.Events.Add(new AppointmentEvent { At = a.ConsultStartedAt.Value, ToStatus = AppointmentStatus.InConsultation, Title = "In consultation", Actor = docActor, Note = "Called in from the queue" });
                                    }
                                    if (status == AppointmentStatus.Completed)
                                    {
                                        a.CompletedAt = Clamp(a.ConsultStartedAt!.Value.AddMinutes(_rng.Next(8, step + 5)), a.ConsultStartedAt.Value, end.AddMinutes(20), now);
                                        a.Events.Add(new AppointmentEvent { At = a.CompletedAt.Value, ToStatus = AppointmentStatus.Completed, Title = "Completed", Actor = docActor, Note = "Visit notes saved" });
                                    }
                                }
                            }
                            a.Status = status;
                            foreach (var e in a.Events) e.ActorId = null;
                            list.Add(a);
                        }
                    }
                }
            }

            // Running numbers in booking order; queue positions in check-in order per doctor and day.
            var n = 2001;
            foreach (var a in list.OrderBy(x => x.CreatedOn).ThenBy(x => x.Start)) a.Number = n++;
            foreach (var g in list.Where(x => x.CheckedInAt != null).GroupBy(x => (x.DoctorId, x.Start.Date)))
            {
                var q = 1;
                foreach (var a in g.OrderBy(x => x.CheckedInAt)) a.QueueNumber = q++;
            }

            _db.Appointment.AddRange(list);
            await _db.SaveChangesAsync();
            _logger.LogInformation("Seeded {Count} demo appointments.", list.Count);
        }

        private static DateTime Clamp(DateTime value, DateTime min, DateTime max, DateTime now)
        {
            if (max > now) max = now;
            if (value > max) value = max;
            if (value < min) value = min;
            return value;
        }
    }
}
