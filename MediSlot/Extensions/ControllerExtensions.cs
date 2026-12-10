using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using Core.Contants;

namespace MediSlot.Extensions
{
    public static class ControllerExtensions
    {
        public static void Success(this Controller controller, string message, bool dismissable = true)
        {
            AddAlert(controller, AlertStyles.Success, message, dismissable);
        }

        public static void Information(this Controller controller, string message, bool dismissable = true)
        {
            AddAlert(controller, AlertStyles.Information, message, dismissable);
        }

        public static void Warning(this Controller controller, string message, bool dismissable = true)
        {
            AddAlert(controller, AlertStyles.Warning, message, dismissable);
        }

        public static void Danger(this Controller controller, string message, bool dismissable = true)
        {
            AddAlert(controller, AlertStyles.Danger, message, dismissable);
        }

        /// <summary>A full toast: title, what it means, a reference line ("APT-2417 · Ahmed Raza") and up to two actions.</summary>
        public static void Toast(this Controller controller, string alertStyle, string title, string? body = null, string? meta = null, params AlertAction[] actions)
        {
            Add(controller, new Alert
            {
                AlertStyle = alertStyle,
                Message = body == null ? title : $"{title}. {body}",
                Title = title,
                Body = body,
                Meta = meta,
                Actions = actions.Take(2).ToList(),
                Dismissable = true
            });
        }

        private static void AddAlert(this Controller controller, string alertStyle, string message, bool dismissable)
        {
            Add(controller, new Alert
            {
                AlertStyle = alertStyle,
                Message = message,
                Dismissable = dismissable
            });
        }

        private static void Add(Controller controller, Alert alert)
        {
            var alerts = controller.TempData.DeserializeAlerts(Alert.TempDataKey);
            alerts.Add(alert);
            controller.TempData.SerializeAlerts(Alert.TempDataKey, alerts);
        }

        public static void SerializeAlerts(this ITempDataDictionary tempData, string alertKeyName, List<Alert> alerts)
        {
            tempData[alertKeyName] = JsonConvert.SerializeObject(alerts);
        }

        public static List<Alert> DeserializeAlerts(this ITempDataDictionary tempData, string alertKeyName)
        {
            var alerts = new List<Alert>();
            if (tempData.ContainsKey(alertKeyName))
            {
                alerts = JsonConvert.DeserializeObject<List<Alert>>(tempData[alertKeyName].ToString());
            }
            return alerts;
        }
    }
}
