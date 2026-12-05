using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using MoldeMVC_Core.Data;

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

        // =====================================================================
        // LOGICA DE NEGOCIO: asientos de una reserva y check-in (MongoDB, async)
        // =====================================================================

        // Inserta una asignacion por pasajero y tramo. El indice unico {vueloId, numeroAsiento}
        // rechaza dos asignaciones activas del mismo asiento (RF-050, CP-013). Si falla, se compensa
        // borrando lo insertado (RNF-012). Devuelve el error o null.
        public static async Task<string?> InsertarAsignacionesAsync(AerolineaMongoContext db, string reservaId,
            List<Vuelo> vuelos, List<(Pasajero pasajero, Dictionary<string, int> asientos)> pasajeros)
        {
            const string errorGenerico = "No se pudo registrar la reserva. Inténtelo nuevamente.";
            string? error = null;
            for (int intento = 0; intento < 3; intento++)
            {
                error = null;
                int baseId = await AerolineaMongoContext.SiguienteIdSqlAsync(db.Asignaciones);
                var ahora = DateTime.UtcNow;
                var asignaciones = new List<Asignacion>();
                foreach (var vuelo in vuelos)
                {
                    foreach (var x in pasajeros)
                    {
                        asignaciones.Add(new Asignacion
                        {
                            _id = ObjectId.GenerateNewId().ToString(),
                            idSql = baseId + asignaciones.Count,
                            reservaId = reservaId,
                            pasajeroId = x.pasajero._id,
                            vueloId = vuelo._id,
                            numeroAsiento = x.asientos[vuelo._id],
                            importeTramo = vuelo.ruta.tarifaReferencial,
                            estado = "PENDIENTE",
                            fechaAsignacion = ahora,
                            checkIn = null
                        });
                    }
                }

                try
                {
                    await db.Asignaciones.InsertManyAsync(asignaciones);
                    return null;
                }
                catch (MongoBulkWriteException ex)
                {
                    var duplicado = ex.WriteErrors.Where(e => e.Category == ServerErrorCategory.DuplicateKey).ToList();
                    error = duplicado.Count > 0 ? Reserva.MensajeAsientoNoDisponible : errorGenerico;
                    await CompensarAsync(db, reservaId);
                    // Choque solo de idSql (no de asiento/pasajero): se reintenta
                    if (duplicado.Count > 0 && duplicado.All(e => e.Message.Contains("idSql") && !e.Message.Contains("numeroAsiento") && !e.Message.Contains("pasajeroId")))
                    {
                        continue;
                    }
                    return error;
                }
                catch (MongoWriteException ex)
                {
                    await CompensarAsync(db, reservaId);
                    return ex.WriteError.Category == ServerErrorCategory.DuplicateKey ? Reserva.MensajeAsientoNoDisponible : errorGenerico;
                }
                catch (MongoException)
                {
                    await CompensarAsync(db, reservaId);
                    return errorGenerico;
                }
            }
            return error;
        }

        private static async Task CompensarAsync(AerolineaMongoContext db, string reservaId)
        {
            try
            {
                await db.Asignaciones.DeleteManyAsync(a => a.reservaId == reservaId);
            }
            catch (MongoException)
            {
                // Ultimo recurso: marcarlas canceladas para que no ocupen asientos
                await db.Asignaciones.UpdateManyAsync(a => a.reservaId == reservaId,
                    Builders<Asignacion>.Update.Set(a => a.estado, "CANCELADA"));
            }
        }

        // RF-036: registra el check-in de forma atomica (indice/condicion: uno por asignacion, CP-028).
        // Devuelve el error o null si quedo registrado.
        public static async Task<string?> RegistrarCheckInAsync(AerolineaMongoContext db, string asignacionId)
        {
            try
            {
                // Solo se trae el documento con el mayor checkIn.idSql (consulta ordenada + Limit 1)
                var ultimoCheckIn = await db.Asignaciones
                    .Find(Builders<Asignacion>.Filter.Ne(a => a.checkIn, null))
                    .Sort(Builders<Asignacion>.Sort.Descending("checkIn.idSql"))
                    .Limit(1)
                    .Project(a => a.checkIn!.idSql)
                    .ToListAsync();
                int idSql = (ultimoCheckIn.Count == 0 ? 0 : ultimoCheckIn[0]) + 1;

                var fa = Builders<Asignacion>.Filter;
                // Atomico: solo si no hay check-in vigente (o esta ANULADO) y la asignacion sigue CONFIRMADA
                var filtro = fa.Eq(a => a._id, asignacionId)
                           & fa.Eq(a => a.estado, "CONFIRMADA")
                           & (fa.Eq(a => a.checkIn, null) | fa.Eq("checkIn.estado", "ANULADO"));
                var resultado = await db.Asignaciones.UpdateOneAsync(filtro,
                    Builders<Asignacion>.Update.Set(a => a.checkIn, new CheckIn
                    {
                        idSql = idSql,
                        fechaRegistro = DateTime.UtcNow,
                        estado = "COMPLETADO"
                    }));
                if (resultado.ModifiedCount == 0)
                {
                    return "El check-in de este pasajero ya fue registrado o la reserva cambió de estado.";
                }
                return null;
            }
            catch (MongoException)
            {
                return "No se pudo registrar el check-in. Inténtelo nuevamente.";
            }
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
