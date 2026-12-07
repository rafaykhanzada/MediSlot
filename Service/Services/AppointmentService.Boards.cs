using System.Globalization;
using Core.Data.DTO;
using Core.Data.Entities;
using Core.Utils;
using Microsoft.EntityFrameworkCore;

namespace Service.Services
{
    /// <summary>Calendar (day / week), doctor queue and the reception dashboard.</summary>
    public partial class AppointmentService
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Bar order in the week view: final states first, then upcoming.</summary>
        private static readonly string[] SegmentOrder =
        [
            AppointmentStatus.Completed, AppointmentStatus.InConsultation, AppointmentStatus.CheckedIn,
            AppointmentStatus.Confirmed, AppointmentStatus.Requested, AppointmentStatus.NoShow
        ];

        private sealed record DoctorRow(int Id, string Name, string? Spec, bool OnLeave, bool OnCall, int SlotMinutes, string? Room);

        private async Task<List<DoctorRow>> DoctorRowsAsync(int? onlyDoctorId)
        {
            var q = _unitOfWork.DoctorRepository.Query().Where(d => d.DeletedOn == null && d.IsActive);
            if (onlyDoctorId is int id) q = q.Where(d => d.Id == id);
            return await q.OrderBy(d => d.FullName).Select(d => new DoctorRow(
                d.Id, d.FullName,
                d.Specializations.OrderByDescending(s => s.IsPrimary).Select(s => s.Specialization!.Name).FirstOrDefault(),
                d.IsOnLeave, d.IsOnCall, d.SlotMinutes, d.Room)).ToListAsync();
        }

        private static DateTime OpenDay(DateTime d, int step)
        {
            while (!ClinicHours.IsOpenDay(d)) d = d.AddDays(step);
            return d;
        }

        // ------------------------------------------------------------------ Calendar

