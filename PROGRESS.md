# MediSlot — build progress

_Autonomous run started 2026-12-07. See DECISIONS.md for every judgement call._

## Summary

_(written at the end of the run)_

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
- [ ] Build, run, commit

### 2. Doctors & Specializations
- [ ] Models + migration (`AddDoctors`)
- [ ] Doctors directory (list, filter by specialization, availability today)
- [ ] Doctor create / edit (specialization relation, fee, slot length, room)
- [ ] Specializations CRUD
- [ ] Seed data
- [ ] Build, run, commit

### 3. Admin
- [ ] Staff list (users + roles, active/inactive)
- [ ] Add / edit staff (role, link doctor profile), deactivate / reactivate
- [ ] Specializations tab
- [ ] Build, run, commit

### 4. Schedules & booking
- [ ] DoctorSchedule + Appointment models + migration (`AddScheduling`), unique slot index
- [ ] Weekly schedule editor per doctor
- [ ] Booking flow: patient → doctor → date → slot → type/reason → confirm
- [ ] Server-side clash check (transaction + filtered unique index) and slot-clash UI variant
- [ ] Seed schedules + appointments
- [ ] Build, run, commit

### 5. Appointment detail, calendar, queue
- [ ] Appointment detail (status actions, timeline, out-of-date / stale variant)
- [ ] Calendar (day / week by doctor)
- [ ] Doctor queue (Waiting → In consultation → Done / No-show, visit notes)
- [ ] Dashboard wired to live data
- [ ] Build, run, commit

### 6. Billing
- [ ] Invoice + InvoiceItem models + migration (`AddBilling`)
- [ ] Visit bill (line items, discount, payment)
- [ ] Printable invoice
- [ ] Billing list + payment status
- [ ] Build, run, commit

### 7. Notifications
- [ ] Notification model + migration (`AddNotifications`)
- [ ] Created on booking, cancellation, invoice events
- [ ] Top-bar panel + unread count, notifications page, mark read
- [ ] Build, run, commit

### 8. Patient portal
- [ ] Patient sign-in (CNIC / mobile + one-time code), separate Patient role
- [ ] My appointments, book appointment, my invoices (mobile-first)
- [ ] Build, run, commit

### Final
- [ ] Full build, migrations from scratch on a fresh database
- [ ] Every route returns 200 / screens clicked through
- [ ] Summary written above
