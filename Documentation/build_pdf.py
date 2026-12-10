"""
Builds the A4 project documentation PDF for the AIMS appointment system.

    python -I Documentation/build_pdf.py

Writes AIMS_Project_Documentation.html (the source) and AIMS_Project_Documentation.pdf next to this file.
The PDF is printed by Microsoft Edge (or Chrome) in headless mode. It is printed twice: the first pass finds
the page each section starts on (PyMuPDF), the second fills those numbers into the table of contents.
"""
import html
import re
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

import pymupdf as fitz

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
HTML_OUT = HERE / "AIMS_Project_Documentation.html"
COVER_IMAGE = (HERE / "assets" / "AIMS_Hospital.jpg").as_uri()
PDF_OUT = HERE / "AIMS_Project_Documentation.pdf"
FONT = (ROOT / "MediSlot" / "wwwroot" / "assets" / "fonts" / "inter" / "inter-v20-latin.woff2").as_uri()

BROWSERS = [
    r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Google\Chrome\Application\chrome.exe",
]

STUDENTS = [
    ("2380171", "Shahrose Islam"),
    ("2580142", "Abdul Qadeer Gorar"),
    ("2580143", "Abdul Rafay Khan"),
    ("2580144", "Abdul Rehman"),
    ("2580145", "Abdul Samad"),
]
TEACHER = "Rohit Kumar"
SUBJECT = "Software Engineering"
CLASS = "BSSE - 3B"
TERM = "Fall 2026"
DATE = "December 2026"
UNIVERSITY = "SZABIST University"
UNIVERSITY_FULL = "Shaheed Zulfikar Ali Bhutto Institute of Science and Technology"
CAMPUS = "Karachi"

TEAL, TEAL_D, INK, MUTED, LINE = "#0F766E", "#115E59", "#0F172A", "#64748B", "#E2E8F0"
E = html.escape


# ----------------------------------------------------------------------------------------------- SVG helpers

def svg(w, h, body, label):
    return (f'<svg class="fig-svg" viewBox="0 0 {w} {h}" role="img" aria-label="{E(label)}" '
            f'xmlns="http://www.w3.org/2000/svg" font-family="Inter, Segoe UI, sans-serif">'
            '<defs><marker id="ah" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">'
            f'<path d="M0 0L10 5L0 10z" fill="{MUTED}"/></marker>'
            '<marker id="aht" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">'
            f'<path d="M0 0L10 5L0 10z" fill="{TEAL}"/></marker>'
            '<marker id="tri" viewBox="0 0 12 12" refX="11" refY="6" markerWidth="11" markerHeight="11" orient="auto-start-reverse">'
            f'<path d="M0 0L12 6L0 12z" fill="#FFFFFF" stroke="{MUTED}" stroke-width="1.2"/></marker>'
            '<marker id="open" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="8" markerHeight="8" orient="auto-start-reverse">'
            f'<path d="M0 0L10 5L0 10" fill="none" stroke="{MUTED}" stroke-width="1.4"/></marker></defs>'
            f'{body}</svg>')


def rect(x, y, w, h, fill="#FFFFFF", stroke=LINE, r=8, sw=1.2):
    return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{r}" fill="{fill}" stroke="{stroke}" stroke-width="{sw}"/>'


def text(x, y, s, size=11, weight=400, fill=INK, anchor="middle"):
    return f'<text x="{x}" y="{y}" font-size="{size}" font-weight="{weight}" fill="{fill}" text-anchor="{anchor}">{E(s)}</text>'


def arrow(x1, y1, x2, y2, color=MUTED, dash=False, teal=False):
    d = ' stroke-dasharray="4 3"' if dash else ""
    m = "aht" if teal else "ah"
    return f'<line x1="{x1}" y1="{y1}" x2="{x2}" y2="{y2}" stroke="{color}" stroke-width="1.4"{d} marker-end="url(#{m})"/>'


def architecture_svg():
    rows = [
        ("Clients", "Staff browser (desktop)  ·  Patient browser (mobile portal)  ·  Public docs", "#F8FAFC", "#CBD5E1"),
        ("MediSlot (Web)", "Controllers  ·  Razor views  ·  Tag helpers  ·  Identity sign-in  ·  wwwroot  ·  ReminderWorker", "#F0FDFA", "#5EEAD4"),
        ("Service", "Business rules  ·  Validation  ·  Booking & lifecycle  ·  Billing  ·  Notifications  ·  ResultModel", "#ECFDF5", "#86EFAC"),
        ("UnitofWork", "One DbContext per request  ·  Repository properties  ·  Transactions & retry strategy", "#EFF6FF", "#93C5FD"),
        ("Repository", "Generic repository + feature repositories  ·  IQueryable queries and projections", "#F5F3FF", "#C4B5FD"),
        ("Core", "Entities  ·  DTOs / view models  ·  ApplicationDbContext  ·  Migrations  ·  Constants & utilities", "#FFFBEB", "#FCD34D"),
        ("SQL Server", "tbl* tables  ·  Identity tables  ·  Unique & filtered indexes  ·  Row-version columns", "#F8FAFC", "#CBD5E1"),
    ]
    out, y = [], 8
    for i, (name, desc, fill, stroke) in enumerate(rows):
        out.append(rect(8, y, 664, 46, fill, stroke))
        out.append(text(24, y + 20, name, 12.5, 700, INK, "start"))
        out.append(text(24, y + 37, desc, 10, 400, "#334155", "start"))
        if i < len(rows) - 1:
            out.append(arrow(340, y + 46, 340, y + 62))
        y += 62
    return svg(680, y - 6, "".join(out), "Five-layer architecture")


STATUS = {
    "Requested": ("#FEF3C7", "#92400E"), "Confirmed": ("#DBEAFE", "#1E40AF"), "Checked-in": ("#EDE9FE", "#5B21B6"),
    "In consultation": ("#CCFBF1", "#115E59"), "Completed": ("#DCFCE7", "#166534"),
    "Cancelled": ("#F1F5F9", "#991B1B"), "No-show": ("#FFE4E6", "#9F1239"),
}


CLASS_OF = {"Requested": "RequestedState", "Confirmed": "ConfirmedState", "Checked-in": "CheckedInState",
            "In consultation": "InConsultationState", "Completed": "CompletedState", "Cancelled": "CancelledState", "No-show": "NoShowState"}


def node(x, y, name, w=100, h=46):
    bg, fg = STATUS[name]
    return (rect(x, y, w, h, bg, fg, 14, 1.2) + text(x + w / 2, y + 20, name, 10.4, 700, fg)
            + f'<text x="{x + w / 2}" y="{y + 35}" font-size="7.4" fill="{fg}" text-anchor="middle" font-family="{MONO}" opacity="0.85">{CLASS_OF[name]}</text>')


def lifecycle_svg():
    o = []
    xs = [10, 148, 286, 424, 562]
    names = ["Requested", "Confirmed", "Checked-in", "In consultation", "Completed"]
    y = 70
    for x, n in zip(xs, names):
        o.append(node(x, y, n))
    for i in range(4):
        o.append(arrow(xs[i] + 100, y + 23, xs[i + 1] - 2, y + 23, TEAL, teal=True))
    labels = ["confirm", "check in", "start", "complete"]
    for i, l in enumerate(labels):
        o.append(text((xs[i] + 100 + xs[i + 1]) / 2, y + 16, l, 8.6, 600, MUTED))
    # Checked-in -> Completed directly
    o.append(f'<path d="M336 70 C 380 18, 570 18, 612 68" fill="none" stroke="{TEAL}" stroke-width="1.4" stroke-dasharray="4 3" marker-end="url(#aht)"/>')
    o.append(text(474, 26, "complete directly (no separate start)", 9, 500, MUTED))
    # Final branches
    o.append(node(148, 196, "Cancelled"))
    o.append(node(424, 196, "No-show"))
    o.append(arrow(60, 116, 178, 194))
    o.append(arrow(198, 116, 198, 194))
    o.append(arrow(318, 116, 222, 194))
    o.append(arrow(232, 116, 446, 194))
    o.append(arrow(350, 116, 470, 194))
    o.append(text(96, 160, "cancel (reason)", 9, 500, MUTED, "end"))
    o.append(text(560, 160, "No-show after 15-min grace", 9, 500, MUTED, "start"))
    o.append(text(560, 173, "(or patient left the queue)", 9, 400, MUTED, "start"))
    o.append(text(670, 268, "Completed, Cancelled and No-show are final (IsFinal = true).", 9.5, 600, INK, "end"))
    return svg(680, 276, "".join(o), "Appointment lifecycle state machine")


def booking_svg():
    o = []
    steps = [
        (6, "Pick a free slot", "picker offers free slots only"),
        (176, "Confirm (POST)", "anti-forgery checked"),
        (346, "Serializable transaction", "re-check slot + patient overlap"),
    ]
    for x, t, s in steps:
        o.append(rect(x, 20, 150, 52, "#F8FAFC", "#CBD5E1"))
        o.append(text(x + 75, 42, t, 11, 700))
        o.append(text(x + 75, 59, s, 9, 400, MUTED))
    o.append(arrow(156, 46, 174, 46))
    o.append(arrow(326, 46, 344, 46))
    # decision
    o.append(f'<path d="M590 16 L640 46 L590 76 L540 46 Z" fill="#FFFBEB" stroke="#F59E0B" stroke-width="1.2"/>')
    o.append(text(590, 50, "Still free?", 10, 700, "#92400E"))
    o.append(arrow(496, 46, 538, 46))
    # yes
    o.append(arrow(590, 76, 590, 112, TEAL, teal=True))
    o.append(text(600, 98, "yes", 9.5, 700, TEAL, "start"))
    o.append(rect(470, 114, 204, 58, "#F0FDFA", "#5EEAD4"))
    o.append(text(572, 136, "Insert appointment (APT-n)", 11, 700, TEAL_D))
    o.append(text(572, 153, "unique index UX_tblAppointment_DoctorSlot", 8.8, 400, MUTED))
    o.append(text(572, 165, "status Requested · notifications written", 8.8, 400, MUTED))
    # no
    o.append(f'<path d="M540 46 L520 46" stroke="none"/>')
    o.append(arrow(560, 64, 300, 128))
    o.append(text(430, 111, "no: another desk or the portal won", 9.5, 700, "#9F1239"))
    o.append(rect(66, 114, 232, 58, "#FFF1F2", "#FDA4AF"))
    o.append(text(182, 136, "409 · \u201cSlot just got taken\u201d", 11, 700, "#9F1239"))
    o.append(text(182, 153, "nearest free times offered instead", 8.8, 400, MUTED))
    o.append(text(182, 165, "deadlocks are retried by the execution strategy", 8.8, 400, MUTED))
    return svg(680, 180, "".join(o), "Double-booking guard")


