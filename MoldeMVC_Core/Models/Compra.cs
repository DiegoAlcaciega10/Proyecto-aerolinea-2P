using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // Coleccion "compras": pagos[] y comprobantes[] embebidos; reservaId es referencia
    [BsonIgnoreExtraElements]
    public partial class Compra
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string _id { get; set; } = default!;
        public int idSql { get; set; } = default!;
        [BsonRepresentation(BsonType.ObjectId)]
        public string reservaId { get; set; } = default!;
        public DateTime fechaCompra { get; set; } = default!;
        public decimal importe { get; set; } = default!;
        public string moneda { get; set; } = default!;
        public string estado { get; set; } = default!;
        public string claveIdempotencia { get; set; } = default!;
        public List<Pago> pagos { get; set; } = new();
        public List<Comprobante> comprobantes { get; set; } = new();
    }

    [BsonIgnoreExtraElements]
    public class Pago
    {
        public int idSql { get; set; } = default!;
        public DateTime fechaPago { get; set; } = default!;
        public decimal importe { get; set; } = default!;
        public string estado { get; set; } = default!;
        public string metodoPago { get; set; } = default!;
        public string marcaTarjeta { get; set; } = default!;
        public string ultimosCuatroDigitos { get; set; } = default!;
        public string? nombreTitular { get; set; }
        public string codigoOperacion { get; set; } = default!;
        public bool esSimulado { get; set; } = default!;
        public string? mensajeResultado { get; set; }
    }

    [BsonIgnoreExtraElements]
    public class Comprobante
    {
        public int idSql { get; set; } = default!;
        public string tipo { get; set; } = default!;
        public string numero { get; set; } = default!;
        public DateTime fechaEmision { get; set; } = default!;
        public string estado { get; set; } = default!;
    }
}
