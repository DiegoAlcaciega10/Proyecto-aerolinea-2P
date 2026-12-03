using System.Globalization;
using System.Security.Claims;
using MongoDB.Bson;
using MongoDB.Driver;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;

namespace MoldeMVC_Core.Services
{
    // Reglas de negocio de reservas. Todo async.
    // Registrar en Program.cs: builder.Services.AddScoped<ServicioReservas>();
    public class ServicioReservas
    {
        public const int MinutosRetencion = 30;
        public const int HorasCancelacionPagada = 24;
        public const int MinutosConexion = 60;
        public const int CapacidadMaxima = 7;

        public const string MensajeAsientoNoDisponible = "El asiento ya no está disponible, elija otro";

        private static readonly string[] EstadosActivos = { "PENDIENTE", "CONFIRMADA" };

        private readonly AerolineaMongoContext _db;

        public ServicioReservas(AerolineaMongoContext db)
        {
            _db = db;
        }

        // ---------------------------------------------------------------
        // Transiciones de estado de la reserva (PU-05)
        // ---------------------------------------------------------------
        public static bool EsTransicionValida(string desde, string hacia)
        {
            return desde switch
            {
                "PENDIENTE" => hacia == "CONFIRMADA" || hacia == "CANCELADA" || hacia == "EXPIRADA",
                "CONFIRMADA" => hacia == "CANCELADA",
                _ => false
            };
        }

        // Titular de la reserva o personal autorizado (RF-033, CP-016)
        public static bool PuedeOperar(Reserva reserva, ClaimsPrincipal usuario)
        {
            var id = usuario.FindFirstValue(ClaimTypes.NameIdentifier);
            return (id != null && reserva.usuarioId == id)
                || usuario.IsInRole(RolesUsuarios.Counter)
                || usuario.IsInRole(RolesUsuarios.Administrador)
                || usuario.IsInRole(RolesUsuarios.Superusuario);
        }

        // ---------------------------------------------------------------
        // Fechas del vuelo: fechaOperacion (sin hora) + hora de la frecuencia
        // ---------------------------------------------------------------
        public static DateTime SalidaUtc(Vuelo vuelo) => Combinar(vuelo.fechaOperacion, vuelo.frecuencia.horaSalida);

        public static DateTime Llegada(Vuelo vuelo) => Combinar(vuelo.fechaOperacion, vuelo.frecuencia.horaLlegada);

        // Las horas de las frecuencias son hora local de Ecuador continental (UTC-5, sin horario de verano).
        // fechaOperacion se guarda como la fecha local a las 00:00 UTC; para comparar con DateTime.UtcNow
        // se suma la hora local y el desfase de 5 horas.
        public static readonly TimeSpan DesfaseEcuador = TimeSpan.FromHours(5);

        private static DateTime Combinar(DateTime fecha, string hora)
        {
            var baseFecha = DateTime.SpecifyKind(fecha.Date, DateTimeKind.Utc);
            var local = TimeSpan.TryParse(hora, CultureInfo.InvariantCulture, out var h) ? baseFecha + h : baseFecha;
            return local + DesfaseEcuador;
        }

        // Hora actual de Ecuador (para mostrar al usuario)
        public static DateTime AhoraEcuador => DateTime.UtcNow - DesfaseEcuador;

