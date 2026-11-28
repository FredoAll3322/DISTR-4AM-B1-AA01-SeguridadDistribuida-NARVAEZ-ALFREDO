using Auth.Api.Models;
using Microsoft.AspNetCore.Identity;

namespace Auth.Api.Data;

public static class SeedData
{
    public static async Task InicializarAsync(IServiceProvider serviceProvider)
    {
        var roleManager = serviceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = serviceProvider.GetRequiredService<UserManager<UsuarioApp>>();
        var config = serviceProvider.GetRequiredService<IConfiguration>();
        var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("SeedData");

        string[] roles = ["Cliente", "Administrador"];
        foreach (var rol in roles)
        {
            if (!await roleManager.RoleExistsAsync(rol))
            {
                await roleManager.CreateAsync(new IdentityRole(rol));
            }
        }

        // El administrador inicial se toma desde User Secrets o variables de entorno
        var adminEmail = config["SeedAdmin:Email"];
        var adminPassword = config["SeedAdmin:Password"];
        var adminNombre = config["SeedAdmin:Nombre"] ?? "Administrador Inicial";

        if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword))
        {
            logger.LogWarning("SeedAdmin:Email o SeedAdmin:Password no configurados. Se omitió el seeding del administrador inicial.");
            return;
        }

        var adminExistente = await userManager.FindByEmailAsync(adminEmail);
        if (adminExistente == null)
        {
            var admin = new UsuarioApp
            {
                UserName = adminEmail,
                Email = adminEmail,
                EmailConfirmed = true,
                NombreCompleto = adminNombre,
                Activo = true,
                FechaRegistro = DateTime.UtcNow
            };

            var resultado = await userManager.CreateAsync(admin, adminPassword);
            if (resultado.Succeeded)
            {
                await userManager.AddToRoleAsync(admin, "Administrador");
                logger.LogInformation("Administrador inicial creado correctamente.");
            }
            else
            {
                logger.LogError("No se pudo crear el administrador inicial: {Errores}",
                    string.Join(", ", resultado.Errors.Select(e => e.Description)));
            }
        }
    }
}
