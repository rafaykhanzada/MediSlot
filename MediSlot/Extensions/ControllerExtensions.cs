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

        private static void AddAlert(this Controller controller, string alertStyle, string message, bool dismissable)
        {
            var alerts = controller.TempData.DeserializeAlerts(Alert.TempDataKey);

            alerts.Add(new Alert
            {
                AlertStyle = alertStyle,
                Message = message,
                Dismissable = dismissable
            });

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
