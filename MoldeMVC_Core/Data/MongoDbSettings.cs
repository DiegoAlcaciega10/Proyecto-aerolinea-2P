namespace MoldeMVC_Core.Data
{
    // Datos de conexion a MongoDB (seccion "MongoDbSettings" de appsettings.json)
    public class MongoDbSettings
    {
        public string ConnectionString { get; set; } = null!;
        public string DatabaseName { get; set; } = null!;
    }
}