        public async Task<CalendarVM> Calendar(DateTime? date, string? view, int? onlyDoctorId, DateTime now)
        {
            var vm = new CalendarVM { View = view == "week" ? "week" : "day", Today = now.Date, Mine = onlyDoctorId != null };
            var day = OpenDay((date ?? now).Date, 1);
            vm.Date = day;
            var doctors = await DoctorRowsAsync(onlyDoctorId);
            var ids = doctors.Select(d => d.Id).ToList();

            if (vm.View == "day")
            {
                vm.Prev = OpenDay(day.AddDays(-1), -1);
                vm.Next = OpenDay(day.AddDays(1), 1);
                vm.RangeLabel = day.ToString("dddd, d MMMM yyyy", Inv) + " · 9 AM–8 PM";
                var firstHour = ClinicHours.Hours[0];
                var hourCount = ClinicHours.Close - firstHour;
                vm.Rows = Enumerable.Range(firstHour, hourCount).Select(h => day.AddHours(h).ToString("h tt", Inv)).ToList();
                if (day == now.Date && now.Hour >= firstHour && now.Hour < ClinicHours.Close)
                {
                    vm.NowRow = now.Hour - firstHour;
                    vm.NowMinute = now.Minute / 5 * 5;
                }

                var weekday = ClinicHours.DayOf(day);
                var hours = await _unitOfWork.DoctorScheduleRepository.Query()
                    .Where(s => ids.Contains(s.DoctorId) && s.Day == weekday).Select(s => new { s.DoctorId, s.Hour }).ToListAsync();
                var appts = await Live.Where(a => ids.Contains(a.DoctorId) && a.Start >= day && a.Start < day.AddDays(1))
                    .Select(a => new { a.Id, a.DoctorId, a.Start, a.End, a.Status, a.Type, Patient = a.Patient!.FullName })
                    .ToListAsync();

                foreach (var d in doctors)
                {
                    var open = hours.Where(h => h.DoctorId == d.Id).Select(h => h.Hour).ToHashSet();
                    var col = new CalendarColumnVM
                    {
                        DoctorId = d.Id,
                        Name = d.Name,
                        Spec = d.Spec,
                        Initials = Fmt.Initials(d.Name),
                        Avatar = Fmt.Avatar(d.Id)
                    };
                    // Hatched runs: on leave (whole day), lunch break, hours outside the doctor's schedule.
                    string? Label(int h) => d.OnLeave && day >= now.Date ? "On leave"
                        : h >= ClinicHours.BreakStart && h < ClinicHours.BreakEnd ? "Break"
                        : open.Contains(h) ? null : "Off duty";
                    for (var i = 0; i < hourCount;)
                    {
                        var label = Label(firstHour + i);
                        if (label == null) { i++; continue; }
                        var span = 1;
                        while (i + span < hourCount && Label(firstHour + i + span) == label) span++;
                        col.Off.Add((i, span, label));
                        i += span;
                    }
                    col.Blocks = appts.Where(a => a.DoctorId == d.Id && a.Start.Hour >= firstHour && a.Start.Hour < ClinicHours.Close)
                        .OrderBy(a => a.Status == AppointmentStatus.Cancelled ? 0 : 1).ThenBy(a => a.Start)
                        .Select(a => new CalendarBlockVM
                        {
                            Id = a.Id,
                            Row = a.Start.Hour - firstHour,
                            Minute = a.Start.Minute / 5 * 5,
                            Minutes = Math.Clamp((int)Math.Round((a.End - a.Start).TotalMinutes / 5.0) * 5, 15, 60),
                            Start = a.Start,
                            Status = a.Status,
                            Type = a.Type,
                            Patient = a.Patient
                        }).ToList();
                    col.Count = col.Blocks.Count;
                    vm.Columns.Add(col);
                }
                return vm;
            }

            // Week: Monday–Saturday of the chosen date.
            var monday = day.AddDays(1 - ClinicHours.DayOf(day));
            var days = Enumerable.Range(0, 6).Select(i => monday.AddDays(i)).ToList();
            vm.Prev = monday.AddDays(-7);
            vm.Next = monday.AddDays(7);
            vm.RangeLabel = monday.Month == days[^1].Month
                ? $"{monday.Day} – {days[^1].ToString("d MMMM yyyy", Inv)}"
                : $"{monday.ToString("d MMM", Inv)} – {days[^1].ToString("d MMM yyyy", Inv)}";
            vm.WeekDays = days.Select(d => (d, d.ToString("ddd d", Inv) + (d == now.Date ? " · Today" : ""), d == now.Date)).ToList();

            var schedule = await _unitOfWork.DoctorScheduleRepository.Query()
                .Where(s => ids.Contains(s.DoctorId)).Select(s => new { s.DoctorId, s.Day, s.Hour }).ToListAsync();
            var weekAppts = await Live.Where(a => ids.Contains(a.DoctorId) && a.Start >= monday && a.Start < monday.AddDays(6) && a.Status != AppointmentStatus.Cancelled)
                .Select(a => new { a.DoctorId, a.Start, a.Status }).ToListAsync();

            foreach (var d in doctors)
            {
                var row = new CalendarWeekRowVM { DoctorId = d.Id, Name = d.Name, Spec = d.Spec };
                foreach (var date2 in days)
                {
                    var dayHours = schedule.Where(s => s.DoctorId == d.Id && s.Day == ClinicHours.DayOf(date2)).Select(s => s.Hour).ToList();
                    var cell = new CalendarWeekCellVM { Date = date2 };
                    if (d.OnLeave && date2 >= now.Date) cell.OffLabel = "On leave";
                    else if (dayHours.Count == 0) cell.OffLabel = "Off";
                    else
                    {
                        var list = weekAppts.Where(a => a.DoctorId == d.Id && a.Start.Date == date2).ToList();
                        var taken = list.Select(a => a.Start).ToHashSet();
                        var step = d.SlotMinutes is 15 or 20 or 30 ? d.SlotMinutes : 30;
                        cell.Free = dayHours.SelectMany(h => Enumerable.Range(0, 60 / step).Select(k => date2.AddHours(h).AddMinutes(k * step)))
                            .Count(s => s > now && !taken.Contains(s));
                        cell.Total = list.Count;
                        cell.Segments = list.OrderBy(a => Array.IndexOf(SegmentOrder, a.Status)).Select(a => a.Status).ToList();
                    }
                    row.Cells.Add(cell);
                }
                vm.Week.Add(row);
            }
            return vm;
        }

