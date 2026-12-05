using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using MoldeMVC_Core.Data;

namespace MoldeMVC_Core.Models
{
    // CLASE PARCIAL de Vuelo
    // [ModelMetadataType] une esta clase con VueloMetadata: ASP.NET lee las
    // validaciones de alli como si estuvieran escritas en la entidad.
    [ModelMetadataType(typeof(VueloMetadata))]
    public partial class Vuelo
    {
        // Las horas de las frecuencias son hora local de Ecuador continental (UTC-5, sin horario de verano).
        public static readonly TimeSpan DesfaseEcuador = TimeSpan.FromHours(5);

        // RT-01: capacidad máxima de un Embraer Phenom 300E
        public const int CapacidadMaxima = 7;

        // DP-10: tiempo mínimo de conexión entre tramos de un itinerario
        public const int MinutosConexion = 60;

        // Hora actual de Ecuador (para mostrar al usuario y para los filtros por fecha)
        public static DateTime AhoraEcuador => DateTime.UtcNow - DesfaseEcuador;

        // =====================================================================
        // LOGICA DE NEGOCIO: disponibilidad de asientos (MongoDB, todo async)
        // =====================================================================

        // Numeros de asiento ocupados (asignaciones PENDIENTE/CONFIRMADA) de un vuelo
        public static async Task<HashSet<int>> ObtenerAsientosOcupadosAsync(AerolineaMongoContext db, string vueloId)
        {
            var ocupan = await db.ObtenerAsignacionesQueOcupanAsync(Builders<Asignacion>.Filter.Eq(a => a.vueloId, vueloId));
            return ocupan.Select(a => a.numeroAsiento).ToHashSet();
        }

        // Asientos libres: capacidad - asignaciones vigentes (sec. 18.1: no se guarda como valor)
        public async Task<int> DisponiblesAsync(AerolineaMongoContext db)
        {
            if (aeronave == null)
            {
                return 0;
            }
            var ocupados = await ObtenerAsientosOcupadosAsync(db, _id);
            return Math.Max(0, aeronave.capacidadAsientos - ocupados.Count);
        }

        // Motivo por el que no se puede reservar el vuelo; null si está permitido
        public static async Task<string?> MotivoNoReservableAsync(AerolineaMongoContext db, Vuelo? vuelo, int cantidadPasajeros)
        {
            if (vuelo == null)
            {
                return "El vuelo seleccionado no existe.";
            }
            var motivo = vuelo.MotivoNoReservable(cantidadPasajeros, DateTime.UtcNow);
            if (motivo != null)
            {
                return motivo;
            }

            var ruta = await db.Rutas.Find(r => r._id == vuelo.ruta.rutaId).FirstOrDefaultAsync();
            var frecuenciaRuta = ruta?.frecuencias.FirstOrDefault(f => f.idSql == vuelo.frecuencia.idSql);
            var aeronaveCompleta = vuelo.aeronave == null
                ? null
                : await db.Aeronaves.Find(a => a._id == vuelo.aeronave.aeronaveId).FirstOrDefaultAsync();
            motivo = vuelo.MotivoDisponibilidadOperativa(ruta?.activa == true, frecuenciaRuta?.activa == true, aeronaveCompleta?.estado);
            if (motivo != null)
            {
                return motivo;
            }

            int disponibles = await vuelo.DisponiblesAsync(db);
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

        // Continuidad (destino = siguiente origen) y conexión mínima de 60 min (DP-10, PU-03); null si es válido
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
                if (b.SalidaProgramadaUtc - a.LlegadaProgramadaUtc < TimeSpan.FromMinutes(MinutosConexion))
                {
                    return "La conexión en " + a.ruta.destino.codigoIATA + " es menor al mínimo de " + MinutosConexion + " minutos.";
                }
            }
            return null;
        }

        // ---------- CAMPOS DEL FORMULARIO (no se guardan en MongoDB) ----------
        [BsonIgnore]
        public int? frecuenciaIdSql { get; set; }

        [BsonIgnore]
        public string? aeronaveId { get; set; }

        // ---------- LOGICA DE NEGOCIO (calculos) ----------
        private static readonly string[] Dias = { "", "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado", "Domingo" };

        [BsonIgnore, ValidateNever]
        public int AsientosOcupados { get; set; }

