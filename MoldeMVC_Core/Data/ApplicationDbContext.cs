using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Data
{
    // SQL Server: SOLO identidad (AspNetUsers, AspNetRoles, AspNetUserRoles...).
    // Las entidades operacionales viven en MongoDB (AerolineaMongoContext).
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.Entity<ApplicationUser>(entity =>
            {
                entity.Property(user => user.Nombres).HasMaxLength(100);
                entity.Property(user => user.Apellidos).HasMaxLength(100);
            });
        }
    }
}