def erd_svg():
    cx = [58, 200, 342, 484, 626]
    ry = [14, 108, 202, 296]
    W, H = 108, 52
    ents = {
        "Specialization": (0, 0, "Name, icon"), "DoctorSpecialization": (1, 0, "IsPrimary"),
        "Doctor": (2, 0, "fees, slot, room"), "DoctorSchedule": (3, 0, "weekday, hour"),
        "User (Identity)": (4, 0, "sign-in, roles, desk"),
        "VisitMedicine": (0, 1, "drug, Urdu dose"), "VisitRecord": (1, 1, "vitals, diagnosis"),
        "Appointment": (2, 1, "APT-n, status, version"), "Patient": (3, 1, "MR no., CNIC, mobile"),
        "Notification": (4, 1, "type, audience"),
        "ServiceItem": (0, 2, "ECG, CBC, \u2026"), "InvoiceItem": (1, 2, "line, amount"),
        "Invoice": (2, 2, "number, total, version"), "AppointmentEvent": (3, 2, "from \u2192 to, actor"),
        "NotificationRead": (4, 2, "per-user read"),
        "Payment": (2, 3, "method, amount"),
    }
    pos = {k: (cx[c], ry[r]) for k, (c, r, _) in ents.items()}
    o = []

    def link(a, b, la="1", lb="*", path=None):
        (ax, ay), (bx, by) = pos[a], pos[b]
        if path:
            o.append(f'<path d="{path}" fill="none" stroke="{MUTED}" stroke-width="1.2"/>')
            return
        # connect box edges
        if ay == by:
            x1, x2 = (ax + W / 2, bx - W / 2) if ax < bx else (ax - W / 2, bx + W / 2)
            y1 = y2 = ay + H / 2
        elif ax == bx:
            x1 = x2 = ax
            y1, y2 = (ay + H, by) if ay < by else (ay, by + H)
        else:
            x1, y1 = ax + (-W / 2 + 14 if bx < ax else W / 2 - 14), ay + H
            x2, y2 = bx + (W / 2 - 14 if bx < ax else -W / 2 + 14), by
        o.append(f'<line x1="{x1}" y1="{y1}" x2="{x2}" y2="{y2}" stroke="{MUTED}" stroke-width="1.2"/>')
        if y1 == y2:  # horizontal: one label above the line, the other below
            sgn = 1 if x2 > x1 else -1
            o.append(text(x1 + sgn * 4, y1 - 4, la, 8.6, 700, TEAL, "start" if sgn > 0 else "end"))
            o.append(text(x2 - sgn * 4, y2 + 11, lb, 8.6, 700, TEAL, "end" if sgn > 0 else "start"))
        elif x1 == x2:  # vertical: both to the right of the line
            o.append(text(x1 + 5, y1 + 11, la, 8.6, 700, TEAL, "start"))
            o.append(text(x2 + 5, y2 - 4, lb, 8.6, 700, TEAL, "start"))
        else:
            dx, dy = x2 - x1, y2 - y1
            n = max((dx * dx + dy * dy) ** 0.5, 1)
            ux, uy = dx / n, dy / n
            o.append(text(x1 + ux * 10 + 8, y1 + uy * 10 + 3, la, 8.6, 700, TEAL, "start"))
            o.append(text(x2 - ux * 10 + 8, y2 - uy * 10 + 3, lb, 8.6, 700, TEAL, "start"))

    link("Specialization", "DoctorSpecialization")
    link("Doctor", "DoctorSpecialization")
    link("Doctor", "DoctorSchedule")
    link("Doctor", "Appointment")
    link("Patient", "Appointment")
    link("User (Identity)", "Patient", "1", "0..1")
    link("VisitRecord", "VisitMedicine")
    link("Appointment", "VisitRecord", "1", "0..1")
    link("Appointment", "Invoice", "1", "0..1")
    link("Invoice", "InvoiceItem")
    link("ServiceItem", "InvoiceItem")
    link("Invoice", "Payment")
    link("Appointment", "AppointmentEvent")
    link("Patient", "Notification")
    link("Notification", "NotificationRead")
    # User -> Doctor routed above the first row
    ux, uy = pos["User (Identity)"]
    dx, dy = pos["Doctor"]
    o.append(f'<path d="M{ux} {uy} L{ux} {uy - 9} L{dx + 30} {uy - 9} L{dx + 30} {dy}" fill="none" stroke="{MUTED}" stroke-width="1.2"/>')
    o.append(text(ux + 5, uy - 1, "1", 8.6, 700, TEAL, "start"))
    o.append(text(dx + 35, dy - 1, "0..1", 8.6, 700, TEAL, "start"))
    for k, (c, r, sub) in ents.items():
        x, y = pos[k]
        key = k in ("Appointment", "Patient", "Doctor", "Invoice")
        o.append(rect(x - W / 2, y, W, H, "#F0FDFA" if key else "#FFFFFF", TEAL if key else "#CBD5E1", 6))
        o.append(f'<rect x="{x - W / 2}" y="{y}" width="{W}" height="20" rx="6" fill="{TEAL if key else "#F1F5F9"}"/>')
        o.append(f'<rect x="{x - W / 2}" y="{y + 12}" width="{W}" height="8" fill="{TEAL if key else "#F1F5F9"}"/>')
        o.append(text(x, y + 14, k, 8.8, 700, "#FFFFFF" if key else INK))
        o.append(text(x, y + 38, sub, 8.2, 400, "#334155"))
    return svg(692, 354, "".join(o), "Entity relationship diagram")


# ----------------------------------------------------------------------------------------------- UML helpers

MONO = "Consolas, 'Cascadia Mono', monospace"


def uml(x, y, w, name, members=(), stereo=None, italic=False, key=False):
    """A UML class box. Returns (svg, height, (cx_top, y_top), (cx_bottom, y_bottom))."""
    head = 30 if stereo else 22
    h = head + (len(members) * 12.5 + 10 if members else 0)
    o = [rect(x, y, w, h, "#F0FDFA" if key else "#FFFFFF", TEAL if key else "#94A3B8", 4, 1.1)]
    o.append(f'<rect x="{x}" y="{y}" width="{w}" height="{head}" rx="4" fill="{"#CCFBF1" if key else "#F1F5F9"}"/>')
    if members:
        o.append(f'<line x1="{x}" y1="{y + head}" x2="{x + w}" y2="{y + head}" stroke="{"#5EEAD4" if key else "#CBD5E1"}" stroke-width="1"/>')
    ty = y + 15
    if stereo:
        o.append(text(x + w / 2, y + 11, stereo, 8, 500, MUTED))
        ty = y + 23
    style = ' font-style="italic"' if italic else ""
    o.append(f'<text x="{x + w / 2}" y="{ty}" font-size="10" font-weight="700" fill="{INK}" text-anchor="middle"{style}>{E(name)}</text>')
    for i, m in enumerate(members):
        o.append(f'<text x="{x + 7}" y="{y + head + 14 + i * 12.5}" font-size="8.3" fill="#334155" font-family="{MONO}">{E(m)}</text>')
    return "".join(o), h, (x + w / 2, y), (x + w / 2, y + h)


def inherit(parent_bottom, child_tops, dashed=False):
    """Generalisation (solid) or realisation (dashed): children joined on a bus, one hollow triangle at the parent."""
    px, py = parent_bottom
    bus = py + 16
    d = ' stroke-dasharray="5 3"' if dashed else ""
    o = []
    xs = [cx for cx, _ in child_tops] + [px]
    o.append(f'<line x1="{min(xs)}" y1="{bus}" x2="{max(xs)}" y2="{bus}" stroke="{MUTED}" stroke-width="1.2"{d}/>')
    for cx, cy in child_tops:
        o.append(f'<line x1="{cx}" y1="{cy}" x2="{cx}" y2="{bus}" stroke="{MUTED}" stroke-width="1.2"{d}/>')
    o.append(f'<line x1="{px}" y1="{bus}" x2="{px}" y2="{py + 1}" stroke="{MUTED}" stroke-width="1.2"{d} marker-end="url(#tri)"/>')
    return "".join(o)


def assoc(x1, y1, x2, y2, label=None, dashed=False, lx=None, ly=None, anchor="middle"):
    d = ' stroke-dasharray="5 3"' if dashed else ""
    o = [f'<line x1="{x1}" y1="{y1}" x2="{x2}" y2="{y2}" stroke="{MUTED}" stroke-width="1.2"{d} marker-end="url(#open)"/>']
    if label:
        o.append(text(lx if lx is not None else (x1 + x2) / 2, ly if ly is not None else (y1 + y2) / 2 - 4, label, 8.4, 600, TEAL, anchor))
    return "".join(o)


def person_svg():
    o = []
    s, h, _, pb = uml(232, 6, 236, "Person", ["+ Name : string", "+ RoleName : string", "+ DisplayName : string  {virtual}",
                                              "+ AudienceLabel : string  {virtual}", "+ CanPerform(to, state) : bool",
                                              "+ PermissionHint : string  {virtual}"], "«abstract»", True, True)
    o.append(s)
    s, h1_, pat_top, _ = uml(8, 150, 210, "Patient", ["+ FullName, Cnic, Phone, MrNumber", "+ RoleName → \"Patient\"",
                                                       "+ CanPerform → cancel own,", "      only before check-in"])
    o.append(s)
    s, hs, staff_top, sb = uml(400, 150, 210, "Staff", ["+ WorkArea : string", "+ ActivityName : string"], "«abstract»", True, True)
    o.append(s)
    o.append(inherit(pb, [pat_top, staff_top]))
    y2 = 268
    s, _, d_top, _ = uml(218, y2, 168, "Doctor", ["+ DisplayName → \"Dr. …\"", "+ WorkArea → specialty", "+ CanPerform → start,", "      complete, No-show"])
    o.append(s)
    s, _, r_top, _ = uml(394, y2, 140, "Receptionist", ["- _name, _desk", "+ WorkArea → desk", "+ CanPerform → all"])
    o.append(s)
    s, _, a_top, _ = uml(542, y2, 132, "Administrator", ["- _name", "+ WorkArea → \"Admin\"", "+ CanPerform → all"])
    o.append(s)
    o.append(inherit(sb, [d_top, r_top, a_top]))
    o.append(text(10, 300, "Entities (tblPatient, tblDoctor)", 8.6, 600, TEAL, "start"))
    o.append(text(10, 313, "inherit from Person / Staff;", 8.6, 400, MUTED, "start"))
    o.append(text(10, 326, "Receptionist and Administrator", 8.6, 400, MUTED, "start"))
    o.append(text(10, 339, "are built by UserFactory.", 8.6, 400, MUTED, "start"))
    return svg(680, 350, "".join(o), "Person class hierarchy")


def state_svg():
    o = []
    s, h, appt_top, _ = uml(8, 8, 180, "Appointment", ["+ Status : string", "+ State : AppointmentState", "+ MoveTo(to)"], "«entity»")
    o.append(s)
    s, h, _, sb = uml(262, 8, 300, "AppointmentState", ["+ Key, Label : string", "+ IsFinal : bool  {virtual}",
                                                       "# OnConfirm() … OnNoShow() : AppointmentState?", "      {virtual, null = not allowed}",
                                                       "+ CanMoveTo(to) : bool", "+ MoveTo(to)  // throws IllegalTransition"], "«abstract»", True, True)
    o.append(s)
    o.append(assoc(188, 44, 260, 44, "state  1", lx=224, ly=38))
    row1 = [("RequestedState", ["OnConfirm, OnCancel"]), ("ConfirmedState", ["OnCheckIn, OnCancel,", "OnNoShow"]),
            ("CheckedInState", ["OnStartVisit, OnComplete,", "OnCancel, OnNoShow"]), ("InConsultationState", ["OnComplete"])]
    row2 = [("CompletedState", ["IsFinal = true"]), ("CancelledState", ["IsFinal = true"]), ("NoShowState", ["IsFinal = true"])]
    tops = []
    x = 8
    for name, mem in row1:
        s, _, t, _ = uml(x, 168, 162, name, mem, key=False)
        o.append(s); tops.append(t); x += 168
    x = 92
    for name, mem in row2:
        s, _, t, _ = uml(x, 252, 162, name, mem)
        o.append(s); tops.append(t); x += 168
    # Row 2 joins the same bus through the gaps between row-1 boxes.
    px, py = sb
    bus = py + 16
    o.append(f'<line x1="{min(t[0] for t in tops)}" y1="{bus}" x2="{max(t[0] for t in tops)}" y2="{bus}" stroke="{MUTED}" stroke-width="1.2"/>')
    for i, (cx, cy) in enumerate(tops):
        if i < 4:
            o.append(f'<line x1="{cx}" y1="{cy}" x2="{cx}" y2="{bus}" stroke="{MUTED}" stroke-width="1.2"/>')
        else:
            gx = [173, 341, 509][i - 4]
            o.append(f'<path d="M{cx} {cy} L{cx} {cy - 8} L{gx} {cy - 8} L{gx} {bus}" fill="none" stroke="{MUTED}" stroke-width="1.2"/>')
    o.append(f'<line x1="{px}" y1="{bus}" x2="{px}" y2="{py + 1}" stroke="{MUTED}" stroke-width="1.2" marker-end="url(#tri)"/>')
    return svg(680, 300, "".join(o), "State pattern classes")


def observer_svg():
    o = []
    srcs = ["AppointmentService (book, status, reschedule)", "BillingService (payment)", "ReminderWorker (1 h / 6 PM)", "\u201cSend reminder now\u201d button"]
    for i, t in enumerate(srcs):
        o.append(rect(8, 10 + i * 30, 206, 24, "#F8FAFC", "#CBD5E1", 4))
        o.append(text(16, 26 + i * 30, t, 8.6, 500, INK, "start"))
    o.append(assoc(214, 70, 230, 70))
    s, h, _, _ = uml(232, 34, 140, "NotificationService", ["builds AppointmentNews", "(snapshot of the visit)"])
    o.append(s)
    o.append(assoc(372, 62, 440, 62, "PublishAsync", lx=406, ly=55))
    s, hp, _, pb = uml(442, 8, 232, "AppointmentEventPublisher", ["- subscribers : List<INotifier>", "+ Subscribe(n) / Unsubscribe(n)",
                                                                   "+ PublishAsync(news) : int", "   → n.Update(news, deliveries)",
                                                                   "   → save deliveries"], "«subject»", key=True)
    o.append(s)
    s, hi, it, ib = uml(442, 148, 232, "INotifier", ["+ Name : string", "+ Update(news, deliveries)"], "«interface»", True, True)
    o.append(s)
    o.append(assoc(558, 8 + hp, 558, 146, "notifies  *", lx=566, ly=136, anchor="start"))
    s, _, inbox_top, inbox_b = uml(330, 246, 170, "InboxNotifier", ["# Audience, Channel", "# Message(...)"], "«abstract»", True)
    o.append(s)
    s, _, con_top, _ = uml(520, 246, 154, "ConsoleLogNotifier", ["logs \"[AIMS] Reminder →", " Ahmed Raza and Dr. …\""])
    o.append(s)
    o.append(inherit(ib, [inbox_top, con_top], dashed=True))
    s, _, p_top, _ = uml(250, 340, 160, "PatientNotifier", ["patient inbox (SMS + App)"])
    o.append(s)
    s, _, d_top, _ = uml(420, 340, 160, "DoctorNotifier", ["doctor inbox (App)"])
    o.append(s)
    o.append(inherit(inbox_b, [p_top, d_top]))
    o.append(text(8, 165, "Subscriptions (DependencyRegister):", 8.8, 700, TEAL, "start"))
    for i, t in enumerate(["publisher.Subscribe(patientNotifier);", "publisher.Subscribe(doctorNotifier);", "publisher.Subscribe(consoleLogNotifier);"]):
        o.append(f'<text x="8" y="{181 + i * 13}" font-size="8.4" fill="#334155" font-family="{MONO}">{E(t)}</text>')
    return svg(680, 386, "".join(o), "Observer pattern classes")


