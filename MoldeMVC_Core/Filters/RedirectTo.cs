using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MoldeMVC_Core.Filters
{
    // Filtro de acción global (Guía de Filtros). Se ejecuta antes de cada acción MVC.
    // Si el usuario NO está autenticado y pide una página privada, lo envía al login.
    // Las páginas públicas (inicio, búsqueda de vuelos, resultados, disponibilidad e
    // itinerario) quedan abiertas, como pide el mapa de navegación (área pública).
    // Las páginas /Identity/Account/* son Razor Pages: el filtro no las intercepta.
    public class RedirectTo : IActionFilter
    {
        private static readonly HashSet<string> RutasPublicas = new(StringComparer.OrdinalIgnoreCase)
        {
            "home/index", "home/privacy", "home/about", "home/contact", "home/error",
            "vuelos/buscar", "vuelos/resultados", "vuelos/disponibilidad", "vuelos/itinerario"
        };

        public void OnActionExecuting(ActionExecutingContext context)
        {
            var user = context.HttpContext.User;
            if (user.Identity == null || !user.Identity.IsAuthenticated)
            {
                var controlador = context.RouteData.Values["controller"]?.ToString();
                var accion = context.RouteData.Values["action"]?.ToString();
                var ruta = (controlador + "/" + accion).ToLower();

                if (!RutasPublicas.Contains(ruta))
                {
                    var returnUrl = context.HttpContext.Request.Path + context.HttpContext.Request.QueryString;
                    context.Result = new RedirectResult("/Identity/Account/Login?ReturnUrl=" + Uri.EscapeDataString(returnUrl));
                }
            }
        }

        public void OnActionExecuted(ActionExecutedContext context)
        {
        }
    }
}
