using System.Text.Json;

namespace MoldeMVC_Core.Models
{
    // Extensiones para guardar objetos en la sesion como JSON (Guia de Sesiones)
    public static class SessionJsonExtensions
    {
        public static T? GetObject<T>(this ISession session, string key)
        {
            var value = session.GetString(key);
            return value == null ? default : JsonSerializer.Deserialize<T>(value);
        }

        public static void SetObject<T>(this ISession session, string key, T value)
        {
            session.SetString(key, JsonSerializer.Serialize(value));
        }
    }

    // Clase de apoyo: reserva en curso (se conserva en sesion entre las pantallas 8, 9 y 10)
    public class ReservaEnCurso
    {
        public const string ClaveSesion = "ReservaEnCurso";

        // Usuario que inició la reserva (se descarta si la sesión pasa a otro usuario)
        public string? UsuarioId { get; set; }
        public string VueloId { get; set; } = "";
        public List<int> Asientos { get; set; } = new();
        public List<Pasajero> Pasajeros { get; set; } = new();

        // Itinerario con escalas: ItinerarioId, orden de vuelos y asientos por vuelo.
        // VueloId = primer tramo y Asientos = asientos del primer tramo (misma cantidad en todos).
        public string? ItinerarioId { get; set; }
        public List<string> VueloIds { get; set; } = new();
        public Dictionary<string, List<int>> AsientosPorVuelo { get; set; } = new();
        public bool EsItinerario => !string.IsNullOrEmpty(ItinerarioId);
    }
}