def factory_svg():
    o = []
    s, h, _, fb = uml(8, 8, 300, "AppointmentFactory", ["+ Kind(type) : AppointmentKind", "+ Create(kind, patient, doctor,", "     SlotTime, fee, …) : Appointment"], "«factory»", key=True)
    o.append(s)
    s, _, _, _ = uml(8, 112, 140, "Appointment", ["Status = Requested"], "«entity»")
    o.append(s)
    o.append(assoc(78, 8 + h, 78, 110, "«creates»", dashed=True, lx=84, ly=100, anchor="start"))
    s, hk, kt, kb = uml(170, 112, 170, "AppointmentKind", ["+ Key, Label", "+ FeeFrom(opd, fu, emg)", "+ QueuePriority, BookableOnline"], "«abstract»", True)
    o.append(s)
    o.append(assoc(250, 8 + h, 250, 110, "«creates»", dashed=True, lx=256, ly=100, anchor="start"))
    tops = []
    for i, (n, m) in enumerate([("OpdAppointment", "fee = OPD"), ("FollowUpAppointment", "fee = follow-up"), ("EmergencyAppointment", "fee = emergency / none")]):
        s, _, t, _ = uml(8 + i * 132, 236, 128, n, [m])
        o.append(s); tops.append(t)
    o.append(inherit(kb, tops))
    s, hu, _, ub = uml(370, 8, 304, "UserFactory", ["+ CreateAccount(kind, userName, name,", "     email, phone, desk) : User",
                                                     "+ CreateStaffMember(user, roles) : Staff"], "«factory»", key=True)
    o.append(s)
    s, _, _, _ = uml(370, 112, 140, "User (Identity)", ["Dr. title, desk,", "patient e-mail"], "«entity»")
    o.append(s)
    o.append(assoc(440, 8 + hu, 440, 110, "«creates»", dashed=True, lx=446, ly=100, anchor="start"))
    s, _, _, _ = uml(530, 112, 144, "Receptionist / Administrator", ["(Staff subclasses)"])
    o.append(s)
    o.append(assoc(602, 8 + hu, 602, 110, "«creates»", dashed=True, lx=608, ly=100, anchor="start"))
    o.append(text(414, 200, "Callers: desk and portal booking, demo seed,", 8.6, 500, INK, "start"))
    o.append(text(414, 213, "staff and portal invites, admin seed, and", 8.6, 500, INK, "start"))
    o.append(text(414, 226, "the lifecycle's acting staff member.", 8.6, 500, INK, "start"))
    o.append(text(414, 246, "A test checks that \u201cnew Appointment\u201d and", 8.6, 600, TEAL, "start"))
    o.append(text(414, 259, "\u201cnew User\u201d appear only in the factories.", 8.6, 600, TEAL, "start"))
    return svg(680, 290, "".join(o), "Factory pattern classes")


def stick(x, y, name):
    c = "#334155"
    return (f'<circle cx="{x}" cy="{y}" r="8" fill="none" stroke="{c}" stroke-width="1.4"/>'
            f'<line x1="{x}" y1="{y + 8}" x2="{x}" y2="{y + 32}" stroke="{c}" stroke-width="1.4"/>'
            f'<line x1="{x - 13}" y1="{y + 16}" x2="{x + 13}" y2="{y + 16}" stroke="{c}" stroke-width="1.4"/>'
            f'<line x1="{x}" y1="{y + 32}" x2="{x - 11}" y2="{y + 48}" stroke="{c}" stroke-width="1.4"/>'
            f'<line x1="{x}" y1="{y + 32}" x2="{x + 11}" y2="{y + 48}" stroke="{c}" stroke-width="1.4"/>'
            + text(x, y + 62, name, 9.4, 700))


def usecase_svg():
    o = []
    o.append(rect(110, 6, 460, 470, "#FCFCFD", "#94A3B8", 6, 1.2))
    o.append(text(340, 24, "AIMS — Appointment & Clinic Management System", 10, 700, TEAL_D))
    uc = {  # name: (cx, cy)
        "Register Patient": (220, 58), "Search Patient": (220, 104),
        "Book Appointment": (220, 162), "Check Slot Availability": (450, 162),
        "Send Reminder": (450, 220), "Cancel Appointment": (220, 220),
        "Reschedule Appointment": (220, 272), "Confirm Appointment": (220, 322),
        "Check In Patient": (220, 372), "Complete Visit": (450, 322), "Generate Bill": (450, 380),
        "Mark No-show": (450, 272), "Manage Doctor Schedule": (450, 62), "Manage Staff & Doctors": (450, 108),
        "View Notifications": (340, 440),
    }
    for n, (cx, cy) in uc.items():
        o.append(f'<ellipse cx="{cx}" cy="{cy}" rx="84" ry="17" fill="#F0FDFA" stroke="{TEAL}" stroke-width="1.1"/>')
        o.append(text(cx, cy + 3.5, n, 8.8, 600, INK))
    actors = {"Receptionist": (52, 150), "Patient": (52, 330), "Doctor": (628, 240), "Admin": (628, 60)}
    for n, (x, y) in actors.items():
        o.append(stick(x, y, n))

    def edge(actor, case):
        ax, ay = actors[actor]
        cx, cy = uc[case]
        ax2 = ax + (16 if cx > ax else -16)
        ex = cx - 84 if cx > ax else cx + 84
        o.append(f'<line x1="{ax2}" y1="{ay + 22}" x2="{ex}" y2="{cy}" stroke="#94A3B8" stroke-width="1"/>')

    for c in ["Register Patient", "Search Patient", "Book Appointment", "Cancel Appointment", "Reschedule Appointment", "Confirm Appointment", "Check In Patient"]:
        edge("Receptionist", c)
    for c in ["Book Appointment", "Cancel Appointment", "View Notifications"]:
        edge("Patient", c)
    for c in ["Complete Visit", "Mark No-show", "Manage Doctor Schedule", "View Notifications"]:
        edge("Doctor", c)
    for c in ["Manage Staff & Doctors", "Manage Doctor Schedule"]:
        edge("Admin", c)

    def rel(a, b, label, lx, ly):
        (x1, y1), (x2, y2) = uc[a], uc[b]
        if y1 == y2:
            sx, ex = (x1 + 84, x2 - 84) if x2 > x1 else (x1 - 84, x2 + 84)
            sy = ey = y1
        else:
            sx, sy, ex, ey = x1 + (60 if x2 > x1 else 0), y1 + (17 if y2 > y1 else -17), x2 - (60 if x2 > x1 else 0), y2 + (-17 if y2 > y1 else 17)
        o.append(f'<line x1="{sx}" y1="{sy}" x2="{ex}" y2="{ey}" stroke="{TEAL}" stroke-width="1.1" stroke-dasharray="5 3" marker-end="url(#aht)"/>')
        o.append(text(lx, ly, label, 8.4, 600, TEAL))

    rel("Book Appointment", "Check Slot Availability", "«include»", 335, 156)
    rel("Send Reminder", "Book Appointment", "«extend»", 330, 182)
    rel("Reschedule Appointment", "Check Slot Availability", "«include»", 360, 238)
    rel("Complete Visit", "Generate Bill", "«include»", 492, 354)
    rel("Check In Patient", "Generate Bill", "«include»", 350, 392)
    return svg(680, 482, "".join(o), "Use case diagram")


# ----------------------------------------------------------------------------------------------- content

def table(head, rows, cls=""):
    th = "".join(f"<th>{h}</th>" for h in head)
    tr = "".join("<tr>" + "".join(f"<td>{c}</td>" for c in r) + "</tr>" for r in rows)
    return f'<table class="{cls}"><thead><tr>{th}</tr></thead><tbody>{tr}</tbody></table>'


TOC = []  # (id, number, title, level)


def mk(sid):
    # Invisible page marker. Characters are separated so tiny text never merges two equal letters ("ll").
    return "@@" + "|".join(sid) + "@@"


def h1(num, title, sid):
    TOC.append((sid, num, title, 1))
    return f'<h1 id="{sid}"><span class="mk">{mk(sid)}</span><span class="num">{num}</span>{E(title)}</h1>'


def h2(num, title, sid):
    TOC.append((sid, num, title, 2))
    return f'<h2 id="{sid}"><span class="mk">{mk(sid)}</span><span class="num">{num}</span>{E(title)}</h2>'


def figure(svg_markup, caption):
    return f'<figure>{svg_markup}<figcaption>{caption}</figcaption></figure>'


SHOTS = HERE / "screenshots"
FIG_NO = [9]  # diagrams are Figures 1-9; screenshots continue the numbering


def shot(files, caption, cls=""):
    """A screenshot figure (taken from the running application) with the next figure number."""
    FIG_NO[0] += 1
    files = [files] if isinstance(files, str) else files
    imgs = "".join(f'<img src="{(SHOTS / f).as_uri()}" alt="">' for f in files)
    return f'<figure class="shot {cls}"><div class="shot__imgs">{imgs}</div><figcaption>Figure {FIG_NO[0]} — {caption}</figcaption></figure>'


SCREENS = {
    "m-pat": [("03_patients.jpg", "Patient registry with search by name, CNIC, phone or MR number")],
    "m-doc": [("05_doctors.jpg", "Doctors directory, profile and weekly availability grid")],
    "m-book": [("06_booking.jpg", "Booking wizard, step 4: only free slots can be picked")],
    "m-appt": [("02_dashboard.jpg", "Receptionist dashboard with today's live appointment queue"),
               ("07_appointment.jpg", "Appointment detail: status stepper, allowed actions and the Send reminder now button"),
               ("08_blocked.jpg", "Illegal transition blocked: \u201cCannot check in a Cancelled appointment\u201d")],
    "m-bill": [("11_visit_bill.jpg", "Visit record and bill after a completed visit")],
    "m-notif": [("13_notifications.jpg", "Notification centre with reminders and status updates")],
    "m-portal": [(["15_portal_home.jpg", "15b_portal_visits.jpg"], "Patient portal on a phone: home and visits &amp; bills", "pair")],
}