        // ------------------------------------------------------------------ Doctor queue

        public async Task<QueueVM?> Queue(int doctorId, DateTime now)
        {
            var doctor = (await DoctorRowsAsync(doctorId)).FirstOrDefault();
            if (doctor == null) return null;
            var today = now.Date;
            var items = await Live.Where(a => a.DoctorId == doctorId && a.Start >= today && a.Start < today.AddDays(1))
                .Select(a => new QueueItemVM
                {
                    Id = a.Id,
                    PatientId = a.PatientId,
                    Name = a.Patient!.FullName,
                    Type = a.Type,
                    Status = a.Status,
                    Start = a.Start,
                    CheckedInAt = a.CheckedInAt,
                    StartedAt = a.ConsultStartedAt,
                    EndedAt = a.CompletedAt ?? a.CancelledAt,
                    Sex = a.Patient.Sex,
                    Note = a.Note,
                    RowVersion = Convert.ToBase64String(a.RowVersion),
                    DateOfBirth = a.Patient.DateOfBirth
                }).ToListAsync();

            var noShowTimes = await _unitOfWork.AppointmentEventRepository.Query()
                .Where(e => e.ToStatus == AppointmentStatus.NoShow && e.Appointment!.DoctorId == doctorId && e.Appointment.Start >= today && e.Appointment.Start < today.AddDays(1))
                .Select(e => new { e.AppointmentId, e.At }).ToListAsync();
            foreach (var n in noShowTimes)
            {
                var item = items.FirstOrDefault(i => i.Id == n.AppointmentId);
                if (item != null) item.EndedAt = n.At;
            }

            return new QueueVM
            {
                Now = now,
                DoctorId = doctor.Id,
                DoctorName = doctor.Name,
                Room = doctor.Room,
                Current = items.Where(i => i.Status == AppointmentStatus.InConsultation).OrderByDescending(i => i.StartedAt).FirstOrDefault(),
                Waiting = items.Where(i => i.Status == AppointmentStatus.CheckedIn)
                    .OrderBy(i => i.Type == AppointmentType.Emergency ? 0 : 1).ThenBy(i => i.Start).ToList(),
                Seen = items.Count(i => i.Status == AppointmentStatus.Completed),
                StillBooked = items.Count(i => i.Status is AppointmentStatus.Requested or AppointmentStatus.Confirmed),
                NextBooked = items.Where(i => (i.Status is AppointmentStatus.Requested or AppointmentStatus.Confirmed) && i.Start >= now)
                    .OrderBy(i => i.Start).FirstOrDefault(),
                Earlier = items.Where(i => i.Status is AppointmentStatus.Completed or AppointmentStatus.NoShow)
                    .OrderByDescending(i => i.EndedAt ?? i.Start).ToList()
            };
        }

        public async Task<int> WaitingCount(int doctorId, DateTime now)
        {
            var today = now.Date;
            return await Live.CountAsync(a => a.DoctorId == doctorId && a.Start >= today && a.Start < today.AddDays(1) && a.Status == AppointmentStatus.CheckedIn);
        }

        // ------------------------------------------------------------------ Dashboard

