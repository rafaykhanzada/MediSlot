namespace Core.Contants
{
    /// <summary>
    /// A toast (Design system › Toasts): a title saying what happened, an optional body saying what it means for
    /// the patient or the slot, an optional reference line ("APT-2417 · Ahmed Raza") and at most two actions.
    /// Older callers set only <see cref="Message"/>; it is split into title and body when shown.
    /// </summary>
    public class Alert
    {
        public const string TempDataKey = "TempDataAlerts";

        public string AlertStyle { get; set; }
        public string Message { get; set; }
        public bool Dismissable { get; set; }

        public string? Title { get; set; }
        public string? Body { get; set; }
        public string? Meta { get; set; }
        public List<AlertAction> Actions { get; set; } = [];

        /// <summary>Title and body to show: the explicit ones, or <see cref="Message"/> split after its first sentence.</summary>
        public (string Title, string? Body) Text()
        {
            if (!string.IsNullOrWhiteSpace(Title)) return (Title!, string.IsNullOrWhiteSpace(Body) ? null : Body);
            return Split(Message ?? string.Empty);
        }

        private static readonly HashSet<string> Abbreviations = new(StringComparer.OrdinalIgnoreCase)
        {
            "Dr", "Mr", "Mrs", "Ms", "Prof", "No", "St", "Sr", "Jr", "vs", "etc", "e.g", "i.e"
        };

        /// <summary>"Checked in. Ahmed Raza is #2 in the queue." → ("Checked in", "Ahmed Raza is #2 in the queue.").</summary>
        public static (string Title, string? Body) Split(string message)
        {
            message = message.Trim();
            for (var i = message.IndexOf(". ", StringComparison.Ordinal); i > 0; i = message.IndexOf(". ", i + 2, StringComparison.Ordinal))
            {
                var start = message.LastIndexOf(' ', i - 1) + 1;
                if (Abbreviations.Contains(message[start..i])) continue;
                var rest = message[(i + 2)..].Trim();
                return rest.Length == 0 ? (message[..i], null) : (message[..i], rest);
            }
            return (message.EndsWith('.') && !message.EndsWith("..") ? message[..^1] : message, null);
        }
    }

    /// <summary>A toast button: a link, the primary one filled. <see cref="Drawer"/> opens that panel URL in the slide-over.</summary>
    public class AlertAction
    {
        public string Label { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public bool Primary { get; set; }
        public string? Drawer { get; set; }
    }

    public static class AlertStyles
    {
        public const string Success = "success";
        public const string Information = "info";
        public const string Warning = "warning";
        public const string Danger = "danger";
    }
}
