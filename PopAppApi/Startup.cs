using System;
using Core.Supports.Clients;
using Core.Supports.Configs;
using Core.Supports.Idempotency;
using Database.Models;
using Database.Supports.Contexts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using API.Supports.Interfaces;
using API.Supports.Managers;
using Microsoft.OpenApi.Models;
using API.Supports.Constants;
using API.Supports.Filters;

namespace API
{
    public class Startup
    {
        // Upper bound for each call to AudD or Last.fm.
        private const int UpstreamTimeoutSeconds = 10;

        public Startup(IConfiguration configuration)
        {
            Configuration = configuration;
        }

        public IConfiguration Configuration { get; }

        // This method gets called by the runtime. Use this method to add services to the container.
        public void ConfigureServices(IServiceCollection services)
        {
            services.AddDbContext<PopAppContext>(options =>
                options.UseSqlServer(Configuration.GetConnectionString("DefaultConnection")));

            services.AddSingleton<IJwtAuthenticationManager>(new JwtAuthenticationManager(Configuration[JwtSigningKey.ConfigurationKey]));

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = false,
                    ValidateAudience = false,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    // Same key bytes as JwtAuthenticationManager uses to sign the tokens.
                    IssuerSigningKey = new SymmetricSecurityKey(JwtSigningKey.GetBytes(Configuration[JwtSigningKey.ConfigurationKey]))
                };
            });

            services.AddControllers();

            // Program.Main validates both URLs before the host runs, so a bad value is logged and exits with code 1
            // instead of crashing here. GetRequired still throws the same message if that check is ever bypassed.
            services.AddHttpClient<AudDClient>(client =>
            {
                client.BaseAddress = UpstreamUrls.GetRequired(Configuration, UpstreamUrls.AudDUrlKey);
                client.Timeout = TimeSpan.FromSeconds(UpstreamTimeoutSeconds);
            });

            services.AddHttpClient<LastFMClient>(client =>
            {
                client.BaseAddress = UpstreamUrls.GetRequired(Configuration, UpstreamUrls.LastFMUrlKey);
                client.Timeout = TimeSpan.FromSeconds(UpstreamTimeoutSeconds);
            });

            // One store for every request, kept in this process's memory: run a single instance of the API.
            // Built on first use, after Program.Main has validated the idempotency limits, so a bad value is logged and
            // exits with code 1 instead of crashing here. GetTtl and GetMaxEntries still throw the same message if that
            // check is ever bypassed.
            services.AddSingleton(_ => new IdempotencyStore<RecognizedSongModel>(
                IdempotencySettings.GetTtl(Configuration), IdempotencySettings.GetMaxEntries(Configuration)));

            services.AddHealthChecks();

            services.AddSwaggerGen(swaggerGen =>
            {
                swaggerGen.AddSecurityDefinition("Bearer", SwashbuckleConfig.SecurityScheme);
                swaggerGen.AddSecurityRequirement(SwashbuckleConfig.SecurityRequirements);
                swaggerGen.SchemaFilter<AllowAdditionalPropertiesSchemaFilter>();
                swaggerGen.OperationFilter<IdempotencyKeyOperationFilter>();
            });
        }

        // This method gets called by the runtime. Use this method to configure the HTTP request pipeline.
        public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
        {
            if (env.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
            }

            app.UseHttpsRedirection();

            app.UseSwagger();

            app.UseSwaggerUI(c =>
            {
                c.SwaggerEndpoint("/swagger/v1/swagger.json", "PopAppAPI");
                c.RoutePrefix = string.Empty;
            });

            app.UseRouting();

            app.UseAuthentication();
            app.UseAuthorization();

            app.UseEndpoints(endpoints =>
            {
                endpoints.MapControllers();
                endpoints.MapHealthChecks("/health");
            });
        }
    }
}