def build_body():
    TOC.clear()
    FIG_NO[0] = 9
    s = []

    # ---------------- 1. Introduction
    s.append('<section class="chapter first">')
    s.append(h1("1", "Introduction", "intro"))
    s.append(h2("1.1", "Background", "bg"))
    s.append("""<p>Outpatient clinics in Pakistan still run much of their day on paper registers, phone calls and memory.
    A receptionist books a slot in a diary, another desk books the same slot for a walk-in, the doctor does not know who is
    waiting, and the bill is written by hand. The <strong>Advanced Institute of Medical Sciences (AIMS), Karachi</strong> is the
    case-study institute for this project: a multi-specialty outpatient department with reception desks, doctors in several
    specialties and patients who increasingly expect to see their appointments and bills on their phones.</p>
    <p>This document describes <strong>AIMS — Appointment &amp; Clinic Management System</strong>, a web application that takes an
    appointment from the first booking through check-in, consultation and billing, and keeps patients and doctors informed
    along the way. The source code solution is named <code>MediSlot</code>; the product is branded AIMS throughout the user
    interface.</p>""")
    s.append(h2("1.2", "Problem statement", "problem"))
    s.append("""<ul>
    <li><strong>Double booking.</strong> Two desks (or a desk and a patient online) can promise the same time to two people.</li>
    <li><strong>No shared view of the day.</strong> Reception, doctors and administration each keep their own picture of who is booked, waiting or finished.</li>
    <li><strong>Lost changes.</strong> A screen left open for a few minutes can act on information that is no longer true, for example completing an appointment someone else has cancelled.</li>
    <li><strong>Manual billing.</strong> Fees, tests and payments are recorded by hand, which causes errors and makes outstanding balances hard to see.</li>
    <li><strong>Patients are not informed.</strong> Reminders depend on staff remembering to call, which leads to no-shows.</li>
    </ul>""")
    s.append(h2("1.3", "Objectives", "objectives"))
    s.append("""<ol>
    <li>Book appointments in under 30 seconds, with a guarantee that a doctor's slot can never be booked twice.</li>
    <li>Follow every appointment through a clear lifecycle (Requested → Confirmed → Checked-in → In consultation → Completed, or Cancelled / No-show) with an activity log of who did what and when.</li>
    <li>Give each role (Admin, Receptionist, Doctor, Patient) only the screens and actions it needs.</li>
    <li>Generate the bill automatically, record payments and print an A4 invoice with the amount in words.</li>
    <li>Remind patients and doctors automatically and show status changes in a notification centre.</li>
    <li>Offer patients a mobile portal to view visits, bills and alerts, and to book or cancel.</li>
    <li>Ship with automated tests for every module and with in-app documentation for every role.</li>
    </ol>""")
    s.append(h2("1.4", "Scope", "scope"))
    s.append(table(["In scope", "Out of scope (future work)"], [
        ["Patient registration and search (CNIC, mobile, MR number)", "SMS and e-mail delivery (no gateway; reminders are in-app)"],
        ["Doctors, specializations, fees and weekly availability", "Public REST API and webhooks (documented as a plan only)"],
        ["Booking wizard with server-side clash protection", "Refund payments and discounts"],
        ["Appointment lifecycle, calendar, doctor queue, live dashboard", "Per-date schedule exceptions (one-off days off)"],
        ["Visit record, bill, payments, printable invoice", "Pharmacy, laboratory and inpatient (ward) modules"],
        ["Notification centre and reminder worker", "Insurance claims and accounting integration"],
        ["Patient portal (mobile), documentation centre", "Full Urdu translation of every screen"],
    ], "two"))
    s.append("</section>")

    # ---------------- 2. Process model
    s.append('<section class="chapter">')
    s.append(h1("2", "Software Process Model", "process"))
    s.append("""<p>The project followed the <strong>incremental model</strong>. The requirements were understood up front from
    the interface design (one artboard per screen), but the system was delivered in small, working increments. Each increment
    added one module end to end — database migration, repository, service, controller, views and seed data — and was built,
    run and committed before the next started. This kept a working system at every step, let later modules reuse earlier
    ones (booking uses patients and doctors; billing uses the lifecycle), and made each change small enough to review.</p>""")
    s.append(table(["#", "Increment", "Delivered", "Date"], [
        ["0", "Groundwork", "Design system (colours, components, icons), layouts, roles, sign-in, dashboard shell", "07 Dec 2026"],
        ["1", "Patients", "Model and migration, live search list, register / edit form, profile", "07 Dec 2026"],
        ["2", "Doctors &amp; specializations", "Doctor profiles, many-to-many specializations, fees, directory", "07 Dec 2026"],
        ["3", "Admin &amp; staff", "Staff on Identity users, invite links, set-password page, deactivate", "07 Dec 2026"],
        ["4", "Scheduling &amp; booking", "Weekly availability grid, booking wizard, server-side clash check", "07 Dec 2026"],
        ["5", "Lifecycle, calendar, queue", "Appointment detail and actions, stale-update guard, calendar, doctor queue, live dashboard", "07 Dec 2026"],
        ["6", "Billing", "Visit record, bill, payments, printable A4 invoice, billing list", "08 Dec 2026"],
        ["7", "Notifications", "Notification centre, unread counts, slide-over panel, reminder worker", "08 Dec 2026"],
        ["8", "Patient portal", "Mobile sign-in, home, visits &amp; bills, alerts, booking, cancelling", "08 Dec 2026"],
        ["9", "Verification &amp; testing", "Automated integration tests, one file per module", "10 Dec 2026"],
        ["10", "Documentation &amp; refinements", "Documentation centre (15 guides), AIMS branding, toast and notification redesign", "10 Dec 2026"],
        ["11", "OOP &amp; design patterns", "Value objects, Person hierarchy, State, Observer and Factory patterns, “Send reminder now”, 52 more tests", "10 Dec 2026"],
    ], "incr"))
    s.append("""<p>Every judgement call made while building — where the design and the real behaviour differed, or where a rule
    had to be chosen — was written down in a decisions log (<code>DECISIONS.md</code>), and progress was tracked as a checklist
    (<code>PROGRESS.md</code>). Version control used Git, with one commit per increment.</p>""")
    s.append("</section>")

    # ---------------- 3. Requirements
    s.append('<section class="chapter">')
    s.append(h1("3", "Requirements Specification", "req"))
    s.append(h2("3.1", "Stakeholders and user roles", "roles"))
    s.append(table(["Role", "Uses the system to", "Signs in at"], [
        ["<strong>Admin</strong>", "Manage staff, doctors, specializations and fees; everything reception can do", "<code>/</code> (staff sign-in)"],
        ["<strong>Receptionist</strong>", "Register patients, book, confirm, check in, cancel, reschedule, collect payments, print invoices", "<code>/</code>"],
        ["<strong>Doctor</strong>", "See today's queue, start visits, write visit notes and prescriptions, complete visits, set availability", "<code>/</code>"],
        ["<strong>Patient</strong>", "See upcoming visits, bills and alerts; book and cancel from a phone", "<code>/portal/login</code>"],
    ]))
    s.append(h2("3.2", "Functional requirements", "fr"))
    s.append(table(["ID", "Requirement"], [
        ["FR-01", "Staff sign in with username or e-mail and password; five failed attempts lock the account for five minutes."],
        ["FR-02", "Every screen and action is limited by role (Admin, Receptionist, Doctor, Patient); everything requires sign-in unless it is public."],
        ["FR-03", "An admin adds staff members and gets a one-time set-password link (valid 24 hours); staff can be edited, deactivated and reactivated."],
        ["FR-04", "Reception registers and edits patients; CNIC and mobile are validated and normalised; a duplicate CNIC is refused; an MR number is generated."],
        ["FR-05", "Patients can be searched by name, CNIC, mobile or MR number, with filters and paging, as you type."],
        ["FR-06", "Admins manage doctors (specializations, OPD / Follow-up / Emergency fees, slot length, room, PMDC number, leave and on-call)."],
        ["FR-07", "Each doctor has a weekly availability grid; hours that already have bookings cannot be closed."],
        ["FR-08", "A booking wizard (patient → type → doctor → date &amp; slot → review) books an appointment; a slot can never be booked twice."],
        ["FR-09", "Appointments move through the lifecycle only along allowed transitions and only by allowed roles; every change is logged."],
        ["FR-10", "An action taken from an out-of-date page is refused, logged and explained (\u201cTransition blocked\u201d)."],
        ["FR-11", "Reception can reschedule to another free time of the same doctor."],
        ["FR-12", "A calendar (day by doctor, week), the doctor's queue and a live dashboard show the day."],
        ["FR-13", "The doctor writes the visit record: vitals, complaint, diagnosis, prescription (with Urdu dose), follow-up and tests."],
        ["FR-14", "The bill opens at check-in; extras are added; payment is collected (cash, card, bank transfer); a printable A4 invoice shows the amount in words."],
        ["FR-15", "Notifications are written for every booking and status change; reminders go out one hour before and at 6 PM the day before."],
        ["FR-16", "Patients use a mobile portal to see visits, bills and alerts, and to book and cancel; English and Urdu greetings."],
        ["FR-17", "A public documentation centre has searchable guides for every role and an API reference."],
        ["FR-18", "Every action gives immediate feedback as a toast message that says what happened and what it means."],
    ], "fr"))
    s.append(h2("3.3", "Non-functional requirements", "nfr"))
    s.append(table(["Quality", "Requirement and how it is met"], [
        ["Security", "Global sign-in policy; role checks on every controller; anti-forgery tokens on every form; password policy and lockout; output encoding; soft delete keeps medical records."],
        ["Reliability &amp; integrity", "Serializable booking transaction, unique database index on doctor + start time, row-version (optimistic concurrency) on appointments and invoices, SQL retry strategy."],
        ["Usability", "One design system for every screen; responsive layouts; the booking wizard keeps its state in the URL so Back and Forward work."],
        ["Accessibility", "Semantic HTML, ARIA roles for dialogs, tabs and toasts, visible focus, keyboard shortcuts, reduced-motion support, dark mode."],
        ["Performance", "Server-side paging and filtering; queries are projected in the database (IQueryable) instead of in memory."],
        ["Maintainability", "Five-layer architecture, one consistent recipe per feature, ResultModel for every service call, decisions log, 294 automated tests."],
        ["Localisation", "Pakistani formats (CNIC, +92 mobile, PKR with lakh / crore in words), Urdu lines on reminders, prescriptions and invoices."],
        ["Portability", ".NET 8 (pinned by global.json) on Windows or Linux, SQL Server; configuration in appsettings files."],
    ], "fr"))
    s.append(h2("3.4", "Business rules", "rules"))
    s.append(table(["Rule", "Value"], [
        ["Clinic hours", "Monday–Saturday, 9 AM–1 PM and 3 PM–8 PM (break 1–3 PM); Sunday closed"],
        ["Slot length", "15, 20 or 30 minutes per doctor"],
        ["Check-in", "Only on the appointment's day"],
        ["No-show", "From Confirmed only after a 15-minute grace period; from Checked-in if the patient left"],
        ["Consultation", "One patient in consultation per doctor at a time"],
        ["Fees", "Fixed at booking by appointment type (OPD, Follow-up, Emergency); no emergency fee means no emergency cover"],
        ["Numbers", "Patients <code>MR-{year}-{5 digits}</code>; appointments <code>APT-{n}</code>; currency PKR <code>decimal(18,2)</code>"],
        ["Reminders", "1 hour before, and 6 PM the evening before for later days; notification window 14 days"],
        ["Cancelling after check-in", "The bill is voided and marked \u201crefund due\u201d"],
    ], "two"))
    s.append("</section>")

    # ---------------- 4. Use cases
    s.append('<section class="chapter">')
    s.append(h1("4", "Use Case Model", "usecases"))
    s.append(h2("4.1", "Use case diagram", "ucdiagram"))
    s.append("""<p>Four actors and fifteen use cases. <em>Book Appointment</em> and <em>Reschedule Appointment</em> always
    <strong>include</strong> <em>Check Slot Availability</em>; <em>Send Reminder</em> <strong>extends</strong> <em>Book
    Appointment</em> (it happens only when reminders are on); checking in and completing a visit include <em>Generate Bill</em>.
    The hand-drawn diagram submitted with this report follows this one.</p>""")
    s.append(figure(usecase_svg(), "Figure 1 — Use case diagram (reference for the hand-drawn version)"))
    s.append(h2("4.2", "Actors and use cases", "ucmatrix"))
    y, n = "\u2713", ""
    s.append(table(["ID", "Use case", "Admin", "Recep.", "Doctor", "Patient"], [
        ["UC-01", "Sign in / sign out", y, y, y, y],
        ["UC-02", "Manage staff and invite links", y, n, n, n],
        ["UC-03", "Manage doctors, specializations and fees", y, n, n, n],
        ["UC-04", "Set weekly availability", y, n, "own", n],
        ["UC-05", "Register / edit patient", y, y, n, n],
        ["UC-06", "Search and view patients", y, y, y, n],
        ["UC-07", "Book appointment", y, y, n, "portal"],
        ["UC-08", "Confirm, check in, cancel, reschedule", y, y, n, "cancel own"],
        ["UC-09", "Start visit, write notes, complete", y, "complete", "own", n],
        ["UC-10", "Mark No-show", y, y, "own", n],
        ["UC-11", "Collect payment and print invoice", y, y, n, "print own"],
        ["UC-12", "View calendar, queue and dashboard", y, y, "own", n],
        ["UC-13", "Read and manage notifications", y, y, "own", "own"],
        ["UC-14", "Create a patient-portal invite", y, y, n, n],
        ["UC-15", "Read documentation", y, y, y, y],
    ], "matrix"))
    s.append(h2("4.3", "Use case descriptions", "ucdesc"))
    s.append(table(["UC-07", "Book appointment"], [
        ["Actors", "Receptionist (primary), Admin; Patient through the portal"],
        ["Precondition", "The patient is registered; the doctor is active and has open hours"],
        ["Main flow", "1. Search and pick the patient. 2. Choose OPD, Follow-up or Emergency. 3. Choose a doctor (filter by specialization; next free time and fee shown). 4. Choose a date and a free slot. 5. Review, add a reason and reminders, confirm."],
        ["Alternative flow", "4a. The slot is taken while reviewing → \u201cSlot just got taken\u201d with the nearest free times. 1a. The same patient already has an appointment at that time → refused, naming it."],
        ["Postcondition", "Appointment APT-n is Requested; notifications are written for the patient and the doctor"],
    ], "uc"))
    s.append(table(["UC-08", "Check in a patient"], [
        ["Actors", "Receptionist (primary), Admin"],
        ["Precondition", "The appointment is Confirmed and is today"],
        ["Main flow", "1. Open the appointment (dashboard, calendar or search). 2. Select <em>Check in</em>. 3. The system checks the page still shows the current status, gives a queue number, opens the bill with the consultation fee as paid at check-in, and notifies the doctor."],
        ["Alternative flow", "2a. Someone changed the appointment meanwhile → \u201cTransition blocked\u201d dialog, nothing changes, the attempt is logged."],
        ["Postcondition", "Status Checked-in; the patient appears in the doctor's queue"],
    ], "uc"))
    s.append(table(["UC-09", "Complete a visit"], [
        ["Actors", "Doctor (primary), Admin"],
        ["Precondition", "The appointment is Checked-in or In consultation and belongs to the doctor"],
        ["Main flow", "1. Open the patient from the queue. 2. Record vitals, complaint, diagnosis, prescription, follow-up and tests. 3. Select <em>Save &amp; complete visit</em>. 4. The bill is finalised with the ordered tests."],
        ["Postcondition", "Status Completed; the record is read-only; the patient is notified with the bill total"],
    ], "uc"))
    s.append("</section>")

    # ---------------- 5. Design
    s.append('<section class="chapter">')
    s.append(h1("5", "System Design", "design"))
    s.append(h2("5.1", "Architecture", "arch"))
    s.append("""<p>The application uses a <strong>five-layer architecture</strong>. Each layer depends only on the layer below it,
    so business rules never live in controllers or views, and the database is reached only through repositories and a unit of
    work. Every service method returns a <code>ResultModel</code> (success, message, data), which keeps error handling the same
    across the whole system.</p>""")
    s.append(figure(architecture_svg(), "Figure 2 — Five-layer architecture"))
    s.append(h2("5.2", "Technology stack", "stack"))
    s.append(table(["Area", "Technology"], [
        ["Language and framework", "C# 12, ASP.NET Core 8 MVC (Razor views, tag helpers)"],
        ["Data access", "Entity Framework Core 8.0.8 with SQL Server, migrations; Dapper 2.1 available"],
        ["Authentication", "ASP.NET Core Identity 8 (users, roles, lockout, password reset tokens)"],
        ["Mapping and serialisation", "AutoMapper 13.0.1, Newtonsoft.Json 13"],
        ["Logging", "Serilog.AspNetCore 8"],
        ["Front end", "Hand-written CSS with custom properties (light and dark themes), vanilla JavaScript, SVG icon sprite, Inter font"],
        ["Testing", "xUnit 2.9, Microsoft.AspNetCore.Mvc.Testing (WebApplicationFactory), throw-away SQL Server databases"],
        ["Tools", "Visual Studio 2022, .NET CLI and dotnet-ef, Git"],
    ], "two"))
    s.append(h2("5.3", "Database design", "db"))
    s.append("""<p>The database has 15 application tables (prefixed <code>tbl</code>) plus the ASP.NET Core Identity tables,
    created by seven migrations: <code>Initial</code>, <code>AddPatients</code>, <code>AddDoctors</code>, <code>AddStaffDesk</code>,
    <code>AddScheduling</code>, <code>AddBilling</code> and <code>AddNotifications</code>. Records are soft-deleted
    (<code>DeletedOn</code>, <code>IsActive</code>) so medical history is never lost.</p>""")
    s.append(figure(erd_svg(), "Figure 3 — Entity relationship diagram (main entities and cardinalities)"))
    s.append(table(["Table", "Purpose"], [
        ["Patient", "Demographics, CNIC, mobile, MR number, blood group, allergies, emergency contact; optional portal account"],
        ["Doctor, Specialization, DoctorSpecialization", "Doctor profile, fees, room, PMDC; many-to-many specializations with a primary flag"],
        ["DoctorSchedule", "Weekly template of open hours per doctor and weekday"],
        ["Appointment, AppointmentEvent", "Booking, status, lifecycle times, queue number, row version; activity log of every change and refused attempt"],
        ["VisitRecord, VisitMedicine", "Doctor's notes, vitals, diagnosis, follow-up; prescription lines with Urdu dose"],
        ["Invoice, InvoiceItem, Payment, ServiceItem", "Bill per appointment, lines, payments and the tests / procedures catalogue"],
        ["Notification, NotificationRead", "Reminders and status updates for patients and doctors; read state per user"],
    ], "two"))
    s.append(h2("5.4", "Appointment lifecycle", "lifecycle"))
    s.append("""<p>The lifecycle is a state machine implemented with the <strong>State pattern</strong> (section 6.5): each
    node below is a class (its class name is printed inside it), and each arrow is an overridden move in that class. The
    service also checks the role and the business rules before it changes anything.</p>""")
    s.append(figure(lifecycle_svg(), "Figure 4 — Appointment lifecycle (state diagram; matches the State classes)"))
    s.append(h2("5.5", "Preventing double booking and lost updates", "concurrency"))
    s.append("""<p>Double booking is prevented in three independent ways: the slot picker offers only free slots; the booking
    is re-checked inside a serializable transaction (slot free and no overlapping appointment for the same patient); and a
    filtered unique index on doctor and start time rejects any duplicate that slips through. A lost update on an appointment
    or a bill is caught by a row-version column: the page sends the status it was showing, and if the server's status is
    different nothing is changed, the attempt is logged and the user is told who changed it.</p>""")
    s.append(figure(booking_svg(), "Figure 5 — Double-booking guard"))
    s.append(h2("5.6", "Security design", "security"))
    s.append("""<ul>
    <li><strong>Authentication:</strong> ASP.NET Core Identity cookies; a global fallback policy requires sign-in, and only sign-in, set-password, portal sign-in and documentation pages are public.</li>
    <li><strong>Authorisation:</strong> role attributes on controllers and actions, plus scope checks in services (a doctor acts only on their own patients; a patient sees only their own records and bills).</li>
    <li><strong>Input and output:</strong> server-side validation of every form, anti-forgery tokens on every POST, HTML encoding of all user text.</li>
    <li><strong>Accounts:</strong> password policy, lockout after five failures, one-time invite links valid for 24 hours, deactivation that ends open sessions.</li>
    </ul>""")
    s.append("</section>")

    # ---------------- 6. OOP and design patterns
    s.append('<section class="chapter">')
    s.append(h1("6", "Object-Oriented Design and Design Patterns", "oop"))
    s.append("""<p>The project brief asks for at least two of the OOP pillars and all three of the Observer, State and Factory
    patterns, clearly visible in the code. All of them are implemented, and they are not side demonstrations: every booking,
    status change, reminder and account in the running system goes through these classes. The domain classes live in
    <code>Core/Domain</code> (value objects, people, states, factories) and the observers in <code>Service/Notifications</code>.</p>""")
    s.append(h2("6.1", "Requirements checklist", "oopcheck"))
    s.append(table(["Brief requirement", "Where it is in the code", "Status"], [
        ["Patient registration: add, update, search by name / CNIC / phone", "<code>PatientService</code>, Patients screens", "Done"],
        ["Doctor management: specialization, available time slots", "<code>DoctorService</code>, <code>ScheduleService</code>, availability grid", "Done"],
        ["Book, reschedule, cancel; a slot is never double-booked", "<code>AppointmentService.Book</code> (serializable transaction + unique index)", "Done"],
        ["Lifecycle Requested → Confirmed → Checked-in → Completed / Cancelled / No-show", "State classes in <code>Core/Domain/States</code>", "Done"],
        ["Reminders to patient and doctor (console / log acceptable)", "<code>ReminderWorker</code>, \u201cSend reminder now\u201d, <code>PatientNotifier</code>, <code>DoctorNotifier</code>, <code>ConsoleLogNotifier</code>", "Done"],
        ["Visit record and bill after completion", "<code>BillingService</code>, visit record &amp; bill screen, A4 invoice", "Done"],
        ["Encapsulation: private fields with validation (CNIC, phone, slot time)", "<code>Cnic</code>, <code>PhoneNumber</code>, <code>SlotTime</code>", "Done"],
        ["Inheritance + polymorphism: Person → Patient, Doctor, Receptionist", "<code>Person</code> → <code>Patient</code>; <code>Staff</code> → <code>Doctor</code>, <code>Receptionist</code>, <code>Administrator</code>", "Done"],
        ["Abstraction: abstract Staff class / Notifier interface", "<code>abstract Person</code>, <code>abstract Staff</code>, <code>INotifier</code>, <code>abstract InboxNotifier</code>, <code>abstract AppointmentState</code>", "Done"],
        ["Observer: patients and doctors subscribe to appointment events", "<code>AppointmentEventPublisher</code> + subscribed notifiers", "Done"],
        ["State: each status its own class; illegal transitions rejected", "<code>RequestedState</code> … <code>NoShowState</code>, <code>IllegalTransitionException</code>", "Done"],
        ["Factory: users and appointment types (OPD, Emergency, Follow-up)", "<code>AppointmentFactory</code>, <code>UserFactory</code>", "Done"],
        ["Use case diagram (≥ 8 use cases, «include» / «extend»)", "Section 4.1 (reference for the hand-drawn version)", "Done"],
        ["State diagram matching the State classes", "Section 5.4 (each node names its class)", "Done"],
        ["Demo: book → confirm → remind → check-in → complete, then an illegal transition", "Section 10.2, and the automated test in M14", "Done"],
    ], "check"))

    s.append(h2("6.2", "Encapsulation", "encap"))
    s.append("""<p>CNIC numbers, mobile numbers and slot times are small classes whose data sits in <strong>private readonly
    fields</strong>. The constructor is private, so the only way to get an object is through <code>TryParse</code> /
    <code>Parse</code> / <code>TryCreate</code>, which validate first; an invalid CNIC, phone number or slot can therefore never
    exist in memory. The existing helpers (<code>Fmt.Cnic</code>, <code>Fmt.IsMobile</code>, the form validation attributes)
    delegate to these classes, and booking validates every slot with <code>SlotTime</code>.</p>""")
    s.append("""<pre>public sealed class Cnic
{
    private readonly string _digits;                 // only set after validation
    private Cnic(string digits) => _digits = digits;  // no public constructor

    public static bool TryParse(string? value, out Cnic? cnic) { /* 13 digits, dashes or spaces only */ }
    public static Cnic Parse(string? value) =>
        TryParse(value, out var c) ? c! : throw new FormatException(FormatHint);
    public override string ToString() => $"{_digits[..5]}-{_digits[5..12]}-{_digits[12]}";
}</pre>""")
    s.append(table(["Class", "Private fields", "Rules enforced"], [
        ["<code>Cnic</code>", "<code>_digits</code>", "13 digits; only digits, dashes and spaces; prints 12345-1234567-1"],
        ["<code>PhoneNumber</code>", "<code>_digits</code>", "Pakistani mobile (03XX / +92 3XX), 10 digits after +92; prints +92 3XX XXXXXXX"],
        ["<code>SlotTime</code>", "<code>_start</code>, <code>_minutes</code>", "Monday–Saturday; 9 AM–1 PM or 3–8 PM; length 10/12/15/20/30/60; on a slot boundary"],
    ], "three"))

    s.append(h2("6.3", "Inheritance and polymorphism", "inherit"))
    s.append("""<p>Everyone the clinic deals with is a <code>Person</code>. <code>Patient</code> and <code>Doctor</code> are the
    real database entities, so the hierarchy runs on live data; <code>Receptionist</code> and <code>Administrator</code> are built
    from a staff account by <code>UserFactory</code>. The members are computed (read-only), so the database schema did not change
    — a test compares the model with the migrations to prove it.</p>""")
    s.append(figure(person_svg(), "Figure 6 — Person class hierarchy (UML)"))
    s.append("""<p><strong>Polymorphism in use.</strong> When anyone changes an appointment, the service asks the acting
    <code>Person</code> whether it may — without knowing which subclass it is. A patient may only cancel before check-in, a
    doctor may only start, complete or mark No-show, and front-desk staff may do any move. The refusal message also comes from
    the object, and the activity log names staff by their own <code>WorkArea</code>.</p>""")
    s.append("""<pre>// AppointmentService.Transition
// person is a Receptionist, Administrator, Doctor or Patient
Person? person = await PersonActingOnAsync(appt, scope);
if (person == null || !person.CanPerform(to, appt.State))   // overridden per subclass
{
    _resultModel.Message = person?.PermissionHint ?? RefusalFor(scope);
    return _resultModel;
}</pre>""")

    s.append(h2("6.4", "Abstraction", "abstraction"))
    s.append(table(["Abstract type", "What it hides", "Implemented by"], [
        ["<code>abstract class Person</code>", "Name, role, who may change an appointment", "Patient, Staff"],
        ["<code>abstract class Staff</code>", "The work area shown in the activity log", "Doctor, Receptionist, Administrator"],
        ["<code>interface INotifier</code>", "How someone is told about an event", "PatientNotifier, DoctorNotifier, ConsoleLogNotifier"],
        ["<code>abstract class InboxNotifier</code>", "Writing to a person's in-app inbox", "PatientNotifier, DoctorNotifier"],
        ["<code>abstract class AppointmentState</code>", "Which moves a status allows", "Seven state classes"],
        ["<code>abstract class AppointmentKind</code>", "Fee and rules of an appointment type", "OPD, Follow-up, Emergency"],
    ], "three"))

    s.append(h2("6.5", "State pattern", "statep"))
    s.append("""<p>Each appointment status is its own class derived from <code>AppointmentState</code>. The base class has one
    hook per event (<code>OnConfirm</code>, <code>OnCheckIn</code>, <code>OnStartVisit</code>, <code>OnComplete</code>,
    <code>OnCancel</code>, <code>OnNoShow</code>) that returns <code>null</code> — not allowed. A state overrides only the moves it
    permits and returns the next state. <code>Appointment.MoveTo(to)</code> asks the current state; anything else throws
    <code>IllegalTransitionException</code>, e.g. <em>\u201cCannot move a Cancelled appointment to Completed.\u201d</em>
    The service checks <code>appt.State.CanMoveTo(to)</code> first and turns a refusal into a clear message; the state diagram in
    section 5.4 is drawn from these classes and a test checks every arrow.</p>""")
    s.append(figure(state_svg(), "Figure 7 — State pattern classes (UML)"))
    s.append("""<pre>public sealed class ConfirmedState : AppointmentState
{
    public override string Key => AppointmentStatus.Confirmed;
    public override string Label => "Confirmed";
    protected override AppointmentState OnCheckIn() => AppointmentStates.CheckedIn;
    protected override AppointmentState OnCancel()  => AppointmentStates.Cancelled;
    protected override AppointmentState OnNoShow()  => AppointmentStates.NoShow;
    // OnConfirm, OnStartVisit, OnComplete are not overridden → those moves are rejected
}</pre>""")

    s.append(h2("6.6", "Observer pattern", "observer"))
    s.append("""<p><code>AppointmentEventPublisher</code> is the subject. At start-up the patients' notifier, the doctors'
    notifier and the console-log notifier <strong>subscribe</strong> to it. Booking, every status change, rescheduling, payments
    and reminders (the one-minute <code>ReminderWorker</code> and the \u201cSend reminder now\u201d button) are published as an
    <code>AppointmentNews</code> event; the publisher calls <code>Update</code> on every subscriber. The patient notifier writes
    the patient's notification, the doctor notifier the doctor's, and the console notifier writes a line such as
    <code>[AIMS] Reminder → Ahmed Raza and Dr. Ayesha Khan · APT-2417 · Mon 7 Dec, 4:30 PM</code> to the log. Adding an SMS or
    e-mail notifier later only needs one new class and one <code>Subscribe</code> call.</p>""")
    s.append(figure(observer_svg(), "Figure 8 — Observer pattern classes (UML)"))

    s.append(h2("6.7", "Factory pattern", "factoryp"))
    s.append("""<p><code>AppointmentFactory</code> creates appointment types — <code>OpdAppointment</code>,
    <code>FollowUpAppointment</code>, <code>EmergencyAppointment</code>, each choosing its own fee and rules — and the
    appointments themselves, always in the Requested state for a validated <code>SlotTime</code>. <code>UserFactory</code> creates
    every sign-in account (staff invites, portal invites, the admin and demo seeds) with the right defaults for its kind, and the
    acting front-desk staff member. A test scans the source code and fails if <code>new Appointment</code> or
    <code>new User</code> appears anywhere outside the two factories.</p>""")
    s.append(figure(factory_svg(), "Figure 9 — Factory pattern classes (UML)"))
    s.append("</section>")

    # ---------------- 7. Modules
    s.append('<section class="chapter">')
    s.append(h1("7", "Modules and Screens", "modules"))
    s.append("<p>Each module is described below with screenshots taken from the running application (demo data).</p>")
    mods = [
        ("7.1", "Patients", "m-pat", "Patients list with as-you-type search (name, CNIC, phone, MR), gender, visit and doctor filters and paging. Registration form with CNIC / mobile formatting, live duplicate-CNIC warning and a medical &amp; emergency section. Patient profile with clinical flags, next appointment, history, visits, bills and the patient-portal access card."),
        ("7.2", "Doctors &amp; specializations", "m-doc", "Doctors directory with specialization filter pills, duty badges (On duty, On call, On leave, Until 1 PM, Off today), fees and profile cards. Admin forms for doctor profiles and a specializations catalogue; a specialization in use cannot be removed."),
        ("7.3", "Admin &amp; staff", "m-admin", "Staff list by role with status (Active, Invited, On leave, Inactive). Adding a doctor also creates the doctor profile. Invite links to set a password, edit, deactivate and reactivate; the last admin can never be removed."),
        ("7.4", "Scheduling &amp; booking", "m-book", "Weekly availability grid (admin, or the doctor for their own grid) with locked hours. Six-step booking wizard with doctor next-free times, fee by type, reminders, and the \u201cslot just got taken\u201d alternative times."),
        ("7.5", "Appointment detail, calendar, queue and dashboard", "m-appt", "Appointment page with status stepper, the actions allowed for the role, cancel / No-show / reschedule dialogs, reminders, bill card and activity log. Calendar day view by doctor (off duty, break and leave shaded, \u201cnow\u201d line) and week view with load bars. Doctor queue (in consultation, waiting with emergencies first, earlier today). Live dashboard with KPIs and the next appointments."),
        ("7.6", "Billing", "m-bill", "Visit record &amp; bill screen: vitals, complaint, diagnosis chips, prescription with Urdu dose, follow-up and tests. Bill with consultation fee and extras from the service catalogue, payment by cash, card or bank transfer. Printable A4 invoice (English and Urdu, amount in words). Billing list with collected-today, outstanding and month KPIs."),
        ("7.7", "Notifications", "m-notif", "Notification centre as a slide-over panel and a page: \u201cN new\u201d count, tabs (All, Reminders, Status updates), recipient filter, Unread-only switch, New and Earlier groups, delivery state (Delivered / Seen) and a direct link from each notification. A background ReminderWorker writes reminders every minute."),
        ("7.8", "Patient portal", "m-portal", "Mobile-first portal at <code>/portal</code>: sign-in with CNIC or mobile, home with the next appointment and directions, visits &amp; bills, alerts, three-step booking and cancelling, English / Urdu greeting."),
        ("7.9", "Documentation centre", "m-docs", "Public documentation at <code>/docs</code>: search with popular topics, role paths, 15 step-by-step guides with \u201cOn this page\u201d, related guides and feedback, a changelog, and the API reference."),
    ]
    for num, title, sid, text_ in mods:
        TOC.append((sid, num, title.replace("&amp;", "&"), 2))
        items = [shot(*item) for item in SCREENS.get(sid, [])]
        # keep the heading, its text and the first screenshot on one page
        s.append(f'<div class="keep"><h2 id="{sid}"><span class="mk">{mk(sid)}</span><span class="num">{num}</span>{title}</h2><p>{text_}</p>{"".join(items[:1])}</div>')
        s.extend(items[1:])
    s.append("</section>")

    # ---------------- 7. Implementation
    s.append('<section class="chapter">')
    s.append(h1("8", "Implementation", "impl"))
    s.append(h2("8.1", "Project structure", "structure"))
    s.append("""<pre class="tree">MediSlot.sln
├── Core/            Entities, DTOs / view models, ApplicationDbContext, Migrations, constants, utilities
│   └── Domain/      ValueObjects (Cnic, PhoneNumber, SlotTime), People (Person, Staff, Receptionist,
│                    Administrator), States (7 state classes), Factories (AppointmentFactory, UserFactory)
├── Repository/      Generic and feature repositories (IQueryable queries)
├── UnitofWork/      IUnitOfWork: repositories + transactions on one DbContext
├── Service/         IServices + Services: patients, doctors, staff, appointments, billing,
│   │                notifications, portal, seeding
│   └── Notifications/  Observer: INotifier, AppointmentEventPublisher, Patient / Doctor / ConsoleLog notifiers
├── MediSlot/        ASP.NET Core MVC web project
│   ├── Controllers/ Account, Admin, Appointment, Billing, Dashboard, Docs, Doctor,
│   │                Notification, Patient, Portal, Specialization, Error
│   ├── Views/       68 Razor views and partials, layouts for staff, portal, sign-in and docs
│   ├── Docs/        Documentation catalogue (guides, search index)
│   └── wwwroot/     theme.css, components.css, site.css, docs.css, JavaScript, icon sprite, fonts
└── MediSlot.Tests/  xUnit integration tests, one file per module</pre>""")
    s.append("</section>")

    # ---------------- 8. Testing
    s.append('<section class="chapter">')
    s.append(h1("9", "Testing", "testing"))
    s.append(h2("9.1", "Test strategy", "strategy"))
    s.append("""<p>The system is tested with <strong>automated integration tests</strong> written in xUnit. Each test run starts
    the whole application in memory with <code>WebApplicationFactory</code> against a brand-new SQL Server database
    (<code>MediSlot_Tests_&lt;timestamp&gt;</code>): every migration is applied, the demo data is seeded, and the tests use the real
    services or real HTTP requests with cookies and anti-forgery tokens, exactly as a browser would. The database is dropped
    when the run ends. This black-box approach tests the screens, the business rules and the database constraints together.</p>
    <p>Test levels used: <strong>unit</strong> (pure functions such as message splitting and formatting), <strong>integration</strong>
    (services against the database) and <strong>system</strong> (HTTP requests through routing, authorisation, controllers and views).</p>""")
    s.append(h2("9.2", "Results by module", "results"))
    s.append(table(["Module", "What is covered", "Cases", "Result"], [
        ["M00 Startup", "Migrations applied, roles and admin seeded, demo data for every module, no double booking in seed data", "6", "Pass"],
        ["M01 Account", "Sign-in for every role, wrong password, unknown user, invited staff, return URL, sign-out, anonymous redirects, no role picker", "23", "Pass"],
        ["M02 Patients", "Register, validation, duplicate CNIC, MR number, search by name / CNIC / phone, profile", "15", "Pass"],
        ["M03 Doctors", "Directory, filters, fees, specializations, availability grid and locked hours", "14", "Pass"],
        ["M04 Admin &amp; staff", "Invite links (once only, tamper-proof), set password, edit, deactivate / reactivate, lockout after five wrong passwords", "14", "Pass"],
        ["M05 Booking", "Wizard steps, free slots, clash check, same-patient overlap, simultaneous bookings", "16", "Pass"],
        ["M06 Lifecycle", "Every allowed and refused transition, role rules, grace period, stale page (409)", "25", "Pass"],
        ["M07 Billing", "Bill at check-in, extras, payment, void on cancel, invoice, row-version guard", "11", "Pass"],
        ["M08 Notifications", "Events, reminders, unread counts, read / unread, mark all, role visibility", "8", "Pass"],
        ["M09 Portal", "Invite, sign-in by CNIC or mobile, own data only, booking, cancelling", "18", "Pass"],
        ["M10 Screens", "Every screen opens for every role; role redirects", "41", "Pass"],
        ["M11 Documentation", "Every page public, links and anchors resolve, search, feedback", "34", "Pass"],
        ["M12 Branding", "Institute names on sign-in, sidebar, portal, invoice and notifications", "7", "Pass"],
        ["M13 Toasts &amp; panel", "Toast tones, reference line and actions; notification panel groups and actions", "10", "Pass"],
        ["M14 OOP &amp; patterns", "CNIC / phone / slot validation, Person polymorphism, every state and arrow, observers and subscriptions, factories, no stray <code>new</code>, the demo flow, no schema change", "52", "Pass"],
        ["<strong>Total</strong>", "", "<strong>294</strong>", "<strong>294 / 294 Pass</strong>"],
    ], "tests"))
    s.append(h2("9.3", "Sample test cases", "samples"))
    s.append(table(["ID", "Scenario", "Expected result", "Status"], [
        ["TC-01", "Two receptionists confirm the same doctor's slot at the same moment", "One booking succeeds; the other gets \u201cslot just got taken\u201d with alternatives (HTTP 409)", "Pass"],
        ["TC-02", "Register a patient with a CNIC that already exists", "Refused with a duplicate warning; no record created", "Pass"],
        ["TC-03", "Complete an appointment that another desk cancelled a moment ago", "Nothing changes; \u201cTransition blocked\u201d; attempt logged; error toast \u201cCannot complete a Cancelled appointment\u201d", "Pass"],
        ["TC-04", "Mark No-show five minutes after the appointment time", "Refused until the 15-minute grace period has passed", "Pass"],
        ["TC-05", "A doctor tries to confirm an appointment", "Refused; status unchanged", "Pass"],
        ["TC-06", "Check in a confirmed appointment today", "Queue number given, bill opened with the fee, doctor notified", "Pass"],
        ["TC-07", "Collect payment on a bill opened in an older page", "\u201cThe bill changed since you opened it\u201d; no double charge", "Pass"],
        ["TC-08", "A patient opens another patient's invoice in the portal", "Refused: \u201cThat bill isn't on your account\u201d", "Pass"],
        ["TC-09", "Wrong password five times", "Account locked for five minutes", "Pass"],
        ["TC-10", "Close an availability hour that has future bookings", "Refused; the hour stays open and explains why", "Pass"],
        ["TC-11", "Demo: book → confirm → send reminder → check in → complete, then cancel the completed appointment", "Patient and doctor each get a reminder; the cancel is refused: “Cannot cancel a Completed appointment”", "Pass"],
        ["TC-12", "Search the source code for <code>new Appointment</code> / <code>new User</code>", "Found only inside AppointmentFactory and UserFactory", "Pass"],
    ], "samples"))
    s.append("</section>")

    # ---------------- 9. Deployment & user guide
    s.append('<section class="chapter">')
    s.append(h1("10", "Installation and User Guide", "install"))
    s.append(h2("10.1", "Installation", "setup"))
    s.append("""<ol class="steps">
    <li>Install the <strong>.NET 8 SDK</strong> and <strong>SQL Server</strong> (Express or Developer edition is enough).</li>
    <li>In <code>MediSlot/appsettings.json</code> set the connection string, <code>DefaultPass</code> (at least 5 characters with an upper-case letter, a lower-case letter and a digit) and <code>DefaultAdminEmail</code>.</li>
    <li>Restore tools and create the database:<pre>dotnet tool restore
dotnet ef database update --project Core --startup-project MediSlot</pre></li>
    <li>Run the application and open the address it prints:<pre>dotnet run --project MediSlot</pre></li>
    <li>Sign in as <code>admin</code> with the configured password. In Development, demo staff, doctors, patients and a few weeks of appointments are created automatically.</li>
    <li>Run the automated tests at any time:<pre>dotnet test MediSlot.Tests</pre></li>
    </ol>""")
    s.append(h2("10.2", "Demo script", "demo"))
    s.append("""<p>The brief's demo, run in the browser with the application started from a terminal
    (<code>dotnet run --project MediSlot</code>) so the console log is visible. Use an appointment for <strong>today</strong>, at a
    time that is still ahead, because check-in is only possible on the appointment's day.</p>
    <ol class="steps">
    <li><strong>Book</strong> — sign in as a receptionist → <em>New booking</em> → patient, OPD, doctor, today's next free slot →
    confirm. The appointment opens as <em>Requested</em>; the toast shows its <code>APT-…</code> number.</li>
    <li><strong>Confirm</strong> — <em>Confirm</em> on the appointment page. The toast offers <em>View notifications</em>: the
    patient's confirmation is there (Observer → PatientNotifier).</li>
    <li><strong>Remind</strong> — <em>Send reminder now</em> in the Reminders card. The patient and the doctor each get a
    reminder in the notification panel, and the terminal prints
    <code>[AIMS] Reminder → &lt;patient&gt; and &lt;doctor&gt; · APT-… · &lt;time&gt;</code> (ConsoleLogNotifier). The automatic
    reminders 1 hour before and at 6 PM the day before arrive the same way.</li>
    <li><strong>Check in</strong> — <em>Check in</em>: queue number given, bill opened, doctor notified.</li>
    <li><strong>Complete</strong> — sign in as the doctor → <em>Today's queue</em> → <em>Start visit</em> → write the notes →
    <em>Save &amp; complete visit</em>. The bill is finalised and the patient is notified.</li>
    <li><strong>Illegal transition</strong> — open another of today's confirmed appointments in two browser tabs. In the first
    tab, <em>Cancel</em> it. In the second (still showing Confirmed) select <em>Check in</em>: the <em>Transition blocked</em>
    dialog appears, nothing changes, the attempt is written to the activity log, and after <em>Reload</em> the error toast says
    <em>“Cannot check in a Cancelled appointment”</em>. The CancelledState class allows no moves at all.</li>
    </ol>
    <p>The same flow runs as an automated test:
    <code>dotnet test MediSlot.Tests --filter Demo_book_confirm_remind_check_in_complete</code>.</p>""")
    s.append("</section>")

    # ---------------- 10. Limitations, future, conclusion
    s.append('<section class="chapter">')
    s.append(h1("11", "Limitations and Future Work", "future"))
    s.append(table(["Current limitation", "Planned improvement"], [
        ["No SMS or e-mail gateway: reminders appear in the app, and invite links are copied and sent by staff", "Connect an SMS / WhatsApp and e-mail provider; record delivery; one-time codes for patient sign-in"],
        ["The API reference describes a planned REST API and webhooks", "Build the API with API keys for integration with lab and accounting systems"],
        ["Refunds are a note on a voided bill; discounts have no screen", "Refund transactions and an approved-discount workflow"],
        ["Availability is a weekly template plus an on-leave flag", "Per-date exceptions (single day off, extra session)"],
        ["AutoMapper 13.0.1 has published security advisories", "Upgrade or replace the package"],
        ["Only greetings and reminders are in Urdu", "Full Urdu translation and right-to-left layouts"],
    ], "two"))
    s.append("""<p>Other natural extensions are reports and analytics (doctor utilisation, revenue by specialty, no-show rates),
    laboratory and pharmacy modules, and cloud deployment with automated builds.</p>""")
    s.append(h1("12", "Conclusion", "conclusion"))
    s.append("""<p>AIMS replaces paper registers and phone calls with one shared system for the whole outpatient day. The
    project met its objectives: appointments are booked quickly and can never be double-booked; every appointment follows a
    controlled lifecycle with a full activity log; each role sees only what it needs; bills and invoices are produced
    automatically; patients and doctors are reminded; and patients can use the portal from their phones.</p>
    <p>From a software engineering point of view, the incremental process delivered a working system after every step, the
    five-layer architecture kept rules in one place, the State, Observer and Factory patterns give the lifecycle, notifications
    and object creation one clear home each, and 294 automated tests give confidence that each module still works
    as the system grows. The decisions log records every trade-off, so the team — or the next team — can see why the system
    behaves as it does.</p>""")
    s.append(h1("A", "Appendix: Glossary", "glossary"))
    s.append(table(["Term", "Meaning"], [
        ["OPD", "Outpatient department; a regular consultation"],
        ["MR number", "Medical record number given to each patient (MR-yyyy-nnnnn)"],
        ["CNIC", "Computerised National Identity Card number (12345-1234567-1)"],
        ["PMDC", "Pakistan Medical &amp; Dental Council registration number of a doctor"],
        ["No-show", "A patient who did not arrive within the grace period"],
        ["Row version", "A database column that changes on every update, used to detect edits from out-of-date pages"],
        ["Toast", "A short message that appears in a corner of the screen after an action"],
    ], "two"))
    s.append(h1("B", "Appendix: References", "refs"))
    s.append("""<ol class="refs">
    <li>I. Sommerville, <em>Software Engineering</em>, 10th ed. Pearson, 2016.</li>
    <li>R. S. Pressman and B. R. Maxim, <em>Software Engineering: A Practitioner's Approach</em>, 9th ed. McGraw-Hill, 2019.</li>
    <li>Microsoft, \u201cASP.NET Core documentation,\u201d Microsoft Learn. learn.microsoft.com/aspnet/core</li>
    <li>Microsoft, \u201cEntity Framework Core documentation,\u201d Microsoft Learn. learn.microsoft.com/ef/core</li>
    <li>xUnit.net, \u201cxUnit.net documentation.\u201d xunit.net</li>
    <li>W3C, \u201cWeb Content Accessibility Guidelines (WCAG) 2.2,\u201d 2023. w3.org/TR/WCAG22</li>
    </ol>""")
    s.append("</section>")
    return "".join(s)


