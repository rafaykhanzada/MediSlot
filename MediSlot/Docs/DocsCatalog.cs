namespace MediSlot.Docs
{
    /// <summary>One guide: its place in the sidebar, what search matches, and the partial that holds its text.</summary>
    public sealed record DocGuide(
        string Slug,
        string Title,
        string NavTitle,
        string Section,
        int Minutes,
        string[] Roles,
        string Summary,
        string Keywords,
        DateTime Updated,
        string[] Related)
    {
        public string Url => DocsCatalog.GuideUrl(Slug);
        /// <summary>Razor partial with the article body: Views/Docs/Guides/_{slug}.cshtml.</summary>
        public string Partial => $"Guides/_{Slug}";
    }

    /// <summary>A search hit (guides and the API reference share one list, as in the design).</summary>
    public sealed record DocHit(string Title, string Section, int Minutes, string Url);

    /// <summary>A dated entry in "What's new".</summary>
    public sealed record DocChange(DateTime Date, string Kind, string Title, string Text);

    /// <summary>
    /// The documentation's table of contents. Guides are static content (Razor partials) rather than database
    /// rows: they change with the code they describe, so they are reviewed and shipped together.
    /// </summary>
    public static class DocsCatalog
    {
        public const string Version = "v1.0";
        public const string HomeUrl = "/docs";
        public const string ApiUrl = "/docs/api";

        public static string GuideUrl(string slug) => $"/docs/guides/{slug}";

        private static readonly DateTime D8 = new(2026, 12, 8);
        private static readonly DateTime D10 = new(2026, 12, 10);

        public static readonly string[] Sections = ["Getting started", "Reception", "Doctors", "Billing & admin"];

        /// <summary>Sidebar order; previous / next follow it.</summary>
        public static readonly IReadOnlyList<DocGuide> Guides =
        [
            new("set-up-your-clinic", "Set up your clinic", "Set up your clinic", "Getting started", 3, ["Admin"],
                "Specializations, doctors, weekly hours and staff, in that order.",
                "setup set up new clinic start first admin configure", D10, ["specializations-and-fees", "weekly-availability", "staff-and-roles"]),
            new("roles-and-permissions", "Roles and permissions", "Roles & permissions", "Getting started", 3, ["Admin", "Receptionist", "Doctor"],
                "What admins, receptionists, doctors and patients can each see and do.",
                "role roles permission permissions access admin receptionist doctor patient who can", D10, ["staff-and-roles", "appointment-lifecycle"]),

            new("dashboard", "The reception dashboard", "Dashboard overview", "Reception", 3, ["Receptionist"],
                "Today's numbers, the live appointment table and the doctors on duty.",
                "dashboard today kpi live table waiting pending reception overview", D10, ["appointment-lifecycle", "calendar"]),
            new("register-a-patient", "Register a patient with CNIC and MR number", "Register a patient", "Reception", 3, ["Receptionist"],
                "Search first, then register with CNIC and mobile; the MR number is given on save.",
                "patient register new cnic mr number mobile duplicate search edit profile", D10, ["book-an-appointment", "patient-portal"]),
            new("book-an-appointment", "Book an appointment in five steps", "Book an appointment", "Reception", 4, ["Receptionist"],
                "Patient, visit type, doctor, slot, review. Clashes are caught on the server.",
                "book booking appointment slot opd emergency follow-up fee wizard conflict taken", D10, ["appointment-lifecycle", "weekly-availability"]),
            new("appointment-lifecycle", "Appointment lifecycle", "Appointment lifecycle", "Reception", 6, ["Receptionist", "Doctor"],
                "What each status means, who can change it, and what happens when a change isn't allowed.",
                "status statuses confirm check in check-in complete cancel no-show lifecycle transition blocked reschedule", D10, ["book-an-appointment", "todays-queue"]),
            new("calendar", "Calendar views", "Calendar views", "Reception", 2, ["Receptionist", "Doctor"],
                "The day view by doctor and the week view with load bars.",
                "calendar day week schedule view load", D10, ["dashboard", "weekly-availability"]),
            new("notifications", "Notifications and reminders", "Notifications", "Reception", 3, ["Receptionist", "Doctor"],
                "The bell, unread counts, and the 1-hour and day-before reminders.",
                "notification notifications bell alert reminder reminders sms unread urdu english", D10, ["appointment-lifecycle", "patient-portal"]),

            new("todays-queue", "Work the doctor's today queue", "Today's queue", "Doctors", 3, ["Doctor"],
                "Who is with you, who is waiting, and how to move to the next patient.",
                "queue doctor today waiting next patient start visit emergency", D10, ["visit-notes", "appointment-lifecycle"]),
            new("weekly-availability", "Open or close a doctor's hours", "Weekly availability", "Doctors", 3, ["Doctor", "Admin"],
                "The weekly grid of open hours, slot length, and hours that can't be closed.",
                "availability schedule hours slot close open doctor week grid leave", D10, ["book-an-appointment", "set-up-your-clinic"]),
            new("visit-notes", "Write visit notes", "Visit notes", "Doctors", 4, ["Doctor"],
                "Vitals, diagnosis, prescription with Urdu dosing, follow-up and tests ordered.",
                "visit notes record vitals diagnosis prescription medicine urdu follow-up tests complete", D10, ["visit-bill-and-invoice", "todays-queue"]),

            new("visit-bill-and-invoice", "Print a visit bill and A4 invoice", "Visit bill & invoice", "Billing & admin", 3, ["Receptionist"],
                "The bill opened at check-in, extras, collecting payment and the printable invoice.",
                "bill billing invoice print pdf pkr payment pay collect receipt extras void refund", D10, ["visit-notes", "appointment-lifecycle"]),
            new("staff-and-roles", "Add staff and set roles", "Staff & roles", "Billing & admin", 3, ["Admin"],
                "Invite links, deactivating accounts and what each role can do.",
                "staff role roles admin receptionist doctor permissions invite password deactivate", D10, ["roles-and-permissions", "set-up-your-clinic"]),
            new("specializations-and-fees", "Specializations and fees", "Specializations & fees", "Billing & admin", 2, ["Admin"],
                "The specialization list and each doctor's OPD, emergency and follow-up fees.",
                "specialization specializations fee fees price opd emergency follow-up pkr", D10, ["set-up-your-clinic", "book-an-appointment"]),
            new("patient-portal", "The patient portal", "Patient portal", "Billing & admin", 4, ["Receptionist", "Patient"],
                "Portal invites, patient sign-in, booking and cancelling from a phone.",
                "portal patient mobile phone invite sign in password book cancel urdu", D10, ["notifications", "register-a-patient"])
        ];

        /// <summary>The design's search list also carries the API reference.</summary>
        private static readonly (DocHit Hit, string Keywords)[] ApiEntries =
        [
            (new DocHit("Create an appointment (API)", "API reference", 5, ApiUrl), "api post appointment rest developer endpoint create"),
            (new DocHit("Webhooks and events", "API reference", 4, ApiUrl + "#webhooks"), "webhook webhooks event events api developer callback")
        ];

        /// <summary>The home page's numbered list.</summary>
        public static readonly string[] Popular =
            ["book-an-appointment", "appointment-lifecycle", "register-a-patient", "weekly-availability", "visit-bill-and-invoice"];

        /// <summary>Quick searches under the home search box.</summary>
        public static readonly (string Label, string Query)[] Chips =
            [("Check in a patient", "check in"), ("Close a doctor's hours", "close hours"), ("Print an invoice", "invoice"), ("Webhooks", "webhook")];

        public static readonly IReadOnlyList<DocChange> Changes =
        [
            new(D10, "NEW", "Documentation", "Guides for every role and the API reference, searchable from one page."),
            new(D8, "NEW", "Patient portal", "Patients sign in with CNIC or mobile to see visits and bills, book, and cancel before check-in."),
            new(D8, "NEW", "Notification centre and reminders", "An unread count in the top bar, a slide-over panel, and reminders one hour and the evening before each visit."),
            new(D8, "NEW", "Visit record, bill and A4 invoice", "Doctors write the visit record; the bill opens at check-in and prints as an A4 invoice."),
            new(new DateTime(2026, 12, 7), "NEW", "“Slot just got taken” handling in booking", "If another desk books the same slot while you're on the review step, you're offered the nearest free times instead of an error.")
        ];

        public static DocGuide? Find(string? slug) =>
            Guides.FirstOrDefault(g => string.Equals(g.Slug, slug, StringComparison.OrdinalIgnoreCase));

        public static DocGuide? Previous(DocGuide g) => Neighbour(g, -1);
        public static DocGuide? Next(DocGuide g) => Neighbour(g, +1);

        private static DocGuide? Neighbour(DocGuide g, int step)
        {
            var i = Guides.ToList().IndexOf(g) + step;
            return i >= 0 && i < Guides.Count ? Guides[i] : null;
        }

        /// <summary>Every word must appear in the title, section or keywords (as in the design's search).</summary>
        public static List<DocHit> Search(string? q)
        {
            var words = Words(q);
            if (words.Length == 0) return [];
            var guides = Guides.Select(g => (Hit: new DocHit(g.Title, g.Section, g.Minutes, g.Url), Hay: $"{g.Title} {g.Keywords} {g.Section} {g.Summary}"));
            var api = ApiEntries.Select(a => (a.Hit, Hay: $"{a.Hit.Title} {a.Keywords} {a.Hit.Section}"));
            return guides.Concat(api)
                .Where(x => words.All(w => x.Hay.Contains(w, StringComparison.OrdinalIgnoreCase)))
                .Select(x => x.Hit).ToList();
        }

        /// <summary>The same list for the page's live search (filtered in the browser, same rule).</summary>
        public static IEnumerable<object> SearchIndex() =>
            Guides.Select(g => new { t = g.Title, sec = g.Section, m = g.Minutes, href = g.Url, k = $"{g.Keywords} {g.Summary}" })
                .Concat(ApiEntries.Select(a => new { t = a.Hit.Title, sec = a.Hit.Section, m = a.Hit.Minutes, href = a.Hit.Url, k = a.Keywords }));

        public static string[] Words(string? q) =>
            (q ?? string.Empty).ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    }
}
