using System.Text.Json;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Services
{
    // Guarda en la sesion (clave "User") solo los datos publicos del usuario (Guia de Sesiones).
    // Nunca se serializa el ApplicationUser completo (tiene PasswordHash y otros datos sensibles).
    public static class SesionUsuario
    {
        public const string Clave = "User";

        public static void Guardar(ISession sesion, ApplicationUser usuario)
        {
            var datos = new Dictionary<string, string?>
            {
                ["Id"] = usuario.Id,
                ["UserName"] = usuario.UserName,
                ["Email"] = usuario.Email,
                ["Nombres"] = usuario.Nombres,
                ["Apellidos"] = usuario.Apellidos
            };
            sesion.SetString(Clave, JsonSerializer.Serialize(datos));
        }

        public static void Quitar(ISession sesion)
        {
            sesion.Remove(Clave);
        }
    }
}
