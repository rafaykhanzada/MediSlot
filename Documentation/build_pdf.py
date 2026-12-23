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
    "m-book": [("06_booking.jpg", "Booking wizard: only free slots can be picked")],
    "m-appt": [("02_dashboard.jpg", "Reception dashboard with today's queue"),
               ("07_appointment.jpg", "Appointment page: status, allowed actions, Send reminder now")],
    "m-bill": [("11_visit_bill.jpg", "Visit record and bill")],
    "m-portal": [(["15_portal_home.jpg", "15b_portal_visits.jpg"], "Patient portal on a phone", "pair")],
}


def build_body():
    TOC.clear()
    FIG_NO[0] = 9
    s = []

    # ---------------- 1. Introduction
    s.append('<section class="chapter first">')
    s.append(h1("1", "Introduction", "intro"))
    s.append("""<p><strong>AIMS</strong> is a web app for the outpatient department of the Advanced Institute of Medical
    Sciences, Karachi. It handles an appointment from booking to the final bill. (The code solution is called
    <code>MediSlot</code>.)</p>""")
    s.append(h2("1.1", "Problem", "problem"))
    s.append("""<ul>
    <li>Two desks can book the same slot for two patients.</li>
    <li>Reception, doctors and admin each have a different picture of the day.</li>
    <li>Bills are written by hand, so mistakes happen.</li>
    <li>Patients are not reminded, so they miss appointments.</li>
    </ul>""")
    s.append(h2("1.2", "Objectives", "objectives"))
    s.append("""<ol>
    <li>Fast booking; a slot can <strong>never</strong> be booked twice.</li>
    <li>Every appointment follows one clear lifecycle, with a log of who did what.</li>
    <li>Each role (Admin, Receptionist, Doctor, Patient) sees only what it needs.</li>
    <li>Bills and printable invoices are made automatically.</li>
    <li>Patients and doctors get reminders; patients get a mobile portal.</li>
    </ol>""")
    s.append(h2("1.3", "Scope", "scope"))
    s.append(table(["In scope", "Not in scope (future)"], [
        ["Patients, doctors, schedules, booking", "SMS / e-mail sending (reminders are in-app)"],
        ["Appointment lifecycle, calendar, queue, dashboard", "Public REST API"],
        ["Visit record, bill, payments, invoice", "Pharmacy, lab and ward modules"],
        ["Notifications, patient portal, help pages", "Refunds, discounts, insurance"],
    ], "two"))
    s.append("</section>")

    # ---------------- 2. Process model
    s.append('<section class="chapter">')
    s.append(h1("2", "Process Model", "process"))
    s.append("""<p>We used the <strong>incremental model</strong>: one module at a time, each one finished and working
    (database → code → screens) before the next. So there was always a working system, and each change was small.</p>""")
    s.append(table(["#", "Increment", "What it added"], [
        ["0", "Groundwork", "Design system, layouts, roles, sign-in"],
        ["1–3", "Patients, doctors, staff", "Registration, search, doctor profiles, staff invites"],
        ["4–5", "Booking &amp; lifecycle", "Availability, booking wizard, appointment actions, calendar, queue"],
        ["6–8", "Billing, notifications, portal", "Bills and invoices, reminders, patient mobile portal"],
        ["9–11", "Testing, docs, OOP patterns", "294 automated tests, help centre, State / Observer / Factory"],
    ], ))
    s.append("</section>")

    # ---------------- 3. Requirements
    s.append('<section class="chapter">')
    s.append(h1("3", "Requirements", "req"))
    s.append(h2("3.1", "User roles", "roles"))
    s.append(table(["Role", "Can do"], [
        ["<strong>Admin</strong>", "Manage staff, doctors and fees; plus everything reception does"],
        ["<strong>Receptionist</strong>", "Register patients, book, confirm, check in, cancel, take payments"],
        ["<strong>Doctor</strong>", "See own queue, write visit notes, complete visits, set availability"],
        ["<strong>Patient</strong>", "Use the phone portal: see visits and bills, book, cancel"],
    ], "two"))
    s.append(h2("3.2", "Functional requirements", "fr"))
    s.append(table(["ID", "The system must"], [
        ["FR-01", "Let staff sign in; lock the account after 5 wrong passwords."],
        ["FR-02", "Limit every screen and action by role."],
        ["FR-03", "Register, edit and search patients (name, CNIC, phone, MR number); refuse duplicate CNICs."],
        ["FR-04", "Manage doctors, specializations, fees and weekly availability."],
        ["FR-05", "Book appointments with a wizard; never double-book a slot."],
        ["FR-06", "Move appointments only along allowed status changes, and log every change."],
        ["FR-07", "Refuse an action made from an out-of-date page, and explain why."],
        ["FR-08", "Record the visit (vitals, diagnosis, prescription) and create the bill and invoice."],
        ["FR-09", "Send reminders (1 hour before, and 6 PM the day before) and status updates."],
        ["FR-10", "Give patients a mobile portal."],
    ], "fr"))
    s.append(h2("3.3", "Non-functional requirements", "nfr"))
    s.append(table(["Quality", "How it is met"], [
        ["Security", "Sign-in required, role checks, anti-forgery tokens, account lockout"],
        ["Data integrity", "Database transaction + unique index stop double booking; row versions stop lost updates"],
        ["Usability", "One consistent design, works on phone and desktop, dark mode"],
        ["Maintainability", "Layered architecture, 294 automated tests"],
        ["Local formats", "CNIC, +92 numbers, PKR amounts in words, some Urdu text"],
    ], "two"))
    s.append(h2("3.4", "Key business rules", "rules"))
    s.append(table(["Rule", "Value"], [
        ["Clinic hours", "Mon–Sat, 9 AM–1 PM and 3–8 PM; Sunday closed"],
        ["Slot length", "15, 20 or 30 minutes per doctor"],
        ["Check-in", "Only on the appointment day"],
        ["No-show", "Only after a 15-minute grace period"],
        ["Fees", "Set by type: OPD, Follow-up or Emergency"],
    ], "two"))
    s.append("</section>")

    # ---------------- 4. Use cases
    s.append('<section class="chapter">')
    s.append(h1("4", "Use Cases", "usecases"))
    s.append("""<p>Four actors and fifteen use cases. <em>Book</em> and <em>Reschedule</em> always
    <strong>include</strong> <em>Check Slot Availability</em>. <em>Send Reminder</em> <strong>extends</strong>
    <em>Book Appointment</em>.</p>""")
    s.append(figure(usecase_svg(), "Figure 1 — Use case diagram"))
    s.append(h2("4.1", "Main use case: Book appointment", "ucdesc"))
    s.append(table(["UC-07", "Book appointment"], [
        ["Actor", "Receptionist (or Patient through the portal)"],
        ["Before", "Patient is registered; doctor has open hours"],
        ["Steps", "1. Pick patient. 2. Pick type (OPD / Follow-up / Emergency). 3. Pick doctor. 4. Pick a free slot. 5. Confirm."],
        ["If it fails", "Slot taken meanwhile → \u201cSlot just got taken\u201d with nearby free times."],
        ["After", "Appointment is <em>Requested</em>; patient and doctor are notified"],
    ], "uc"))
    s.append("</section>")

    # ---------------- 5. Design
    s.append('<section class="chapter">')
    s.append(h1("5", "System Design", "design"))
    s.append(h2("5.1", "Architecture", "arch"))
    s.append("""<p>Five layers. Each layer only talks to the one below it, so business rules stay in the service layer and
    only repositories touch the database.</p>""")
    s.append(figure(architecture_svg(), "Figure 2 — Five-layer architecture"))
    s.append(h2("5.2", "Technology", "stack"))
    s.append(table(["Area", "Technology"], [
        ["Web app", "C# 12, ASP.NET Core 8 MVC"],
        ["Database", "SQL Server with Entity Framework Core 8"],
        ["Sign-in", "ASP.NET Core Identity"],
        ["Front end", "Plain CSS and JavaScript"],
        ["Testing", "xUnit integration tests"],
    ], "two"))
    s.append(h2("5.3", "Database", "db"))
    s.append("""<p>15 tables. Records are never really deleted (soft delete), so medical history is kept.</p>""")
    s.append(figure(erd_svg(), "Figure 3 — Entity relationship diagram"))
    s.append(h2("5.4", "Appointment lifecycle", "lifecycle"))
    s.append("""<p>Each box is a State class in the code (see 6.4). Only the arrows shown are allowed.</p>""")
    s.append(figure(lifecycle_svg(), "Figure 4 — Appointment lifecycle"))
    s.append(h2("5.5", "No double booking", "concurrency"))
    s.append("""<p>Three guards: (1) the slot picker shows only free slots; (2) booking re-checks the slot inside a database
    transaction; (3) a unique index on <em>doctor + start time</em> rejects any duplicate. If a page is out of date (someone
    else changed the appointment), the action is refused and logged.</p>""")
    s.append(figure(booking_svg(), "Figure 5 — Double-booking guard"))
    s.append("</section>")

    # ---------------- 6. OOP and design patterns
    s.append('<section class="chapter">')
    s.append(h1("6", "OOP and Design Patterns", "oop"))
    s.append("""<p>All OOP pillars and the three required patterns are used in the real code paths, not as side demos.</p>""")
    s.append(table(["Requirement", "Where in the code"], [
        ["Encapsulation", "<code>Cnic</code>, <code>PhoneNumber</code>, <code>SlotTime</code>"],
        ["Inheritance + polymorphism", "<code>Person</code> → <code>Patient</code>, <code>Staff</code> → <code>Doctor</code>, <code>Receptionist</code>, <code>Administrator</code>"],
        ["Abstraction", "<code>abstract Person</code>, <code>abstract Staff</code>, <code>INotifier</code>, <code>abstract AppointmentState</code>"],
        ["State pattern", "<code>RequestedState</code> … <code>NoShowState</code>"],
        ["Observer pattern", "<code>AppointmentEventPublisher</code> + notifiers"],
        ["Factory pattern", "<code>AppointmentFactory</code>, <code>UserFactory</code>"],
    ], "two"))

    s.append(h2("6.1", "Encapsulation", "encap"))
    s.append("""<p>CNIC, phone and slot time are small classes with <strong>private fields</strong> and a private
    constructor. You can only create one through <code>Parse</code> / <code>TryParse</code>, which validates first, so an
    invalid value can never exist.</p>""")
    s.append("""<pre>public sealed class Cnic
{
    private readonly string _digits;
    private Cnic(string digits) => _digits = digits;   // no public constructor
    public static bool TryParse(string? value, out Cnic? cnic) { /* checks 13 digits */ }
}</pre>""")

    s.append(h2("6.2", "Inheritance and polymorphism", "inherit"))
    s.append("""<p>Everyone is a <code>Person</code>. When someone changes an appointment, the code calls
    <code>person.CanPerform(...)</code> without knowing the subclass. Each subclass answers differently: a patient can only
    cancel, a doctor can start or complete, reception can do any move.</p>""")
    s.append(figure(person_svg(), "Figure 6 — Person class hierarchy"))

    s.append(h2("6.3", "Abstraction", "abstraction"))
    s.append(table(["Abstract type", "Hides", "Implemented by"], [
        ["<code>Person</code>", "Who may change an appointment", "Patient, Staff"],
        ["<code>INotifier</code>", "How someone is notified", "Patient / Doctor / ConsoleLog notifiers"],
        ["<code>AppointmentState</code>", "Which moves a status allows", "Seven state classes"],
    ], "three"))

    s.append(h2("6.4", "State pattern", "statep"))
    s.append("""<p>Each status is its own class. A state overrides only the moves it allows; any other move throws
    <code>IllegalTransitionException</code> (e.g. \u201cCannot move a Cancelled appointment to Completed\u201d).</p>""")
    s.append(figure(state_svg(), "Figure 7 — State pattern classes"))

    s.append(h2("6.5", "Observer pattern", "observer"))
    s.append("""<p><code>AppointmentEventPublisher</code> is the subject. The patient, doctor and console-log notifiers
    subscribe to it. Every booking, status change and reminder is published once, and each notifier reacts. Adding SMS later
    means adding one new class.</p>""")
    s.append(figure(observer_svg(), "Figure 8 — Observer pattern classes"))

    s.append(h2("6.6", "Factory pattern", "factoryp"))
    s.append("""<p><code>AppointmentFactory</code> creates OPD, Follow-up and Emergency appointments (each with its own fee).
    <code>UserFactory</code> creates all user accounts. A test fails if <code>new Appointment</code> or <code>new User</code>
    appears anywhere else.</p>""")
    s.append(figure(factory_svg(), "Figure 9 — Factory pattern classes"))
    s.append("</section>")

    # ---------------- 7. Modules
    s.append('<section class="chapter">')
    s.append(h1("7", "Modules and Screens", "modules"))
    mods = [
        ("7.1", "Patients", "m-pat", "Register, edit and search patients. CNIC and phone are checked; duplicates are refused."),
        ("7.2", "Doctors &amp; staff", "m-doc", "Doctor profiles, fees and specializations. Admin invites staff with a one-time link."),
        ("7.3", "Booking", "m-book", "Weekly availability grid and a step-by-step booking wizard that only offers free slots."),
        ("7.4", "Appointments, calendar &amp; dashboard", "m-appt", "Appointment page with allowed actions and activity log; calendar; doctor queue; live dashboard."),
        ("7.5", "Billing", "m-bill", "Visit notes, bill, payments (cash, card, bank) and a printable A4 invoice."),
        ("7.6", "Notifications", "m-notif", "Notification panel with reminders and status updates. A background worker sends reminders every minute."),
        ("7.7", "Patient portal", "m-portal", "Mobile portal at <code>/portal</code>: see visits, bills and alerts; book and cancel."),
    ]
    for num, title, sid, text_ in mods:
        TOC.append((sid, num, title.replace("&amp;", "&"), 2))
        items = [shot(*item) for item in SCREENS.get(sid, [])]
        s.append(f'<div class="keep"><h2 id="{sid}"><span class="mk">{mk(sid)}</span><span class="num">{num}</span>{title}</h2><p>{text_}</p>{"".join(items[:1])}</div>')
        s.extend(items[1:])
    s.append("</section>")

    # ---------------- 8. Testing
    s.append('<section class="chapter">')
    s.append(h1("8", "Testing", "testing"))
    s.append("""<p>Automated <strong>xUnit integration tests</strong>. Each run starts the full app against a fresh SQL Server
    database, runs real requests like a browser would, then deletes the database.</p>""")
    s.append(table(["Area", "Tests", "Result"], [
        ["Sign-in, roles and screens", "70", "Pass"],
        ["Patients, doctors, staff", "43", "Pass"],
        ["Booking and lifecycle", "41", "Pass"],
        ["Billing, notifications, portal", "37", "Pass"],
        ["Docs, branding, UI messages", "51", "Pass"],
        ["OOP and design patterns", "52", "Pass"],
        ["<strong>Total</strong>", "<strong>294</strong>", "<strong>All pass</strong>"],
    ], "tests"))
    s.append(h2("8.1", "Sample test cases", "samples"))
    s.append(table(["ID", "Scenario", "Expected", "Status"], [
        ["TC-01", "Two desks book the same slot at once", "One succeeds, the other gets \u201cslot just got taken\u201d", "Pass"],
        ["TC-02", "Register a duplicate CNIC", "Refused", "Pass"],
        ["TC-03", "Complete an appointment someone just cancelled", "Refused and logged", "Pass"],
        ["TC-04", "Doctor tries to confirm an appointment", "Refused", "Pass"],
        ["TC-05", "Patient opens another patient's bill", "Refused", "Pass"],
        ["TC-06", "Wrong password 5 times", "Account locked for 5 minutes", "Pass"],
    ], "samples"))
    s.append("</section>")

    # ---------------- 9. Install & demo
    s.append('<section class="chapter">')
    s.append(h1("9", "How to Run", "install"))
    s.append(h2("9.1", "Setup", "setup"))
    s.append("""<ol class="steps">
    <li>Install the <strong>.NET 8 SDK</strong> and <strong>SQL Server</strong>.</li>
    <li>Set the connection string and <code>DefaultPass</code> in <code>MediSlot/appsettings.json</code>.</li>
    <li>Create the database and run:<pre>dotnet tool restore
dotnet ef database update --project Core --startup-project MediSlot
dotnet run --project MediSlot</pre></li>
    <li>Sign in with one of the accounts below. Demo data is created automatically.</li>
    <li>Run tests: <code>dotnet test MediSlot.Tests</code></li>
    </ol>""")
    s.append(h2("9.2", "Login accounts", "logins"))
    s.append("""<p>Every account uses the password <code>Hello123@</code> (the <code>DefaultPass</code> setting). Apart from
    <code>admin</code>, these accounts are created only when the app runs in Development mode.</p>""")
    s.append(table(["Role", "Username (staff sign-in at <code>/</code>)"], [
        ["Admin", "<code>admin</code> (or <code>admin@aims.local</code>), <code>kashif.mahmood</code>"],
        ["Receptionist", "<code>rabia.saleem</code>, <code>asma.javed</code>"],
        ["Doctor", "<code>ayesha.khan</code>, <code>fatima.malik</code>, <code>usman.tariq</code>, "
                   "<code>bilal.hussain</code>, <code>hamza.sheikh</code>, <code>sana.iqbal</code>"],
    ], "two"))
    s.append(table(["Patient (portal at <code>/portal/login</code>)", "Sign in with CNIC or mobile"], [
        ["Ahmed Raza", "<code>35202-1234567-1</code> or <code>+92 300 1234567</code>"],
        ["Zainab Bibi", "<code>35201-7654321-2</code> or <code>+92 333 7788990</code>"],
        ["Hira Nawaz", "<code>35401-2233445-4</code> or <code>+92 302 9988776</code>"],
    ], "two"))
    s.append("""<p><code>owais.qureshi</code> is an invited doctor who has not set a password yet, so that account
    cannot sign in.</p>""")
    s.append(h2("9.3", "Demo", "demo"))
    s.append("""<ol class="steps">
    <li><strong>Book</strong> an appointment for today as a receptionist → status <em>Requested</em>.</li>
    <li><strong>Confirm</strong> it → the patient gets a notification (Observer).</li>
    <li><strong>Send reminder now</strong> → patient and doctor get a reminder; the console prints a log line.</li>
    <li><strong>Check in</strong> → queue number given, bill opened.</li>
    <li>As the doctor, <strong>complete</strong> the visit → bill finalised.</li>
    <li><strong>Illegal move:</strong> cancel an appointment in one tab, then try <em>Check in</em> in another tab →
    \u201cCannot check in a Cancelled appointment\u201d (State pattern).</li>
    </ol>""")
    s.append(shot("08_blocked.jpg", "Illegal move blocked"))
    s.append("</section>")

    # ---------------- 10. Limitations & conclusion
    s.append('<section class="chapter">')
    s.append(h1("10", "Limitations and Future Work", "future"))
    s.append("""<ul>
    <li>No real SMS / e-mail yet; reminders are shown in the app.</li>
    <li>No public API yet.</li>
    <li>No refunds, discounts or one-off days off.</li>
    <li>Only part of the app is in Urdu.</li>
    </ul>""")
    s.append(h1("11", "Conclusion", "conclusion"))
    s.append("""<p>AIMS replaces paper registers with one shared system. Slots cannot be double-booked, every appointment
    follows a controlled lifecycle, bills are automatic, and patients get reminders and a mobile portal. The incremental
    process, layered design, three design patterns and 294 passing tests keep the system reliable and easy to extend.</p>""")
    s.append(h1("A", "Glossary", "glossary"))
    s.append(table(["Term", "Meaning"], [
        ["OPD", "Outpatient department (regular consultation)"],
        ["MR number", "Patient's medical record number"],
        ["CNIC", "Pakistani national ID card number"],
        ["No-show", "Patient did not arrive in time"],
        ["Row version", "A column that changes on each update, used to spot out-of-date pages"],
    ], "two"))
    s.append(h1("B", "References", "refs"))
    s.append("""<ol class="refs">
    <li>I. Sommerville, <em>Software Engineering</em>, 10th ed. Pearson, 2016.</li>
    <li>R. S. Pressman and B. R. Maxim, <em>Software Engineering: A Practitioner's Approach</em>, 9th ed. McGraw-Hill, 2019.</li>
    <li>Microsoft, \u201cASP.NET Core documentation.\u201d learn.microsoft.com/aspnet/core</li>
    <li>Microsoft, \u201cEntity Framework Core documentation.\u201d learn.microsoft.com/ef/core</li>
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
  <p><strong>AIMS</strong> is a clinic appointment system for the outpatient department of the Advanced Institute of Medical
  Sciences, Karachi, built as the {E(SUBJECT)} project ({E(CLASS)}, {E(TERM)}). Reception registers patients and books
  appointments that can never be double-booked; doctors work from a live queue; bills and invoices are made automatically;
  patients get reminders and a mobile portal. It uses ASP.NET Core 8 MVC and SQL Server, applies the four OOP pillars with
  the State, Observer and Factory patterns, and passes 294 automated tests.</p>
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
table.tests td:first-child { width: 60%; font-weight: 600; }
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
ol.steps li { margin-bottom: 5pt; break-inside: avoid; }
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
