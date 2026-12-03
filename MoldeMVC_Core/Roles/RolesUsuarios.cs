using Microsoft.AspNetCore.Identity;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Roles
{
    //******************** Roles y usuarios iniciales creados por código ********************
    // Se ejecuta al arrancar la aplicación (Program.cs). Crea los 4 roles del enunciado,
    // los usuarios iniciales y les asigna su rol. Si ya existen, no los duplica.
    public class RolesUsuarios
    {
        // Nombres de los roles (constantes para usarlas en [Authorize(Roles = ...)])
        public const string Superusuario = "Superusuario";
        public const string Administrador = "Administrador";
        public const string Counter = "Counter";
        public const string Pasajero = "Pasajero";

        public static readonly string[] TodosLosRoles = { Superusuario, Administrador, Counter, Pasajero };

        public static async Task InitializeRoles(IServiceProvider serviceProvider)
        {
            var roleManager = serviceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var userManager = serviceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            // 1. Crear los roles
            foreach (var role in TodosLosRoles)
            {
                if (!await roleManager.RoleExistsAsync(role))
                {
                    await roleManager.CreateAsync(new IdentityRole(role));
                }
            }

            // 2. Usuarios iniciales (los Id de los pasajeros coinciden con usuarioId de las reservas en MongoDB)
            //    Contraseñas académicas de prueba: cambiarlas fuera del entorno de desarrollo.
            var usuarios = new[]
            {
                new { Id = (string?)null, UserName = "superusuario", Email = "superusuario@aerolineavip.ec", Password = "SuperUsuario123", Nombres = "José María", Apellidos = "Sandoval Espinosa", Rol = Superusuario },
                new { Id = (string?)null, UserName = "admin01", Email = "admin@aerolineavip.ec", Password = "Admin123", Nombres = "Diego Alejandro", Apellidos = "Alcaciega Tigse", Rol = Administrador },
                new { Id = (string?)null, UserName = "counter01", Email = "counter@aerolineavip.ec", Password = "Counter123", Nombres = "Agente", Apellidos = "Counter", Rol = Counter },
                new { Id = (string?)"7c1e4a20-0001-4b6e-9a01-000000000001", UserName = "cliente01", Email = "cliente01@gmail.com", Password = "Cliente123", Nombres = "Mariana Isabel", Apellidos = "Cevallos Ortiz", Rol = Pasajero },
                new { Id = (string?)"7c1e4a20-0002-4b6e-9a01-000000000002", UserName = "cliente02", Email = "cliente02@yahoo.com", Password = "Cliente123", Nombres = "Carlos Eduardo", Apellidos = "Andrade Villacís", Rol = Pasajero },
                new { Id = (string?)"7c1e4a20-0003-4b6e-9a01-000000000003", UserName = "cliente03", Email = "cliente03@hotmail.com", Password = "Cliente123", Nombres = "Diego Sebastián", Apellidos = "Zambrano Loor", Rol = Pasajero },
                new { Id = (string?)"7c1e4a20-0004-4b6e-9a01-000000000004", UserName = "cliente04", Email = "cliente04@gmail.com", Password = "Cliente123", Nombres = "Gabriela Fernanda", Apellidos = "Herrera Castillo", Rol = Pasajero },
                new { Id = (string?)"7c1e4a20-0005-4b6e-9a01-000000000005", UserName = "cliente05", Email = "cliente05@yahoo.com", Password = "Cliente123", Nombres = "Sebastián Andrés", Apellidos = "Guerrero León", Rol = Pasajero }
            };

            // 3. Crear cada usuario y asignarle su rol
            foreach (var u in usuarios)
            {
                var user = await userManager.FindByNameAsync(u.UserName);
                if (user == null)
                {
                    user = new ApplicationUser
                    {
                        Id = u.Id ?? Guid.NewGuid().ToString(),
                        UserName = u.UserName,
                        Email = u.Email,
                        Nombres = u.Nombres,
                        Apellidos = u.Apellidos,
                        EmailConfirmed = true
                    };
                    var resultado = await userManager.CreateAsync(user, u.Password);
                    if (!resultado.Succeeded)
                    {
                        throw new InvalidOperationException("No se pudo crear el usuario " + u.UserName + ": " +
                            string.Join(" | ", resultado.Errors.Select(e => e.Description)));
                    }
                }

                if (!await userManager.IsInRoleAsync(user, u.Rol))
                {
                    await userManager.AddToRoleAsync(user, u.Rol);
                }
            }
        }
    }
}
