using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace MoldeMVC_Core.Models
{
    public class ApplicationUser : IdentityUser
    {
        [Required(ErrorMessage = "Ingrese sus nombres.")]
        [StringLength(100, MinimumLength = 2, ErrorMessage = "Los nombres deben tener entre 2 y 100 caracteres.")]
        [RegularExpression(@"^[a-zA-ZáéíóúÁÉÍÓÚñÑüÜ ]+$", ErrorMessage = "Los nombres solo pueden contener letras y espacios.")]
        [Display(Name = "Nombres")]
        public string? Nombres { get; set; }

        [Required(ErrorMessage = "Ingrese sus apellidos.")]
        [StringLength(100, MinimumLength = 2, ErrorMessage = "Los apellidos deben tener entre 2 y 100 caracteres.")]
        [RegularExpression(@"^[a-zA-ZáéíóúÁÉÍÓÚñÑüÜ ]+$", ErrorMessage = "Los apellidos solo pueden contener letras y espacios.")]
        [Display(Name = "Apellidos")]
        public string? Apellidos { get; set; }
    }
}