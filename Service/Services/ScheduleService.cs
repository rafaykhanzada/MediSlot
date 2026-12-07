using Core.Constants;
using Core.Data.DTO;
using Core.Data.Entities;
using Core.Utils;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Service.IServices;
using UnitofWork;

namespace Service.Services
{
    /// <summary>Doctors' weekly hours and the bookable slots they produce.</summary>
    public class ScheduleService(IUnitOfWork unitOfWork, ILogger<ScheduleService> logger) : IScheduleService
    {
        public string UserId { get; set; } = string.Empty;
        private readonly ResultModel _resultModel = new();
        private readonly IUnitOfWork _unitOfWork = unitOfWork;
        private readonly ILogger<ScheduleService> _logger = logger;

        private sealed record Window(DateTime Start, DateTime End);

        private async Task<HashSet<(int Day, int Hour)>> HoursAsync(int doctorId) =>
            (await _unitOfWork.DoctorScheduleRepository.Query().Where(s => s.DoctorId == doctorId)
                .Select(s => new { s.Day, s.Hour }).ToListAsync())
            .Select(x => (x.Day, x.Hour)).ToHashSet();

        /// <summary>Live (slot-holding) appointments of a doctor in [from, to).</summary>
        private async Task<List<Window>> BookedAsync(int doctorId, DateTime from, DateTime to, int? ignoreId = null) =>
            (await _unitOfWork.AppointmentRepository.Query()
                .Where(a => a.DoctorId == doctorId && a.DeletedOn == null && a.Status != AppointmentStatus.Cancelled
                            && a.Start < to && a.End > from && (ignoreId == null || a.Id != ignoreId))
                .Select(a => new { a.Start, a.End }).ToListAsync())
            .Select(a => new Window(a.Start, a.End)).ToList();

        private static List<SlotVM> Build(DateTime date, int slotMinutes, HashSet<(int Day, int Hour)> hours, List<Window> booked, DateTime now)
        {
            var list = new List<SlotVM>();
            if (!ClinicHours.IsOpenDay(date)) return list;
            var day = ClinicHours.DayOf(date);
            var step = slotMinutes is 15 or 20 or 30 ? slotMinutes : 30;
            foreach (var h in ClinicHours.Hours.Where(h => hours.Contains((day, h))))
            {
                for (var m = 0; m < 60; m += step)
                {
                    var start = date.Date.AddHours(h).AddMinutes(m);
                    var end = start.AddMinutes(step);
                    var state = start < now ? "past"
                        : booked.Any(b => b.Start < end && b.End > start) ? "booked"
                        : "free";
                    list.Add(new SlotVM { Start = start, End = end, State = state });
                }
            }
            return list;
        }

        public async Task<List<SlotVM>> Slots(int doctorId, DateTime date, DateTime now, int? ignoreAppointmentId = null)
        {
            var doctor = await _unitOfWork.DoctorRepository.Query().Where(d => d.Id == doctorId).Select(d => new { d.SlotMinutes }).FirstOrDefaultAsync();
            if (doctor == null) return [];
            var hours = await HoursAsync(doctorId);
            var booked = await BookedAsync(doctorId, date.Date, date.Date.AddDays(1), ignoreAppointmentId);
            return Build(date, doctor.SlotMinutes, hours, booked, now);
        }

        public async Task<List<SlotPeriodVM>> Periods(int doctorId, DateTime date, DateTime now, int? ignoreAppointmentId = null)
        {
            var slots = await Slots(doctorId, date, now, ignoreAppointmentId);
            return new[]
            {
                new SlotPeriodVM { Label = "Morning", Slots = slots.Where(s => s.Start.Hour < ClinicHours.BreakStart).ToList() },
                new SlotPeriodVM { Label = "Afternoon & evening", Slots = slots.Where(s => s.Start.Hour >= ClinicHours.BreakEnd).ToList() }
            }.Where(p => p.Slots.Count > 0).ToList();
        }

