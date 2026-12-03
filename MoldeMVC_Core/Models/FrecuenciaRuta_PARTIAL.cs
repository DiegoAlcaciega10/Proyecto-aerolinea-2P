using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // CLASE PARCIAL de FrecuenciaRuta (la frecuencia vive embebida en ruta.frecuencias).
    [ModelMetadataType(typeof(FrecuenciaRutaMetadata))]
    public partial class FrecuenciaRuta : IValidatableObject
    {
        // ---------- CAMPOS DEL FORMULARIO (no se guardan en MongoDB) ----------
        // Ruta elegida (la frecuencia se guarda dentro de esa ruta).
        [BsonIgnore]
        public string? rutaId { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (TimeSpan.TryParse(horaSalida, out var salida) && TimeSpan.TryParse(horaLlegada, out var llegada) && llegada <= salida)
            {
                yield return new ValidationResult("La hora de llegada debe ser posterior a la hora de salida.", new[] { nameof(horaLlegada) });
            }
        }
    }

    public class FrecuenciaRutaMetadata
    {
        [ValidateNever]
        public int idSql { get; set; }

        [Display(Name = "Ruta")]
        [Required(ErrorMessage = "Seleccione la ruta.")]
        public string? rutaId { get; set; }

        [Display(Name = "Día de la semana")]
        [Range(1, 7, ErrorMessage = "El día debe estar entre 1 (lunes) y 7 (domingo).")]
        public int diaSemana { get; set; }

        [Display(Name = "Hora de salida")]
        [Required(ErrorMessage = "La hora de salida es obligatoria.")]
        [RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d(:[0-5]\d)?$", ErrorMessage = "Use el formato HH:mm.")]
        public string horaSalida { get; set; } = default!;

        [Display(Name = "Hora de llegada")]
        [Required(ErrorMessage = "La hora de llegada es obligatoria.")]
        [RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d(:[0-5]\d)?$", ErrorMessage = "Use el formato HH:mm.")]
        public string horaLlegada { get; set; } = default!;

        [Display(Name = "Activa")]
        public bool activa { get; set; }
    }

    // Clase de apoyo para listar frecuencias junto a su ruta (Index de Frecuencias)
    public class FrecuenciaConRuta
    {
        public string RutaId { get; set; } = "";
        public string RutaTexto { get; set; } = "";
        public bool RutaActiva { get; set; }
        public FrecuenciaRuta Frecuencia { get; set; } = default!;
    }
}
