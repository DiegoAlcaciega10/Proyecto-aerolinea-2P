using System.Globalization;

namespace MoldeMVC_Core.Models
{
    // CLASE DE APOYO (no es entidad, no se guarda en MongoDB): una fila del reporte de ocupacion
    // agrupada por vuelo, fecha o ruta. Igual que AsientoVuelo en la guia, solo sirve para mostrar/exportar.
    public class FilaReporte
    {
        public string Clave { get; set; } = "";
        public string Detalle { get; set; } = "";
        public int Vuelos { get; set; }
        public int Capacidad { get; set; }
        public int Ocupados { get; set; }

        public int Disponibles => Math.Max(0, Capacidad - Ocupados);
        public double Porcentaje => Capacidad == 0 ? 0 : Math.Round(Ocupados * 100.0 / Capacidad, 1);
        public string PorcentajeTexto => Porcentaje.ToString("0.0", CultureInfo.InvariantCulture) + " %";
    }
}