        public async Task<DashboardVM> Dashboard(string? filter, DateTime now)
        {
            var today = now.Date;
            var vm = new DashboardVM { Now = now };
            var todayQ = Live.Where(a => a.Start >= today && a.Start < today.AddDays(1));
            var all = await Summaries(todayQ).OrderBy(a => a.Start).ToListAsync();
            var live = all.Where(a => a.Status != AppointmentStatus.Cancelled).ToList();

            vm.Total = live.Count;
            vm.Done = live.Count(a => a.Status is AppointmentStatus.Completed or AppointmentStatus.NoShow);
            var waiting = live.Where(a => a.Status == AppointmentStatus.CheckedIn && a.CheckedInAt != null).OrderBy(a => a.CheckedInAt).ToList();
            vm.Waiting = waiting.Count;
            if (waiting.Count > 0)
                vm.LongestWait = $"Longest wait {Math.Max(0, (int)(now - waiting[0].CheckedInAt!.Value).TotalMinutes)} min ({waiting[0].PatientName})";
            var pending = Live.Where(a => a.Status == AppointmentStatus.Requested && a.End > now);
            vm.Pending = await pending.CountAsync();
            vm.OldestRequest = await pending.OrderBy(a => a.CreatedOn).Select(a => (DateTime?)a.CreatedOn).FirstOrDefaultAsync();
            var noShows = live.Where(a => a.Status == AppointmentStatus.NoShow).ToList();
            vm.NoShows = noShows.Count;
            vm.NoShowNames = noShows.Select(a => a.PatientName).Take(2).ToList();

            // The live table shows a window around now (the clinic's next few hours); outside hours, the whole day.
            var window = all.Where(a => a.Start >= now.AddMinutes(-60) && a.Start <= now.AddMinutes(150)).ToList();
            var rows = window.Count > 0 ? window : all;
            vm.Counts = new Dictionary<string, int>
            {
                ["all"] = rows.Count,
                [AppointmentStatus.Requested] = rows.Count(r => r.Status == AppointmentStatus.Requested),
                [AppointmentStatus.Confirmed] = rows.Count(r => r.Status == AppointmentStatus.Confirmed),
                [AppointmentStatus.CheckedIn] = rows.Count(r => r.Status is AppointmentStatus.CheckedIn or AppointmentStatus.InConsultation)
            };
            vm.Filter = vm.Counts.ContainsKey(filter ?? "") ? filter! : "all";
            vm.Rows = vm.Filter switch
            {
                "all" => rows,
                AppointmentStatus.CheckedIn => rows.Where(r => r.Status is AppointmentStatus.CheckedIn or AppointmentStatus.InConsultation).ToList(),
                _ => rows.Where(r => r.Status == vm.Filter).ToList()
            };
            vm.WindowLabel = window.Count > 0
                ? $"Showing today's {ShortTime(window[0].Start)}–{ShortTime(window[^1].End)} window"
                : all.Count > 0 ? "Showing all of today's appointments" : "Showing today's appointments";

            var ids = vm.Rows.Select(r => r.Id).ToList();
            var meta = await Live.Where(a => ids.Contains(a.Id)).Select(a => new { a.Id, a.RowVersion }).ToListAsync();
            vm.RowVersions = meta.ToDictionary(m => m.Id, m => Convert.ToBase64String(m.RowVersion));
            var marked = await _unitOfWork.AppointmentEventRepository.Query()
                .Where(e => ids.Contains(e.AppointmentId) && e.ToStatus == AppointmentStatus.NoShow)
                .Select(e => new { e.AppointmentId, e.At }).ToListAsync();
            vm.EndNotes = vm.Rows.ToDictionary(r => r.Id, r => r.Status switch
            {
                AppointmentStatus.CheckedIn => "Waiting for doctor",
                AppointmentStatus.InConsultation => "With doctor",
                AppointmentStatus.Completed => "Visit done",
                AppointmentStatus.Cancelled => "Slot released",
                AppointmentStatus.NoShow => marked.FirstOrDefault(m => m.AppointmentId == r.Id) is { } m ? $"Marked {Fmt.Time(m.At)}" : "No-show",
                _ => string.Empty
            });

            vm.Reminders = await UpcomingRemindersAsync(now);

            var directory = (DoctorDirectoryVM?)(await _doctorService.GetDirectory(null, null)).Data;
            foreach (var d in (directory?.Doctors ?? []).Where(d => d.DutyKind is "duty" or "until" or "call"))
            {
                string free;
                if (d.DutyKind == "call") free = "On call";
                else
                {
                    var n = (await _scheduleService.Slots(d.Id, today, now)).Count(s => s.State == "free");
                    free = n == 0 ? "Fully booked" : n == 1 ? "1 slot left" : $"{n} slots left";
                }
                vm.OnDuty.Add(new DutyDoctorVM
                {
                    Id = d.Id,
                    Name = d.FullName,
                    Spec = string.Join(" · ", new[] { d.PrimarySpecialization, d.Room }.Where(s => !string.IsNullOrEmpty(s))),
                    Initials = Fmt.Initials(d.FullName),
                    Avatar = Fmt.Avatar(d.Id),
                    Free = free
                });
            }
            return vm;
        }