        // ---------------------------------------------------------------
        // Expiraciones: pendientes vencidas -> EXPIRADA y asientos -> LIBERADA
        // ---------------------------------------------------------------
        public async Task ProcesarExpiracionesAsync()
        {
            var ahora = DateTime.UtcNow;
            var filtro = Builders<Reserva>.Filter.Eq(r => r.estado, "PENDIENTE")
                       & Builders<Reserva>.Filter.Lt(r => r.fechaExpiracion, ahora);
            var vencidas = await _db.Reservas.Find(filtro).Project(r => r._id).ToListAsync();
            if (vencidas.Count == 0)
            {
                return;
            }

            await _db.Reservas.UpdateManyAsync(
                Builders<Reserva>.Filter.In(r => r._id, vencidas) & Builders<Reserva>.Filter.Eq(r => r.estado, "PENDIENTE"),
                Builders<Reserva>.Update.Set(r => r.estado, "EXPIRADA"));

            await _db.Asignaciones.UpdateManyAsync(
                Builders<Asignacion>.Filter.In(a => a.reservaId, vencidas) & Builders<Asignacion>.Filter.Eq(a => a.estado, "PENDIENTE"),
                Builders<Asignacion>.Update.Set(a => a.estado, "LIBERADA"));

            await _db.Compras.UpdateManyAsync(
                Builders<Compra>.Filter.In(c => c.reservaId, vencidas) & Builders<Compra>.Filter.Eq(c => c.estado, "PENDIENTE"),
                Builders<Compra>.Update.Set(c => c.estado, "ANULADA"));
        }

        // ---------------------------------------------------------------
        // Disponibilidad
        // ---------------------------------------------------------------
        public async Task<HashSet<int>> ObtenerAsientosOcupadosAsync(string vueloId)
        {
            var ocupan = await _db.ObtenerAsignacionesQueOcupanAsync(Builders<Asignacion>.Filter.Eq(a => a.vueloId, vueloId));
            return ocupan.Select(a => a.numeroAsiento).ToHashSet();
        }

        public async Task<int> DisponiblesAsync(Vuelo vuelo)
        {
            if (vuelo.aeronave == null)
            {
                return 0;
            }
            var ocupados = await ObtenerAsientosOcupadosAsync(vuelo._id);
            return Math.Max(0, vuelo.aeronave.capacidadAsientos - ocupados.Count);
        }

        // Devuelve el motivo por el que no se puede reservar; null si esta permitido
        public async Task<string?> MotivoNoReservableAsync(Vuelo? vuelo, int cantidadPasajeros)
        {
            if (vuelo == null)
            {
                return "El vuelo seleccionado no existe.";
            }
            if (vuelo.estado == "CANCELADO")
            {
                return "Vuelo cancelado.";
            }
            if (vuelo.estado == "COMPLETADO" || SalidaUtc(vuelo) <= DateTime.UtcNow)
            {
                return "El vuelo ya salió.";
            }
            if (vuelo.estado != "PROGRAMADO" && vuelo.estado != "CONFIRMADO")
            {
                return "Este vuelo no admite reservas.";
            }
            if (vuelo.aeronave == null)
            {
                return "Este vuelo aún no tiene aeronave asignada; sus asientos no pueden reservarse.";
            }

            // RT-02: la fecha debe corresponder al dia de la semana de la frecuencia
            int dia = ((int)vuelo.fechaOperacion.DayOfWeek + 6) % 7 + 1;
            if (dia != vuelo.frecuencia.diaSemana)
            {
                return "La fecha del vuelo no corresponde al día autorizado por su frecuencia.";
            }

            int maximo = Math.Min(CapacidadMaxima, vuelo.aeronave.capacidadAsientos);
            if (cantidadPasajeros < 1 || cantidadPasajeros > maximo)
            {
                return "Seleccione entre 1 y " + maximo + " pasajeros.";
            }

            int disponibles = await DisponiblesAsync(vuelo);
            if (disponibles == 0)
            {
                return "No quedan asientos disponibles en este vuelo.";
            }
            if (disponibles < cantidadPasajeros)
            {
                return "Solo quedan " + disponibles + " asientos disponibles.";
            }
            return null;
        }

