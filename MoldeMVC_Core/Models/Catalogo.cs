using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Coleccion "catalogos": los catalogos de SQL en una sola coleccion (campo tipo)
    [BsonIgnoreExtraElements]
    public partial class Catalogo
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; } = default!;
        public string tipo { get; set; } = default!;
        public string codigo { get; set; } = default!;
        public string descripcion { get; set; } = default!;
        [BsonIgnoreIfNull] public bool? ocupaInventario { get; set; }
        [BsonIgnoreIfNull] public string? estadoVisual { get; set; }
        [BsonIgnoreIfNull] public bool? activo { get; set; }
        [BsonIgnoreIfNull] public bool? activa { get; set; }
        [BsonIgnoreIfNull] public int? longitudNumero { get; set; }
        [BsonIgnoreIfNull] public int? longitudCodigoSeguridad { get; set; }
        [BsonIgnoreIfNull] public string? prefijosReferencia { get; set; }
        [BsonIgnoreIfNull] public string? rutaLogo { get; set; }
    }
}