        public async Task<List<DateTabVM>> Dates(int doctorId, DateTime from, DateTime now, int count = 6)
        {
            var doctor = await _unitOfWork.DoctorRepository.Query().Where(d => d.Id == doctorId).Select(d => new { d.SlotMinutes }).FirstOrDefaultAsync();
            var hours = await HoursAsync(doctorId);
            var days = new List<DateTime>();
            for (var d = from.Date; days.Count < count; d = d.AddDays(1))
                if (ClinicHours.IsOpenDay(d)) days.Add(d);
            var booked = await BookedAsync(doctorId, days[0], days[^1].AddDays(1));
            return days.Select(d =>
            {
                var slots = Build(d, doctor?.SlotMinutes ?? 30, hours, booked, now);
                return new DateTabVM
                {
                    Date = d,
                    Dow = d == now.Date ? "Today" : d.ToString("ddd"),
                    Free = slots.Count(s => s.State == "free"),
                    Open = slots.Count > 0
                };
            }).ToList();
        }

        public async Task<Dictionary<int, DateTime?>> NextFree(IEnumerable<int> doctorIds, DateTime now, int days = 7)
        {
            var ids = doctorIds.Distinct().ToList();
            var slotLen = await _unitOfWork.DoctorRepository.Query().Where(d => ids.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.SlotMinutes);
            var schedule = (await _unitOfWork.DoctorScheduleRepository.Query().Where(s => ids.Contains(s.DoctorId)).ToListAsync())
                .GroupBy(s => s.DoctorId).ToDictionary(g => g.Key, g => g.Select(s => (s.Day, s.Hour)).ToHashSet());
            var to = now.Date.AddDays(days);
            var appts = (await _unitOfWork.AppointmentRepository.Query()
                    .Where(a => ids.Contains(a.DoctorId) && a.DeletedOn == null && a.Status != AppointmentStatus.Cancelled && a.Start < to && a.End > now)
                    .Select(a => new { a.DoctorId, a.Start, a.End }).ToListAsync())
                .GroupBy(a => a.DoctorId).ToDictionary(g => g.Key, g => g.Select(a => new Window(a.Start, a.End)).ToList());

            var result = new Dictionary<int, DateTime?>();
            foreach (var id in ids)
            {
                DateTime? next = null;
                var hours = schedule.GetValueOrDefault(id) ?? [];
                var booked = appts.GetValueOrDefault(id) ?? [];
                for (var d = now.Date; d < to && next == null; d = d.AddDays(1))
                    next = Build(d, slotLen.GetValueOrDefault(id, 30), hours, booked, now).FirstOrDefault(s => s.State == "free")?.Start;
                result[id] = next;
            }
            return result;
        }

        public async Task<Dictionary<int, List<int>>> HoursOn(IEnumerable<int> doctorIds, DateTime date)
        {
            var ids = doctorIds.Distinct().ToList();
            var day = ClinicHours.DayOf(date);
            var rows = await _unitOfWork.DoctorScheduleRepository.Query().Where(s => ids.Contains(s.DoctorId) && s.Day == day).ToListAsync();
            return ids.ToDictionary(id => id, id => rows.Where(r => r.DoctorId == id).Select(r => r.Hour).OrderBy(h => h).ToList());
        }

        public async Task<AvailabilityVM?> Availability(int doctorId, DateTime now, bool canEdit)
        {
            var doctor = await _unitOfWork.DoctorRepository.Query().Where(d => d.Id == doctorId && d.DeletedOn == null)
                .Select(d => new { d.Id, d.FullName, d.SlotMinutes }).FirstOrDefaultAsync();
            if (doctor == null) return null;

            var hours = await HoursAsync(doctorId);
            // The week shown: this week (Mon–Sat), or next week on Sunday.
            var today = now.Date;
            var monday = today.AddDays(-(ClinicHours.DayOf(today) - 1));
            if (today.DayOfWeek == DayOfWeek.Sunday) monday = today.AddDays(1);

            // Upcoming live appointments per weekday-hour lock that hour (closing it would strand them).
            var upcoming = await _unitOfWork.AppointmentRepository.Query()
                .Where(a => a.DoctorId == doctorId && a.DeletedOn == null && a.Start >= now && AppointmentStatus.Open.Contains(a.Status))
                .Select(a => a.Start).ToListAsync();
            var bookedAt = upcoming.GroupBy(s => (ClinicHours.DayOf(s), s.Hour)).ToDictionary(g => g.Key, g => g.Count());

            var vm = new AvailabilityVM
            {
                DoctorId = doctor.Id,
                DoctorName = doctor.FullName,
                WeekStart = monday,
                SlotMinutes = doctor.SlotMinutes,
                CanEdit = canEdit,
                Days = ClinicHours.Days.Select(d => (d, $"{monday.AddDays(d - 1):ddd} {monday.AddDays(d - 1).Day}")).ToList()
            };
            var rowHours = ClinicHours.Hours.Where(h => h < ClinicHours.BreakStart)
                .Append(ClinicHours.BreakStart)
                .Concat(ClinicHours.Hours.Where(h => h >= ClinicHours.BreakEnd));
            foreach (var h in rowHours)
            {
                var row = new AvailabilityRowVM { Hour = h, Label = Fmt.Time(new TimeSpan(h, 0, 0)), IsBreak = h == ClinicHours.BreakStart };
                if (!row.IsBreak)
                    row.Cells = ClinicHours.Days.Select(d => new AvailabilityCellVM
                    {
                        Day = d,
                        Hour = h,
                        Open = hours.Contains((d, h)),
                        Booked = bookedAt.GetValueOrDefault((d, h))
                    }).ToList();
                vm.Rows.Add(row);
            }
            var perHour = 60 / (doctor.SlotMinutes is 15 or 20 or 30 ? doctor.SlotMinutes : 30);
            vm.OpenSlots = vm.Rows.SelectMany(r => r.Cells).Count(c => c.Open) * perHour;
            vm.Booked = vm.Rows.SelectMany(r => r.Cells).Sum(c => c.Booked);
            return vm;
        }

