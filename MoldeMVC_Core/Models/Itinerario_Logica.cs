using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // CLASE PARCIAL de Itinerario: campos de formulario y Metadata.
    [ModelMetadataType(typeof(ItinerarioMetadata))]
    public partial class Itinerario
    {
        // ---------- CAMPOS DEL FORMULARIO (no se guardan en MongoDB) ----------
        // Vuelos elegidos, en el orden de las filas del formulario (orden del tramo = posicion).
        [BsonIgnore]
        public List<string?>? vueloIds { get; set; }
    }

    public class ItinerarioMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [Display(Name = "Referencia")]
        [Required(ErrorMessage = "La referencia es obligatoria.")]
        [StringLength(30, ErrorMessage = "Máximo 30 caracteres.")]
        [RegularExpression(@"^[A-Za-z0-9\-_]+$", ErrorMessage = "Solo letras, números, guion y guion bajo.")]
        public string referencia { get; set; } = default!;

        [Display(Name = "Nombre")]
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [StringLength(150, ErrorMessage = "Máximo 150 caracteres.")]
        public string nombre { get; set; } = default!;

        [Display(Name = "Estado")]
        [Required(ErrorMessage = "El estado es obligatorio.")]
        public string estado { get; set; } = default!;

        [ValidateNever]
        public List<TramoItinerario> tramos { get; set; } = new();

        [Display(Name = "Vuelos del itinerario")]
        public List<string?>? vueloIds { get; set; }
    }
}
