using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace MoldeMVC_Core.Models
{
    // CLASE PARCIAL de Aeropuerto: las validaciones viven en AeropuertoMetadata.
    [ModelMetadataType(typeof(AeropuertoMetadata))]
    public partial class Aeropuerto
    {
    }

    public class AeropuertoMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [Display(Name = "Código IATA")]
        [Required(ErrorMessage = "El código IATA es obligatorio.")]
        [RegularExpression("^[A-Z]{3}$", ErrorMessage = "El código IATA debe tener 3 letras mayúsculas (por ejemplo UIO).")]
        public string codigoIATA { get; set; } = default!;

        [Display(Name = "Nombre")]
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [StringLength(100, ErrorMessage = "Máximo 100 caracteres.")]
        public string nombre { get; set; } = default!;

        [Display(Name = "Localidad")]
        [Required(ErrorMessage = "La localidad es obligatoria.")]
        [StringLength(100, ErrorMessage = "Máximo 100 caracteres.")]
        public string localidad { get; set; } = default!;

        [Display(Name = "Activo")]
        public bool activo { get; set; }
    }
}
