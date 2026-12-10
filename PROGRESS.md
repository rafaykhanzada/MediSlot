# MediSlot — build progress

_Autonomous run started 2026-12-07. See DECISIONS.md for every judgement call._

## Summary

**Built (8 modules, one local commit each, nothing pushed):** patients; doctors & specializations; admin / staff with invite links; doctor schedules and the booking wizard with a server-side clash check; appointment detail with lifecycle actions and the stale-update guard, calendar (day / week), doctor queue and a live dashboard; billing (visit record, bill, payments, printable A4 invoice, billing list); notifications (slide-over, page, unread counts, reminder worker); and the mobile patient portal (`/portal`: sign-in, home, visits & bills, alerts, booking, cancelling). 7 migrations; realistic seed data for every module.

**Verified:** clean full build (0 errors; remaining warnings are in pre-existing boilerplate files plus the AutoMapper advisory). All 7 migrations applied from scratch to a separate `MediSlot_Fresh` database, which then seeded itself from empty, and no model changes are pending. On that database, 66 screen routes return 200 for admin, reception, doctor and patient. The 5 other routes redirect on purpose by role: reception can't edit doctors or specializations, a doctor's "My profile" opens their doctor page, and admin's "Visits" opens the billing list. Key flows were exercised end to end: booking clash, stale transitions, check-in → bill → notes → payment, notifications, portal invite → set password → sign-in, portal booking and cancel, and invoice ownership.

**Stubbed / needs a decision** (details under "Needs review" in DECISIONS.md):
- No email or SMS sender. Staff and portal invites are copy-paste links, reminders appear only in the app, and portal sign-in uses a password rather than a one-time code.
- No refund records and no discount UI.
- No per-date schedule exceptions.
- AutoMapper 13.0.1 security advisory (pre-existing package).
- The local dev database was seeded before a fix that makes doctor–patient pairings realistic. Reseed it if that matters.

**Review first:**
1. `AppointmentService` booking and lifecycle: clash check, transitions, role scopes including the new patient scope.
2. `BillingService.Pay` / row-version handling.
3. `PortalController`'s access guard and `PortalService.FindLoginAsync`, which is patient sign-in by CNIC or mobile.
4. The "Needs review" list in DECISIONS.md.

## Checklist

### 0. Groundwork
- [x] Roles: Admin, Receptionist, Doctor, Patient (seeded)
- [x] Role-aware sidebar with real links

### 1. Patients
- [x] Model + migration (`AddPatients`)
- [x] Service + repository + unit of work
- [x] Patients list (search name/CNIC/phone, gender filter, paging, live results) — last-visit / next-appointment columns and the visit + doctor filters are wired in module 4
- [x] Register / edit patient form (server + client validation, CNIC/phone formatting, duplicate check)
- [x] Patient profile (header, details, clinical flags, tabs) — history / visits / bills tabs fill in as modules 4–6 land
- [x] Seed data
- [x] Build, run, commit

### 2. Doctors & Specializations
- [x] Models + migration (`AddDoctors`), many-to-many doctor ↔ specialization with a primary flag
- [x] Doctors directory (list, filter by specialization pills, duty badge, profile card, fees) — weekly availability grid lands with schedules in module 4
- [x] Doctor create / edit (specializations, fees, slot length, room, leave / on-call)
- [x] Specializations CRUD (`/specialization/index`, shared card partial reused on the Admin page)
- [x] Seed data (11 specializations, 6 doctors with Doctor-role accounts)
- [x] Build, run, commit

### 3. Admin
- [x] Staff list on the existing user/role tables (role tabs with counts, status: Active / On leave / Invited / Inactive), migration `AddStaffDesk`
- [x] Add staff member (role cards; doctor → creates the doctor profile; receptionist → desk) with an invite link to set a password
- [x] Edit staff (receptionist/admin; doctors go to their doctor profile, which now syncs the sign-in account), deactivate / reactivate, new invite link
- [x] Set-password page for invite links (`/account/setpassword`)
- [x] Specializations card on the same page (shared partial)
- [x] Seed data (2 receptionists, 1 admin from the design)
- [x] Build, run, commit

### 4. Schedules & booking
- [x] DoctorSchedule + Appointment + AppointmentEvent models, migration `AddScheduling`, filtered unique slot index `UX_tblAppointment_DoctorSlot`
- [x] Weekly availability grid on the Doctors page (open/close hours, hours with bookings locked, slot length; admin or the doctor), live duty badges
- [x] Booking wizard: patient (live search) → type → doctor (spec filter, next free, fee) → date & slot → review & confirm → done
- [x] Server-side clash check (serializable, retry-safe transaction + unique index + same-patient overlap) and the slot-conflict variant with nearest free times — verified with two simultaneous bookings
- [x] Patients list: last visit / next appointment columns, visit and doctor filters; profile: next appointment, history, visits
- [x] Seed schedules + ~1,080 appointments with activity logs
- [x] Build, run, commit

