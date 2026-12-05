using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // CLASE PARCIAL de Ruta: campos de formulario (no se guardan) y Metadata.
    [ModelMetadataType(typeof(RutaMetadata))]
    public partial class Ruta
    {
        // ---------- CAMPOS DEL FORMULARIO (no se guardan en MongoDB) ----------
        // Aeropuertos elegidos: con ellos el controlador arma origen y destino (embebidos).
        [BsonIgnore]
        public string? origenId { get; set; }

        [BsonIgnore]
        public string? destinoId { get; set; }

        // ---------- LOGICA DE NEGOCIO (calculos) ----------
        [BsonIgnore, ValidateNever]
        public string RutaTexto => origen == null || destino == null ? "" : origen.codigoIATA + " → " + destino.codigoIATA;
    }

    public class RutaMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [ValidateNever]
        public AeropuertoResumen origen { get; set; } = default!;

        [ValidateNever]
        public AeropuertoResumen destino { get; set; } = default!;

        [ValidateNever]
        public List<FrecuenciaRuta> frecuencias { get; set; } = new();

        [Display(Name = "Aeropuerto de origen")]
        [Required(ErrorMessage = "Seleccione el aeropuerto de origen.")]
        public string? origenId { get; set; }

        [Display(Name = "Aeropuerto de destino")]
        [Required(ErrorMessage = "Seleccione el aeropuerto de destino.")]
        public string? destinoId { get; set; }

        [Display(Name = "Tarifa referencial (USD)")]
        [Required(ErrorMessage = "La tarifa referencial es obligatoria.")]
        [Range(typeof(decimal), "0.01", "100000", ErrorMessage = "La tarifa debe ser mayor que 0.", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
        public decimal tarifaReferencial { get; set; }

        [Display(Name = "Activa")]
        public bool activa { get; set; }
    }
}