        [BsonIgnore, ValidateNever]
        public List<AsientoVuelo> Asientos { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public decimal Precio => ruta.tarifaReferencial;

        [BsonIgnore, ValidateNever]
        public string PrecioTexto => "$ " + Precio.ToString("N2", CultureInfo.InvariantCulture);

        [BsonIgnore, ValidateNever]
        public string RutaTexto => ruta.origen.codigoIATA + " → " + ruta.destino.codigoIATA;

        [BsonIgnore, ValidateNever]
        public string OrigenTexto => ruta.origen.nombre + " (" + ruta.origen.localidad + ")";

        [BsonIgnore, ValidateNever]
        public string DestinoTexto => ruta.destino.nombre + " (" + ruta.destino.localidad + ")";

        [BsonIgnore, ValidateNever]
        public string FechaTexto => fechaOperacion.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

        [BsonIgnore, ValidateNever]
        public string DiaTexto => frecuencia.diaSemana >= 1 && frecuencia.diaSemana <= 7 ? Dias[frecuencia.diaSemana] : "";

        [BsonIgnore, ValidateNever]
        public string HorarioTexto => Hora(frecuencia.horaSalida) + " - " + Hora(frecuencia.horaLlegada);

        [BsonIgnore, ValidateNever]
        public bool TieneAeronave => aeronave != null;

        [BsonIgnore, ValidateNever]
        public string AeronaveTexto => aeronave == null ? "Sin aeronave asignada" : aeronave.matricula + " · " + aeronave.fabricante + " " + aeronave.modelo;

        [BsonIgnore, ValidateNever]
        public int? Capacidad => aeronave?.capacidadAsientos;

        [BsonIgnore, ValidateNever]
        public int? AsientosDisponibles => aeronave == null ? null : Math.Max(0, aeronave.capacidadAsientos - AsientosOcupados);

        [BsonIgnore, ValidateNever]
        public string DisponibilidadTexto => AsientosDisponibles == null ? "Sin aeronave" : AsientosDisponibles + " de " + Capacidad;

        [BsonIgnore, ValidateNever]
        public string ClaseDisponibilidad => AsientosDisponibles == null ? "text-bg-secondary" : AsientosDisponibles == 0 ? "text-bg-danger" : "text-bg-success";

        [BsonIgnore, ValidateNever]
        public DateTime SalidaProgramadaUtc => ObtenerHorarioUtc(frecuencia?.horaSalida);

        [BsonIgnore, ValidateNever]
        public DateTime LlegadaProgramadaUtc => ObtenerHorarioUtc(frecuencia?.horaLlegada);

        public string? MotivoNoReservable(int cantidadPasajeros, DateTime ahoraUtc)
        {
            if (estado == "CANCELADO")
            {
                return "Vuelo cancelado.";
            }
            if (estado == "COMPLETADO")
            {
                return "El vuelo ya salió.";
            }
            if (estado != "PROGRAMADO" && estado != "CONFIRMADO")
            {
                return "Este vuelo no admite reservas.";
            }
            if (frecuencia == null || !HorarioValido())
            {
                return "El horario del vuelo no es válido.";
            }

            int dia = ((int)fechaOperacion.DayOfWeek + 6) % 7 + 1;
            if (dia != frecuencia.diaSemana)
            {
                return "La fecha del vuelo no corresponde al día autorizado por su frecuencia.";
            }
            if (SalidaProgramadaUtc <= ahoraUtc)
            {
                return "El vuelo ya salió.";
            }
            if (aeronave == null)
            {
                return "Este vuelo aún no tiene aeronave asignada; sus asientos no pueden reservarse.";
            }

            int capacidad = Math.Min(CapacidadMaxima, aeronave.capacidadAsientos);
            if (capacidad < 1)
            {
                return "La aeronave no tiene una capacidad de asientos válida.";
            }
            if (cantidadPasajeros < 1 || cantidadPasajeros > capacidad)
            {
                return "Seleccione entre 1 y " + capacidad + " pasajeros.";
            }
            return null;
        }

        public string? MotivoDisponibilidadOperativa(bool rutaActiva, bool frecuenciaActiva, string? estadoAeronave)
        {
            if (!rutaActiva || !frecuenciaActiva)
            {
                return "La ruta o su frecuencia no están disponibles para reservas.";
            }
            if (aeronave == null || estadoAeronave != "DISPONIBLE")
            {
                return "La aeronave no está habilitada para nuevas reservas.";
            }
            return null;
        }

        private bool HorarioValido()
        {
            return TimeSpan.TryParse(frecuencia.horaSalida, CultureInfo.InvariantCulture, out var salida)
                && TimeSpan.TryParse(frecuencia.horaLlegada, CultureInfo.InvariantCulture, out var llegada)
                && salida >= TimeSpan.Zero
                && salida < TimeSpan.FromDays(1)
                && llegada > salida
                && llegada < TimeSpan.FromDays(1);
        }

        private DateTime ObtenerHorarioUtc(string? hora)
        {
            var fechaUtc = DateTime.SpecifyKind(fechaOperacion.Date, DateTimeKind.Utc);
            return TimeSpan.TryParse(hora, CultureInfo.InvariantCulture, out var horaLocal)
                ? fechaUtc + horaLocal + DesfaseEcuador
                : DateTime.MinValue;
        }

        private static string Hora(string hora)
        {
            return hora.Length >= 5 ? hora.Substring(0, 5) : hora;
        }

        // Cuenta cuantos asientos ocupa cada vuelo y lo asigna a cada vuelo de la lista
        public static void CalcularOcupacion(IEnumerable<Vuelo> vuelos, IEnumerable<Asignacion> asignacionesQueOcupan)
        {
            var ocupadosPorVuelo = asignacionesQueOcupan
                .GroupBy(a => a.vueloId)
                .ToDictionary(g => g.Key, g => g.Count());

            foreach (var vuelo in vuelos)
            {
                vuelo.AsientosOcupados = ocupadosPorVuelo.GetValueOrDefault(vuelo._id, 0);
            }
        }

        // Arma el listado de asientos de la aeronave marcando los ocupados
        public void CalcularAsientos(Aeronave? aeronaveCompleta, IEnumerable<Asignacion> asignacionesQueOcupan)
        {
            var numerosOcupados = asignacionesQueOcupan
                .Where(a => a.vueloId == _id)
                .Select(a => a.numeroAsiento)
                .ToHashSet();

            AsientosOcupados = numerosOcupados.Count;
            Asientos = aeronaveCompleta == null
                ? new List<AsientoVuelo>()
                : aeronaveCompleta.asientos
                    .OrderBy(a => a.numeroAsiento)
                    .Select(a => new AsientoVuelo
                    {
                        NumeroAsiento = a.numeroAsiento,
                        Codigo = a.codigo,
                        Ubicacion = a.ubicacion,
                        Fila = a.fila,
                        Lado = a.lado,
                        Estado = numerosOcupados.Contains(a.numeroAsiento) ? "OCUPADO" : "DISPONIBLE"
                    })
                    .ToList();
        }

        // Arma el mapa de asientos con estado visual (DISPONIBLE / RESERVADO / OCUPADO) segun el catalogo EstadoAsignacion
        public void CalcularAsientosConEstado(Aeronave? aeronave, IEnumerable<Asignacion> ocupan, IEnumerable<Catalogo> estadosAsignacion)
        {
            var visualPorEstado = estadosAsignacion
                .Where(c => c.tipo == "EstadoAsignacion")
                .ToDictionary(c => c.codigo, c => c.estadoVisual ?? "OCUPADO");

            var estadoPorAsiento = new Dictionary<int, string>();
            foreach (var a in ocupan.Where(x => x.vueloId == _id))
            {
                estadoPorAsiento[a.numeroAsiento] = visualPorEstado.GetValueOrDefault(a.estado, "OCUPADO");
            }

            AsientosOcupados = estadoPorAsiento.Count;
            Asientos = aeronave == null
                ? new List<AsientoVuelo>()
                : aeronave.asientos
                    .OrderBy(a => a.numeroAsiento)
                    .Select(a => new AsientoVuelo
                    {
                        NumeroAsiento = a.numeroAsiento,
                        Codigo = a.codigo,
                        Ubicacion = a.ubicacion,
                        Fila = a.fila,
                        Lado = a.lado,
                        Estado = estadoPorAsiento.GetValueOrDefault(a.numeroAsiento, "DISPONIBLE")
                    })
                    .ToList();
        }
    }

