using Core.Constants;
using Core.Data.DTO;
using Core.Data.Entities;
using Core.Utils;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Service.IServices;
using UnitofWork;

namespace Service.Services
{
    /// <summary>Visit records, invoices and payments.</summary>
    public class BillingService(IUnitOfWork unitOfWork, UserManager<User> userManager, INotificationService notificationService, ILogger<BillingService> logger) : IBillingService
    {
        public string UserId { get; set; } = string.Empty;
        private readonly ResultModel _resultModel = new();
        private readonly IUnitOfWork _unitOfWork = unitOfWork;
        private readonly UserManager<User> _userManager = userManager;
        private readonly ILogger<BillingService> _logger = logger;
        private readonly INotificationService _notificationService = notificationService;

        private const int FirstSeq = 4000;

        /// <summary>"INV-26-04127".</summary>
        public static string NumberFor(int seq, DateTime issued) => $"INV-{issued:yy}-{seq:D5}";

        private static string ConsultLabel(string type) => "Consultation — " + AppointmentType.Label(type);

        // ------------------------------------------------------------------ Lifecycle hooks

        public async Task OpenAtCheckInAsync(int appointmentId)
        {
            var invoice = await EnsureInvoiceAsync(appointmentId);
            if (invoice == null) return;
            if (invoice.Status == InvoiceStatus.Void)
            {
                // Checked in again after a void is not possible (final states), but keep it safe.
                return;
            }
            if (!invoice.Payments.Any(p => p.Stage == "check-in"))
            {
                var appt = await _unitOfWork.AppointmentRepository.Query().Where(a => a.Id == appointmentId)
                    .Select(a => new { a.Fee, a.CheckedInAt }).FirstAsync();
                invoice.Payments.Add(new Payment
                {
                    At = appt.CheckedInAt ?? DateTime.Now,
                    Amount = appt.Fee,
                    Method = "cash",
                    Stage = "check-in",
                    ReceivedById = UserId,
                    ReceivedBy = await ReceiverAsync()
                });
            }
            Recalculate(invoice);
            await _unitOfWork.CompleteAsync();
        }

        public async Task FinaliseAsync(int appointmentId)
        {
            var invoice = await EnsureInvoiceAsync(appointmentId);
            if (invoice == null) return;
            Recalculate(invoice);
            await _unitOfWork.CompleteAsync();
        }

        public async Task VoidAsync(int appointmentId, string reason)
        {
            var invoice = await _unitOfWork.InvoiceRepository.Tracked().FirstOrDefaultAsync(i => i.AppointmentId == appointmentId);
            if (invoice == null || invoice.Status == InvoiceStatus.Void) return;
            invoice.Status = InvoiceStatus.Void;
            invoice.VoidReason = reason.Length > 120 ? reason[..120] : reason;
            invoice.UpdatedOn = DateTime.Now;
            invoice.UpdatedBy = UserId;
            await _unitOfWork.CompleteAsync();
        }

