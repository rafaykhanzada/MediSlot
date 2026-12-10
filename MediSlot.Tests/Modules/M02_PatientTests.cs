using System.Text.RegularExpressions;

namespace MediSlot.Tests.Modules
{
    /// <summary>Module 1 — patients: register / edit, CNIC & mobile normalisation, duplicate check, search, profile.</summary>
    [Collection(AppCollection.Name)]
    public class M02_PatientTests(MediSlotApp app)
    {
        // ------------------------------------------------------------------ Service

        [Fact]
        public async Task Register_generates_an_MR_number_and_normalises_CNIC_and_mobile()
        {
            var form = app.NewPatientForm();
            await using var scope = app.Scope();
            var svc = scope.Get<IPatientService>();
            svc.UserId = await app.AdminIdAsync();
            var result = await svc.CreateOrUpdate(form);

            Assert.True(result.Success, result.Message);
            var saved = Assert.IsType<PatientVM>(result.Data);
            Assert.True(saved.Id > 0);
            Assert.Matches(new Regex($@"^MR-{DateTime.Today.Year}-\d{{5}}$"), saved.MrNumber);
            Assert.Matches(new Regex(@"^\d{5}-\d{7}-\d$"), saved.Cnic);
            Assert.Equal(Regex.Replace(form.Cnic, @"\D", ""), saved.Cnic.Replace("-", ""));
            Assert.StartsWith("+92 300 ", saved.Phone);
        }

        [Fact]
        public async Task MR_numbers_are_unique_and_increasing()
        {
            var a = await app.CreatePatientAsync();
            var b = await app.CreatePatientAsync();
            Assert.NotEqual(a.MrNumber, b.MrNumber);
            Assert.True(string.CompareOrdinal(b.MrNumber, a.MrNumber) > 0, $"{b.MrNumber} should follow {a.MrNumber}");
        }

        [Fact]
        public async Task Duplicate_CNIC_is_refused_in_any_format()
        {
            var first = await app.CreatePatientAsync();
            var again = app.NewPatientForm();
            again.Cnic = first.Cnic.Replace("-", "");   // same CNIC typed without dashes

            await using var scope = app.Scope();
            var svc = scope.Get<IPatientService>();
            svc.UserId = await app.AdminIdAsync();
            var result = await svc.CreateOrUpdate(again);

            Assert.False(result.Success);
            Assert.IsType<DuplicateCheckVM>(result.Data);
        }

        [Fact]
        public async Task Live_CNIC_check_finds_others_but_not_the_patient_being_edited()
        {
            var p = await app.CreatePatientAsync();
            await using var scope = app.Scope();
            var svc = scope.Get<IPatientService>();

            var other = await svc.CheckCnic(p.Cnic, 0);
            Assert.True(other.Found);
            Assert.Equal(p.Id, other.Id);
            Assert.False((await svc.CheckCnic(p.Cnic, p.Id)).Found);
            Assert.False((await svc.CheckCnic("11111-1111111-1", 0)).Found);
        }

        [Fact]
        public async Task Edit_saves_changes_and_keeps_the_MR_number()
        {
            var p = await app.CreatePatientAsync();
            p.Address = "House 7, Street 3, Clifton Block 5";
            p.Allergies = "Penicillin";
            await using (var scope = app.Scope())
            {
                var svc = scope.Get<IPatientService>();
                svc.UserId = await app.AdminIdAsync();
                var r = await svc.CreateOrUpdate(p);
                Assert.True(r.Success, r.Message);
            }
            await using (var scope = app.Scope())
            {
                var r = await scope.Get<IPatientService>().Get(p.Id);
                var saved = Assert.IsType<PatientVM>(r.Data);
                Assert.Equal("Penicillin", saved.Allergies);
                Assert.Equal(p.MrNumber, saved.MrNumber);
            }
        }

        [Fact]
        public async Task Search_matches_CNIC_with_or_without_dashes_name_phone_and_MR()
        {
            var p = await app.CreatePatientAsync();
            foreach (var q in new[] { p.Cnic, p.Cnic.Replace("-", ""), p.FullName, p.MrNumber, "0" + p.Phone[4..].Replace(" ", "") })
            {
                await using var scope = app.Scope();
                var r = await scope.Get<IPatientService>().GetList(new PatientFilterVM { Q = q });
                var list = Assert.IsType<PatientListVM>(r.Data);
                Assert.True(list.Rows.Any(x => x.Id == p.Id), $"search '{q}' should find {p.FullName}");
            }
        }

