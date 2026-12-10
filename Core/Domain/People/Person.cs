using Core.Data.Common;
using Core.Data.Entities;
using Core.Domain.States;

namespace Core.Domain.People
{
    /// <summary>
    /// INHERITANCE + POLYMORPHISM + ABSTRACTION — everyone the clinic deals with.
    ///
    ///   Person (abstract)
    ///   ├── Patient                  (entity, tblPatient)
    ///   └── Staff (abstract)
    ///       ├── Doctor               (entity, tblDoctor)
    ///       ├── Receptionist         (built from a staff account by UserFactory)
    ///       └── Administrator        (built from a staff account by UserFactory)
    ///
    /// Callers work with <see cref="Person"/> and get role-specific behaviour from the overrides:
    /// <see cref="CanPerform"/> decides who may change an appointment, <see cref="PermissionHint"/> explains a refusal,
    /// <see cref="DisplayName"/> and <see cref="AudienceLabel"/> name the person on screens and notifications.
    /// The members are read-only (computed), so Entity Framework does not map them to columns.
    /// </summary>
    public abstract class Person : HasIdDate
    {
        /// <summary>The person's name as recorded.</summary>
        public abstract string Name { get; }

        /// <summary>"Patient", "Doctor", "Receptionist", "Admin".</summary>
        public abstract string RoleName { get; }

        public virtual string DisplayName => Name;

        /// <summary>"Patient · Ahmed Raza", "Doctor · Dr. Ayesha Khan" — who a notification is for.</summary>
        public virtual string AudienceLabel => $"{RoleName} · {DisplayName}";

        /// <summary>May this person move an appointment that is in <paramref name="current"/> to <paramref name="toStatus"/>?</summary>
        public abstract bool CanPerform(string toStatus, AppointmentState current);

        /// <summary>Shown when <see cref="CanPerform"/> says no.</summary>
        public virtual string PermissionHint => "You don't have permission to change this appointment.";

        public override string ToString() => AudienceLabel;
    }

    /// <summary>
    /// ABSTRACTION — a member of staff. Every staff member has a work area that appears in the activity log
    /// ("Rabia Saleem · Reception", "Dr. Ayesha Khan · Cardiology"); each subclass says what it is.
    /// </summary>
    public abstract class Staff : Person
    {
        public abstract string WorkArea { get; }

        /// <summary>How the person is named in an appointment's activity log.</summary>
        public string ActivityName => string.IsNullOrWhiteSpace(WorkArea) ? DisplayName : $"{DisplayName} · {WorkArea}";
    }

    /// <summary>Front desk: runs the whole appointment lifecycle.</summary>
    public sealed class Receptionist : Staff
    {
        private readonly string _name;
        private readonly string? _desk;

        internal Receptionist(string name, string? desk)
        {
            _name = name;
            _desk = desk;
        }

        public override string Name => _name;
        public override string RoleName => "Receptionist";

        /// <summary>"Reception" for the main desk, otherwise the desk's name ("Counter 2").</summary>
        public override string WorkArea =>
            string.IsNullOrWhiteSpace(_desk) || _desk.Contains("Main reception") ? "Reception" : _desk.Split(" · ")[0];

        public override bool CanPerform(string toStatus, AppointmentState current) => AppointmentStates.IsKnown(toStatus);
    }

    /// <summary>Administrator: everything the front desk can do, plus staff and clinic settings.</summary>
    public sealed class Administrator : Staff
    {
        private readonly string _name;

        internal Administrator(string name) => _name = name;

        public override string Name => _name;
        public override string RoleName => "Admin";
        public override string WorkArea => "Admin";
        public override bool CanPerform(string toStatus, AppointmentState current) => AppointmentStates.IsKnown(toStatus);
    }
}