        // ---------------------------------------------------------------
        // Crear reserva (con doble verificacion y compensacion tipo saga)
        // ---------------------------------------------------------------
        public async Task<(Reserva? reserva, string? error)> CrearReservaAsync(
            string usuarioId, string vueloId, List<(Pasajero pasajero, int numeroAsiento)> seleccion)
        {
            if (seleccion == null)
            {
                return (null, "Seleccione al menos un asiento y registre al pasajero.");
            }
            var general = seleccion
                .Select(s => (s.pasajero, new Dictionary<string, int> { [vueloId ?? ""] = s.numeroAsiento }))
                .ToList();
            return await CrearReservaAsync(usuarioId, new List<string> { vueloId ?? "" }, general);
        }

        // Continuidad (destino = siguiente origen) y conexion minima de 60 min (DP-10); null si es valido
        public static string? MotivoConexion(IList<Vuelo> vuelos)
        {
            for (int i = 0; i < vuelos.Count - 1; i++)
            {
                var a = vuelos[i];
                var b = vuelos[i + 1];
                if (a.ruta.destino.codigoIATA != b.ruta.origen.codigoIATA)
                {
                    return "Los tramos del itinerario no son continuos.";
                }
                if (SalidaUtc(b) - Llegada(a) < TimeSpan.FromMinutes(MinutosConexion))
                {
                    return "La conexión en " + a.ruta.destino.codigoIATA + " es menor al mínimo de " + MinutosConexion + " minutos.";
                }
            }
            return null;
        }

        // Reserva de un itinerario con escalas (DP-09): una reserva, una asignacion por pasajero y tramo.
        public async Task<(Reserva? reserva, string? error)> CrearReservaItinerarioAsync(
            string usuarioId, string itinerarioId, List<(Pasajero pasajero, Dictionary<string, int> asientos)> seleccion)
        {
            if (!ObjectId.TryParse(itinerarioId, out _))
            {
                return (null, "El itinerario seleccionado no existe.");
            }
            var itinerario = await _db.Itinerarios.Find(i => i._id == itinerarioId).FirstOrDefaultAsync();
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
            return await CrearReservaAsync(usuarioId, vueloIds, seleccion);
        }

        // Version general: vueloIds en orden de viaje; cada pasajero lleva un asiento por vuelo.
        public async Task<(Reserva? reserva, string? error)> CrearReservaAsync(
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

            await ProcesarExpiracionesAsync();

            var vuelosDb = await _db.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, vueloIds)).ToListAsync();
            var vuelos = new List<Vuelo>();
            foreach (var id in vueloIds)
            {
                var v = vuelosDb.FirstOrDefault(x => x._id == id);
                var motivo = await MotivoNoReservableAsync(v, seleccion.Count);
                if (motivo != null || v == null)
                {
                    return (null, motivo ?? "El vuelo seleccionado no existe.");
                }
                vuelos.Add(v);
            }

            // Continuidad y conexion minima entre tramos consecutivos (DP-10)
            var motivoConexion = MotivoConexion(vuelos);
            if (motivoConexion != null)
            {
                return (null, motivoConexion);
            }

            // Datos obligatorios (RF-024) y catalogo de tipos de documento
            var tipos = await _db.Catalogos.Find(c => c.tipo == "TipoDocumentoIdentidad").ToListAsync();
            var normalizados = new List<(Pasajero pasajero, Dictionary<string, int> asientos)>();
            foreach (var (p, asientos) in seleccion)
            {
                var codigoTipo = p.tipoDocumentoCodigo ?? p.tipoDocumento?.codigo;
                var tipo = tipos.FirstOrDefault(t => t.codigo == codigoTipo);
                var numeroDoc = (p.numeroDocumento ?? "").Trim();
                var nombres = (p.nombres ?? "").Trim();
                var apellidos = (p.apellidos ?? "").Trim();
                if (tipo == null || numeroDoc.Length == 0 || nombres.Length == 0 || apellidos.Length == 0)
                {
                    return (null, "Complete los datos obligatorios de todos los pasajeros (tipo y número de documento, nombres y apellidos).");
                }
                if (tipo.codigo == "CEDULA" && !Pasajero.ValidarCedula(numeroDoc))
                {
                    return (null, "La cédula " + numeroDoc + " no es válida.");
                }
                normalizados.Add((new Pasajero
                {
                    tipoDocumento = new TipoDocumentoPasajero { codigo = tipo.codigo, descripcion = tipo.descripcion },
                    numeroDocumento = numeroDoc,
                    nombres = nombres,
                    apellidos = apellidos,
                    fechaNacimiento = p.fechaNacimiento.HasValue ? DateTime.SpecifyKind(p.fechaNacimiento.Value.Date, DateTimeKind.Utc) : null,
                    correo = string.IsNullOrWhiteSpace(p.correo) ? null : p.correo.Trim(),
                    telefono = string.IsNullOrWhiteSpace(p.telefono) ? null : p.telefono.Trim()
                }, asientos));
            }

