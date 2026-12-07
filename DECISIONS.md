# Decisions log

Judgement calls made during the autonomous build (2026-12-07). Each entry: what was chosen and why.

## Needs review

_(items that are stubbed or need a human decision)_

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