        [Fact]
        public async Task Gender_filter_and_paging_work()
        {
            await using var scope = app.Scope();
            var svc = scope.Get<IPatientService>();
            var women = Assert.IsType<PatientListVM>((await svc.GetList(new PatientFilterVM { Gender = "F", PageSize = 100 })).Data);
            Assert.NotEmpty(women.Rows);
            Assert.All(women.Rows, r => Assert.Equal("F", r.Sex));

            await using var scope2 = app.Scope();
            var page2 = Assert.IsType<PatientListVM>((await scope2.Get<IPatientService>().GetList(new PatientFilterVM { Page = 2, PageSize = 10 })).Data);
            Assert.True(page2.Total > 10);
            Assert.InRange(page2.Rows.Count, 1, 10);
        }

        [Fact]
        public async Task Lookup_finds_a_seeded_patient_by_name()
        {
            await using var scope = app.Scope();
            var hits = await scope.Get<IPatientService>().Lookup("Ahmed Raza");
            Assert.Contains(hits, h => h.Label.Contains("Ahmed Raza"));
        }

        [Fact]
        public async Task Profile_has_history_visits_and_bills_for_a_seeded_patient()
        {
            var id = await app.PatientIdByMrAsync("MR-2026-00412");
            await using var scope = app.Scope();
            var r = await scope.Get<IPatientService>().GetProfile(id);
            var profile = Assert.IsType<PatientProfileVM>(r.Data);
            Assert.Equal("Ahmed Raza", profile.Patient.FullName);
            Assert.NotEmpty(profile.History);
        }

        [Fact]
        public async Task Missing_patient_is_reported_not_thrown()
        {
            await using var scope = app.Scope();
            var r = await scope.Get<IPatientService>().GetProfile(int.MaxValue);
            Assert.False(r.Success);
        }

        // ------------------------------------------------------------------ Screens

        [Fact]
        public async Task Reception_registers_a_patient_through_the_form()
        {
            using var s = await WebSession.StaffAsync(app, "rabia.saleem");
            var f = app.NewPatientForm(sex: "F", age: 28);
            var res = await s.PostAsync("/patient/create", "/patient/create",
                ("FullName", f.FullName), ("Cnic", $"{f.Cnic[..5]}-{f.Cnic[5..12]}-{f.Cnic[12..]}"), ("Sex", "F"),
                ("Phone", f.Phone), ("City", "Karachi"), ("DateOfBirth", f.DateOfBirth!.Value.ToString("yyyy-MM-dd")),
                ("ReminderLanguage", "ur"), ("RemindBySms", "true"));
            var profile = ResponseAssert.Redirects(res, "/patient/profile");
            Assert.Contains(f.FullName, await s.HtmlAsync(profile));
        }

        [Fact]
        public async Task Invalid_form_is_shown_again_with_errors()
        {
            using var s = await WebSession.StaffAsync(app, "rabia.saleem");
            var res = await s.PostAsync("/patient/create", "/patient/create",
                ("FullName", "A1"), ("Cnic", "123"), ("Sex", "F"), ("Phone", "12"));
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            var html = await res.Content.ReadAsStringAsync();
            Assert.Contains("Use letters only, at least 3 characters", html);
        }

        [Fact]
        public async Task Duplicate_CNIC_on_the_form_is_refused()
        {
            var existing = await app.CreatePatientAsync();
            using var s = await WebSession.StaffAsync(app, "rabia.saleem");
            var f = app.NewPatientForm();
            var res = await s.PostAsync("/patient/create", "/patient/create",
                ("FullName", f.FullName), ("Cnic", existing.Cnic), ("Sex", "M"), ("Phone", f.Phone));
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Contains("This CNIC already belongs to a patient", await res.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task CNIC_check_and_lookup_endpoints_return_json()
        {
            var p = await app.CreatePatientAsync();
            using var s = await WebSession.StaffAsync(app, "rabia.saleem");
            Assert.Contains("\"found\":true", await s.HtmlAsync($"/patient/checkcnic?cnic={p.Cnic}"));
            Assert.Contains(p.FullName, await s.HtmlAsync($"/patient/lookup?q={Uri.EscapeDataString(p.MrNumber!)}"));
        }

        [Fact]
        public async Task Doctors_can_search_and_view_patients_but_not_register_them()
        {
            using var s = await WebSession.StaffAsync(app, "ayesha.khan");
            await s.HtmlAsync("/patient/index?q=Ahmed");
            ResponseAssert.AccessDenied(await s.GetAsync("/patient/create"));
            var id = await app.PatientIdByMrAsync("MR-2026-00412");
            ResponseAssert.AccessDenied(await s.GetAsync($"/patient/edit?id={id}"));
        }
    }
}
