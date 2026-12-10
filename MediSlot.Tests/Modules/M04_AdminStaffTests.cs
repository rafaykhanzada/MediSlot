namespace MediSlot.Tests.Modules
{
    /// <summary>Module 3 — admin: staff list, invites with set-password links, deactivate / reactivate, lockout.</summary>
    [Collection(AppCollection.Name)]
    public class M04_AdminStaffTests(MediSlotApp app)
    {
        private async Task<StaffInviteVM> InviteAsync(string role, int? specializationId = null, string? email = null)
        {
            var n = app.NextSerial();
            await using var scope = app.Scope();
            var svc = scope.Get<IStaffService>();
            svc.UserId = await app.AdminIdAsync();
            var r = await svc.Invite(new StaffFormVM
            {
                Role = role,
                FullName = $"Test Staff {Clinic.Letters(n)}",
                Email = email ?? $"test.staff{n}@aims.edu.pk",
                Phone = $"0321{5000000 + n:0000000}",
                Desk = role == "receptionist" ? "Counter 9" : null,
                SpecializationId = specializationId
            });
            Assert.True(r.Success, r.Message);
            return Assert.IsType<StaffInviteVM>(r.Data);
        }

        private async Task<string> SetPasswordAsync(StaffInviteVM invite, string password = MediSlotApp.Password)
        {
            using var s = new WebSession(app);
            var link = $"/account/setpassword?userId={invite.UserId}&token={Uri.EscapeDataString(invite.Token)}";
            var res = await s.PostAsync("/account/setpassword", link,
                ("UserId", invite.UserId), ("Token", invite.Token), ("Password", password), ("ConfirmPassword", password));
            ResponseAssert.ToLoginPage(res);
            await using var db = app.NewDbContext();
            return await db.User.Where(u => u.Id == invite.UserId).Select(u => u.UserName!).SingleAsync();
        }

        private async Task<ResultModel> SetActiveAsync(string id, bool active, string? actor = null)
        {
            await using var scope = app.Scope();
            var svc = scope.Get<IStaffService>();
            svc.UserId = actor ?? await app.AdminIdAsync();
            return await svc.SetActive(id, active);
        }

        [Fact]
        public async Task Staff_list_has_role_tabs_with_counts()
        {
            foreach (var tab in new[] { "all", "doctor", "receptionist", "admin" })
            {
                await using var scope = app.Scope();
                var r = await scope.Get<IStaffService>().List(tab);
                Assert.True(r.Success, r.Message);
                var page = Assert.IsType<StaffPageVM>(r.Data);
                Assert.NotEmpty(page.Rows);
                if (tab != "all") Assert.All(page.Rows, row => Assert.Equal(tab, row.Role));
            }
        }

        [Fact]
        public async Task Seeded_invited_doctor_shows_as_invited()
        {
            await using var scope = app.Scope();
            var page = Assert.IsType<StaffPageVM>((await scope.Get<IStaffService>().List("doctor")).Data);
            Assert.Equal("invited", page.Rows.Single(r => r.UserName == "owais.qureshi").StatusKey);
        }

        [Fact]
        public async Task Invited_receptionist_sets_a_password_and_signs_in()
        {
            var invite = await InviteAsync("receptionist");
            var userName = await SetPasswordAsync(invite);

            using var s = await WebSession.StaffAsync(app, userName);
            await s.HtmlAsync("/dashboard/index");
            await s.HtmlAsync("/appointment/book");
            ResponseAssert.AccessDenied(await s.GetAsync("/admin/index"));
        }

        [Fact]
        public async Task An_invite_link_works_only_once()
        {
            var invite = await InviteAsync("receptionist");
            await SetPasswordAsync(invite);

            using var s = new WebSession(app);
            var html = await s.HtmlAsync($"/account/setpassword?userId={invite.UserId}&token={Uri.EscapeDataString(invite.Token)}");
            Assert.DoesNotContain("name=\"ConfirmPassword\"", html);
        }

        [Fact]
        public async Task A_tampered_invite_token_is_rejected()
        {
            var invite = await InviteAsync("receptionist");
            using var s = new WebSession(app);
            var html = await s.HtmlAsync($"/account/setpassword?userId={invite.UserId}&token=not-a-real-token");
            Assert.DoesNotContain("name=\"ConfirmPassword\"", html);
        }

        [Fact]
        public async Task Doctor_invite_creates_a_linked_doctor_profile()
        {
            int spec;
            await using (var db = app.NewDbContext())
                spec = await db.Specialization.Where(s => s.Name == "ENT").Select(s => s.Id).SingleAsync();
            var invite = await InviteAsync("doctor", spec);

            await using var db2 = app.NewDbContext();
            var doctor = await db2.Doctor.Include(d => d.Specializations).SingleAsync(d => d.UserId == invite.UserId);
            Assert.StartsWith("Dr. ", doctor.FullName);
            Assert.Contains(doctor.Specializations, s => s.SpecializationId == spec);
        }

        [Fact]
        public async Task Doctor_invite_without_specialization_is_refused()
        {
            await using var scope = app.Scope();
            var svc = scope.Get<IStaffService>();
            svc.UserId = await app.AdminIdAsync();
            var r = await svc.Invite(new StaffFormVM { Role = "doctor", FullName = "No Spec Doctor", Email = $"nospec{app.NextSerial()}@aims.edu.pk" });
            Assert.False(r.Success);
        }

        [Fact]
        public async Task Email_already_in_use_is_refused()
        {
            var email = $"dupe{app.NextSerial()}@aims.edu.pk";
            await InviteAsync("receptionist", email: email);
            await using var scope = app.Scope();
            var svc = scope.Get<IStaffService>();
            svc.UserId = await app.AdminIdAsync();
            var r = await svc.Invite(new StaffFormVM { Role = "receptionist", FullName = "Second Person", Email = email });
            Assert.False(r.Success);
            Assert.Contains("already has an account", r.Message);
        }

        [Fact]
        public async Task Renewing_an_invite_works_until_a_password_is_set()
        {
            var invite = await InviteAsync("receptionist");
            await using (var scope = app.Scope())
                Assert.True((await scope.Get<IStaffService>().RenewInvite(invite.UserId)).Success);
            await SetPasswordAsync(invite);
            await using (var scope = app.Scope())
            {
                var r = await scope.Get<IStaffService>().RenewInvite(invite.UserId);
                Assert.False(r.Success);
                Assert.Contains("already set a password", r.Message);
            }
        }

        [Fact]
        public async Task Deactivated_staff_cannot_sign_in_until_reactivated()
        {
            var invite = await InviteAsync("receptionist");
            var userName = await SetPasswordAsync(invite);

            Assert.True((await SetActiveAsync(invite.UserId, false)).Success);
            using (var s = new WebSession(app))
                Assert.Equal(HttpStatusCode.OK, (await s.LoginAsync(userName, MediSlotApp.Password)).StatusCode);

            Assert.True((await SetActiveAsync(invite.UserId, true)).Success);
            using (var s = new WebSession(app))
                ResponseAssert.Redirects(await s.LoginAsync(userName, MediSlotApp.Password), "/Dashboard/Index");
        }

        [Fact]
        public async Task Admin_cannot_deactivate_their_own_account()
        {
            var admin = await app.AdminIdAsync();
            var r = await SetActiveAsync(admin, false, actor: admin);
            Assert.False(r.Success);
            Assert.Contains("your own account", r.Message);
        }

        [Fact]
        public async Task Receptionist_details_can_be_edited()
        {
            var invite = await InviteAsync("receptionist");
            StaffFormVM form;
            await using (var scope = app.Scope())
                form = Assert.IsType<StaffFormVM>((await scope.Get<IStaffService>().Get(invite.UserId)).Data);
            form.Desk = "Counter 4 · Lab";
            await using (var scope = app.Scope())
            {
                var svc = scope.Get<IStaffService>();
                svc.UserId = await app.AdminIdAsync();
                var r = await svc.Update(form);
                Assert.True(r.Success, r.Message);
            }
            await using var db = app.NewDbContext();
            Assert.Equal("Counter 4 · Lab", await db.User.Where(u => u.Id == invite.UserId).Select(u => u.Desk).SingleAsync());
        }

        [Fact]
        public async Task Five_wrong_passwords_lock_the_account()
        {
            var invite = await InviteAsync("receptionist");
            var userName = await SetPasswordAsync(invite);
            using var s = new WebSession(app);
            for (var i = 0; i < 5; i++) await s.LoginAsync(userName, "Wrong1Password");
            var res = await s.LoginAsync(userName, MediSlotApp.Password);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Contains("Account locked", await res.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task Admin_pages_are_admin_only()
        {
            using (var admin = await WebSession.StaffAsync(app, "kashif.mahmood"))
            {
                foreach (var role in new[] { "", "?role=doctor", "?role=receptionist", "?role=admin" })
                    await admin.HtmlAsync("/admin/index" + role);
                await admin.HtmlAsync($"/admin/edit?id={await app.UserIdAsync("rabia.saleem")}");
                ResponseAssert.Redirects(await admin.GetAsync($"/admin/edit?id={await app.UserIdAsync("ayesha.khan")}"), "/doctor/edit");
            }
            using var reception = await WebSession.StaffAsync(app, "asma.javed");
            ResponseAssert.AccessDenied(await reception.GetAsync("/admin/index"));
            using var doctor = await WebSession.StaffAsync(app, "usman.tariq");
            ResponseAssert.AccessDenied(await doctor.GetAsync("/admin/index"));
        }
    }
}
