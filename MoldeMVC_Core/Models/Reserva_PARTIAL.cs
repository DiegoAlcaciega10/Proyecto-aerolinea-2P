using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // CLASE PARCIAL de Reserva: campos de formulario, calculos de texto y Metadata
    [ModelMetadataType(typeof(ReservaMetadata))]
    public partial class Reserva
    {
        // ---------- DATOS CARGADOS POR EL CONTROLADOR PARA MOSTRAR ----------
        [BsonIgnore, ValidateNever]
        public List<Asignacion> Asignaciones { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Vuelo> Vuelos { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public Compra? Compra { get; set; }

        [BsonIgnore, ValidateNever]
        public string TitularNombre { get; set; } = "";

        // Motivo por el que no se puede cancelar (null = se puede cancelar)
        [BsonIgnore, ValidateNever]
        public string? MotivoNoCancelable { get; set; }

        // ---------- CALCULOS DE TEXTO ----------
        [BsonIgnore, ValidateNever]
        public string CodigoTexto => string.IsNullOrEmpty(codigoReserva) ? "RV" + idSql.ToString("D8") : codigoReserva;

        [BsonIgnore, ValidateNever]
        public string EstadoTexto => estado switch
        {
            "PENDIENTE" => "Pendiente de pago",
            "CONFIRMADA" => "Confirmada",
            "CANCELADA" => "Cancelada",
            "EXPIRADA" => "Expirada",
            _ => estado
        };

        [BsonIgnore, ValidateNever]
        public string ClaseEstado => estado switch
        {
            "PENDIENTE" => "text-bg-warning",
            "CONFIRMADA" => "text-bg-success",
            "CANCELADA" => "text-bg-danger",
            "EXPIRADA" => "text-bg-secondary",
            _ => "text-bg-light"
        };

        [BsonIgnore, ValidateNever]
        public string FechaCreacionTexto => fechaCreacion.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        [BsonIgnore, ValidateNever]
        public string ExpiracionTexto => fechaExpiracion.HasValue
            ? fechaExpiracion.Value.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)
            : "";

        [BsonIgnore, ValidateNever]
        public string ExpiraHoraTexto => fechaExpiracion.HasValue
            ? fechaExpiracion.Value.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture)
            : "";

        [BsonIgnore, ValidateNever]
        public bool EsPendiente => estado == "PENDIENTE";

        [BsonIgnore, ValidateNever]
        public bool PuedeCancelar => MotivoNoCancelable == null;

        public static bool EsTransicionValida(string desde, string hacia)
        {
            return desde switch
            {
                "PENDIENTE" => hacia == "CONFIRMADA" || hacia == "CANCELADA" || hacia == "EXPIRADA",
                "CONFIRMADA" => hacia == "CANCELADA",
                _ => false
            };
        }

        public string? MotivoNoPagable(DateTime ahoraUtc)
        {
            if (estado != "PENDIENTE")
            {
                return "La reserva " + CodigoTexto + " ya no admite pagos (estado: " + EstadoTexto.ToLowerInvariant() + ").";
            }
            if (fechaExpiracion.HasValue && fechaExpiracion.Value <= ahoraUtc)
            {
                return "La reserva " + CodigoTexto + " expiró y ya no admite pagos.";
            }
            return null;
        }

        public string? EvaluarCancelacion(IEnumerable<Asignacion> asignaciones, IEnumerable<Vuelo> vuelos,
            DateTime ahoraUtc, int horasCancelacionPagada, bool porAerolinea = false)
        {
            if (estado == "CANCELADA" || estado == "EXPIRADA")
            {
                return "La reserva ya está " + estado.ToLowerInvariant() + ".";
            }
            if (porAerolinea)
            {
                return EsTransicionValida(estado, "CANCELADA") ? null : "La reserva no puede cancelarse en su estado actual.";
            }

            var listaVuelos = vuelos.ToList();
            var salida = listaVuelos.Count == 0 ? (DateTime?)null : listaVuelos.Min(v => v.SalidaProgramadaUtc);
            if (salida == null || salida <= ahoraUtc)
            {
                return "El vuelo ya salió; la reserva no puede cancelarse.";
            }
            if (estado == "CONFIRMADA")
            {
                if (salida.Value.AddHours(-horasCancelacionPagada) < ahoraUtc)
                {
                    return "Las reservas pagadas solo pueden cancelarse hasta " + horasCancelacionPagada + " horas antes de la salida.";
                }
                if (asignaciones.Any(a => a.checkIn != null && a.checkIn.estado == "COMPLETADO"))
                {
                    return "La reserva tiene pasajeros con check-in completado; no puede cancelarse.";
                }
            }
            return EsTransicionValida(estado, "CANCELADA") ? null : "La reserva no puede cancelarse en su estado actual.";
        }

        [BsonIgnore, ValidateNever]
        public DateTime? FechaViaje => Vuelos.Count == 0 ? null : Vuelos.Min(v => v.fechaOperacion);

        [BsonIgnore, ValidateNever]
        public string FechaViajeTexto => FechaViaje.HasValue ? FechaViaje.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "";

        [BsonIgnore, ValidateNever]
        public string RutaTexto => string.Join(" | ", Vuelos.OrderBy(v => v.fechaOperacion).Select(v => v.RutaTexto));

        [BsonIgnore, ValidateNever]
        public int CantidadPasajeros => Asignaciones.Select(a => a.pasajeroId).Distinct().Count();

        [BsonIgnore, ValidateNever]
        public decimal Total => Asignaciones
            .Where(a => a.estado == "PENDIENTE" || a.estado == "CONFIRMADA" || estado != "PENDIENTE")
            .Sum(a => a.importeTramo);

        [BsonIgnore, ValidateNever]
        public string TotalTexto => "$ " + Total.ToString("N2", CultureInfo.InvariantCulture);
    }

    // ---------- METADATA ----------
    public class ReservaMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [Display(Name = "Código de reserva")]
        public string? codigoReserva { get; set; }

        [Display(Name = "Titular")]
        [ValidateNever]
        public string usuarioId { get; set; } = default!;

        [Display(Name = "Fecha de creación")]
        [DataType(DataType.DateTime)]
        public DateTime fechaCreacion { get; set; }

        [Display(Name = "Vence")]
        [DataType(DataType.DateTime)]
        public DateTime? fechaExpiracion { get; set; }

        [Display(Name = "Estado")]
        [ValidateNever]
        public string estado { get; set; } = default!;

        [Display(Name = "Motivo de la cancelación")]
        [Required(ErrorMessage = "Indique el motivo de la cancelación.")]
        [StringLength(200, MinimumLength = 5, ErrorMessage = "El motivo debe tener entre 5 y 200 caracteres.")]
        public string? motivoCancelacion { get; set; }

        [Display(Name = "Fecha de cancelación")]
        [DataType(DataType.DateTime)]
        [ValidateNever]
        public DateTime? fechaCancelacion { get; set; }
    }
}
