# Decisions log

Judgement calls made during the autonomous build (2026-12-07). Each entry: what was chosen and why.

## Needs review

_(items that are stubbed or need a human decision)_

- **Staff invites are not emailed.** There is no email sender in the project. "Add staff member" creates the account without a password and shows the admin a one-time set-password link (Identity reset token, valid 24 hours) to copy and send. The button says "Create invite" and the email hint says the admin gets a link, instead of the design's "Send invite" / "An invite … is sent here", so the screen doesn't claim an email went out. To finish: add an `IEmailSender`, email the link from `StaffService.Invite`, and restore the design copy.
- **Reminders and alerts are in-app only; no SMS is sent.** A background worker (`ReminderWorker`, every minute) writes the 1-hour and day-before (6 PM batch) reminders into the notification centre, and every booking / status change / payment writes its notification. The "SMS" / "SMS + App" channel labels show what would be texted, but there is no SMS gateway in the project. To finish: plug an SMS provider into `NotificationService.SaveAsync` for patient-audience items and record delivery. The detail page's reminder lines are still computed from times and flags.
- **Refunds are a note, not a transaction.** When a checked-in visit is cancelled or marked No-show, its bill is voided with "… after check-in · refund due". There is no refund payment record or refund screen. Decide how refunds are paid out and recorded.
- **No discounts in the UI.** Invoices have a `Discount` column (shown on the bill and invoice, always 0) but no screen sets it, as the design shows none. Decide who may give discounts and how they are approved.
- **AutoMapper 13.0.1 has published high-severity advisories (NU1903).** This is a pre-existing package; the build now warns about it. Upgrading wasn't part of this run. Review and upgrade it.
- **No per-date schedule exceptions.** Doctors' availability is a weekly template plus the on-leave flag. A one-off day off or extra session needs either a "schedule exceptions" table or temporarily editing the week. Decide whether that is needed.

## General

- **Roles.** The design has four roles (Admin, Receptionist, Doctor, Patient). Added `Receptionist`, `Doctor` and `Patient` to `ApplicationRole` alongside the existing `Admin`, `User`, `Guest` (kept so nothing that references them breaks). The sidebar shows the design's item set for each role; `User`/`Guest` get the receptionist set.
- **Architecture.** Every module follows BOILERPLATE_GUIDE §5: entity (`HasIdDate`) → `DbSet` + `tbl{Entity}` → VM in `Core/Data/DTO` → AutoMapper map in `MappingRegister` → repository → `IUnitOfWork` property → service returning `ResultModel` → controller → views. Services are registered in `DependencyRegister`. Queries that need joins or projections are written as IQueryable in repository methods instead of the base `Get(...)` (G4: the base returns IEnumerable and would filter in memory).
- **Routes.** The default route has no `{id?}` segment (G19), so ids are passed as query strings (`/patient/profile?id=5`), as the guide prescribes.
- **Soft delete.** Records are soft-deleted (`DeletedOn`, `IsActive=false`) as in the guide; lists filter `DeletedOn == null`.
- **Dates and times.** Stored as local server time (`DateTime.Now`), matching the existing `CreatedOn` convention. Clinic is single-timezone (Lahore).
- **Currency.** PKR, stored as `decimal(18,2)`.
- **Seed data.** A development-only `DemoDataSeeder` runs after the role/admin seed when the environment is Development and the tables are empty. All seeded staff and patient accounts use the `DefaultPass` user-secret, the same as the admin account, so no new credential is introduced.
- **Alerts.** `_Alerts` rendered messages with `Html.Raw`; changed to encoded output because messages can now contain user-entered names.

## 1. Patients

- **Extra fields.** The profile design shows Urdu name, blood group, emergency contact, allergies and conditions, but the form design has no inputs for them. Added a third form section, "Medical & emergency", in the same fieldset style so those profile values can be entered.
- **MR number.** `MR-{year}-{5-digit sequence}`, generated on save from the highest number of the current year (unique index guards races).
- **CNIC uniqueness.** Enforced three ways: live duplicate check on the form (JSON endpoint), a check in the service before saving, and a filtered unique index (`DeletedOn IS NULL`) in the database.
- **Normalisation.** CNIC is stored as `12345-1234567-1`, mobile as `+92 3XX XXXXXXX`. Search compares digits, so any of the formats the design lists match.
- **Live search.** The list is a plain GET form (works without JS). With JS, typing or changing a filter fetches the same URL and swaps the results region — the design's as-you-type filtering, with paging kept server-side.
- **Permissions.** Admin and Receptionist can register/edit; Doctors can search and view (the design gives doctors a "Patients" item). Admin's sidebar has no Patients item in the design, so admins reach patients from other screens (booking, appointments) or the URL.
- **No delete in the UI.** The design has no delete action for patients (medical records are kept). The service has a soft-delete method for completeness; no route exposes it.
- **Format-guide hint.** The design's "Try typing 3520212345671 to see a duplicate warning" is demo copy; it was dropped.
- **Visual checks.** The dev session cookie is not read by the agent, so authenticated pages were checked by saving them (curl, signed in) into an untracked `wwwroot/_snap/` folder and viewing them in Chrome. The folder is git-excluded and deleted at the end.

