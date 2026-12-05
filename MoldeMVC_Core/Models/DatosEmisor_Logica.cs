using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace MoldeMVC_Core.Models
{
    // CLASE PARCIAL de DatosEmisor: Metadata con las validaciones.
    [ModelMetadataType(typeof(DatosEmisorMetadata))]
    public partial class DatosEmisor
    {
    }

    public class DatosEmisorMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [Display(Name = "Nombre comercial")]
        [Required(ErrorMessage = "El nombre comercial es obligatorio.")]
        [StringLength(150, ErrorMessage = "Máximo 150 caracteres.")]
        public string nombreComercial { get; set; } = default!;

        [Display(Name = "Identificación (RUC)")]
        [Required(ErrorMessage = "La identificación es obligatoria.")]
        [StringLength(20, ErrorMessage = "Máximo 20 caracteres.")]
        [RegularExpression(@"^[0-9A-Za-z]+$", ErrorMessage = "Solo letras y números.")]
        public string identificacion { get; set; } = default!;

        [Display(Name = "Dirección")]
        [Required(ErrorMessage = "La dirección es obligatoria.")]
        [StringLength(250, ErrorMessage = "Máximo 250 caracteres.")]
        public string direccion { get; set; } = default!;

        [Display(Name = "Teléfono")]
        [StringLength(20, ErrorMessage = "Máximo 20 caracteres.")]
        [RegularExpression(@"^[0-9+ ]+$", ErrorMessage = "Solo dígitos, espacios y el signo +.")]
        public string? telefono { get; set; }

        [Display(Name = "Correo")]
        [EmailAddress(ErrorMessage = "Ingrese un correo válido.")]
        [StringLength(256, ErrorMessage = "Máximo 256 caracteres.")]
        public string? correo { get; set; }

        [Display(Name = "Leyenda del comprobante")]
        [Required(ErrorMessage = "La leyenda del comprobante es obligatoria.")]
        [StringLength(300, ErrorMessage = "Máximo 300 caracteres.")]
        public string leyendaComprobante { get; set; } = default!;
    }
}