        /// <summary>The appointment's invoice (tracked, with items and payments), created with the consultation line when missing.</summary>
        private async Task<Invoice?> EnsureInvoiceAsync(int appointmentId)
        {
            var invoice = await _unitOfWork.InvoiceRepository.Tracked()
                .Include(i => i.Items).Include(i => i.Payments)
                .FirstOrDefaultAsync(i => i.AppointmentId == appointmentId);
            if (invoice != null) return invoice;

            var appt = await _unitOfWork.AppointmentRepository.Query().Where(a => a.Id == appointmentId && a.DeletedOn == null)
                .Select(a => new
                {
                    a.PatientId, a.Type, a.Fee, a.CheckedInAt, a.Status,
                    Doctor = a.Doctor!.FullName,
                    Spec = a.Doctor.Specializations.OrderByDescending(s => s.IsPrimary).Select(s => s.Specialization!.Name).FirstOrDefault()
                }).FirstOrDefaultAsync();
            if (appt == null) return null;

            var now = DateTime.Now;
            for (var attempt = 0; ; attempt++)
            {
                var seq = (await _unitOfWork.InvoiceRepository.Query().MaxAsync(i => (int?)i.Seq) ?? FirstSeq) + 1;
                invoice = new Invoice
                {
                    Seq = seq,
                    Number = NumberFor(seq, now),
                    AppointmentId = appointmentId,
                    PatientId = appt.PatientId,
                    IssuedAt = now,
                    CreatedOn = now,
                    CreatedBy = UserId,
                    IsActive = true
                };
                invoice.Items.Add(new InvoiceItem
                {
                    Kind = "consult",
                    Description = ConsultLabel(appt.Type),
                    Detail = string.Join(" · ", new[] { appt.Spec, appt.Doctor }.Where(s => !string.IsNullOrEmpty(s))),
                    Qty = 1,
                    Amount = appt.Fee
                });
                if (appt.CheckedInAt is DateTime checkedIn && appt.Status != AppointmentStatus.CheckedIn)
                {
                    // Created after check-in (e.g. completed straight away): the fee was collected at the desk.
                    invoice.Payments.Add(new Payment { At = checkedIn, Amount = appt.Fee, Method = "cash", Stage = "check-in", ReceivedById = UserId, ReceivedBy = await ReceiverAsync() });
                }
                Recalculate(invoice);
                _unitOfWork.InvoiceRepository.Insert(invoice);
                try
                {
                    await _unitOfWork.CompleteAsync();
                    return invoice;
                }
                catch (DbUpdateException) when (attempt < 2)
                {
                    // Another invoice took the number (or this appointment's invoice was just created): reload and retry.
                    _unitOfWork.ClearChanges();
                    var existing = await _unitOfWork.InvoiceRepository.Tracked().Include(i => i.Items).Include(i => i.Payments)
                        .FirstOrDefaultAsync(i => i.AppointmentId == appointmentId);
                    if (existing != null) return existing;
                }
            }
        }

        private static void Recalculate(Invoice invoice)
        {
            invoice.Subtotal = invoice.Items.Sum(i => i.Amount * i.Qty);
            invoice.Total = Math.Max(0, invoice.Subtotal - invoice.Discount);
            invoice.Paid = invoice.Payments.Sum(p => p.Amount);
            if (invoice.Status != InvoiceStatus.Void) invoice.Status = InvoiceStatus.For(invoice.Total, invoice.Paid);
        }

        /// <summary>"Rabia Saleem, Reception" / "Asma Javed, Counter 2" / "Admin User, Admin".</summary>
        private async Task<string> ReceiverAsync()
        {
            if (string.IsNullOrEmpty(UserId)) return "Reception";
            var user = await _userManager.FindByIdAsync(UserId);
            if (user == null) return "Reception";
            var name = user.Name ?? user.UserName ?? "Staff";
            var roles = await _userManager.GetRolesAsync(user);
            if (roles.Contains(ApplicationRole.Receptionist))
                return $"{name}, " + (user.Desk == null || user.Desk.Contains("Main reception") ? "Reception" : user.Desk.Split(" · ")[0]);
            if (roles.Contains(ApplicationRole.Doctor) && !roles.Contains(ApplicationRole.Admin)) return $"{name}, Doctor";
            return $"{name}, Admin";
        }

        // ------------------------------------------------------------------ Visit page