### 5. Appointment detail, calendar, queue
- [x] Appointment detail: stepper, actions by role, cancel (reason) / No-show / reschedule dialogs, activity log, reminders, billing card
- [x] Stale variant: status + row-version check, "Transition blocked" dialog (409), rejected attempt logged
- [x] Calendar: day view by doctor (off-duty / break / leave hatching, now line), week view with load bars
- [x] Doctor queue: in consultation, waiting (emergencies first), start visit, No-show, earlier today; sidebar waiting count
- [x] Dashboard wired to live data (KPIs, live table with Confirm / Check-in, reminders, doctors on duty)
- [x] Build, run, commit (no schema change; visit notes move to module 6 with the visit record)

### 6. Billing
- [x] VisitRecord / VisitMedicine / ServiceItem / Invoice / InvoiceItem / Payment models + migration (`AddBilling`)
- [x] Visit record & bill: doctor's notes (vitals, complaint, diagnosis, prescription with Urdu, follow-up, tests ordered), save & complete; bill opened at check-in, extras, collect payment, void on cancel after check-in, row-version guard
- [x] Printable A4 invoice (print / save as PDF, amount in words)
- [x] Billing list with KPIs + payment status pills; doctor's visit records; bill on the appointment detail and patient profile
- [x] Seed data (service catalogue, visit records and bills for completed visits)
- [x] Build, run, commit

### 7. Notifications
- [x] Notification + NotificationRead models + migration (`AddNotifications`)
- [x] Created on booking, confirmation, check-in, cancellation, No-show, reschedule, completion (bill) and payment; reminder worker for 1-hour and day-before reminders
- [x] Top-bar slide-over + unread count (top bar and sidebar), notifications page, tabs / subscriber / unread filters, toggle read, mark all read
- [x] Seed data (last three days of activity)
- [x] Build, run, commit

### 8. Patient portal
- [x] Patient sign-in at `/portal` (CNIC or mobile + password; one-time codes need an SMS gateway, see Needs review), separate Patient role and mobile layout
- [x] Front-desk portal invite on the patient profile → set-password link
- [x] Home, visits & bills (own invoices, printable), alerts, book (doctor → time → confirm), cancel (mobile-first, English / Urdu toggle)
- [x] Seed data (portal logins for three design patients); no schema change (`Patient.UserId` already existed)
- [x] Build, run, commit

### Final
- [x] Full build, migrations from scratch on a fresh database (`MediSlot_Fresh`; the dev `MediSlot` database was left as is)
- [x] Every route returns 200 / screens clicked through (66 routes across four roles; 5 intentional role redirects)
- [x] Summary written above

### 9. Automated tests (added 2026-12-10)
- [x] `MediSlot.Tests`: xUnit integration tests that start the app in memory on a throw-away SQL Server database, one file per module (startup, account, patients, doctors, admin, booking, lifecycle, billing, notifications, portal, every screen by role, docs)
- [x] 294 tests pass (`dotnet test MediSlot.Tests`)

### 10. Documentation (added 2026-12-10)
- [x] `/docs` home: hero search (server `?q=` plus live filtering), popular chips, role paths, popular guides, lifecycle card, clinic setup steps, What's new, help
- [x] 15 guides at `/docs/guides/{slug}` with sidebar filter, breadcrumb, role tags, copy link, print, "On this page", related, feedback, previous / next; text checked against the app (see DECISIONS.md §9)
- [x] API reference at `/docs/api` as designed (code and response tabs, copy buttons). There is no real API yet, see Needs review
- [x] Dark mode, print styles, keyboard (Ctrl K, tab arrows)
- [x] Tests: every page, every link and anchor, icons, search, feedback; checked in a browser (light and dark)

### 11. Toasts and notification panel redesign
- [x] Toasts: tinted icon, title + body + reference line, up to two actions, top-right stack of 3, 6 s timer with pause, errors stay
- [x] Appointment status toasts with `APT-… · patient`, "View notifications" / "Open visit & bill", stale-page error toast
- [x] Notification panel: new count, underline tabs, toolbar with switch, New / Earlier groups, Delivered/Seen, row actions
- [x] Tests: M13 (10 cases); 242 pass
- [ ] Visual check in a browser (the Chrome extension was not connected)

### 12. OOP pillars and design patterns (course brief)
- [x] Encapsulation: Cnic, PhoneNumber, SlotTime value objects (private fields, validated creation)
- [x] Inheritance + polymorphism + abstraction: Person → Patient; Staff → Doctor, Receptionist, Administrator; used for lifecycle permissions and the activity log
- [x] State: one class per status, illegal moves throw; the lifecycle runs through them
- [x] Observer: publisher + patient / doctor / console-log notifiers; all notifications and reminders go through it
- [x] Factory: AppointmentFactory (OPD / Follow-up / Emergency) and UserFactory; no stray `new Appointment` / `new User`
- [x] "Send reminder now" for the demo; console log line for every event
- [x] Tests: M14 (52 cases, includes the demo flow); 294 pass
- [x] Documentation PDF: chapter 6 (OOP & patterns, UML), use case diagram with «include»/«extend», state diagram naming the classes, demo script
- [ ] Hand-drawn use case diagram (students draw it; Figure 1 in the PDF is the reference)
