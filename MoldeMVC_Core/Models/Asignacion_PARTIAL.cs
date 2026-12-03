using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // CLASE PARCIAL de Asignacion: textos para mostrar (los llena el controlador)
    [ModelMetadataType(typeof(AsignacionMetadata))]
    public partial class Asignacion
    {
        [BsonIgnore, ValidateNever]
        public string PasajeroTexto { get; set; } = "";

        [BsonIgnore, ValidateNever]
        public string VueloTexto { get; set; } = "";

        [BsonIgnore, ValidateNever]
        public string RutaTexto { get; set; } = "";

        [BsonIgnore, ValidateNever]
        public string HorarioTexto { get; set; } = "";

        [BsonIgnore, ValidateNever]
        public string? CodigoAsiento { get; set; }

        [BsonIgnore, ValidateNever]
        public string AsientoCodigo => string.IsNullOrEmpty(CodigoAsiento) ? numeroAsiento.ToString() : CodigoAsiento;

        [BsonIgnore, ValidateNever]
        public string EstadoTexto => estado switch
        {
            "PENDIENTE" => "Reservado",
            "CONFIRMADA" => "Confirmado",
            "CANCELADA" => "Cancelado",
            "LIBERADA" => "Liberado",
            _ => estado
        };

        [BsonIgnore, ValidateNever]
        public string ClaseEstado => estado switch
        {
            "PENDIENTE" => "text-bg-warning",
            "CONFIRMADA" => "text-bg-success",
            "CANCELADA" => "text-bg-danger",
            "LIBERADA" => "text-bg-secondary",
            _ => "text-bg-light"
        };

        [BsonIgnore, ValidateNever]
        public string ImporteTexto => "$ " + importeTramo.ToString("N2", CultureInfo.InvariantCulture);

        [BsonIgnore, ValidateNever]
        public string CheckInTexto => checkIn == null
            ? "Sin check-in"
            : (checkIn.estado == "COMPLETADO" ? "Completado" : "Anulado") + " · " + checkIn.fechaRegistro.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        [BsonIgnore, ValidateNever]
        public bool Activa => estado == "PENDIENTE" || estado == "CONFIRMADA";

        public (bool Elegible, string Motivo) EvaluarElegibilidadCheckIn(Reserva reserva, Vuelo? vuelo,
            DateTime ahoraUtc, int horasApertura, int minutosCierre)
        {
            if (checkIn != null && checkIn.estado == "COMPLETADO")
            {
                return (false, "Check-in ya completado.");
            }
            if (reserva.estado != "CONFIRMADA" || estado != "CONFIRMADA")
            {
                return (false, "Disponible solo para reservas pagadas (la reserva está " + reserva.EstadoTexto.ToLowerInvariant() + ").");
            }
            if (vuelo == null)
            {
                return (false, "No se encontró el vuelo.");
            }
            if (vuelo.estado == "CANCELADO")
            {
                return (false, "El vuelo fue cancelado.");
            }
            if (vuelo.estado == "COMPLETADO" || vuelo.SalidaProgramadaUtc <= ahoraUtc)
            {
                return (false, "El vuelo ya salió.");
            }

            var salida = vuelo.SalidaProgramadaUtc;
            var apertura = salida.AddHours(-horasApertura);
            var cierre = salida.AddMinutes(-minutosCierre);
            if (ahoraUtc < apertura)
            {
                return (false, "Aún no está habilitado: abre el " + (apertura - Vuelo.DesfaseEcuador).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) + " (" + horasApertura + " h antes de la salida).");
            }
            if (ahoraUtc >= cierre)
            {
                return (false, "Check-in cerrado desde el " + (cierre - Vuelo.DesfaseEcuador).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) + " (" + minutosCierre + " min antes de la salida).");
            }
            return (true, "Habilitado hasta el " + (cierre - Vuelo.DesfaseEcuador).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) + ".");
        }
    }

    public class AsignacionMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [Display(Name = "Asiento")]
        public int numeroAsiento { get; set; }

        [Display(Name = "Importe")]
        [DataType(DataType.Currency)]
        public decimal importeTramo { get; set; }

        [Display(Name = "Estado")]
        [ValidateNever]
        public string estado { get; set; } = default!;

        [Display(Name = "Fecha de asignación")]
        [DataType(DataType.DateTime)]
        public DateTime fechaAsignacion { get; set; }

        [Display(Name = "Check-in")]
        public CheckIn? checkIn { get; set; }
    }
}