def cover():
    rows = "".join(f"<tr><td class='id'>{i}</td><td>{E(n)}</td></tr>" for i, n in STUDENTS)
    return f"""
<section class="cover">
  <img class="cover__hero" src="{COVER_IMAGE}" alt="AIMS, Advanced Institute of Medical Sciences, Karachi">
  <div class="cover__band">
    <div class="cover__kicker">{E(SUBJECT)} · Project Documentation</div>
    <h1 class="cover__title">AIMS — Appointment &amp; Clinic Management System</h1>
    <p class="cover__sub">From the first booking to the final bill: patient registration, doctor scheduling, double-booking-proof
    appointments, visit records, billing, notifications and a patient portal.</p>
  </div>
  <div class="cover__body">
    <div class="cover__uni">
      <div class="cover__uni-name">{E(UNIVERSITY)} <span>· {E(CAMPUS)}</span></div>
      <div class="cover__uni-full">{E(UNIVERSITY_FULL)}</div>
    </div>
    <div class="cover__grid">
      <div class="cover__card">
        <div class="cover__label">Submitted to</div>
        <div class="cover__big">{E(TEACHER)}</div>
        <dl class="cover__dl">
          <dt>Subject</dt><dd>{E(SUBJECT)}</dd>
          <dt>Class</dt><dd>{E(CLASS)}</dd>
          <dt>Semester</dt><dd>{E(TERM)}</dd>
          <dt>Submitted</dt><dd>{E(DATE)}</dd>
        </dl>
      </div>
      <div class="cover__card">
        <div class="cover__label">Submitted by</div>
        <table class="cover__team"><thead><tr><th>Student ID</th><th>Name</th></tr></thead><tbody>{rows}</tbody></table>
      </div>
    </div>
    <div class="cover__foot">
      <span>Technology: ASP.NET Core 8 MVC · Entity Framework Core · SQL Server · xUnit</span>
      <span>{E(CLASS)} · {E(TERM)}</span>
    </div>
  </div>
</section>"""


