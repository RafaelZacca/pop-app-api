using System;
using Core.Supports.Clients;
using Database.Supports.Contexts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using API.Supports.Interfaces;
using API.Supports.Managers;
using Microsoft.OpenApi.Models;
using API.Supports.Constants;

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

            services.AddSingleton<IJwtAuthenticationManager>(new JwtAuthenticationManager(Configuration["Security:JwtKey"]));

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = false,
                    ValidateAudience = false,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Configuration["Security:JwtKey"]))
                };
            });

            services.AddControllers();

            services.AddHttpClient<AudDClient>(client =>
            {
                client.BaseAddress = new Uri(Configuration["Api:AudDUrl"]);
                client.Timeout = TimeSpan.FromSeconds(UpstreamTimeoutSeconds);
            });

            services.AddHttpClient<LastFMClient>(client =>
            {
                client.BaseAddress = new Uri(Configuration["Api:LastFMUrl"]);
                client.Timeout = TimeSpan.FromSeconds(UpstreamTimeoutSeconds);
            });

            services.AddHealthChecks();

            services.AddSwaggerGen(swaggerGen =>
            {
                swaggerGen.AddSecurityDefinition("Bearer", SwashbuckleConfig.SecurityScheme);
                swaggerGen.AddSecurityRequirement(SwashbuckleConfig.SecurityRequirements);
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
