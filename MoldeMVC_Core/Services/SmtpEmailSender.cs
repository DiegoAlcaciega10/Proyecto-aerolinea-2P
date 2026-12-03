using Microsoft.AspNetCore.Identity.UI.Services;
using System.Net;
using System.Net.Mail;

namespace MoldeMVC_Core.Services
{
    // Envío de correos de Identity (recuperación de contraseña, RF-004).
    // Si no hay servidor SMTP configurado (sección "Email" en user-secrets), en desarrollo
    // el mensaje se escribe en la consola del servidor para poder probar el flujo sin enviar correos.
    public sealed class SmtpEmailSender : IEmailSender
    {
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<SmtpEmailSender> _logger;

        public SmtpEmailSender(IConfiguration configuration, IWebHostEnvironment environment, ILogger<SmtpEmailSender> logger)
        {
            _configuration = configuration;
            _environment = environment;
            _logger = logger;
        }

        public async Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            var from = _configuration["Email:From"];
            var host = _configuration["Email:Smtp:Host"];
            if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(host))
            {
                if (_environment.IsDevelopment())
                {
                    _logger.LogWarning("SMTP no configurado. Correo de desarrollo para {Email} - {Asunto}: {Mensaje}", email, subject, htmlMessage);
                    return;
                }
                throw new InvalidOperationException("El envío de correos no está configurado.");
            }

            var port = int.TryParse(_configuration["Email:Smtp:Port"], out var p) && p is > 0 and < 65536 ? p : 587;
            var username = _configuration["Email:Smtp:Username"];
            var password = _configuration["Email:Smtp:Password"];

            using var message = new MailMessage(from, email)
            {
                Subject = subject,
                Body = htmlMessage,
                IsBodyHtml = true
            };
            using var client = new SmtpClient(host, port)
            {
                EnableSsl = !bool.TryParse(_configuration["Email:Smtp:EnableSsl"], out var enableSsl) || enableSsl,
                DeliveryMethod = SmtpDeliveryMethod.Network
            };
            if (!string.IsNullOrEmpty(username))
            {
                client.Credentials = new NetworkCredential(username, password);
            }

            await client.SendMailAsync(message);
        }
    }
}