        public async Task<ResultModel> SaveAvailability(AvailabilityFormVM model, DateTime now)
        {
            try
            {
                var doctor = await _unitOfWork.DoctorRepository.Tracked().FirstOrDefaultAsync(d => d.Id == model.DoctorId && d.DeletedOn == null);
                if (doctor == null)
                {
                    _resultModel.Message = MessageString.NotFound;
                    return _resultModel;
                }

                var wanted = new HashSet<(int Day, int Hour)>();
                foreach (var key in model.Open)
                {
                    var parts = key.Split('-');
                    if (parts.Length == 2 && int.TryParse(parts[0], out var d) && int.TryParse(parts[1], out var h)
                        && ClinicHours.Days.Contains(d) && ClinicHours.Hours.Contains(h))
                        wanted.Add((d, h));
                }

                // Hours with upcoming bookings must stay open.
                var upcoming = await _unitOfWork.AppointmentRepository.Query()
                    .Where(a => a.DoctorId == doctor.Id && a.DeletedOn == null && a.Start >= now && AppointmentStatus.Open.Contains(a.Status))
                    .Select(a => a.Start).ToListAsync();
                var locked = upcoming.Select(s => (ClinicHours.DayOf(s), s.Hour)).Distinct().Where(k => !wanted.Contains(k)).ToList();
                if (locked.Count > 0)
                {
                    var (d, h) = locked[0];
                    var label = $"{(DayOfWeek)(d % 7)} {Fmt.Time(new TimeSpan(h, 0, 0))}";
                    _resultModel.Message = $"{label} has booked appointments. Reschedule them before closing this hour.";
                    return _resultModel;
                }

                var current = await _unitOfWork.DoctorScheduleRepository.Tracked().Where(s => s.DoctorId == doctor.Id).ToListAsync();
                var remove = current.Where(s => !wanted.Contains((s.Day, s.Hour))).ToList();
                var have = current.Select(s => (s.Day, s.Hour)).ToHashSet();
                var add = wanted.Where(w => !have.Contains(w)).ToList();
                _unitOfWork.DoctorScheduleRepository.DeleteAll(remove);
                foreach (var (d, h) in add)
                    _unitOfWork.DoctorScheduleRepository.Insert(new DoctorSchedule { DoctorId = doctor.Id, Day = d, Hour = h });

                var slotChanged = false;
                if (model.SlotMinutes is 15 or 20 or 30 && model.SlotMinutes != doctor.SlotMinutes)
                {
                    doctor.SlotMinutes = model.SlotMinutes;
                    doctor.UpdatedOn = DateTime.Now;
                    doctor.UpdatedBy = UserId;
                    slotChanged = true;
                }
                await _unitOfWork.CompleteAsync();

                var changes = remove.Count + add.Count + (slotChanged ? 1 : 0);
                _resultModel.Success = true;
                _resultModel.Message = changes == 0
                    ? "No changes to save."
                    : $"Availability saved · {changes} change{(changes == 1 ? "" : "s")}.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }
    }
}