## 2. Doctors & Specializations

- **Doctor ↔ specialization is many-to-many.** The design shows doctors with two chips (e.g. Cardiology + Echocardiography), so a join table `DoctorSpecialization` with an `IsPrimary` flag decides which one is shown first in lists and on booking.
- **Doctor is a profile, not a user.** `Doctor` has its own table with an optional `UserId` link to the Identity account (filtered unique index). This keeps the clinical/fee data out of `tblUser`, and lets an admin create a doctor before the account exists.
- **Fees.** OPD and Follow-up are required; an empty Emergency fee means "Not offered" (stored as `NULL`).
- **Duty badge.** Until schedules exist, the badge comes from the profile flags (On leave / On call / On duty). Module 4 refines it from today's hours ("Until 3 PM", "Off today").
- **Admin buttons.** The Doctors design has no add/edit buttons; "Add doctor" and "Edit profile" were added for admins only (same button styles), because otherwise doctor profiles can't be maintained outside Staff.
- **Specializations.** The design shows specializations as a card on the Admin page. The card is a partial, also served on its own at `/specialization/index` (Admin sidebar item "Specializations"). A specialization with doctors can't be removed (button disabled + server check), so bookings never point at a missing specialization.
- **Specialization pills** on the Doctors page only list specializations that have at least one doctor; the count in the subtitle includes all of them.
- **Seeded doctor emails** use `@citycare.pk` (the clinic in the design); usernames are `firstname.lastname`.

## 3. Admin

- **Built on the existing Identity tables.** Staff = users in the Admin, Receptionist or Doctor role (`tblUser` + roles); no separate staff table. A user with several roles is listed under the most privileged one. One new column, `tblUser.Desk` (migration `AddStaffDesk`), for the receptionist's desk.
- **Status** is derived, not stored: Inactive (`IsActive = false`) › Invited (no password yet) › On leave (doctor profile flag) › Active. The design has no "Inactive" state; it was added (grey dot) because the brief asks for deactivate/reactivate.
- **Deactivate** sets `IsActive = false` (login already refuses inactive users) and changes the security stamp so open sessions end at the next check. A deactivated doctor's profile is also set inactive and disappears from the directory. You can't deactivate yourself or the last active admin, or demote yourself / the last admin.
- **Role tabs** are links (`/admin/index?role=doctor`), not client-side tabs, so the counts and the list come from the server and the URL is shareable. They use the design's segmented-control look.
- **Editing.** Receptionists and admins are edited on `/admin/edit` (role can switch between Receptionist and Admin). Doctors are edited on their doctor profile; saving it now copies name/email/mobile to the doctor's sign-in account. Turning a receptionist/admin into a doctor isn't offered (add them as a doctor instead).
- **Doctor invite** creates both the account and a doctor profile with the chosen specialization, PMDC number and fees (defaults 2,000 / 4,000 / 1,000 as in the design); other profile fields are filled in later on the doctor profile.
- **User names** come from the email's local part (`owais.qureshi`), with a number added if taken. Staff can sign in with either.
- **Seeded** Rabia Saleem and Asma Javed (receptionists) and Kashif Mahmood (admin) from the design, plus Dr. Owais Qureshi (ENT) left in the "Invited" state, as in the design's after-invite view.

## 4. Schedules & booking