        public async Task<VisitPageVM?> VisitPage(int appointmentId, bool canEdit, bool canBill, DateTime now)
        {
            var vm = await _unitOfWork.AppointmentRepository.Query().Where(a => a.Id == appointmentId && a.DeletedOn == null)
                .Select(a => new VisitPageVM
                {
                    AppointmentId = a.Id,
                    Code = "APT-" + a.Number,
                    Status = a.Status,
                    Type = a.Type,
                    Start = a.Start,
                    StartedAt = a.ConsultStartedAt,
                    CompletedAt = a.CompletedAt,
                    PatientId = a.PatientId,
                    PatientName = a.Patient!.FullName,
                    DoctorId = a.DoctorId,
                    DoctorName = a.Doctor!.FullName,
                    Pmdc = a.Doctor.PmdcNumber,
                    FollowUpFee = a.Doctor.FeeFollowUp,
                    Specialization = a.Doctor.Specializations.OrderByDescending(s => s.IsPrimary).Select(s => s.Specialization!.Name).FirstOrDefault(),
                    RowVersion = Convert.ToBase64String(a.RowVersion)
                }).FirstOrDefaultAsync();
            if (vm == null) return null;

            var record = await _unitOfWork.VisitRecordRepository.Query().Include(r => r.Medicines)
                .FirstOrDefaultAsync(r => r.AppointmentId == appointmentId);
            vm.HasRecord = record != null;
            vm.SignedBy = record?.SignedBy;
            vm.Form = new VisitFormVM
            {
                AppointmentId = appointmentId,
                BloodPressure = record?.BloodPressure,
                Pulse = record?.Pulse,
                SpO2 = record?.SpO2,
                WeightKg = record?.WeightKg,
                Complaint = record?.Complaint ?? (vm.Status is AppointmentStatus.CheckedIn or AppointmentStatus.InConsultation
                    ? await _unitOfWork.AppointmentRepository.Query().Where(a => a.Id == appointmentId).Select(a => a.Note).FirstOrDefaultAsync() : null),
                Diagnosis = record?.Diagnosis,
                FollowUp = record?.FollowUp,
                FollowUpDays = record?.FollowUpDays,
                Seen = vm.Status,
                Medicines = record?.Medicines.OrderBy(m => m.Sort).Select(m => new MedicineVM
                {
                    Name = m.Name, Change = m.Change, Dose = m.Dose, DoseUrdu = m.DoseUrdu, Days = m.Days
                }).ToList() ?? []
            };

            vm.Invoice = await InvoiceQuery(_unitOfWork.InvoiceRepository.Query().Where(i => i.AppointmentId == appointmentId)).FirstOrDefaultAsync();
            vm.Form.Orders = vm.Invoice?.Items.Where(i => i.ServiceItemId != null).Select(i => i.ServiceItemId!.Value).ToList() ?? [];
            vm.Catalog = await _unitOfWork.ServiceItemRepository.Query().Where(s => s.DeletedOn == null && s.IsActive)
                .OrderBy(s => s.Sort).ThenBy(s => s.Name)
                .Select(s => new ServiceItemVM { Id = s.Id, Name = s.Name, Price = s.Price, Category = s.Category }).ToListAsync();

            var open = vm.Status is AppointmentStatus.CheckedIn or AppointmentStatus.InConsultation;
            vm.CanEdit = canEdit && open;
            vm.CanBill = canBill && vm.Invoice != null && vm.Invoice.Status != InvoiceStatus.Void;

            if (record?.FollowUpDays is int days && days > 0)
            {
                var d = (vm.CompletedAt ?? now).Date.AddDays(days);
                if (d.DayOfWeek == DayOfWeek.Sunday) d = d.AddDays(1);
                vm.FollowUpDate = d;
            }

            var next = await _unitOfWork.AppointmentRepository.Query()
                .Where(a => a.DoctorId == vm.DoctorId && a.DeletedOn == null && a.Start.Date == vm.Start.Date && a.Id != vm.AppointmentId
                            && (a.Status == AppointmentStatus.CheckedIn || a.Status == AppointmentStatus.Confirmed || a.Status == AppointmentStatus.Requested))
                .OrderBy(a => a.Status == AppointmentStatus.CheckedIn ? 0 : 1).ThenBy(a => a.Start)
                .Select(a => new { a.Id, a.Patient!.FullName }).FirstOrDefaultAsync();
            vm.NextId = next?.Id;
            vm.NextName = next?.FullName;
            return vm;
        }