def front_matter(pages):
    items = []
    for sid, num, title, level in TOC:
        p = pages.get(sid, "")
        items.append(f'<li class="l{level}"><a href="#{sid}"><span class="tn">{num}</span><span class="tt">{E(title)}</span>'
                     f'<span class="dots"></span><span class="tp">{p}</span></a></li>')
    return f"""
<section class="front">
  <h1 class="plain">Abstract</h1>
  <p>This document presents the analysis, design, implementation and testing of <strong>AIMS — Appointment &amp; Clinic
  Management System</strong>, developed as the semester project for {E(SUBJECT)} ({E(CLASS)}, {E(TERM)}). The system serves the
  outpatient department of the Advanced Institute of Medical Sciences, Karachi: reception registers patients and books
  appointments that can never be double-booked, doctors work from a live queue and write visit records, bills are generated
  at check-in and printed as A4 invoices, reminders and status updates reach patients and doctors, and patients use a mobile
  portal. It is built with ASP.NET Core 8 MVC on a five-layer architecture with Entity Framework Core and SQL Server, was
  applies encapsulation, inheritance, polymorphism and abstraction with the State, Observer and Factory design patterns,
  was delivered in twelve increments, and is verified by 294 automated integration tests.</p>
  <p class="kw"><strong>Keywords:</strong> appointment scheduling, clinic management, ASP.NET Core, incremental model,
  concurrency control, State pattern, Observer pattern, Factory pattern, integration testing.</p>
  <h1 class="plain toc-h">Table of Contents</h1>
  <ol class="toc">{''.join(items)}</ol>
</section>"""


