using System.ComponentModel.DataAnnotations;

namespace Core.Data.DTO
{
    public class LoginVM
    {
        [Required(ErrorMessage = "Email or username is required.")]
        [Display(Name = "Email or username")]
        public string UserName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Password is required.")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Display(Name = "Remember me")]
        public bool RememberMe { get; set; }

        public string? ReturnUrl { get; set; }
    }
}
