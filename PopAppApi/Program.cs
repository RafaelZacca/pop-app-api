using System;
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
            if (!CreateDbIfNotExists(host))
            {
                // Exit with an error code instead of an unhandled exception (which aborts the process).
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

        // Applies EF migrations when Database:MigrateOnStartup is true.
        // Returns false if the requested migrations failed, so the app must not start.
        private static bool CreateDbIfNotExists(IHost host)
        {
            using (var scope = host.Services.CreateScope())
            {
                var services = scope.ServiceProvider;
                var logger = services.GetRequiredService<ILogger<Program>>();
                var migrateOnStartup = services.GetRequiredService<IConfiguration>().GetValue<bool>("Database:MigrateOnStartup");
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
