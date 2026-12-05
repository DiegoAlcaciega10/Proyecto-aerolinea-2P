using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MoldeMVC_Core.Data;

public sealed class CP031RestauracionRespaldoTests : CPTestSupport, IClassFixture<AerolineaWebFactory>
{
    public CP031RestauracionRespaldoTests(AerolineaWebFactory factory) : base(factory) { }

    private static readonly string[] Colecciones =
        { "catalogos", "aeropuertos", "rutas", "aeronaves", "vuelos", "itinerarios", "pasajeros", "reservas", "asignaciones", "compras", "datosEmisor" };

    [Fact]
    [Trait("Case", "CP-031")]
    [Trait("Priority", "Critical")]
    public async Task RespaldoRestauradoEnEntornoAislado_RecuperaLosDatos()
    {
        var client = Factory.Services.GetRequiredService<IMongoClient>();
        var origen = Factory.Services.GetRequiredService<IMongoDatabase>();
        var carpeta = Path.Combine(Path.GetTempPath(), "respaldo_cp031_" + Guid.NewGuid().ToString("N"));
        var nombreDestino = "AerolineaVIP_Restauracion_CP031_" + Guid.NewGuid().ToString("N")[..8];
        Directory.CreateDirectory(carpeta);
        try
        {
            // 1. Respaldo: cada colección se guarda como archivo .bson (documentos BSON consecutivos)
            var respaldo = new Dictionary<string, List<BsonDocument>>();
            foreach (var nombre in Colecciones)
            {
                var docs = await origen.GetCollection<BsonDocument>(nombre).Find(FilterDefinition<BsonDocument>.Empty).ToListAsync();
                respaldo[nombre] = docs;
                await File.WriteAllBytesAsync(Path.Combine(carpeta, nombre + ".bson"), docs.SelectMany(d => d.ToBson()).ToArray());
            }

            // 2. Restauración en una base aislada, leyendo solo desde los archivos
            var destino = client.GetDatabase(nombreDestino);
            foreach (var nombre in Colecciones)
            {
                var docs = LeerBson(await File.ReadAllBytesAsync(Path.Combine(carpeta, nombre + ".bson")));
                if (docs.Count > 0) await destino.GetCollection<BsonDocument>(nombre).InsertManyAsync(docs);
            }

            // 3. Verificación: mismos documentos y la aplicación puede leerlos con sus modelos
            foreach (var nombre in Colecciones)
            {
                var restaurados = (await destino.GetCollection<BsonDocument>(nombre).Find(FilterDefinition<BsonDocument>.Empty).ToListAsync())
                    .ToDictionary(d => d["_id"]);
                Assert.Equal(respaldo[nombre].Count, restaurados.Count);
                Assert.All(respaldo[nombre], d => Assert.Equal(d, restaurados[d["_id"]]));
            }
            Assert.NotEmpty(respaldo["vuelos"]);

            var contexto = new AerolineaMongoContext(destino);
            Assert.Equal(respaldo["vuelos"].Count, (await contexto.Vuelos.Find(_ => true).ToListAsync()).Count);
            Assert.Equal(respaldo["reservas"].Count, (await contexto.Reservas.Find(_ => true).ToListAsync()).Count);
            Assert.NotEmpty(await contexto.EstadosQueOcupanAsync());
        }
        finally
        {
            await client.DropDatabaseAsync(nombreDestino);
            Directory.Delete(carpeta, true);
        }
    }

    private static List<BsonDocument> LeerBson(byte[] bytes)
    {
        var docs = new List<BsonDocument>();
        int pos = 0;
        while (pos < bytes.Length)
        {
            int largo = BitConverter.ToInt32(bytes, pos);
            docs.Add(BsonSerializer.Deserialize<BsonDocument>(bytes.AsSpan(pos, largo).ToArray()));
            pos += largo;
        }
        return docs;
    }
}
