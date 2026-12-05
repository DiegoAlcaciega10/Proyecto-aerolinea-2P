using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Roles;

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

        // =====================================================================
        // LOGICA DE NEGOCIO DE RESERVAS (MongoDB, todo async - RT-09)
        // =====================================================================

        // DP-07: una reserva pendiente retiene los asientos 30 minutos
        public const int MinutosRetencion = 30;

        // DP-08: una reserva pagada se puede cancelar hasta 24 h antes de la salida
        public const int HorasCancelacionPagada = 24;

        public const string MensajeAsientoNoDisponible = "El asiento ya no está disponible, elija otro";

        private static readonly string[] EstadosActivos = { "PENDIENTE", "CONFIRMADA" };

        // Titular de la reserva o personal autorizado (RF-033, CP-016, CP-021)
        public bool PuedeOperar(ClaimsPrincipal usuario)
        {
            var id = usuario.FindFirstValue(ClaimTypes.NameIdentifier);
            return (id != null && usuarioId == id)
                || usuario.IsInRole(RolesUsuarios.Counter)
                || usuario.IsInRole(RolesUsuarios.Administrador)
                || usuario.IsInRole(RolesUsuarios.Superusuario);
        }

        // Motivo por el que no se puede cancelar en este momento (null = se puede)
        public string? CalcularMotivoNoCancelable(IEnumerable<Asignacion> asignaciones, IEnumerable<Vuelo> vuelos, bool porAerolinea = false)
        {
            return EvaluarCancelacion(asignaciones, vuelos, DateTime.UtcNow, HorasCancelacionPagada, porAerolinea);
        }

        public async Task<string?> CalcularMotivoNoCancelableAsync(AerolineaMongoContext db, bool porAerolinea = false)
        {
            var asignaciones = await db.Asignaciones.Find(a => a.reservaId == _id).ToListAsync();
            var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var vuelos = vueloIds.Count == 0 ? new List<Vuelo>() : await db.Vuelos.Find(v => vueloIds.Contains(v._id)).ToListAsync();
            return CalcularMotivoNoCancelable(asignaciones, vuelos, porAerolinea);
        }

        // Carga asignaciones, pasajeros, vuelos y códigos de asiento para mostrar la reserva
        public async Task CargarDetalleAsync(AerolineaMongoContext db)
        {
            var asignaciones = await db.Asignaciones.Find(a => a.reservaId == _id).ToListAsync();
            var pasajeroIds = asignaciones.Select(a => a.pasajeroId).Distinct().ToList();
            var pasajeros = pasajeroIds.Count == 0
                ? new Dictionary<string, Pasajero>()
                : (await db.Pasajeros.Find(p => pasajeroIds.Contains(p._id)).ToListAsync()).ToDictionary(p => p._id);
            var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var vuelos = vueloIds.Count == 0
                ? new Dictionary<string, Vuelo>()
                : (await db.Vuelos.Find(v => vueloIds.Contains(v._id)).ToListAsync()).ToDictionary(v => v._id);
            var aeronaveIds = vuelos.Values.Where(v => v.aeronave != null).Select(v => v.aeronave!.aeronaveId).Distinct().ToList();
            var aeronaves = aeronaveIds.Count == 0
                ? new Dictionary<string, Aeronave>()
                : (await db.Aeronaves.Find(a => aeronaveIds.Contains(a._id)).ToListAsync()).ToDictionary(a => a._id);

            foreach (var a in asignaciones)
            {
                if (pasajeros.TryGetValue(a.pasajeroId, out var p))
                {
                    a.PasajeroTexto = p.NombreCompleto + " (" + p.numeroDocumento + ")";
                }
                if (vuelos.TryGetValue(a.vueloId, out var v))
                {
                    a.VueloTexto = "VIP" + v.idSql.ToString("D5");
                    a.RutaTexto = v.RutaTexto;
                    a.HorarioTexto = v.FechaTexto + " " + v.HorarioTexto;
                    if (v.aeronave != null && aeronaves.TryGetValue(v.aeronave.aeronaveId, out var aero))
                    {
                        a.CodigoAsiento = aero.asientos.FirstOrDefault(s => s.numeroAsiento == a.numeroAsiento)?.codigo;
                    }
                }
            }

            Asignaciones = asignaciones.OrderBy(a => a.vueloId).ThenBy(a => a.numeroAsiento).ToList();
            Vuelos = Asignaciones.Select(a => a.vueloId).Distinct()
                .Where(vuelos.ContainsKey).Select(id => vuelos[id])
                .OrderBy(v => v.SalidaProgramadaUtc).ToList();
        }

        // ---------------------------------------------------------------
        // Expiraciones (DP-07): pendientes vencidas -> EXPIRADA, asientos -> LIBERADA, compra -> ANULADA
        // ---------------------------------------------------------------
        public static async Task ProcesarExpiracionesAsync(AerolineaMongoContext db)
        {
            var ahora = DateTime.UtcNow;
            var filtro = Builders<Reserva>.Filter.Eq(r => r.estado, "PENDIENTE")
                       & Builders<Reserva>.Filter.Lte(r => r.fechaExpiracion, ahora);
            var vencidas = await db.Reservas.Find(filtro).Project(r => r._id).ToListAsync();
            if (vencidas.Count == 0)
            {
                return;
            }

            await db.Reservas.UpdateManyAsync(
                Builders<Reserva>.Filter.In(r => r._id, vencidas) & Builders<Reserva>.Filter.Eq(r => r.estado, "PENDIENTE"),
                Builders<Reserva>.Update.Set(r => r.estado, "EXPIRADA"));

            await db.Asignaciones.UpdateManyAsync(
                Builders<Asignacion>.Filter.In(a => a.reservaId, vencidas) & Builders<Asignacion>.Filter.Eq(a => a.estado, "PENDIENTE"),
                Builders<Asignacion>.Update.Set(a => a.estado, "LIBERADA"));

            await db.Compras.UpdateManyAsync(
                Builders<Compra>.Filter.In(c => c.reservaId, vencidas) & Builders<Compra>.Filter.Eq(c => c.estado, "PENDIENTE"),
                Builders<Compra>.Update.Set(c => c.estado, "ANULADA"));
        }

        // ---------------------------------------------------------------
        // Crear reserva de un vuelo directo
        // ---------------------------------------------------------------
        public static async Task<(Reserva? reserva, string? error)> CrearReservaAsync(AerolineaMongoContext db,
            string usuarioId, string vueloId, List<(Pasajero pasajero, int numeroAsiento)> seleccion)
        {
            if (seleccion == null)
            {
                return (null, "Seleccione al menos un asiento y registre al pasajero.");
            }
            var general = seleccion
                .Select(s => (s.pasajero, new Dictionary<string, int> { [vueloId ?? ""] = s.numeroAsiento }))
                .ToList();
            return await CrearReservaAsync(db, usuarioId, new List<string> { vueloId ?? "" }, general);
        }

        // Reserva de un itinerario con escalas (DP-09): una reserva, una asignación por pasajero y tramo
        public static async Task<(Reserva? reserva, string? error)> CrearReservaItinerarioAsync(AerolineaMongoContext db,
            string usuarioId, string itinerarioId, List<(Pasajero pasajero, Dictionary<string, int> asientos)> seleccion)
        {
            if (!ObjectId.TryParse(itinerarioId, out _))
            {
                return (null, "El itinerario seleccionado no existe.");
            }
            var itinerario = await db.Itinerarios.Find(i => i._id == itinerarioId).FirstOrDefaultAsync();
            if (itinerario == null)
            {
                return (null, "El itinerario seleccionado no existe.");
            }
            if (itinerario.estado != "ACTIVO")
            {
                return (null, "El itinerario no está activo y no admite reservas.");
            }
            var vueloIds = itinerario.tramos.OrderBy(t => t.orden).Select(t => t.vueloId).ToList();
            if (vueloIds.Count == 0)
            {
                return (null, "El itinerario no tiene tramos.");
            }
            return await CrearReservaAsync(db, usuarioId, vueloIds, seleccion);
        }

        // Versión general: vueloIds en orden de viaje; cada pasajero lleva un asiento por vuelo.
        // Doble verificación de disponibilidad (12.5) + índices únicos de MongoDB (11.3.8) + compensación (RNF-012).
        public static async Task<(Reserva? reserva, string? error)> CrearReservaAsync(AerolineaMongoContext db,
            string usuarioId, List<string> vueloIds, List<(Pasajero pasajero, Dictionary<string, int> asientos)> seleccion)
        {
            if (string.IsNullOrWhiteSpace(usuarioId))
            {
                return (null, "Debe iniciar sesión para reservar.");
            }
            if (seleccion == null || seleccion.Count == 0 || vueloIds == null || vueloIds.Count == 0)
            {
                return (null, "Seleccione al menos un asiento y registre al pasajero.");
            }
            if (vueloIds.Any(id => !ObjectId.TryParse(id, out _)))
            {
                return (null, "El vuelo seleccionado no existe.");
            }
            if (vueloIds.Distinct().Count() != vueloIds.Count)
            {
                return (null, "El itinerario repite un mismo vuelo.");
            }
            if (seleccion.Any(s => s.asientos == null || vueloIds.Any(id => !s.asientos.ContainsKey(id))))
            {
                return (null, "Seleccione un asiento para cada pasajero en cada tramo.");
            }

            await ProcesarExpiracionesAsync(db);

            // RF-048: el vuelo debe existir; RF-011/RF-015/RF-020: reservable
            var vuelosDb = await db.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, vueloIds)).ToListAsync();
            var vuelos = new List<Vuelo>();
            foreach (var id in vueloIds)
            {
                var v = vuelosDb.FirstOrDefault(x => x._id == id);
                var motivo = await Vuelo.MotivoNoReservableAsync(db, v, seleccion.Count);
                if (motivo != null || v == null)
                {
                    return (null, motivo ?? "El vuelo seleccionado no existe.");
                }
                vuelos.Add(v);
            }

            // Continuidad y conexión mínima entre tramos consecutivos (DP-10)
            var motivoConexion = Vuelo.MotivoConexion(vuelos);
            if (motivoConexion != null)
            {
                return (null, motivoConexion);
            }

            // Datos obligatorios (RF-024) y catálogo de tipos de documento
            var tipos = await db.Catalogos.Find(c => c.tipo == "TipoDocumentoIdentidad").ToListAsync();
            var normalizados = new List<(Pasajero pasajero, Dictionary<string, int> asientos)>();
            foreach (var (p, asientos) in seleccion)
            {
                var normalizado = p.Normalizar(tipos, out var errorPasajero);
                if (normalizado == null)
                {
                    return (null, errorPasajero);
                }
                normalizados.Add((normalizado, asientos));
            }

            // RF-017: el mismo pasajero no puede repetirse en la reserva (ni por tanto en cada vuelo)
            var claves = normalizados.Select(n => n.pasajero.tipoDocumento.codigo + "|" + n.pasajero.numeroDocumento).ToList();
            if (claves.Distinct().Count() != claves.Count)
            {
                return (null, vuelos.Count == 1
                    ? "Un mismo pasajero no puede registrarse dos veces en el vuelo."
                    : "Un mismo pasajero no puede registrarse dos veces en el itinerario.");
            }

            // Por cada vuelo: asientos válidos y sin repetir, disponibilidad (doble verificación 12.5) y RF-022
            var ocupanPorVuelo = new Dictionary<string, List<Asignacion>>();
            foreach (var vuelo in vuelos)
            {
                var aeronave = await db.Aeronaves.Find(a => a._id == vuelo.aeronave!.aeronaveId).FirstOrDefaultAsync();
                if (aeronave == null)
                {
                    return (null, "La aeronave del vuelo no está disponible.");
                }
                var numerosValidos = aeronave.asientos.Select(a => a.numeroAsiento).ToHashSet();
                var numeros = normalizados.Select(n => n.asientos[vuelo._id]).ToList();
                if (numeros.Any(n => !numerosValidos.Contains(n)))
                {
                    return (null, "Alguno de los asientos seleccionados no existe en la aeronave.");
                }
                if (numeros.Distinct().Count() != numeros.Count)
                {
                    return (null, "No puede seleccionar el mismo asiento más de una vez.");
                }

                var ocupan = await db.ObtenerAsignacionesQueOcupanAsync(Builders<Asignacion>.Filter.Eq(a => a.vueloId, vuelo._id));
                if (ocupan.Select(a => a.numeroAsiento).Intersect(numeros).Any())
                {
                    return (null, MensajeAsientoNoDisponible);
                }
                ocupanPorVuelo[vuelo._id] = ocupan;

                // RF-022: el titular no puede tener otra reserva activa en este vuelo
                var reservasEnVuelo = ocupan.Select(a => a.reservaId).Distinct().ToList();
                if (reservasEnVuelo.Count > 0)
                {
                    bool yaTiene = await db.Reservas.Find(r => reservasEnVuelo.Contains(r._id)
                        && r.usuarioId == usuarioId && (r.estado == "PENDIENTE" || r.estado == "CONFIRMADA")).AnyAsync();
                    if (yaTiene)
                    {
                        return (null, "Ya tiene una reserva activa en el vuelo VIP" + vuelo.idSql.ToString("D5") + ". Cancélela o complete su pago antes de crear otra.");
                    }
                }
            }

            // Buscar o crear cada pasajero por (tipo, número de documento)
            var pasajerosFinales = new List<(Pasajero pasajero, Dictionary<string, int> asientos)>();
            foreach (var (p, asientos) in normalizados)
            {
                var (pasajero, errorPasajero) = await Pasajero.BuscarOCrearAsync(db, p);
                if (pasajero == null)
                {
                    return (null, errorPasajero);
                }
                if (ocupanPorVuelo.Values.Any(o => o.Any(a => a.pasajeroId == pasajero._id)))
                {
                    return (null, "El pasajero " + pasajero.NombreCompleto + " ya tiene un asiento en " + (vuelos.Count == 1 ? "este vuelo." : "alguno de los vuelos del itinerario."));
                }
                pasajerosFinales.Add((pasajero, asientos));
            }

            // Insertar la reserva
            var primeraSalida = vuelos.Min(v => v.SalidaProgramadaUtc);
            var reserva = new Reserva
            {
                _id = ObjectId.GenerateNewId().ToString(),
                usuarioId = usuarioId,
                fechaCreacion = DateTime.UtcNow,
                // DP-07: 30 minutos desde la creación, sin exceder la primera salida
                fechaExpiracion = new[] { DateTime.UtcNow.AddMinutes(MinutosRetencion), primeraSalida }.Min(),
                estado = "PENDIENTE"
            };
            bool reservaInsertada = false;
            for (int intento = 0; intento < 4 && !reservaInsertada; intento++)
            {
                reserva.idSql = await AerolineaMongoContext.SiguienteIdSqlAsync(db.Reservas);
                reserva.codigoReserva = "RV" + reserva.idSql.ToString("D8");
                try
                {
                    await db.Reservas.InsertOneAsync(reserva);
                    reservaInsertada = true;
                }
                catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey && intento < 3)
                {
                    // idSql o codigoReserva repetido por concurrencia: se reintenta
                }
                catch (MongoException)
                {
                    return (null, "No se pudo registrar la reserva. Inténtelo nuevamente.");
                }
            }
            if (!reservaInsertada)
            {
                return (null, "No se pudo registrar la reserva. Inténtelo nuevamente.");
            }

            // Insertar las asignaciones (una por pasajero y tramo); si falla alguna se compensa (RNF-012)
            var error = await Asignacion.InsertarAsignacionesAsync(db, reserva._id, vuelos, pasajerosFinales);
            if (error != null)
            {
                await db.Reservas.DeleteOneAsync(r => r._id == reserva._id);
                return (null, error);
            }

            return (reserva, null);
        }

        // ---------------------------------------------------------------
        // Cancelación (sec. 18.1, DP-08): libera asientos y, si estaba pagada,
        // anula la compra, reversa el pago simulado y emite la NOTA_CREDITO.
        // Devuelve el error o null si todo salió bien.
        // ---------------------------------------------------------------
        public static async Task<string?> CancelarReservaAsync(AerolineaMongoContext db, string reservaId,
            ClaimsPrincipal usuario, string? motivo, bool porAerolinea = false)
        {
            if (!ObjectId.TryParse(reservaId, out _))
            {
                return "La reserva no existe.";
            }
            if (string.IsNullOrWhiteSpace(motivo))
            {
                return "Indique el motivo de la cancelación.";
            }

            await ProcesarExpiracionesAsync(db);
            var reserva = await db.Reservas.Find(r => r._id == reservaId).FirstOrDefaultAsync();
            if (reserva == null)
            {
                return "La reserva no existe.";
            }
            if (!reserva.PuedeOperar(usuario))
            {
                return "No tiene permisos para gestionar esta reserva.";
            }
            var impedimento = await reserva.CalcularMotivoNoCancelableAsync(db, porAerolinea);
            if (impedimento != null)
            {
                return impedimento;
            }

            // Cambio atómico de estado: solo si nadie la modificó mientras tanto
            var estadoAnterior = reserva.estado;
            var resultado = await db.Reservas.UpdateOneAsync(
                Builders<Reserva>.Filter.Eq(r => r._id, reservaId) & Builders<Reserva>.Filter.Eq(r => r.estado, estadoAnterior),
                Builders<Reserva>.Update.Set(r => r.estado, "CANCELADA")
                    .Set(r => r.motivoCancelacion, motivo.Trim())
                    .Set(r => r.fechaCancelacion, DateTime.UtcNow));
            if (resultado.ModifiedCount == 0)
            {
                return "La reserva cambió de estado mientras la gestionaba. Revise su estado actual.";
            }

            // Libera los asientos (sec. 18.1)
            await db.Asignaciones.UpdateManyAsync(
                Builders<Asignacion>.Filter.Eq(a => a.reservaId, reservaId) & Builders<Asignacion>.Filter.In(a => a.estado, EstadosActivos),
                Builders<Asignacion>.Update.Set(a => a.estado, "CANCELADA"));

            // Compra: pendiente -> ANULADA; pagada -> ANULADA + pago REVERSADO + NOTA_CREDITO
            await Compra.AnularPorCancelacionAsync(db, reservaId);
            return null;
        }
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
