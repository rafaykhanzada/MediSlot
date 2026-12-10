namespace MediSlot.Tests.Modules
{
    /// <summary>Module 6 — visit record & bill, extras, payments with the row-version guard, void, invoice, lists.</summary>
    [Collection(AppCollection.Name)]
    public class M07_BillingTests(MediSlotApp app)
    {
        private async Task<Appointment> CheckedInAsync(string? doctor = null)
        {
            var appt = await app.NewAppointmentAsync(doctor);
            await app.WalkAsync(appt, AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn);
            return await app.AppointmentAsync(appt.Id);
        }

        private async Task<List<int>> ServiceItemsAsync(int take)
        {
            await using var db = app.NewDbContext();
            return await db.ServiceItem.Where(s => s.IsActive && s.DeletedOn == null).OrderBy(s => s.Sort).Select(s => s.Id).Take(take).ToListAsync();
        }

        private async Task<ResultModel> PayAsync(int invoiceId, string? rowVersion, string method = "cash")
        {
            await using var scope = app.Scope();
            var svc = scope.Get<IBillingService>();
            svc.UserId = await app.UserIdAsync("rabia.saleem");
            return await svc.Pay(new PayFormVM { InvoiceId = invoiceId, Method = method, RowVersion = rowVersion }, DateTime.Now);
        }

        private async Task<ResultModel> ExtrasAsync(int invoiceId, List<int> items, string? rowVersion = null)
        {
            await using var scope = app.Scope();
            var svc = scope.Get<IBillingService>();
            svc.UserId = await app.UserIdAsync("rabia.saleem");
            return await svc.SetExtras(new ExtrasFormVM { InvoiceId = invoiceId, Items = items, RowVersion = rowVersion });
        }

        [Fact]
        public async Task No_bill_before_check_in()
        {
            var appt = await app.NewAppointmentAsync();
            Assert.Null(await app.InvoiceForAsync(appt.Id));
        }

        [Fact]
        public async Task Check_in_opens_the_bill_with_the_consultation_fee_paid()
        {
            var appt = await CheckedInAsync();
            var inv = await app.InvoiceForAsync(appt.Id);
            Assert.NotNull(inv);
            Assert.Matches(@"^INV-\d{2}-\d+$", inv!.Number);
            Assert.Equal(appt.Fee, inv.Total);
            Assert.Equal(appt.Fee, inv.Paid);
            Assert.Equal(0, inv.Balance);
            Assert.Equal(InvoiceStatus.Paid, inv.Status);
            Assert.Single(inv.Payments);
        }

        [Fact]
        public async Task Extras_raise_the_total_and_payment_clears_the_balance()
        {
            var appt = await CheckedInAsync();
            var inv = (await app.InvoiceForAsync(appt.Id))!;
            var items = await ServiceItemsAsync(2);
            Assert.True((await ExtrasAsync(inv.Id, items)).Success);

            var withExtras = (await app.InvoiceForAsync(appt.Id))!;
            Assert.True(withExtras.Total > appt.Fee);
            Assert.Equal(InvoiceStatus.Partial, withExtras.Status);
            Assert.Equal(withExtras.Total - appt.Fee, withExtras.Balance);

            var paid = await PayAsync(withExtras.Id, withExtras.RowVersion, "card");
            Assert.True(paid.Success, paid.Message);
            var after = (await app.InvoiceForAsync(appt.Id))!;
            Assert.Equal(InvoiceStatus.Paid, after.Status);
            Assert.Equal(0, after.Balance);
            Assert.Equal(2, after.Payments.Count);

            var again = await PayAsync(after.Id, after.RowVersion);
            Assert.False(again.Success);
            Assert.Equal("Nothing left to collect.", again.Message);
        }

        [Fact]
        public async Task Paying_from_an_out_of_date_bill_is_refused()
        {
            var appt = await CheckedInAsync();
            var opened = (await app.InvoiceForAsync(appt.Id))!;          // desk A opens the bill
            Assert.True((await ExtrasAsync(opened.Id, await ServiceItemsAsync(1))).Success);   // desk B adds an extra

            var r = await PayAsync(opened.Id, opened.RowVersion);       // desk A collects with the old page
            Assert.False(r.Success);
            Assert.Contains("changed since you opened it", r.Message);
            Assert.Single((await app.InvoiceForAsync(appt.Id))!.Payments);
        }

        [Fact]
        public async Task Cancelling_after_check_in_voids_the_bill()
        {
            var appt = await CheckedInAsync();
            Assert.True((await app.MoveAsync(appt.Id, AppointmentStatus.Cancelled, appt.Start, reason: "Patient request")).Success);
            var inv = (await app.InvoiceForAsync(appt.Id))!;
            Assert.Equal(InvoiceStatus.Void, inv.Status);
            Assert.Contains("refund due", inv.VoidReason);
            Assert.False((await PayAsync(inv.Id, inv.RowVersion)).Success);
            Assert.False((await ExtrasAsync(inv.Id, await ServiceItemsAsync(1))).Success);
        }

        [Fact]
        public async Task Doctor_writes_the_visit_record_and_ordered_tests_go_on_the_bill()
        {
            var appt = await CheckedInAsync();
            var orders = await ServiceItemsAsync(1);
            await using (var scope = app.Scope())
            {
                var svc = scope.Get<IBillingService>();
                svc.UserId = await app.AdminIdAsync();
                var r = await svc.SaveVisit(new VisitFormVM
                {
                    AppointmentId = appt.Id,
                    BloodPressure = "130/85",
                    Pulse = 78,
                    SpO2 = 98,
                    WeightKg = 72.5m,
                    Complaint = "Chest discomfort on exertion",
                    Diagnosis = "Stable angina; Hypertension",
                    FollowUp = "Review with ECG",
                    FollowUpDays = 14,
                    Medicines = [new MedicineVM { Name = "Aspirin 75mg", Dose = "1 tablet daily", Days = "30" }],
                    Orders = orders,
                    Seen = AppointmentStatus.CheckedIn
                }, appt.Start);
                Assert.True(r.Success, r.Message);
            }

            await using var db = app.NewDbContext();
            var record = await db.VisitRecord.Include(v => v.Medicines).SingleAsync(v => v.AppointmentId == appt.Id);
            Assert.Equal("Stable angina; Hypertension", record.Diagnosis);
            Assert.Single(record.Medicines);
            Assert.StartsWith("Dr. Test", record.SignedBy);
            Assert.Contains("PMDC 12345-P", record.SignedBy);
            var inv = (await app.InvoiceForAsync(appt.Id))!;
            Assert.Contains(inv.Items, i => i.ServiceItemId == orders[0]);
        }

        [Fact]
        public async Task Visit_record_is_locked_before_check_in_and_after_completion()
        {
            var appt = await app.NewAppointmentAsync();
            async Task<ResultModel> Save()
            {
                await using var scope = app.Scope();
                return await scope.Get<IBillingService>().SaveVisit(new VisitFormVM { AppointmentId = appt.Id, Complaint = "x" }, appt.Start);
            }
            Assert.False((await Save()).Success);
            await app.WalkAsync(appt, AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn, AppointmentStatus.Completed);
            var r = await Save();
            Assert.False(r.Success);
            Assert.Contains("can no longer be changed", r.Message);
        }

        [Fact]
        public async Task Completing_finalises_the_bill()
        {
            var appt = await CheckedInAsync();
            await app.WalkAsync(appt, AppointmentStatus.Completed);
            var inv = await app.InvoiceForAsync(appt.Id);
            Assert.NotNull(inv);
            Assert.NotEqual(InvoiceStatus.Void, inv!.Status);
        }

        [Fact]
        public async Task Invoice_list_visits_and_patient_bills()
        {
            await using var scope = app.Scope();
            var svc = scope.Get<IBillingService>();
            var list = await svc.List(new BillingFilterVM(), DateTime.Now);
            Assert.True(list.Total > 0);
            Assert.NotEmpty(list.Rows);

            await using var scope2 = app.Scope();
            var paid = await scope2.Get<IBillingService>().List(new BillingFilterVM { Status = InvoiceStatus.Paid }, DateTime.Now);
            Assert.All(paid.Rows, r => Assert.Equal(InvoiceStatus.Paid, r.Status));

            await using var scope3 = app.Scope();
            var visits = await scope3.Get<IBillingService>().DoctorVisits(await app.DoctorIdAsync("ayesha.khan"), null, 1);
            Assert.NotNull(visits);

            await using var scope4 = app.Scope();
            Assert.NotEmpty(await scope4.Get<IBillingService>().ForPatient(await app.PatientIdByMrAsync("MR-2026-00412")));
        }

        // ------------------------------------------------------------------ Screens

        [Fact]
        public async Task Reception_collects_payment_through_the_screen()
        {
            var appt = await CheckedInAsync();
            var inv = (await app.InvoiceForAsync(appt.Id))!;
            Assert.True((await ExtrasAsync(inv.Id, await ServiceItemsAsync(1))).Success);
            inv = (await app.InvoiceForAsync(appt.Id))!;

            using var s = await WebSession.StaffAsync(app, "rabia.saleem");
            var page = $"/billing/visit?appointmentId={appt.Id}";
            var res = await s.PostAsync("/billing/pay", page,
                ("InvoiceId", inv.Id.ToString()), ("Method", "cash"), ("RowVersion", inv.RowVersion), ("ReturnUrl", page));
            Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
            Assert.Equal(InvoiceStatus.Paid, (await app.InvoiceForAsync(appt.Id))!.Status);
            Assert.Contains(inv.Number, await s.HtmlAsync($"/billing/invoice?id={inv.Id}"));
        }

        [Fact]
        public async Task Billing_list_is_front_desk_only()
        {
            using (var s = await WebSession.StaffAsync(app, "rabia.saleem"))
            {
                await s.HtmlAsync("/billing/index");
                await s.HtmlAsync("/billing/index?status=paid");
            }
            using var doctor = await WebSession.StaffAsync(app, "ayesha.khan");
            ResponseAssert.AccessDenied(await doctor.GetAsync("/billing/index"));
            await doctor.HtmlAsync("/billing/visits");
        }
    }
}