    // ---------- METADATA: validaciones y nombres para mostrar ----------
    // Mismos nombres de propiedad que la entidad. Solo lleva Data Annotations.
    public class VueloMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [Display(Name = "Fecha de operación")]
        [Required(ErrorMessage = "La fecha de operación es obligatoria.")]
        [DataType(DataType.Date)]
        public DateTime fechaOperacion { get; set; }

        [Display(Name = "Estado")]
        [Required(ErrorMessage = "El estado es obligatorio.")]
        [StringLength(20)]
        public string estado { get; set; } = default!;

        [Display(Name = "Ruta")]
        [ValidateNever]
        public RutaVuelo ruta { get; set; } = default!;

        [Display(Name = "Frecuencia")]
        [ValidateNever]
        public FrecuenciaVuelo frecuencia { get; set; } = default!;

        [Display(Name = "Aeronave")]
        public AeronaveVuelo? aeronave { get; set; }

        [Display(Name = "Frecuencia (ruta, día y horario)")]
        [Required(ErrorMessage = "Seleccione una frecuencia.")]
        public int? frecuenciaIdSql { get; set; }

        [Display(Name = "Aeronave")]
        public string? aeronaveId { get; set; }
    }

    // Clase de apoyo para mostrar el mapa de asientos en Details
    public class AsientoVuelo
    {
        public int NumeroAsiento { get; set; }
        public string Codigo { get; set; } = "";
        public string Ubicacion { get; set; } = "";
        public int Fila { get; set; }
        public string Lado { get; set; } = "";
        // "DISPONIBLE", "RESERVADO" u "OCUPADO" (estadoVisual del catalogo EstadoAsignacion)
        public string Estado { get; set; } = "DISPONIBLE";
        public bool Ocupado => Estado != "DISPONIBLE";
        public bool Seleccionable => Estado == "DISPONIBLE";
        public string EstadoTexto => Estado == "OCUPADO" ? "Ocupado" : Estado == "RESERVADO" ? "Reservado" : "Disponible";
        public string ClaseCss => Estado == "OCUPADO" ? "asiento-ocupado" : Estado == "RESERVADO" ? "asiento-reservado" : "asiento-disponible";
        public string ClaseEstado => Estado == "OCUPADO" ? "text-bg-danger" : Estado == "RESERVADO" ? "text-bg-warning" : "text-bg-success";
    }
}
