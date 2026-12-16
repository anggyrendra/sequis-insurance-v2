using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Sequis.Insurance.Application.Services;
using Sequis.Insurance.Application.Validators;

namespace Sequis.Insurance.Application;

public static class DependencyInjection
{
    /// <summary>Registers the use cases (application services) and their validators.</summary>
    public static IServiceCollection AddApplicationLayer(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IApplicationService, ApplicationService>();
        services.AddScoped<IImageService, ImageService>();
        services.AddScoped<IDashboardService, DashboardService>();

        services.AddValidatorsFromAssemblyContaining<RegisterRequestValidator>(ServiceLifetime.Scoped);

        return services;
    }
}
