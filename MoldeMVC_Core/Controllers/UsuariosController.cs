using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;

namespace MoldeMVC_Core.Controllers
{
    // MOD-11: gestión de usuarios y asignación de roles (Superusuario y Administrador).
    // Reglas (validadas en el servidor):
    //  - Solo el Superusuario asigna/quita los roles Superusuario y Administrador.
    //  - El Administrador solo gestiona Counter/Pasajero y no puede editar a un Superusuario/Administrador.
    //  - Nunca se deja al sistema sin Superusuario.
    [Authorize(Roles = "Superusuario,Administrador")]
    public class UsuariosController : Controller
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly ILogger<UsuariosController> _logger;

        private static readonly string[] RolesAltos = { RolesUsuarios.Superusuario, RolesUsuarios.Administrador };
        private static readonly string[] RolesDelAdministrador = { RolesUsuarios.Counter, RolesUsuarios.Pasajero };

        public UsuariosController(UserManager<ApplicationUser> userManager, RoleManager<IdentityRole> roleManager, ILogger<UsuariosController> logger)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _logger = logger;
        }

        private bool EsSuperusuario => User.IsInRole(RolesUsuarios.Superusuario);

        // Roles que el usuario actual puede asignar o quitar
        private IList<string> RolesGestionables(IEnumerable<string> todos) =>
            EsSuperusuario ? todos.ToList() : todos.Where(r => RolesDelAdministrador.Contains(r)).ToList();

        // El Administrador no puede tocar a un Superusuario ni a otro Administrador
        private bool PuedeGestionar(IList<string> rolesDelObjetivo) =>
            EsSuperusuario || !rolesDelObjetivo.Any(r => RolesAltos.Contains(r));

        public async Task<IActionResult> Index(string? q)
        {
            try
            {
                var consulta = _userManager.Users.AsQueryable();
                if (!string.IsNullOrWhiteSpace(q))
                {
                    var texto = q.Trim();
                    consulta = consulta.Where(u => (u.UserName != null && u.UserName.Contains(texto))
                        || (u.Email != null && u.Email.Contains(texto))
                        || (u.Nombres != null && u.Nombres.Contains(texto))
                        || (u.Apellidos != null && u.Apellidos.Contains(texto)));
                }

                var usuarios = await consulta.OrderBy(u => u.UserName).Take(300).ToListAsync();
                var rolesPorUsuario = new Dictionary<string, IList<string>>();
                foreach (var u in usuarios)
                {
                    rolesPorUsuario[u.Id] = await _userManager.GetRolesAsync(u);
                }

                ViewBag.RolesPorUsuario = rolesPorUsuario;
                ViewBag.Q = q;
                ViewBag.EsSuperusuario = EsSuperusuario;
                return View(usuarios);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar usuarios.");
                TempData["Error"] = "No se pudo cargar la lista de usuarios. Intente nuevamente.";
                ViewBag.RolesPorUsuario = new Dictionary<string, IList<string>>();
                ViewBag.Q = q;
                ViewBag.EsSuperusuario = EsSuperusuario;
                return View(new List<ApplicationUser>());
            }
        }

        public async Task<IActionResult> EditarRoles(string id)
        {
            if (string.IsNullOrEmpty(id)) return NotFound();

            var usuario = await _userManager.FindByIdAsync(id);
            if (usuario == null) return NotFound();

            var rolesActuales = await _userManager.GetRolesAsync(usuario);
            if (!PuedeGestionar(rolesActuales))
            {
                TempData["Error"] = "No tiene permisos para modificar los roles de este usuario.";
                return RedirectToAction(nameof(Index));
            }

            await CargarRolesEnViewBag(rolesActuales);
            return View(usuario);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditarRoles(string id, string[]? rolesSeleccionados)
        {
            if (string.IsNullOrEmpty(id)) return NotFound();

            try
            {
                var usuario = await _userManager.FindByIdAsync(id);
                if (usuario == null) return NotFound();

                var actuales = await _userManager.GetRolesAsync(usuario);
                if (!PuedeGestionar(actuales))
                {
                    TempData["Error"] = "No tiene permisos para modificar los roles de este usuario.";
                    return RedirectToAction(nameof(Index));
                }

                var todos = await _roleManager.Roles.Select(r => r.Name!).ToListAsync();
                var gestionables = RolesGestionables(todos);

                // Los roles que el actor no puede gestionar se conservan tal cual; cualquier valor posteado fuera de la lista se ignora
                var seleccion = (rolesSeleccionados ?? Array.Empty<string>()).Where(r => gestionables.Contains(r));
                var nuevos = actuales.Where(r => !gestionables.Contains(r)).Concat(seleccion).Distinct().ToList();

                var aQuitar = actuales.Except(nuevos).ToList();
                var aAgregar = nuevos.Except(actuales).ToList();

                // Nunca se deja el sistema sin Superusuario (incluye quitarse a sí mismo el rol si es el último)
                if (aQuitar.Contains(RolesUsuarios.Superusuario))
                {
                    var superusuarios = await _userManager.GetUsersInRoleAsync(RolesUsuarios.Superusuario);
                    if (superusuarios.Count <= 1)
                    {
                        TempData["Error"] = "No se puede quitar el rol Superusuario al último superusuario del sistema.";
                        return RedirectToAction(nameof(EditarRoles), new { id });
                    }
                }

                if (aQuitar.Count > 0)
                {
                    var r = await _userManager.RemoveFromRolesAsync(usuario, aQuitar);
                    if (!r.Succeeded)
                    {
                        TempData["Error"] = "No se pudieron quitar algunos roles al usuario.";
                        return RedirectToAction(nameof(Index));
                    }
                }
                if (aAgregar.Count > 0)
                {
                    var r = await _userManager.AddToRolesAsync(usuario, aAgregar);
                    if (!r.Succeeded)
                    {
                        TempData["Error"] = "No se pudieron asignar algunos roles al usuario.";
                        return RedirectToAction(nameof(Index));
                    }
                }

                // Refresca la estampa de seguridad para que el cambio de roles se aplique en la próxima validación de la cookie
                await _userManager.UpdateSecurityStampAsync(usuario);

                TempData["Mensaje"] = $"Roles de '{usuario.UserName}' actualizados.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar los roles del usuario {UsuarioId}.", id);
                TempData["Error"] = "Ocurrió un error inesperado al actualizar los roles del usuario.";
                return RedirectToAction(nameof(Index));
            }
        }

        public async Task<IActionResult> Editar(string id)
        {
            if (string.IsNullOrEmpty(id)) return NotFound();

            var usuario = await _userManager.FindByIdAsync(id);
            if (usuario == null) return NotFound();

            if (!PuedeGestionar(await _userManager.GetRolesAsync(usuario)))
            {
                TempData["Error"] = "No tiene permisos para editar a este usuario.";
                return RedirectToAction(nameof(Index));
            }

            ViewBag.Bloqueado = EstaBloqueado(usuario);
            ViewBag.EsElMismo = usuario.Id == _userManager.GetUserId(User);
            return View(usuario);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Editar(string id, [Bind("Id,Nombres,Apellidos,Email")] ApplicationUser form, bool bloqueado)
        {
            if (string.IsNullOrEmpty(id) || id != form.Id) return NotFound();

            var usuario = await _userManager.FindByIdAsync(id);
            if (usuario == null) return NotFound();

            if (!PuedeGestionar(await _userManager.GetRolesAsync(usuario)))
            {
                TempData["Error"] = "No tiene permisos para editar a este usuario.";
                return RedirectToAction(nameof(Index));
            }

            var esElMismo = usuario.Id == _userManager.GetUserId(User);
            ViewBag.EsElMismo = esElMismo;
            ViewBag.Bloqueado = bloqueado;

            var email = form.Email?.Trim();
            if (string.IsNullOrWhiteSpace(email) || !new EmailAddressAttribute().IsValid(email))
            {
                ModelState.AddModelError(nameof(ApplicationUser.Email), "Ingrese un correo electrónico válido.");
            }
            else
            {
                var otro = await _userManager.FindByEmailAsync(email);
                if (otro != null && otro.Id != usuario.Id)
                {
                    ModelState.AddModelError(nameof(ApplicationUser.Email), "Ese correo ya está registrado por otro usuario.");
                }
            }

            if (bloqueado && esElMismo)
            {
                ModelState.AddModelError("", "No puede bloquear su propia cuenta.");
            }

            if (!ModelState.IsValid)
            {
                form.UserName = usuario.UserName;
                return View(form);
            }

            try
            {
                usuario.Nombres = form.Nombres?.Trim();
                usuario.Apellidos = form.Apellidos?.Trim();
                usuario.Email = email;

                var resultado = await _userManager.UpdateAsync(usuario);
                if (!resultado.Succeeded)
                {
                    _logger.LogWarning("Error al editar al usuario {Id}: {Errores}", id, string.Join(",", resultado.Errors.Select(e => e.Code)));
                    ModelState.AddModelError("", "No se pudieron guardar los cambios. Verifique los datos ingresados.");
                    form.UserName = usuario.UserName;
                    return View(form);
                }

                // Bloquear / desbloquear cuenta
                if (bloqueado != EstaBloqueado(usuario))
                {
                    if (bloqueado)
                    {
                        await _userManager.SetLockoutEnabledAsync(usuario, true);
                        await _userManager.SetLockoutEndDateAsync(usuario, DateTimeOffset.MaxValue);
                    }
                    else
                    {
                        await _userManager.SetLockoutEndDateAsync(usuario, null);
                        await _userManager.ResetAccessFailedCountAsync(usuario);
                    }
                    await _userManager.UpdateSecurityStampAsync(usuario);
                }

                TempData["Mensaje"] = $"Usuario '{usuario.UserName}' actualizado.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al editar al usuario {Id}.", id);
                ModelState.AddModelError("", "Ocurrió un error inesperado al guardar los cambios.");
                form.UserName = usuario.UserName;
                return View(form);
            }
        }

        private static bool EstaBloqueado(ApplicationUser u) => u.LockoutEnd != null && u.LockoutEnd > DateTimeOffset.UtcNow;

        // Roles que se muestran como casillas, cuáles están marcados y cuáles puede cambiar el actor
        private async Task CargarRolesEnViewBag(IList<string> rolesActuales)
        {
            var todos = await _roleManager.Roles.OrderBy(r => r.Name).Select(r => r.Name!).ToListAsync();
            ViewBag.RolesDisponibles = todos;
            ViewBag.RolesAsignados = rolesActuales;
            ViewBag.RolesGestionables = RolesGestionables(todos);
        }
    }
}
