using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // CLASE PARCIAL de Aeronave: campos de formulario del modelo embebido y Metadata.
    [ModelMetadataType(typeof(AeronaveMetadata))]
    public partial class Aeronave
    {
        // ---------- CAMPOS DEL FORMULARIO (no se guardan en MongoDB) ----------
        // Con ellos el controlador arma el subdocumento modelo {fabricante, nombre, capacidadAsientos}.
        [BsonIgnore]
        public string? modeloFabricante { get; set; }

        [BsonIgnore]
        public string? modeloNombre { get; set; }

        [BsonIgnore]
        public int? modeloCapacidad { get; set; }

        // ---------- LOGICA DE NEGOCIO (calculos) ----------
        [BsonIgnore, ValidateNever]
        public string ModeloTexto => modelo == null ? "" : modelo.fabricante + " " + modelo.nombre;
    }

    public class AeronaveMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [Display(Name = "Matrícula")]
        [Required(ErrorMessage = "La matrícula es obligatoria.")]
        [RegularExpression(@"^AV-\d{2}$", ErrorMessage = "La matrícula debe tener el formato AV-00 (por ejemplo AV-03).")]
        public string matricula { get; set; } = default!;

        [Display(Name = "Estado")]
        [Required(ErrorMessage = "El estado es obligatorio.")]
        public string estado { get; set; } = default!;

        [ValidateNever]
        public ModeloAeronave modelo { get; set; } = default!;

        [ValidateNever]
        public List<Asiento> asientos { get; set; } = new();

        [Display(Name = "Fabricante")]
        [Required(ErrorMessage = "El fabricante es obligatorio.")]
        [StringLength(60, ErrorMessage = "Máximo 60 caracteres.")]
        public string? modeloFabricante { get; set; }

        [Display(Name = "Modelo")]
        [Required(ErrorMessage = "El nombre del modelo es obligatorio.")]
        [StringLength(60, ErrorMessage = "Máximo 60 caracteres.")]
        public string? modeloNombre { get; set; }

        [Display(Name = "Capacidad de asientos (máx. 7)")]
        [Required(ErrorMessage = "La capacidad es obligatoria.")]
        [Range(1, 7, ErrorMessage = "La capacidad debe estar entre 1 y 7 asientos.")]
        public int? modeloCapacidad { get; set; }
    }
}