- **Weekly template, not per-date.** Availability is a recurring weekly pattern (`tblDoctorSchedule`: doctor, weekday, hour). The grid shows the current week's dates (as in the design) but changes apply to every week. Leave is the existing on-leave flag. Per-date exceptions (a single day off) are not modelled — see Needs review.
- **Clinic hours** are fixed in code (`ClinicHours`): Monday–Saturday, 9 AM–1 PM and 3–8 PM, break 1–3 PM, Sunday closed, as the design states.
- **Slots** come from the open hours and the doctor's slot length (15/20/30 min). A slot is booked if any live appointment overlaps it, past if it has started.
- **Locked hours.** An hour can't be closed while there are upcoming live appointments on that weekday and hour (any future week); the cell shows how many and explains why when clicked. The server refuses too.
- **Who edits hours:** admins, and doctors for their own grid ("Availability" in the doctor sidebar). Receptionists see it read-only.
- **Double booking is prevented three ways:** (1) the slot picker only offers free slots; (2) booking re-checks the slot and the patient's own overlaps inside a serializable transaction; (3) a filtered unique index on (DoctorId, Start) for non-cancelled rows. The context uses SQL Server retry-on-failure, so the transaction runs through the execution strategy (`IUnitOfWork.InTransactionAsync`), which also means a deadlock between two simultaneous bookings is retried and the loser sees "just got taken". Verified by posting the same slot from two receptionists at once: one 302, one 409 with alternatives.
- **The conflict variant** (BookingConflict) is shown both when the confirm POST loses the race (HTTP 409) and when the review step is opened for a slot that has meanwhile been taken. The design's copy "Another receptionist (Counter 2) booked it…" was generalised to "Someone else booked it a moment ago", because the other booking may come from the portal.
- **Wizard state lives in the query string** (`/appointment/book?patientId=…&type=…&doctorId=…&date=…&time=…&step=…`), so each step is a plain link, back/forward work, and the server re-validates every choice on each step (a doctor who goes on leave or a slot that gets taken drops out).
- **New bookings start as "Requested"** (as in the design's done state). Same-day bookings can't schedule the 1-day reminder; the checkbox is disabled with a note.
- **Same patient, same time:** refused with a message naming the other appointment.
- **A reason-for-visit field** was added to the review step (optional); the appointment, queue and profile show it.
- **Emergency:** doctors without an emergency fee are shown but disabled ("No emergency cover"); on-call doctors are listed first and labelled "On call now". Emergencies still take a slot.
- **Appointment numbers** are `APT-{n}` from a running number (unique index; allocated inside the booking transaction).
- **Duty badges** on the Doctors page now use today's hours: On leave, On call, On duty, "Until 1 PM" (last block ends within two hours), "From 4 PM", "Off today".
- **Seed data** is generated relative to the moment the database is seeded: ~10 weeks of history (completed / no-show / cancelled) and the next 6 days (requested / confirmed), with today's appointments progressed according to the time of day. The design's two walk-through appointments (Ahmed Raza 4:30 PM, Imran Siddiqui 5:00 PM with Dr. Ayesha Khan) are only created if those times are still ahead when seeding runs. This run seeded at 11 PM, so today's clinic day is already finished in the dev database.

## 5. Appointment detail, calendar, queue
- **No migration for this module.** The lifecycle columns (confirmed / checked-in / started / completed / cancelled times, queue number, cancel reason, row version) were added with the scheduling migration; nothing new was needed.
- **Out-of-date pages.** Every action posts the status the page was showing. If the server's status differs, nothing changes, a "{Action} rejected" event ("Server status was Cancelled · no change made") is logged and the page comes back (HTTP 409) with the design's "Transition blocked" dialog naming who changed it and when. A race between two saves is caught by the `RowVersion` concurrency token and handled the same way. From the queue or dashboard the refusal shows as an error toast instead.
- **Who can do what.** Reception and admin can confirm, check in, cancel, mark No-show, complete and reschedule. A doctor can only start a visit, complete it or mark No-show, and only for their own patients. Rules on top of the transition table: check-in only on the appointment's day; No-show from Confirmed only after the 15-minute grace period (the button is disabled until then); one visit in consultation per doctor at a time; Confirm only before the appointment ends.
- **Checked-in → No-show added.** The design's table has no exit for a checked-in patient who leaves; the queue's "Waiting → Done / No-show" needs one, so the queue has a small "No-show" button per waiting patient ("Called, but the patient had left").
- **In consultation** shows on the stepper's third step as "In consultation" (the design's stepper has four steps). Completing from Checked-in directly is still allowed, as in the design.
- **Reschedule** offers the same doctor's free times on the appointment's day (today if that day has passed), inside a serializable transaction with the slot index as the final guard.
- **Queue "Write notes & complete"** opens the visit record & bill screen (module 6).
- **Calendar** day view shows the whole clinic day (9 AM–8 PM, break hatched) with a column per active doctor; hours outside a doctor's weekly hours are hatched "Off duty", doctors on leave "On leave". Blocks are placed with minute/length classes (no inline styles). Week view links each cell to that day. Doctors see only their own column/row ("My schedule").
- **Dashboard** table shows a window from one hour ago to 2½ hours ahead (as in the design's "2:30–5 PM window"); outside clinic hours it shows the whole day. Doctors land on their queue instead of the dashboard.

## 6. Billing
- **One bill per appointment, opened at check-in.** Check-in creates the invoice with the consultation line (fee by appointment type) and records the fee as paid at check-in (cash), matching the design's "Paid at check-in (cash)". Completing the visit finalises it; extras ordered by the doctor are added as lines. Cancelled / No-show after check-in voids it ("refund due"). Visits completed before billing existed get their bill on first view.
- **Visit record** is written by the patient's doctor (or an admin) on the visit record & bill screen while the visit is checked-in or in consultation: vitals, complaint (prefilled from the booking note), diagnoses (semicolon-separated → chips), prescription rows with an Urdu dose column, follow-up text + suggested interval, and tests ordered. "Save & complete visit" saves and moves the appointment to Completed through the same lifecycle rules (stale check included). After completion the record is read-only, as in the design.
- **Extras** come from a small catalogue (`tblServiceItem`: ECG, lipid profile, echo, CBC, …). The doctor ticks them in the record; reception can still toggle them on the bill (the design's checkboxes) until the bill is paid beyond the new total. The bill list shows three, the rest sit behind "More tests & procedures".
- **Payment** collects the balance in one go with a method (cash / card / bank transfer); partial collection isn't offered. Every change to a bill checks its `RowVersion`, so a second counter working from an older page gets "The bill changed since you opened it" instead of a double charge.
- **No SMS receipt.** The design's paid state says "receipt sent by SMS"; there is no SMS gateway, so it says "receipt ready to print".
- **Printable invoice** is its own A4 page (`/billing/invoice?id=`) on the minimal layout, with a print toolbar hidden in print. "Download PDF" opens the same page; the browser's "Save as PDF" produces the file, so no PDF library was added. `?print=1` opens the print dialog. Amount in words uses thousand / lakh / crore. The clinic address and phone lines in the design are placeholders; they show only if `Clinic:Address` / `Clinic:Phone` are configured. The Urdu follow-up line is shown for the standard intervals (1 week, 2 weeks, 1 month, 3 months).
- **Billing list** (`/billing/index`, Admin + Reception) has no artboard; it is built from the existing KPI, pill, table and pager components: collected today, outstanding, billed this month; status pills; search by invoice, patient, MR, CNIC or phone; Collect / Invoice row actions. Doctors get "Visit records" (`/billing/visits`): their completed visits with diagnoses, follow-up and bill status.
- **Seed data**: 12 service items; a visit record (specialization-appropriate complaint, diagnosis, medicines with Urdu, follow-up) and a bill for every seeded completed visit; about a third of last week's visits with tests still have the tests unpaid (partly paid), a few older ones too.

## 7. Notifications
- **Model.** `tblNotification` holds one row per alert with its audience (patient or doctor), audience label ("Patient · Ahmed Raza"), channel, type (reminder / status, the panel's tabs), icon kind and links to the appointment / invoice. Read state is per signed-in user (`tblNotificationRead`), so two receptionists each have their own unread count. Reminders carry a unique key so the worker never writes one twice.
- **Who sees what.** Admin and reception see everything, with the design's Everyone / Patients / Doctors filter; a doctor sees the doctor-audience alerts for their own patients; a patient (portal, module 8) sees their own. The design shows the panel to reception; admins get the same view.
- **Events.** Booking (patient + doctor), confirmed (patient), checked-in (doctor, with queue position and who did it), cancelled (patient by SMS + doctor), No-show (doctor), completed with the bill total (patient), rescheduled (both), payment received (patient). Wording follows the design's examples; "Reply 1 to confirm, 2 to cancel" was dropped because there is no SMS reply handling.
- **Window.** The panel, page and unread count cover the last 14 days, newest first, up to 100 items. "Mark all read" marks everything in that window.
- **Panel.** The top-bar Alerts button opens the design's slide-over, loaded from `/notification/panel`; tabs, subscriber pills, "Unread only", the row toggle (read ↔ unread, as in the design) and "Mark all read" reload it in place and update the top-bar and sidebar counts. Without JavaScript the button goes to `/notification/index`, the same list as a page, which is also the sidebar item. Esc or the backdrop closes the panel.
- **"Reminder settings" link** in the design's footer was left out: there is no reminder settings screen (reminder times are fixed: 1 hour before, 6 PM the day before). The footer shows the window instead.
- **Seed data.** Notifications for the last three days of seeded activity (status changes and the reminders that would have gone out). Anything older than 90 minutes at seeding starts as read for every staff and doctor account.
