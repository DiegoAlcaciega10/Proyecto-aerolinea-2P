using MongoDB.Driver;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Data
{
    // Equivalente a ApplicationDbContext, pero para MongoDB (entidades operacionales).
    // El texto entre comillas es el nombre EXACTO de la coleccion en Compass.
    public class AerolineaMongoContext
    {
        public IMongoCollection<Catalogo> Catalogos { get; }
        public IMongoCollection<Aeropuerto> Aeropuertos { get; }
        public IMongoCollection<Ruta> Rutas { get; }
        public IMongoCollection<Aeronave> Aeronaves { get; }
        public IMongoCollection<Vuelo> Vuelos { get; }
        public IMongoCollection<Pasajero> Pasajeros { get; }
        public IMongoCollection<Itinerario> Itinerarios { get; }
        public IMongoCollection<Reserva> Reservas { get; }
        public IMongoCollection<Asignacion> Asignaciones { get; }
        public IMongoCollection<Compra> Compras { get; }
        public IMongoCollection<DatosEmisor> DatosEmisor { get; }

        public AerolineaMongoContext(IMongoDatabase database)
        {
            Catalogos = database.GetCollection<Catalogo>("catalogos");
            Aeropuertos = database.GetCollection<Aeropuerto>("aeropuertos");
            Rutas = database.GetCollection<Ruta>("rutas");
            Aeronaves = database.GetCollection<Aeronave>("aeronaves");
            Vuelos = database.GetCollection<Vuelo>("vuelos");
            Pasajeros = database.GetCollection<Pasajero>("pasajeros");
            Itinerarios = database.GetCollection<Itinerario>("itinerarios");
            Reservas = database.GetCollection<Reserva>("reservas");
            Asignaciones = database.GetCollection<Asignacion>("asignaciones");
            Compras = database.GetCollection<Compra>("compras");
            DatosEmisor = database.GetCollection<DatosEmisor>("datosEmisor");
        }

        // Codigos de EstadoAsignacion que ocupan inventario (catalogo: ocupaInventario = true)
        public async Task<List<string>> EstadosQueOcupanAsync()
        {
            var estados = await Catalogos
                .Find(c => c.tipo == "EstadoAsignacion" && c.ocupaInventario == true)
                .ToListAsync();
            return estados.Select(e => e.codigo).ToList();
        }

        // Asignaciones (asientos) que ocupan inventario, filtradas por el filtro recibido
        public async Task<List<Asignacion>> ObtenerAsignacionesQueOcupanAsync(FilterDefinition<Asignacion> filtro)
        {
            var estados = await EstadosQueOcupanAsync();
            var filtroFinal = filtro & Builders<Asignacion>.Filter.In(a => a.estado, estados);
            return await Asignaciones.Find(filtroFinal).ToListAsync();
        }

        // Siguiente idSql (el $jsonSchema lo exige y el indice unico no permite repetirlo)
        public static async Task<int> SiguienteIdSqlAsync<T>(IMongoCollection<T> coleccion)
        {
            var ultimo = await coleccion
                .Find(Builders<T>.Filter.Empty)
                .Sort(Builders<T>.Sort.Descending("idSql"))
                .Project(Builders<T>.Projection.Include("idSql"))
                .FirstOrDefaultAsync();
            return ultimo == null || !ultimo.Contains("idSql") ? 1 : ultimo["idSql"].ToInt32() + 1;
        }
    }
}