        private static string ShortTime(DateTime t) => t.Minute == 0 ? t.ToString("h tt", Inv) : t.ToString("h:mm tt", Inv);

        /// <summary>
        /// Reminders computed from confirmed appointments: 1-hour reminders due in the next two hours,
        /// the day-before batch for tomorrow (6 PM), and those delivered in the last hour.
        /// </summary>
        private async Task<List<DashboardReminderVM>> UpcomingRemindersAsync(DateTime now)
        {
            var list = new List<DashboardReminderVM>();
            var soon = await Live.Where(a => a.Status == AppointmentStatus.Confirmed && a.RemindHourBefore
                                             && a.Start > now.AddMinutes(60) && a.Start <= now.AddMinutes(180))
                .OrderBy(a => a.Start).Take(3)
                .Select(a => new { a.Start, Patient = a.Patient!.FullName, Doctor = a.Doctor!.FullName }).ToListAsync();
            foreach (var a in soon)
            {
                var at = a.Start.AddHours(-1);
                var mins = (int)Math.Ceiling((at - now).TotalMinutes);
                list.Add(new DashboardReminderVM
                {
                    Title = $"{a.Patient} — {a.Doctor} at {Fmt.Time(a.Start)}",
                    Meta = $"SMS + app · sends {Fmt.Time(at)} (in {(mins >= 60 ? $"{mins / 60} h {mins % 60} min" : $"{mins} min")})",
                    State = "Scheduled", Icon = "bell", Tone = "confirmed"
                });
            }

            var tomorrow = OpenDay(now.Date.AddDays(1), 1);
            var batchAt = tomorrow.AddDays(-1).AddHours(18);
            var tomorrowCount = await Live.CountAsync(a => a.Start >= tomorrow && a.Start < tomorrow.AddDays(1)
                                                           && a.Status == AppointmentStatus.Confirmed && a.RemindDayBefore);
            if (tomorrowCount > 0)
            {
                var label = tomorrow == now.Date.AddDays(1) ? "Tomorrow's" : tomorrow.ToString("dddd's", Inv);
                list.Add(batchAt > now
                    ? new DashboardReminderVM { Title = $"{label} {tomorrowCount} confirmed patients", Meta = $"Day-before SMS batch · {Fmt.Time(batchAt)}", State = "Queued", Icon = "calendar", Tone = "muted" }
                    : new DashboardReminderVM { Title = $"{label} {tomorrowCount} confirmed patients", Meta = $"Day-before SMS batch · sent {Fmt.Time(batchAt)}", State = "Delivered", Icon = "check", Tone = "completed" });
            }

            var sent = await Live.Where(a => a.RemindHourBefore && a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.Requested
                                             && a.Start > now && a.Start <= now.AddMinutes(60))
                .OrderByDescending(a => a.Start).Take(2)
                .Select(a => new { a.Start, Patient = a.Patient!.FullName, Doctor = a.Doctor!.FullName }).ToListAsync();
            foreach (var a in sent)
                list.Add(new DashboardReminderVM
                {
                    Title = $"{a.Patient} — {a.Doctor} at {Fmt.Time(a.Start)}",
                    Meta = $"SMS · sent {Fmt.Time(a.Start.AddHours(-1))}",
                    State = "Delivered", Icon = "check", Tone = "completed"
                });
            return list.Take(4).ToList();
        }
    }
}
