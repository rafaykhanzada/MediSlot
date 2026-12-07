using Core.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Service.Services
{
    public partial class DemoDataSeeder
    {
        // ------------------------------------------------------------------ Billing (VisitBill + Invoice artboards)
        private static readonly (string Name, decimal Price, string Category)[] SeedServiceItems =
        [
            ("ECG (12-lead)", 1500, "Procedure"),
            ("Lipid profile", 2200, "Lab"),
            ("Echocardiography", 6000, "Imaging"),
            ("CBC", 900, "Lab"),
            ("HbA1c", 1800, "Lab"),
            ("Fasting blood sugar", 400, "Lab"),
            ("Urine R/E", 500, "Lab"),
            ("Ultrasound (abdomen / pelvis)", 3000, "Imaging"),
            ("X-ray (single view)", 1200, "Imaging"),
            ("Nebulisation", 500, "Procedure"),
            ("Wound dressing", 600, "Procedure"),
            ("Skin scraping (KOH)", 800, "Lab")
        ];

        private sealed record Rx(string Name, string Dose, string Urdu, string Days, string? Change = null);

        private sealed record VisitTemplate(
            string Complaint, string Diagnosis, Rx[] Medicines, string? FollowUp, int? FollowUpDays, string[] Orders,
            (int Sys, int Dia) Bp, int Weight);

        /// <summary>Plausible visits per primary specialization (used for completed seeded appointments).</summary>
        private static readonly Dictionary<string, VisitTemplate[]> VisitTemplates = new()
        {
            ["Cardiology"] =
            [
                new("Chest tightness on climbing stairs for 2 weeks, settles with rest. No pain at rest. Known hypertensive.",
                    "Suspected stable angina; Hypertension, uncontrolled",
                    [new("Aspirin 75 mg", "1 tablet after lunch", "دوپہر کے کھانے کے بعد ایک گولی", "30"),
                     new("Atorvastatin 20 mg", "1 tablet at night", "رات کو ایک گولی", "30"),
                     new("Amlodipine 10 mg", "1 tablet in the morning", "صبح ایک گولی", "30", "↑ from 5 mg"),
                     new("GTN spray 0.4 mg", "Under tongue if chest pain", "سینے میں درد ہو تو زبان کے نیچے", "As needed")],
                    "In 2 weeks with lipid profile and echo report", 14, ["ECG (12-lead)", "Lipid profile"], (148, 92), 82),
                new("Palpitations off and on for a month, worse with tea. No fainting.",
                    "Palpitations, likely benign ectopics",
                    [new("Bisoprolol 2.5 mg", "1 tablet in the morning", "صبح ایک گولی", "30")],
                    "In 1 month, cut down on tea", 30, ["ECG (12-lead)", "CBC"], (128, 82), 70),
                new("BP review. Taking medicines regularly, occasional headache.",
                    "Hypertension, controlled",
                    [new("Losartan 50 mg", "1 tablet in the morning", "صبح ایک گولی", "30")],
                    "In 3 months for BP review", 90, [], (134, 84), 76)
            ],
            ["Gynecology"] =
            [
                new("Antenatal visit, 24 weeks. Feeling well, good fetal movements.",
                    "Pregnancy, 24 weeks, uncomplicated",
                    [new("Folic acid 5 mg", "1 tablet daily", "روزانہ ایک گولی", "30"),
                     new("Calcium + Vitamin D", "1 tablet after dinner", "رات کے کھانے کے بعد ایک گولی", "30")],
                    "In 4 weeks with ultrasound report", 30, ["Ultrasound (abdomen / pelvis)", "CBC"], (112, 72), 64),
                new("Irregular periods for 6 months, weight gain.",
                    "Suspected PCOS",
                    [new("Metformin 500 mg", "1 tablet twice a day after meals", "کھانے کے بعد دن میں دو بار ایک گولی", "30")],
                    "In 1 month with ultrasound and sugar report", 30, ["Ultrasound (abdomen / pelvis)", "Fasting blood sugar"], (118, 76), 71)
            ],
            ["Pediatrics"] =
            [
                new("Fever and cough for 3 days, eating less. No breathing difficulty.",
                    "Upper respiratory tract infection",
                    [new("Paracetamol syrup 120 mg/5 ml", "5 ml every 6 hours if fever", "بخار ہو تو ہر چھ گھنٹے بعد 5 ملی لیٹر", "3"),
                     new("Saline nasal drops", "2 drops in each nostril 3 times a day", "دن میں تین بار ہر نتھنے میں دو قطرے", "5")],
                    "If fever lasts beyond 3 more days", null, [], (100, 64), 22),
                new("Wheezing at night for a week, known asthmatic.",
                    "Asthma, mild exacerbation",
                    [new("Salbutamol inhaler with spacer", "2 puffs when wheezy", "سانس پھولے تو دو پف", "As needed"),
                     new("Prednisolone 5 mg", "2 tablets in the morning", "صبح دو گولیاں", "3")],
                    "In 1 week for review", 7, ["Nebulisation"], (98, 62), 24)
            ],
            ["General Medicine"] =
            [
                new("Sugar level review. Fasting readings 160–180 at home.",
                    "Type 2 diabetes, poorly controlled",
                    [new("Metformin 1 g", "1 tablet twice a day after meals", "کھانے کے بعد دن میں دو بار ایک گولی", "30", "↑ from 500 mg"),
                     new("Glimepiride 2 mg", "1 tablet before breakfast", "ناشتے سے پہلے ایک گولی", "30")],
                    "In 1 month with HbA1c", 30, ["HbA1c", "Fasting blood sugar"], (138, 86), 84),
                new("Fever with body aches for 4 days.",
                    "Viral fever; Rule out dengue",
                    [new("Paracetamol 500 mg", "2 tablets every 6 hours if fever", "بخار ہو تو ہر چھ گھنٹے بعد دو گولیاں", "5"),
                     new("ORS sachet", "1 sachet in 1 litre of water through the day", "ایک لیٹر پانی میں ایک ساشے دن بھر", "3")],
                    "In 1 week if fever persists, with CBC", 7, ["CBC"], (118, 74), 68),
                new("Stomach ache and loose motions since yesterday.",
                    "Acute gastroenteritis",
                    [new("ORS sachet", "1 sachet after every loose motion", "ہر پتلے پاخانے کے بعد ایک ساشے", "3"),
                     new("Omeprazole 20 mg", "1 capsule before breakfast", "ناشتے سے پہلے ایک کیپسول", "7")],
                    null, null, ["Urine R/E"], (114, 72), 66)
            ],
            ["Orthopedics"] =
            [
                new("Right knee pain after a fall 5 days ago, swelling on climbing stairs.",
                    "Knee sprain, right",
                    [new("Naproxen 500 mg", "1 tablet twice a day after meals", "کھانے کے بعد دن میں دو بار ایک گولی", "5"),
                     new("Diclofenac gel", "Apply on the knee 3 times a day", "دن میں تین بار گھٹنے پر لگائیں", "7")],
                    "In 2 weeks, earlier if swelling increases", 14, ["X-ray (single view)"], (126, 80), 78),
                new("Lower back pain for a month, worse after sitting long hours.",
                    "Mechanical low back pain",
                    [new("Paracetamol 500 mg", "2 tablets 3 times a day", "دن میں تین بار دو گولیاں", "7"),
                     new("Thiocolchicoside 4 mg", "1 tablet twice a day", "دن میں دو بار ایک گولی", "5")],
                    "In 2 weeks after physiotherapy", 14, [], (122, 78), 80)
            ],
            ["Dermatology"] =
            [
                new("Itchy rash on both arms for 2 weeks, spreading.",
                    "Tinea corporis",
                    [new("Terbinafine cream 1%", "Apply twice a day", "دن میں دو بار لگائیں", "21"),
                     new("Cetirizine 10 mg", "1 tablet at night", "رات کو ایک گولی", "10")],
                    "In 3 weeks", 30, ["Skin scraping (KOH)"], (118, 76), 65),
                new("Acne on face for 6 months, not settling with face wash.",
                    "Acne vulgaris, moderate",
                    [new("Adapalene gel 0.1%", "Thin layer at night", "رات کو ہلکی تہہ لگائیں", "30"),
                     new("Doxycycline 100 mg", "1 capsule after breakfast", "ناشتے کے بعد ایک کیپسول", "30")],
                    "In 1 month", 30, [], (116, 74), 58)
            ]
        };

        private async Task SeedBillingAsync()
        {
            if (!await _db.ServiceItem.AnyAsync())
            {
                var sort = 1;
                foreach (var (name, price, category) in SeedServiceItems)
                    _db.ServiceItem.Add(new ServiceItem { Name = name, Price = price, Category = category, Sort = sort++, CreatedOn = DateTime.Now, IsActive = true });
                await _db.SaveChangesAsync();
            }
            if (await _db.Invoice.AnyAsync() || await _db.VisitRecord.AnyAsync()) return;

            var catalog = await _db.ServiceItem.ToDictionaryAsync(s => s.Name);
            var doctors = await _db.Doctor
                .Select(d => new
                {
                    d.Id, d.FullName, d.PmdcNumber,
                    Spec = d.Specializations.OrderByDescending(s => s.IsPrimary).Select(s => s.Specialization!.Name).FirstOrDefault()
                })
                .ToDictionaryAsync(d => d.Id);
            var visits = await _db.Appointment
                .Where(a => a.DeletedOn == null && a.CheckedInAt != null
                            && (a.Status == AppointmentStatus.CheckedIn || a.Status == AppointmentStatus.InConsultation || a.Status == AppointmentStatus.Completed))
                .OrderBy(a => a.CheckedInAt).ThenBy(a => a.Id)
                .ToListAsync();
            if (visits.Count == 0) return;

            var now = DateTime.Now;
            var seq = 4000;
            string Receiver() => _rng.NextDouble() < 0.6 ? "Rabia Saleem, Reception" : "Asma Javed, Counter 2";
            string Method() { var r = _rng.NextDouble(); return r < 0.72 ? "cash" : r < 0.92 ? "card" : "bank"; }

            var invoices = new List<Invoice>();
            var records = new List<VisitRecord>();
            foreach (var a in visits)
            {
                var doc = doctors[a.DoctorId];
                var issued = a.CheckedInAt!.Value;
                seq++;
                var invoice = new Invoice
                {
                    Seq = seq,
                    Number = BillingService.NumberFor(seq, issued),
                    AppointmentId = a.Id,
                    PatientId = a.PatientId,
                    IssuedAt = issued,
                    CreatedOn = issued,
                    IsActive = true
                };
                invoice.Items.Add(new InvoiceItem
                {
                    Kind = "consult",
                    Description = "Consultation — " + AppointmentType.Label(a.Type),
                    Detail = $"{doc.Spec ?? "General"} · {doc.FullName}",
                    Qty = 1,
                    Amount = a.Fee
                });
                if (a.Fee > 0)
                    invoice.Payments.Add(new Payment { At = issued, Amount = a.Fee, Method = "cash", Stage = "check-in", ReceivedBy = Receiver() });

                if (a.Status == AppointmentStatus.Completed && VisitTemplates.TryGetValue(doc.Spec ?? "", out var templates))
                {
                    var t = templates[_rng.Next(templates.Length)];
                    var done = a.CompletedAt ?? a.End;
                    var record = new VisitRecord
                    {
                        AppointmentId = a.Id,
                        BloodPressure = $"{t.Bp.Sys + _rng.Next(-6, 7)}/{t.Bp.Dia + _rng.Next(-4, 5)}",
                        Pulse = _rng.Next(68, 96),
                        SpO2 = _rng.Next(96, 100),
                        WeightKg = t.Weight + _rng.Next(-6, 7),
                        Complaint = t.Complaint,
                        Diagnosis = t.Diagnosis,
                        FollowUp = t.FollowUp,
                        FollowUpDays = t.FollowUpDays,
                        SignedBy = string.Join(" · ", new[] { doc.FullName, doc.Spec, doc.PmdcNumber == null ? null : "PMDC " + doc.PmdcNumber }.Where(s => s != null)),
                        SignedAt = done,
                        CreatedOn = a.ConsultStartedAt ?? done,
                        UpdatedOn = done,
                        IsActive = true
                    };
                    var sort = 0;
                    foreach (var m in t.Medicines)
                        record.Medicines.Add(new VisitMedicine { Sort = sort++, Name = m.Name, Change = m.Change, Dose = m.Dose, DoseUrdu = m.Urdu, Days = m.Days });
                    records.Add(record);

                    // Most visits order what the template suggests; some skip one test.
                    foreach (var name in t.Orders.Where(_ => _rng.NextDouble() < 0.8))
                    {
                        if (!catalog.TryGetValue(name, out var item)) continue;
                        invoice.Items.Add(new InvoiceItem { Kind = "extra", ServiceItemId = item.Id, Description = item.Name, Detail = "Ordered during visit", Qty = 1, Amount = item.Price });
                    }

                    var extras = invoice.Items.Where(i => i.Kind == "extra").Sum(i => i.Amount);
                    if (extras > 0)
                    {
                        // Recent visits sometimes leave with the tests unpaid (paying when they bring the report).
                        var recent = (now - done).TotalDays < 7;
                        var r = _rng.NextDouble();
                        if (!(recent && r < 0.35) && r >= 0.04)
                            invoice.Payments.Add(new Payment { At = done.AddMinutes(_rng.Next(2, 12)), Amount = extras, Method = Method(), Stage = "checkout", ReceivedBy = Receiver() });
                    }
                }

                invoice.Subtotal = invoice.Items.Sum(i => i.Amount * i.Qty);
                invoice.Total = invoice.Subtotal - invoice.Discount;
                invoice.Paid = invoice.Payments.Sum(p => p.Amount);
                invoice.Status = InvoiceStatus.For(invoice.Total, invoice.Paid);
                invoice.UpdatedOn = invoice.Payments.Count > 0 ? invoice.Payments.Max(p => p.At) : issued;
                invoices.Add(invoice);
            }

            _db.VisitRecord.AddRange(records);
            _db.Invoice.AddRange(invoices);
            await _db.SaveChangesAsync();
            _logger.LogInformation("Seeded {Invoices} invoices and {Records} visit records.", invoices.Count, records.Count);
        }
    }
}
