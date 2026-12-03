using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // CLASE PARCIAL de Catalogo: Metadata y calculos.
    [ModelMetadataType(typeof(CatalogoMetadata))]
    public partial class Catalogo
    {
        // Los tipos de estado del sistema (EstadoVuelo, EstadoReserva...) no se crean ni se eliminan
        [BsonIgnore, ValidateNever]
        public bool EsEstadoSistema => tipo != null && tipo.StartsWith("Estado", StringComparison.Ordinal);
    }

    public class CatalogoMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [Display(Name = "Tipo de catálogo")]
        [Required(ErrorMessage = "El tipo es obligatorio.")]
        [StringLength(40, ErrorMessage = "Máximo 40 caracteres.")]
        public string tipo { get; set; } = default!;

        [Display(Name = "Código")]
        [Required(ErrorMessage = "El código es obligatorio.")]
        [StringLength(40, ErrorMessage = "Máximo 40 caracteres.")]
        [RegularExpression(@"^[A-Za-z0-9_]+$", ErrorMessage = "El código solo puede tener letras, números y guion bajo.")]
        public string codigo { get; set; } = default!;

        [Display(Name = "Descripción")]
        [Required(ErrorMessage = "La descripción es obligatoria.")]
        [StringLength(200, ErrorMessage = "Máximo 200 caracteres.")]
        public string descripcion { get; set; } = default!;

        [Display(Name = "Ocupa inventario")]
        public bool? ocupaInventario { get; set; }

        [Display(Name = "Estado visual")]
        [StringLength(40, ErrorMessage = "Máximo 40 caracteres.")]
        public string? estadoVisual { get; set; }

        [Display(Name = "Activo")]
        public bool? activo { get; set; }

        [Display(Name = "Activa")]
        public bool? activa { get; set; }

        [Display(Name = "Longitud del número")]
        [Range(1, 30, ErrorMessage = "Entre 1 y 30.")]
        public int? longitudNumero { get; set; }

        [Display(Name = "Longitud del código de seguridad")]
        [Range(1, 6, ErrorMessage = "Entre 1 y 6.")]
        public int? longitudCodigoSeguridad { get; set; }

        [Display(Name = "Prefijos de referencia")]
        [StringLength(100, ErrorMessage = "Máximo 100 caracteres.")]
        public string? prefijosReferencia { get; set; }
    }
}