        private static IQueryable<InvoiceVM> InvoiceQuery(IQueryable<Invoice> q) => q.Select(i => new InvoiceVM
        {
            Id = i.Id,
            Number = i.Number,
            Status = i.Status,
            IssuedAt = i.IssuedAt,
            Subtotal = i.Subtotal,
            Discount = i.Discount,
            Total = i.Total,
            Paid = i.Paid,
            VoidReason = i.VoidReason,
            RowVersion = Convert.ToBase64String(i.RowVersion),
            Items = i.Items.OrderBy(x => x.Kind == "consult" ? 0 : 1).ThenBy(x => x.Id).Select(x => new InvoiceItemVM
            {
                Id = x.Id, Kind = x.Kind, ServiceItemId = x.ServiceItemId, Description = x.Description, Detail = x.Detail, Qty = x.Qty, Amount = x.Amount
            }).ToList(),
            Payments = i.Payments.OrderBy(p => p.At).Select(p => new PaymentVM
            {
                At = p.At, Amount = p.Amount, Method = p.Method, Stage = p.Stage, ReceivedBy = p.ReceivedBy
            }).ToList(),
            AppointmentId = i.AppointmentId,
            AppointmentCode = "APT-" + i.Appointment!.Number,
            AppointmentType = i.Appointment.Type,
            AppointmentStart = i.Appointment.Start,
            PatientId = i.PatientId,
            PatientName = i.Patient!.FullName,
            Cnic = i.Patient.Cnic,
            Phone = i.Patient.Phone,
            Mr = i.Patient.MrNumber,
            Address = i.Patient.Address != null && i.Patient.City != null ? i.Patient.Address + ", " + i.Patient.City : i.Patient.Address ?? i.Patient.City,
            DoctorName = i.Appointment.Doctor!.FullName,
            Specialization = i.Appointment.Doctor.Specializations.OrderByDescending(s => s.IsPrimary).Select(s => s.Specialization!.Name).FirstOrDefault(),
            Room = i.Appointment.Doctor.Room
        });