CSS = """
@font-face { font-family: 'Inter'; font-weight: 100 900; src: url('__FONT__') format('woff2'); }
@page {
  size: A4; margin: 22mm 17mm 20mm 17mm;
  @top-left { content: "AIMS — Appointment & Clinic Management System"; font: 500 7.8pt Inter, sans-serif; color: #64748B; }
  @top-right { content: "Project Documentation"; font: 500 7.8pt Inter, sans-serif; color: #64748B; }
  @bottom-left { content: "SZABIST Karachi · Software Engineering · BSSE - 3B · Fall 2026"; font: 500 7.8pt Inter, sans-serif; color: #64748B; }
  @bottom-right { content: "Page " counter(page) " of " counter(pages); font: 600 7.8pt Inter, sans-serif; color: #0F766E; }
}
@page :first { margin: 0; @top-left { content: none; } @top-right { content: none; } @bottom-left { content: none; } @bottom-right { content: none; } }
* { box-sizing: border-box; }
html { -webkit-print-color-adjust: exact; print-color-adjust: exact; }
body { margin: 0; font-family: Inter, 'Segoe UI', sans-serif; font-size: 9.6pt; line-height: 1.55; color: #1E293B; }
.mk { color: #FFFFFF; font-size: 1px; position: absolute; }
p { margin: 0 0 8pt; text-align: justify; hyphens: auto; }
ul, ol { margin: 0 0 9pt; padding-left: 17pt; }
li { margin-bottom: 3pt; }
code { font-family: Consolas, 'Cascadia Mono', monospace; font-size: 8.6pt; background: #F1F5F9; padding: 0 3px; border-radius: 3px; color: #0F172A; }
pre { font-family: Consolas, 'Cascadia Mono', monospace; font-size: 8.4pt; background: #FFFFFF; color: #0F172A; border: 1px solid #CBD5E1; border-left: 3px solid #475569; padding: 8pt 10pt; border-radius: 4px; margin: 5pt 0 4pt; white-space: pre-wrap; line-height: 1.45; }
pre.tree { background: #F8FAFC; color: #0F172A; border: 1px solid #E2E8F0; font-size: 8.2pt; }
.chapter { margin-top: 22pt; }   /* chapters follow on: no half-empty pages at chapter ends */
.chapter.first { break-before: page; margin-top: 0; }
h1 { position: relative; font-size: 19pt; line-height: 1.2; color: #0F172A; margin: 0 0 12pt; padding-bottom: 8pt; border-bottom: 2px solid #0F766E; letter-spacing: -0.01em; break-after: avoid; }
h1 .num { display: inline-block; min-width: 26pt; color: #0F766E; }
h1.plain { border-bottom: 2px solid #0F766E; }
.chapter h1 + h2 { margin-top: 4pt; }
h1:not(:first-child) { margin-top: 22pt; }
h2 { position: relative; font-size: 12.2pt; color: #115E59; margin: 15pt 0 6pt; break-after: avoid; }
h2 .num { display: inline-block; min-width: 30pt; color: #0F766E; }
table { width: 100%; border-collapse: collapse; margin: 4pt 0 11pt; font-size: 8.7pt; line-height: 1.45; }
thead { display: table-header-group; }
tr { break-inside: avoid; }
th { background: #0F766E; color: #FFFFFF; text-align: left; font-weight: 600; padding: 5pt 7pt; }
td { padding: 5pt 7pt; border-bottom: 1px solid #E2E8F0; vertical-align: top; }
tbody tr:nth-child(even) td { background: #F8FAFC; }
table.two td:first-child { width: 38%; font-weight: 600; color: #0F172A; }
table.fr td:first-child { width: 13%; font-weight: 700; color: #0F766E; white-space: nowrap; }
table.incr td:first-child { width: 5%; font-weight: 700; color: #0F766E; text-align: center; }
table.incr td:nth-child(2) { width: 24%; font-weight: 600; }
table.incr td:last-child { width: 14%; white-space: nowrap; color: #475569; }
table.matrix td:first-child { width: 10%; font-weight: 700; color: #0F766E; }
table.matrix td:nth-child(n+3), table.matrix th:nth-child(n+3) { text-align: center; width: 11%; }
table.matrix td:nth-child(n+3) { color: #0F766E; font-weight: 700; }
table.uc { break-inside: avoid; }
table.uc th:first-child { width: 18%; }
table.uc td:first-child { font-weight: 600; color: #0F172A; background: #F0FDFA; }
table.tests td:first-child { width: 20%; font-weight: 600; }
table.tests td:nth-child(3), table.tests th:nth-child(3) { text-align: center; width: 8%; }
table.tests td:last-child { width: 14%; color: #166534; font-weight: 700; }
table.samples td:first-child { width: 9%; font-weight: 700; color: #0F766E; white-space: nowrap; }
table.check td:first-child { width: 42%; }
table.check td:last-child, table.check th:last-child { width: 9%; text-align: center; }
table.check td:last-child { color: #166534; font-weight: 700; }
table.three td:first-child { width: 27%; }
pre + table, table + pre { margin-top: 8pt; }
table.samples td:last-child { width: 8%; color: #166534; font-weight: 700; }
figure { margin: 6pt 0 12pt; padding: 10pt; border: 1px solid #E2E8F0; border-radius: 8px; break-inside: avoid; background: #FFFFFF; }
.fig-svg { width: 100%; height: auto; display: block; }
figure.shot { padding: 6pt; }
.shot__imgs { display: flex; justify-content: center; gap: 8mm; }
.shot__imgs img { filter: grayscale(1); display: block; max-width: 100%; max-height: 80mm; width: auto; height: auto; border: 1px solid #E2E8F0; border-radius: 5px; }
figure.pair .shot__imgs img { max-height: 92mm; }
.keep { }   /* heading stays with its text (h2 break-after: avoid); the screenshot may move to the next page */
figcaption { margin-top: 6pt; font-size: 8.4pt; color: #64748B; text-align: center; font-weight: 500; }
ol.steps li { margin-bottom: 5pt; }
ol.refs li { margin-bottom: 4pt; }
.kw { font-size: 9pt; color: #334155; }

/* Cover */
.cover { width: 210mm; height: 297mm; display: flex; flex-direction: column; overflow: hidden; }
.cover__hero { display: block; width: 210mm; height: 118mm; object-fit: cover; object-position: center top; flex: none; }
.cover__band { background: linear-gradient(160deg, #0B4F4A 0%, #0F766E 55%, #14B8A6 130%); color: #FFFFFF; padding: 9mm 20mm 9mm; flex: none; display: flex; flex-direction: column; }
.cover__brand { display: flex; align-items: center; gap: 12px; }
.cover__logo { width: 46px; height: 46px; border-radius: 11px; background: rgba(255,255,255,0.16); display: flex; align-items: center; justify-content: center; }
.cover__brand b { display: block; font-size: 20pt; letter-spacing: 0.04em; line-height: 1.1; }
.cover__brand small { display: block; font-size: 9pt; color: #CCFBF1; }
.cover__kicker { font-size: 9pt; font-weight: 600; letter-spacing: 0.12em; text-transform: uppercase; color: #99F6E4; }
.cover__title { margin: 6pt 0 7pt; font-size: 25pt; line-height: 1.12; letter-spacing: -0.02em; border: 0; padding: 0; color: #FFFFFF; }
.cover__sub { margin: 0; font-size: 10pt; line-height: 1.5; color: #E6FFFA; max-width: 150mm; text-align: left; }
.cover__body { flex: 1; padding: 9mm 20mm 10mm; display: flex; flex-direction: column; background: #FFFFFF; }
.cover__uni { text-align: center; padding-bottom: 9pt; margin-bottom: 7mm; border-bottom: 1px solid #E2E8F0; }
.cover__uni-name { font-size: 16pt; font-weight: 800; letter-spacing: 0.02em; color: #0F172A; }
.cover__uni-name span { color: #0F766E; font-weight: 700; }
.cover__uni-full { margin-top: 3pt; font-size: 9.4pt; color: #64748B; letter-spacing: 0.02em; }
.cover__grid { display: grid; grid-template-columns: 0.85fr 1.15fr; gap: 10mm; }
.cover__card { border: 1px solid #E2E8F0; border-radius: 10px; padding: 12pt 14pt; }
.cover__label { font-size: 8pt; font-weight: 700; letter-spacing: 0.1em; text-transform: uppercase; color: #0F766E; margin-bottom: 6pt; }
.cover__big { font-size: 15pt; font-weight: 700; color: #0F172A; margin-bottom: 8pt; }
.cover__dl { display: grid; grid-template-columns: auto 1fr; gap: 4pt 10pt; margin: 0; font-size: 9.6pt; }
.cover__dl dt { color: #64748B; }
.cover__dl dd { margin: 0; font-weight: 600; color: #0F172A; }
.cover__team { margin: 0; font-size: 9.6pt; }
.cover__team th { background: #F0FDFA; color: #115E59; }
.cover__team td { padding: 5pt 7pt; }
.cover__team td.id { font-family: Consolas, monospace; font-weight: 700; color: #0F766E; width: 34%; }
.cover__foot { margin-top: auto; padding-top: 8pt; border-top: 1px solid #E2E8F0; display: flex; justify-content: space-between; font-size: 8.4pt; color: #64748B; }

/* Front matter and contents */
.front { break-before: page; }
.toc-h { margin-top: 20pt; }
ol.toc { list-style: none; padding: 0; margin: 0; }
ol.toc li { margin: 0; }
ol.toc a { display: flex; align-items: baseline; gap: 6pt; color: #1E293B; text-decoration: none; padding: 2.4pt 0; }
ol.toc li.l1 a { font-weight: 700; color: #0F172A; margin-top: 5pt; font-size: 10pt; }
ol.toc li.l2 a { padding-left: 22pt; font-size: 9.2pt; color: #334155; }
ol.toc .tn { min-width: 22pt; color: #0F766E; font-weight: 700; }
ol.toc li.l2 .tn { min-width: 26pt; font-weight: 600; }
ol.toc .dots { flex: 1; border-bottom: 1px dotted #CBD5E1; transform: translateY(-3pt); }
ol.toc .tp { min-width: 16pt; text-align: right; font-variant-numeric: tabular-nums; font-weight: 600; color: #0F766E; }
"""


