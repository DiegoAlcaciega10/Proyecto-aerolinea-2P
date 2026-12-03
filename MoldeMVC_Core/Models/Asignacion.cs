using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Coleccion "asignaciones" = ReservaPasajeroVuelo (reserva + pasajero + vuelo + asiento).
    // El check-in (1:1) va embebido.
    [BsonIgnoreExtraElements]
    public partial class Asignacion
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; } = default!;
        public int idSql { get; set; } = default!;
        [BsonRepresentation(BsonType.ObjectId)]
        public string reservaId { get; set; } = default!;
        [BsonRepresentation(BsonType.ObjectId)]
        public string pasajeroId { get; set; } = default!;
        [BsonRepresentation(BsonType.ObjectId)]
        public string vueloId { get; set; } = default!;
        public int numeroAsiento { get; set; } = default!;
        public decimal importeTramo { get; set; } = default!;
        public string estado { get; set; } = default!;
        public DateTime fechaAsignacion { get; set; } = default!;
        public CheckIn? checkIn { get; set; }
    }

    [BsonIgnoreExtraElements]
    public class CheckIn
    {
        public int idSql { get; set; } = default!;
        public DateTime fechaRegistro { get; set; } = default!;
        public string estado { get; set; } = default!;
    }
}
