using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Application.Interfaces;
using Sequis.Insurance.Infrastructure.Persistence;
using Sequis.Insurance.Infrastructure.Repositories;
using Sequis.Insurance.Infrastructure.Security;
using Sequis.Insurance.Infrastructure.Services;

namespace Sequis.Insurance.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureLayer(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
                               ?? throw new InvalidOperationException(
                                   "Connection string 'Default' is missing. Set ConnectionStrings__Default or appsettings.");

        services.AddDbContext<InsuranceDbContext>(options =>
        {
            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null);
                npgsql.MigrationsAssembly(typeof(InsuranceDbContext).Assembly.GetName().Name);
            });

            if (configuration.GetValue<bool>("Database:EnableSensitiveDataLogging"))
            {
                options.EnableSensitiveDataLogging();
            }
        });

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<InsuranceDbContext>());
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IInsuranceApplicationRepository, InsuranceApplicationRepository>();
        services.AddScoped<IApplicationImageRepository, ApplicationImageRepository>();

        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<ImageOptions>(configuration.GetSection(ImageOptions.SectionName));
        services.Configure<PasswordPolicyOptions>(configuration.GetSection(PasswordPolicyOptions.SectionName));
        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName));
        services.Configure<SeedingOptions>(configuration.GetSection(SeedingOptions.SectionName));

        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
        services.AddScoped<ITokenService, JwtTokenService>();
        services.AddScoped<IImageValidator, ImageValidator>();
        services.AddScoped<ICurrentUserService, HttpCurrentUserService>();
        services.AddScoped<DbInitializer>();

        return services;
    }
}