HEX = re.compile(r'(?<![&\w])(?<!href=")#([0-9a-fA-F]{6}|[0-9a-fA-F]{3})(?![\w-])')


def bw(markup):
    """Black and white: every hex colour becomes the grey of the same lightness (cover page excluded)."""
    def grey(m):
        h = m.group(1)
        if len(h) == 3:
            h = "".join(c * 2 for c in h)
        r, g, b = (int(h[i:i + 2], 16) for i in (0, 2, 4))
        y = round(0.2126 * r + 0.7152 * g + 0.0722 * b)
        return f"#{y:02X}{y:02X}{y:02X}"
    return HEX.sub(grey, markup)


def document(pages):
    body = bw(build_body())
    front = bw(front_matter(pages))
    css = CSS.replace("__FONT__", FONT)
    a, b = css.index("/* Cover */"), css.index("/* Front matter and contents */")
    css = bw(css[:a]) + css[a:b] + bw(css[b:])   # only the title page keeps its colours
    return f"""<!DOCTYPE html>
<html lang="en"><head><meta charset="utf-8"><title>AIMS — Project Documentation</title><style>{css}</style></head>
<body>{cover()}{front}{body}</body></html>"""


def print_pdf(html_path, pdf_path):
    """Print with the first installed browser that finishes; a browser that hangs is skipped."""
    for exe in [b for b in BROWSERS if os.path.exists(b)]:
        profile = tempfile.mkdtemp(prefix="aims-pdf-")
        try:
            subprocess.run([exe, "--headless=new", "--disable-gpu", "--no-first-run", "--no-pdf-header-footer",
                            f"--user-data-dir={profile}", "--virtual-time-budget=8000",
                            f"--print-to-pdf={pdf_path}", html_path.as_uri()],
                           check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=120)
            return
        except subprocess.TimeoutExpired:
            print(f"{Path(exe).name} timed out; trying the next browser")
        finally:
            shutil.rmtree(profile, ignore_errors=True)
    sys.exit("Microsoft Edge or Google Chrome is needed to print the PDF.")


def section_pages(pdf_path):
    doc = fitz.open(pdf_path)
    found = {}
    for i, page in enumerate(doc):
        t = page.get_text()
        for sid, *_ in TOC:
            if sid not in found and mk(sid) in t:
                found[sid] = i + 1
    n = doc.page_count
    doc.close()
    return found, n


def main():
    build_body()  # fills TOC
    HTML_OUT.write_text(document({sid: "00" for sid, *_ in TOC}), encoding="utf-8")
    print_pdf(HTML_OUT, PDF_OUT)
    pages, _ = section_pages(PDF_OUT)
    HTML_OUT.write_text(document(pages), encoding="utf-8")
    print_pdf(HTML_OUT, PDF_OUT)
    check, n = section_pages(PDF_OUT)
    missing = [sid for sid, *_ in TOC if sid not in check]
    moved = [sid for sid in check if check[sid] != pages.get(sid)]
    print(f"pages: {n}; sections: {len(check)}/{len(TOC)}; missing: {missing}; moved after numbering: {moved}")
    print(PDF_OUT)


if __name__ == "__main__":
    main()
