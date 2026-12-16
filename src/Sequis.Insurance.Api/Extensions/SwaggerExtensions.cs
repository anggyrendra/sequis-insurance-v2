using System.Reflection;
using Microsoft.OpenApi.Models;

namespace Sequis.Insurance.Api.Extensions;

public static class SwaggerExtensions
{
    public static IServiceCollection AddApiDocumentation(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "Sequis Insurance Application Management API",
                Version = "v1",
                Description =
                    "Secured REST API for managing insurance applications and their supporting images.\n\n" +
                    "**Authentication**\n\n" +
                    "1. `POST /api/auth/register` to create an account.\n" +
                    "2. `POST /api/auth/login` to obtain an access token (15 min) and a refresh token (7 days).\n" +
                    "3. Click **Authorize** and paste the access token (without the `Bearer ` prefix).\n\n" +
                    "The dashboard endpoints under `/api/dashboard` are public and do not require a token.",
                Contact = new OpenApiContact { Name = "Sequis .NET Web Developer Test" }
            });

            var bearerScheme = new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "Enter the JWT access token obtained from POST /api/auth/login."
            };

            options.AddSecurityDefinition("Bearer", bearerScheme);

            options.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecurityScheme
                    {
                        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
                    },
                    Array.Empty<string>()
                }
            });

            var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
            var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
            if (File.Exists(xmlPath))
            {
                options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
            }
        });

        return services;
    }
}
