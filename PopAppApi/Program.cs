using System;
using Core.Supports.Configs;
using Database.Supports.Contexts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace API
{
    public class Program
    {
        public static int Main(string[] args)
        {
            var host = CreateHostBuilder(args).Build();
            if (!HasValidConfiguration(host) || !CreateDbIfNotExists(host))
            {
                // A configuration or database check failed: exit with an error code instead of an unhandled
                // exception (which aborts the process with a stack trace).
                // Disposing the host flushes the console logger so the error is in the log.
                host.Dispose();
                return 1;
            }
            host.Run();
            return 0;
        }

        public static IHostBuilder CreateHostBuilder(string[] args) =>
            Host.CreateDefaultBuilder(args)
                .ConfigureWebHostDefaults(webBuilder =>
                {
                    webBuilder.UseStartup<Startup>();
                });

        // Checks the settings that must be valid before the app starts (the JWT key, the database connection string,
        // the AudD and Last.fm URLs and the idempotency limits). Runs before any migration. Logs every invalid key in
        // one error entry and returns false, so they can all be fixed in one pass.
        private static bool HasValidConfiguration(IHost host)
        {
            var configuration = host.Services.GetRequiredService<IConfiguration>();
            var errors = StartupConfiguration.Validate(configuration);
            if (errors.Count == 0)
            {
                return true;
            }

            var logger = host.Services.GetRequiredService<ILogger<Program>>();
            logger.LogError("Invalid configuration. {Errors}", string.Join(" ", errors));
            return false;
        }

        // Applies EF migrations when Database:MigrateOnStartup is true.
        // Returns false if the flag is invalid or the requested migrations failed, so the app must not start.
        private static bool CreateDbIfNotExists(IHost host)
        {
            using (var scope = host.Services.CreateScope())
            {
                var services = scope.ServiceProvider;
                var logger = services.GetRequiredService<ILogger<Program>>();
                // Parse the flag ourselves (case-insensitive true/false; unset means false) so a bad value
                // is reported clearly instead of throwing out of Main.
                var migrateOnStartupValue = services.GetRequiredService<IConfiguration>()["Database:MigrateOnStartup"];
                var migrateOnStartup = false;
                if (!string.IsNullOrWhiteSpace(migrateOnStartupValue) && !bool.TryParse(migrateOnStartupValue, out migrateOnStartup))
                {
                    logger.LogError("Invalid value '{Value}' for Database:MigrateOnStartup (Database__MigrateOnStartup). Expected 'true' or 'false'.", migrateOnStartupValue);
                    return false;
                }
                try
                {
                    var context = services.GetRequiredService<PopAppContext>();
                    if (migrateOnStartup)
                    {
                        logger.LogInformation("Applying database migrations.");
                        context.Database.Migrate();
                        logger.LogInformation("Database migrations applied.");
                    }
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "An error occurred creating the DB.");
                    // When migrations were requested, a failure must stop the app instead of serving without a schema.
                    if (migrateOnStartup)
                    {
                        return false;
                    }
                }
            }
            return true;
        }
    }
}