            // RF-017: el mismo pasajero no puede repetirse en la reserva (ni por tanto en cada vuelo)
            var claves = normalizados.Select(n => n.pasajero.tipoDocumento.codigo + "|" + n.pasajero.numeroDocumento).ToList();
            if (claves.Distinct().Count() != claves.Count)
            {
                return (null, vuelos.Count == 1
                    ? "Un mismo pasajero no puede registrarse dos veces en el vuelo."
                    : "Un mismo pasajero no puede registrarse dos veces en el itinerario.");
            }

            // Por cada vuelo: asientos validos y sin repetir, disponibilidad (doble verificacion 12.5) y RF-022
            var ocupanPorVuelo = new Dictionary<string, List<Asignacion>>();
            foreach (var vuelo in vuelos)
            {
                var aeronave = await _db.Aeronaves.Find(a => a._id == vuelo.aeronave!.aeronaveId).FirstOrDefaultAsync();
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

                var ocupan = await _db.ObtenerAsignacionesQueOcupanAsync(Builders<Asignacion>.Filter.Eq(a => a.vueloId, vuelo._id));
                if (ocupan.Select(a => a.numeroAsiento).Intersect(numeros).Any())
                {
                    return (null, MensajeAsientoNoDisponible);
                }
                ocupanPorVuelo[vuelo._id] = ocupan;

                // RF-022: el titular no puede tener otra reserva activa en este vuelo
                var reservasEnVuelo = ocupan.Select(a => a.reservaId).Distinct().ToList();
                if (reservasEnVuelo.Count > 0)
                {
                    bool yaTiene = await _db.Reservas.Find(r => reservasEnVuelo.Contains(r._id)
                        && r.usuarioId == usuarioId && (r.estado == "PENDIENTE" || r.estado == "CONFIRMADA")).AnyAsync();
                    if (yaTiene)
                    {
                        return (null, "Ya tiene una reserva activa en el vuelo VIP" + vuelo.idSql.ToString("D5") + ". Cancélela o complete su pago antes de crear otra.");
                    }
                }
            }

