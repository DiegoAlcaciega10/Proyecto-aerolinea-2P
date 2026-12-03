using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    [BsonIgnoreExtraElements]
    public partial class Reserva
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; } = default!;
        public int idSql { get; set; } = default!;
        public string? codigoReserva { get; set; }
        // Id del usuario en AspNetUsers (SQL Server): sin relacion fisica entre motores
        public string usuarioId { get; set; } = default!;
        public DateTime fechaCreacion { get; set; } = default!;
        public DateTime? fechaExpiracion { get; set; }
        public string estado { get; set; } = default!;
        [BsonIgnoreIfNull]
        public string? motivoCancelacion { get; set; }
        [BsonIgnoreIfNull]
        public DateTime? fechaCancelacion { get; set; }
    }
}