        public async Task<ResultModel> SaveVisit(VisitFormVM model, DateTime now)
        {
            try
            {
                var appt = await _unitOfWork.AppointmentRepository.Query().Where(a => a.Id == model.AppointmentId && a.DeletedOn == null)
                    .Select(a => new { a.Id, a.Status, Doctor = a.Doctor!.FullName, a.Doctor.PmdcNumber,
                        Spec = a.Doctor.Specializations.OrderByDescending(s => s.IsPrimary).Select(s => s.Specialization!.Name).FirstOrDefault() })
                    .FirstOrDefaultAsync();
                if (appt == null)
                {
                    _resultModel.Message = MessageString.NotFound;
                    return _resultModel;
                }
                if (appt.Status is not (AppointmentStatus.CheckedIn or AppointmentStatus.InConsultation))
                {
                    _resultModel.Message = $"This visit is {AppointmentService.StatusLabel(appt.Status)}; the record can no longer be changed.";
                    return _resultModel;
                }
                var error = Validate(model);
                if (error != null)
                {
                    _resultModel.Message = error;
                    return _resultModel;
                }

                var record = await _unitOfWork.VisitRecordRepository.Tracked().Include(r => r.Medicines)
                    .FirstOrDefaultAsync(r => r.AppointmentId == model.AppointmentId);
                if (record == null)
                {
                    record = new VisitRecord { AppointmentId = model.AppointmentId, CreatedOn = now, CreatedBy = UserId, IsActive = true };
                    _unitOfWork.VisitRecordRepository.Insert(record);
                }
                record.BloodPressure = Trim(model.BloodPressure, 10);
                record.Pulse = model.Pulse;
                record.SpO2 = model.SpO2;
                record.WeightKg = model.WeightKg;
                record.Complaint = Trim(model.Complaint, 600);
                record.Diagnosis = Trim(string.Join("; ", model.DiagnosisList), 300);
                record.FollowUp = Trim(model.FollowUp, 200);
                record.FollowUpDays = model.FollowUpDays is > 0 ? model.FollowUpDays : null;
                record.SignedBy = Trim(string.Join(" · ", new[] { appt.Doctor, appt.Spec, string.IsNullOrEmpty(appt.PmdcNumber) ? null : "PMDC " + appt.PmdcNumber }.Where(s => !string.IsNullOrEmpty(s))), 160);
                record.SignedAt = now;
                record.UpdatedOn = now;
                record.UpdatedBy = UserId;
                record.Medicines.Clear();
                var sort = 0;
                foreach (var m in model.Medicines.Where(m => !m.IsEmpty))
                {
                    record.Medicines.Add(new VisitMedicine
                    {
                        Sort = sort++,
                        Name = Trim(m.Name, 100)!,
                        Change = Trim(m.Change, 40),
                        Dose = Trim(m.Dose, 100),
                        DoseUrdu = Trim(m.DoseUrdu, 120),
                        Days = Trim(m.Days, 20)
                    });
                }
                await _unitOfWork.CompleteAsync();

                // Tests ordered during the visit go straight onto the bill.
                var invoice = await EnsureInvoiceAsync(model.AppointmentId);
                if (invoice != null && invoice.Status != InvoiceStatus.Void)
                {
                    await ApplyExtrasAsync(invoice, model.Orders, "Ordered during visit");
                    await _unitOfWork.CompleteAsync();
                }

                _resultModel.Success = true;
                _resultModel.Message = "Visit record saved.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        private static string? Validate(VisitFormVM m)
        {
            if (!string.IsNullOrWhiteSpace(m.BloodPressure) && !System.Text.RegularExpressions.Regex.IsMatch(m.BloodPressure.Trim(), @"^\d{2,3}/\d{2,3}$"))
                return "Blood pressure must look like 120/80.";
            if (m.Pulse is < 20 or > 250) return "Pulse must be between 20 and 250 bpm.";
            if (m.SpO2 is < 50 or > 100) return "SpO₂ must be between 50 and 100%.";
            if (m.WeightKg is < 1 or > 400) return "Weight must be between 1 and 400 kg.";
            if (m.FollowUpDays is < 0 or > 365) return "Pick a follow-up interval from the list.";
            return null;
        }

        private static string? Trim(string? s, int max)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = s.Trim();
            return s.Length > max ? s[..max] : s;
        }

        /// <summary>Makes the invoice's extra lines match the chosen service items (consultation line untouched).</summary>
        private async Task ApplyExtrasAsync(Invoice invoice, List<int> wanted, string detail)
        {
            var ids = wanted.Distinct().ToList();
            var catalog = await _unitOfWork.ServiceItemRepository.Query().Where(s => ids.Contains(s.Id) && s.DeletedOn == null).ToListAsync();
            foreach (var item in invoice.Items.Where(i => i.Kind == "extra" && i.ServiceItemId != null && !ids.Contains(i.ServiceItemId.Value)).ToList())
                invoice.Items.Remove(item);
            foreach (var s in catalog.Where(s => !invoice.Items.Any(i => i.ServiceItemId == s.Id)))
                invoice.Items.Add(new InvoiceItem { Kind = "extra", ServiceItemId = s.Id, Description = s.Name, Detail = detail, Qty = 1, Amount = s.Price });
            Recalculate(invoice);
            invoice.UpdatedOn = DateTime.Now;
            invoice.UpdatedBy = UserId;
        }

        // ------------------------------------------------------------------ Bill actions

        public async Task<ResultModel> SetExtras(ExtrasFormVM model)
        {
            try
            {
                var invoice = await _unitOfWork.InvoiceRepository.Tracked().Include(i => i.Items).Include(i => i.Payments)
                    .FirstOrDefaultAsync(i => i.Id == model.InvoiceId);
                if (invoice == null)
                {
                    _resultModel.Message = MessageString.NotFound;
                    return _resultModel;
                }
                if (invoice.Status == InvoiceStatus.Void)
                {
                    _resultModel.Message = "This invoice is void.";
                    return _resultModel;
                }
                await ApplyExtrasAsync(invoice, model.Items, "Added at billing");
                if (invoice.Paid > invoice.Total)
                {
                    _unitOfWork.ClearChanges();
                    _resultModel.Message = "That would leave the bill below what has already been paid. Refund at the desk first.";
                    return _resultModel;
                }
                await _unitOfWork.CompleteAsync();
                _resultModel.Success = true;
                _resultModel.Message = $"Bill updated · total {Fmt.Money(invoice.Total)}.";
            }
            catch (DbUpdateConcurrencyException)
            {
                _unitOfWork.ClearChanges();
                _resultModel.Message = "Someone else changed this bill. Check it again.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        public async Task<ResultModel> Pay(PayFormVM model, DateTime now)
        {
            try
            {
                var invoice = await _unitOfWork.InvoiceRepository.Tracked().Include(i => i.Items).Include(i => i.Payments)
                    .FirstOrDefaultAsync(i => i.Id == model.InvoiceId);
                if (invoice == null)
                {
                    _resultModel.Message = MessageString.NotFound;
                    return _resultModel;
                }
                if (!string.IsNullOrEmpty(model.RowVersion) && Convert.ToBase64String(invoice.RowVersion) != model.RowVersion)
                {
                    _resultModel.Message = "The bill changed since you opened it. Check the new balance and collect again.";
                    return _resultModel;
                }
                var balance = invoice.Balance;
                if (invoice.Status == InvoiceStatus.Void || balance <= 0)
                {
                    _resultModel.Message = invoice.Status == InvoiceStatus.Void ? "This invoice is void." : "Nothing left to collect.";
                    return _resultModel;
                }
                invoice.Payments.Add(new Payment
                {
                    At = now,
                    Amount = balance,
                    Method = PaymentMethod.All.Contains(model.Method) ? model.Method : "cash",
                    Stage = "checkout",
                    ReceivedById = UserId,
                    ReceivedBy = await ReceiverAsync()
                });
                Recalculate(invoice);
                invoice.UpdatedOn = now;
                invoice.UpdatedBy = UserId;
                await _unitOfWork.CompleteAsync();
                _resultModel.Success = true;
                _resultModel.Data = invoice.Id;
                _resultModel.Message = $"Collected {Fmt.Money(balance)} · {invoice.Number} paid in full.";
                await _notificationService.InvoicePaidAsync(invoice.Id, balance, invoice.Payments.Last().Method);
            }
            catch (DbUpdateConcurrencyException)
            {
                _unitOfWork.ClearChanges();
                _resultModel.Message = "The bill changed since you opened it. Check the new balance and collect again.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        public async Task<InvoiceVM?> Invoice(int id)
        {
            var vm = await InvoiceQuery(_unitOfWork.InvoiceRepository.Query().Where(i => i.Id == id)).FirstOrDefaultAsync();
            if (vm == null) return null;
            vm.Cnic = Fmt.Cnic(vm.Cnic);
            vm.Phone = Fmt.Phone(vm.Phone);
            var follow = await _unitOfWork.VisitRecordRepository.Query().Where(r => r.AppointmentId == vm.AppointmentId)
                .Select(r => new { r.FollowUp, r.FollowUpDays }).FirstOrDefaultAsync();
            vm.FollowUp = follow?.FollowUp;
            vm.FollowUpDays = follow?.FollowUpDays;
            return vm;
        }

        public async Task<InvoiceVM?> ForAppointment(int appointmentId) =>
            await InvoiceQuery(_unitOfWork.InvoiceRepository.Query().Where(i => i.AppointmentId == appointmentId)).FirstOrDefaultAsync();

        // ------------------------------------------------------------------ Lists

        public async Task<BillingListVM> List(BillingFilterVM filter, DateTime now)
        {
            var vm = new BillingListVM { Filter = filter };
            filter.Page = Math.Max(1, filter.Page);
            var all = _unitOfWork.InvoiceRepository.Query();
            var q = all;
            if (!string.IsNullOrWhiteSpace(filter.Q))
            {
                var term = filter.Q.Trim();
                var digits = Fmt.Digits(term);
                q = q.Where(i => i.Number.Contains(term) || i.Patient!.FullName.Contains(term) || i.Patient.MrNumber.Contains(term)
                                 || (digits.Length >= 4 && (i.Patient.Phone.Contains(digits) || i.Patient.Cnic.Contains(digits))));
            }
            vm.Counts = new Dictionary<string, int> { ["all"] = await q.CountAsync() };
            foreach (var s in InvoiceStatus.All)
                vm.Counts[s] = await q.CountAsync(i => i.Status == s);
            if (!InvoiceStatus.All.Contains(filter.Status ?? "")) filter.Status = "all";
            if (filter.Status != "all") q = q.Where(i => i.Status == filter.Status);

            vm.Total = await q.CountAsync();
            vm.Rows = await q.OrderByDescending(i => i.IssuedAt).ThenByDescending(i => i.Id)
                .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize)
                .Select(i => new BillingRowVM
                {
                    Id = i.Id,
                    Number = i.Number,
                    IssuedAt = i.IssuedAt,
                    AppointmentId = i.AppointmentId,
                    PatientId = i.PatientId,
                    PatientName = i.Patient!.FullName,
                    PatientMr = i.Patient.MrNumber,
                    DoctorName = i.Appointment!.Doctor!.FullName,
                    Type = i.Appointment.Type,
                    Total = i.Total,
                    Paid = i.Paid,
                    Status = i.Status
                }).ToListAsync();

            var today = now.Date;
            var payments = _unitOfWork.PaymentRepository.Query().Where(p => p.At >= today && p.At < today.AddDays(1) && p.Invoice!.Status != InvoiceStatus.Void);
            vm.CollectedToday = await payments.SumAsync(p => (decimal?)p.Amount) ?? 0;
            vm.PaymentsToday = await payments.CountAsync();
            var open = all.Where(i => i.Status == InvoiceStatus.Unpaid || i.Status == InvoiceStatus.Partial);
            vm.Outstanding = await open.SumAsync(i => (decimal?)(i.Total - i.Paid)) ?? 0;
            vm.OutstandingCount = await open.CountAsync();
            var month = new DateTime(today.Year, today.Month, 1);
            var thisMonth = all.Where(i => i.IssuedAt >= month && i.Status != InvoiceStatus.Void);
            vm.BilledThisMonth = await thisMonth.SumAsync(i => (decimal?)i.Total) ?? 0;
            vm.InvoicesThisMonth = await thisMonth.CountAsync();
            return vm;
        }

        public async Task<VisitListVM> DoctorVisits(int doctorId, string? q, int page)
        {
            var vm = new VisitListVM { Q = q, Page = Math.Max(1, page) };
            vm.DoctorName = await _unitOfWork.DoctorRepository.Query().Where(d => d.Id == doctorId).Select(d => d.FullName).FirstOrDefaultAsync() ?? string.Empty;
            var visits = _unitOfWork.AppointmentRepository.Query()
                .Where(a => a.DoctorId == doctorId && a.DeletedOn == null && a.Status == AppointmentStatus.Completed);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                visits = visits.Where(a => a.Patient!.FullName.Contains(term) || a.Patient.MrNumber.Contains(term)
                                           || _unitOfWork.VisitRecordRepository.Query().Any(r => r.AppointmentId == a.Id && r.Diagnosis!.Contains(term)));
            }
            vm.Total = await visits.CountAsync();
            var records = _unitOfWork.VisitRecordRepository.Query();
            var invoices = _unitOfWork.InvoiceRepository.Query();
            vm.Rows = await visits.OrderByDescending(a => a.Start).Skip((vm.Page - 1) * vm.PageSize).Take(vm.PageSize)
                .Select(a => new VisitRowVM
                {
                    AppointmentId = a.Id,
                    When = a.Start,
                    PatientId = a.PatientId,
                    PatientName = a.Patient!.FullName,
                    Type = a.Type,
                    Diagnosis = records.Where(r => r.AppointmentId == a.Id).Select(r => r.Diagnosis).FirstOrDefault(),
                    FollowUp = records.Where(r => r.AppointmentId == a.Id).Select(r => r.FollowUp).FirstOrDefault(),
                    InvoiceStatus = invoices.Where(i => i.AppointmentId == a.Id).Select(i => i.Status).FirstOrDefault()
                }).ToListAsync();
            return vm;
        }

        public async Task<List<InvoiceSummaryVM>> ForPatient(int patientId)
        {
            var rows = await _unitOfWork.InvoiceRepository.Query().Where(i => i.PatientId == patientId)
                .OrderByDescending(i => i.IssuedAt)
                .Select(i => new
                {
                    i.Id, i.Number, i.IssuedAt, i.Total, i.Paid, i.Status, i.AppointmentId,
                    Items = i.Items.OrderBy(x => x.Kind == "consult" ? 0 : 1).Select(x => x.Kind == "consult" ? "Consultation" : x.Description).ToList(),
                    Method = i.Payments.OrderByDescending(p => p.At).Select(p => p.Method).FirstOrDefault(),
                    Doctor = i.Appointment!.Doctor!.FullName,
                    Patient = i.Patient!.FullName
                }).ToListAsync();
            return rows.Select(r => new InvoiceSummaryVM
            {
                Id = r.Id,
                Number = r.Number,
                Date = r.IssuedAt,
                Items = string.Join(" + ", r.Items),
                Total = r.Total,
                Paid = r.Paid,
                Status = r.Status,
                Method = r.Method == null ? null : PaymentMethod.Label(r.Method),
                PatientName = r.Patient,
                DoctorName = r.Doctor,
                AppointmentId = r.AppointmentId
            }).ToList();
        }
    }
}