            // Buscar o crear cada pasajero por (tipo, numero de documento)
            var pasajerosFinales = new List<(Pasajero pasajero, Dictionary<string, int> asientos)>();
            foreach (var (p, asientos) in normalizados)
            {
                var codigo = p.tipoDocumento.codigo;
                var numeroDoc = p.numeroDocumento;
                var existente = await _db.Pasajeros
                    .Find(x => x.tipoDocumento.codigo == codigo && x.numeroDocumento == numeroDoc)
                    .FirstOrDefaultAsync();
                if (existente != null)
                {
                    if (ocupanPorVuelo.Values.Any(o => o.Any(a => a.pasajeroId == existente._id)))
                    {
                        return (null, "El pasajero " + existente.NombreCompleto + " ya tiene un asiento en " + (vuelos.Count == 1 ? "este vuelo." : "alguno de los vuelos del itinerario."));
                    }
                    pasajerosFinales.Add((existente, asientos));
                    continue;
                }

                p._id = ObjectId.GenerateNewId().ToString();
                p.fechaRegistro = DateTime.UtcNow;
                for (int intento = 0; ; intento++)
                {
                    p.idSql = await AerolineaMongoContext.SiguienteIdSqlAsync(_db.Pasajeros);
                    try
                    {
                        await _db.Pasajeros.InsertOneAsync(p);
                        break;
                    }
                    catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey && intento < 3)
                    {
                        // idSql repetido por concurrencia: se recalcula
                    }
                    catch (MongoException)
                    {
                        return (null, "No se pudo registrar al pasajero. Inténtelo nuevamente.");
                    }
                }
                pasajerosFinales.Add((p, asientos));
            }

            // Insertar la reserva
            var primeraSalida = vuelos.Min(v => SalidaUtc(v));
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
                reserva.idSql = await AerolineaMongoContext.SiguienteIdSqlAsync(_db.Reservas);
                reserva.codigoReserva = "RV" + reserva.idSql.ToString("D8");
                try
                {
                    await _db.Reservas.InsertOneAsync(reserva);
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
            string? errorAsignaciones = null;
            for (int intento = 0; intento < 3; intento++)
            {
                errorAsignaciones = null;
                int baseId = await AerolineaMongoContext.SiguienteIdSqlAsync(_db.Asignaciones);
                var ahora = DateTime.UtcNow;
                var asignaciones = new List<Asignacion>();
                foreach (var vuelo in vuelos)
                {
                    foreach (var x in pasajerosFinales)
                    {
                        asignaciones.Add(new Asignacion
                        {
                            _id = ObjectId.GenerateNewId().ToString(),
                            idSql = baseId + asignaciones.Count,
                            reservaId = reserva._id,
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
                    await _db.Asignaciones.InsertManyAsync(asignaciones);
                    break;
                }
                catch (MongoBulkWriteException ex)
                {
                    var duplicado = ex.WriteErrors.Where(e => e.Category == ServerErrorCategory.DuplicateKey).ToList();
                    errorAsignaciones = duplicado.Count > 0 ? MensajeAsientoNoDisponible : "No se pudo registrar la reserva. Inténtelo nuevamente.";
                    await CompensarAsignacionesAsync(reserva._id);
                    // Choque solo de idSql (no de asiento/pasajero): se reintenta
                    if (duplicado.Count > 0 && duplicado.All(e => e.Message.Contains("idSql") && !e.Message.Contains("numeroAsiento") && !e.Message.Contains("pasajeroId")))
                    {
                        continue;
                    }
                    break;
                }
                catch (MongoWriteException ex)
                {
                    errorAsignaciones = ex.WriteError.Category == ServerErrorCategory.DuplicateKey
                        ? MensajeAsientoNoDisponible
                        : "No se pudo registrar la reserva. Inténtelo nuevamente.";
                    await CompensarAsignacionesAsync(reserva._id);
                    break;
                }
                catch (MongoException)
                {
                    errorAsignaciones = "No se pudo registrar la reserva. Inténtelo nuevamente.";
                    await CompensarAsignacionesAsync(reserva._id);
                    break;
                }
            }
            if (errorAsignaciones != null)
            {
                await _db.Reservas.DeleteOneAsync(r => r._id == reserva._id);
                return (null, errorAsignaciones);
            }

            return (reserva, null);
        }

        private async Task CompensarAsignacionesAsync(string reservaId)
        {
            try
            {
                await _db.Asignaciones.DeleteManyAsync(a => a.reservaId == reservaId);
            }
            catch (MongoException)
            {
                // Ultimo recurso: marcarlas canceladas para que no ocupen asientos
                await _db.Asignaciones.UpdateManyAsync(a => a.reservaId == reservaId,
                    Builders<Asignacion>.Update.Set(a => a.estado, "CANCELADA"));
            }
        }

        // ---------------------------------------------------------------
        // Cancelacion
        // ---------------------------------------------------------------
        public static DateTime? PrimeraSalida(IEnumerable<Vuelo> vuelos)
        {
            var lista = vuelos.ToList();
            return lista.Count == 0 ? null : lista.Min(v => SalidaUtc(v));
        }

        // Indica si una reserva puede cancelarse segun su estado y horario (null = si puede)
        public static string? MotivoNoCancelable(Reserva reserva, IEnumerable<Asignacion> asignaciones, IEnumerable<Vuelo> vuelos, bool porAerolinea = false)
        {
            if (reserva.estado == "CANCELADA" || reserva.estado == "EXPIRADA")
            {
                return "La reserva ya está " + reserva.estado.ToLower() + ".";
            }
            if (porAerolinea)
            {
                // Cancelación por la aerolínea: no aplican la regla de 24 h, ni la de check-in, ni la de salida
                return EsTransicionValida(reserva.estado, "CANCELADA") ? null : "La reserva no puede cancelarse en su estado actual.";
            }
            var salida = PrimeraSalida(vuelos);
            if (salida == null || salida <= DateTime.UtcNow)
            {
                return "El vuelo ya salió; la reserva no puede cancelarse.";
            }
            if (reserva.estado == "CONFIRMADA")
            {
                if (salida.Value.AddHours(-HorasCancelacionPagada) < DateTime.UtcNow)
                {
                    return "Las reservas pagadas solo pueden cancelarse hasta " + HorasCancelacionPagada + " horas antes de la salida.";
                }
                if (asignaciones.Any(a => a.checkIn != null && a.checkIn.estado == "COMPLETADO"))
                {
                    return "La reserva tiene pasajeros con check-in completado; no puede cancelarse.";
                }
            }
            return EsTransicionValida(reserva.estado, "CANCELADA") ? null : "La reserva no puede cancelarse en su estado actual.";
        }

        public async Task<string?> MotivoNoCancelableAsync(Reserva reserva, bool porAerolinea = false)
        {
            var asignaciones = await _db.Asignaciones.Find(a => a.reservaId == reserva._id).ToListAsync();
            var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var vuelos = vueloIds.Count == 0 ? new List<Vuelo>() : await _db.Vuelos.Find(v => vueloIds.Contains(v._id)).ToListAsync();
            return MotivoNoCancelable(reserva, asignaciones, vuelos, porAerolinea);
        }

        // Cancela la reserva: libera los asientos y, si estaba pagada, anula la compra,
        // reversa el pago (simulado) y emite la NOTA_CREDITO. Devuelve el error o null si todo salio bien.
        public async Task<string?> CancelarReservaAsync(string reservaId, ClaimsPrincipal usuario, string? motivo, bool porAerolinea = false)
        {
            if (!ObjectId.TryParse(reservaId, out _))
            {
                return "La reserva no existe.";
            }
            if (string.IsNullOrWhiteSpace(motivo))
            {
                return "Indique el motivo de la cancelación.";
            }

            await ProcesarExpiracionesAsync();
            var reserva = await _db.Reservas.Find(r => r._id == reservaId).FirstOrDefaultAsync();
            if (reserva == null)
            {
                return "La reserva no existe.";
            }
            if (!PuedeOperar(reserva, usuario))
            {
                return "No tiene permisos para gestionar esta reserva.";
            }
            var impedimento = await MotivoNoCancelableAsync(reserva, porAerolinea);
            if (impedimento != null)
            {
                return impedimento;
            }

            var estadoAnterior = reserva.estado;
            var resultado = await _db.Reservas.UpdateOneAsync(
                Builders<Reserva>.Filter.Eq(r => r._id, reservaId) & Builders<Reserva>.Filter.Eq(r => r.estado, estadoAnterior),
                Builders<Reserva>.Update.Set(r => r.estado, "CANCELADA")
                    .Set(r => r.motivoCancelacion, motivo.Trim())
                    .Set(r => r.fechaCancelacion, DateTime.UtcNow));
            if (resultado.ModifiedCount == 0)
            {
                return "La reserva cambió de estado mientras la gestionaba. Revise su estado actual.";
            }

            // Libera los asientos (sec. 18.1)
            await _db.Asignaciones.UpdateManyAsync(
                Builders<Asignacion>.Filter.Eq(a => a.reservaId, reservaId) & Builders<Asignacion>.Filter.In(a => a.estado, EstadosActivos),
                Builders<Asignacion>.Update.Set(a => a.estado, "CANCELADA"));

            // Compra: pendiente -> ANULADA; pagada -> ANULADA + pago REVERSADO + NOTA_CREDITO
            await _db.Compras.UpdateManyAsync(
                Builders<Compra>.Filter.Eq(c => c.reservaId, reservaId) & Builders<Compra>.Filter.Eq(c => c.estado, "PENDIENTE"),
                Builders<Compra>.Update.Set(c => c.estado, "ANULADA"));

            var pagada = await _db.Compras.Find(c => c.reservaId == reservaId && c.estado == "PAGADA").FirstOrDefaultAsync();
            if (pagada != null)
            {
                foreach (var pago in pagada.pagos.Where(p => p.estado == "APROBADO"))
                {
                    pago.estado = "REVERSADO";
                    pago.mensajeResultado = "Pago simulado reversado por cancelación.";
                }
                foreach (var comp in pagada.comprobantes.Where(c => c.tipo == "CONFIRMACION" && c.estado == "EMITIDO"))
                {
                    comp.estado = "ANULADO";
                }

                int siguienteIdSql = await MaximoIdSqlEmbebidoAsync(_db.Compras, "comprobantes") + 1;
                const string prefijo = "NC-ACAD-";
                int maximo = await MaximoNumeroPrefijoAsync(_db.Compras, "NOTA_CREDITO", prefijo);

                pagada.comprobantes.Add(new Comprobante
                {
                    idSql = siguienteIdSql,
                    tipo = "NOTA_CREDITO",
                    numero = prefijo + (maximo + 1).ToString("D6"),
                    fechaEmision = DateTime.UtcNow,
                    estado = "EMITIDO"
                });
                pagada.estado = "ANULADA";
                await _db.Compras.ReplaceOneAsync(c => c._id == pagada._id, pagada);
            }

            return null;
        }

        // ---------------------------------------------------------------
        // Maximos de campos embebidos (idSql / numeracion) sin cargar los documentos completos
        // ---------------------------------------------------------------

        // Maximo idSql de un arreglo embebido (p. ej. Compras.pagos, Compras.comprobantes); 0 si no hay
        public static async Task<int> MaximoIdSqlEmbebidoAsync<T>(IMongoCollection<T> coleccion, string arreglo)
        {
            var r = await coleccion.Aggregate()
                .Unwind(arreglo)
                .Group(new BsonDocument { { "_id", BsonNull.Value }, { "max", new BsonDocument("$max", "$" + arreglo + ".idSql") } })
                .FirstOrDefaultAsync();
            return r == null || !r.Contains("max") || r["max"].IsBsonNull ? 0 : r["max"].ToInt32();
        }

        // Maximo numero consecutivo de los comprobantes de un tipo con prefijo (ej. CNF-000012 -> 12); 0 si no hay
        public static async Task<int> MaximoNumeroPrefijoAsync(IMongoCollection<Compra> coleccion, string tipo, string prefijo)
        {
            var r = await coleccion.Aggregate()
                .Unwind("comprobantes")
                .Match(new BsonDocument { { "comprobantes.tipo", tipo }, { "comprobantes.numero", new BsonDocument("$regex", "^" + System.Text.RegularExpressions.Regex.Escape(prefijo) + "[0-9]+$") } })
                .Project(new BsonDocument { { "_id", 0 }, { "numero", "$comprobantes.numero" } })
                .ToListAsync();
            return r.Select(d => int.Parse(d["numero"].AsString.Substring(prefijo.Length))).DefaultIfEmpty(0).Max();
        }
    }
}
