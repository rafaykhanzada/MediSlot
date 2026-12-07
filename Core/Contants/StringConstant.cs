using Core.Utils;

// ⚠️ G16: folder is "Contants" but the namespace is Core.Constants (Alert.cs uses Core.Contants).
namespace Core.Constants
{
    public static class LogString
    {
        public const string Error = "Error";
    }
    public static class MessageString
    {
        public const string Deleted = "Record Deleted Successfully.";
        public const string Updated = "Record Updated Successfully.";
        public const string Created = "Record Insert Successfully.";
        public const string Success = "Operation Completed Successfully.";
        public const string ServerError = "Internal Server Error Please Contact Adminstrator.";
        public const string LoginError = "Invalid Credentials";
        public const string InvalidLogin = "Invalid login attempt.";
        public const string LockedOut = "Account locked due to too many failed attempts. Try again in a few minutes.";
        public const string NotFound = "Record Not Found";
        public const string CreateError = "Error While Creating Record";
        public const string AlreadyExist = "Record Already Exist!";
        public const string DeleteError = "Error While Deleting Record";
        public const string ValidationError = "Please provide all fields!";
    }
    public static class OpStrings
    {
        public const string StartsWith = "StartsWith";
        public const string EndsWith = "EndsWith";
        public const string Contains = "Contains";
        public const string Equal = "Equals";
    }
    public static class ApplicationRole
    {
        public const string Guest = "Guest";
        public const string RegisterUser = "User";
        public const string Admin = "Admin";

        public static readonly string[] All = [Admin, RegisterUser, Guest];
    }
    public static class SiteUrl
    {
        /// <summary>Content root path, set in Program.cs.</summary>
        public static string FilePath { get; set; } = string.Empty;
    }
    public static class DefaultString
    {
        /// <summary>Password for seeded users ("DefaultPass" config key — keep it in user-secrets / env vars).</summary>
        public static string Password => Config.config?["DefaultPass"] ?? string.Empty;
        public const string AdminUserName = "admin";
        public static string AdminEmail => Config.config?["DefaultAdminEmail"] ?? "admin@medislot.local";
    }
}
