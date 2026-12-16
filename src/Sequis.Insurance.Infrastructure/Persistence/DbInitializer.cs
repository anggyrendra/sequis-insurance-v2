using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sequis.Insurance.Application.Interfaces;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Enums;

namespace Sequis.Insurance.Infrastructure.Persistence;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>Applies pending EF Core migrations at startup (recommended for Docker).</summary>
    public bool MigrateOnStartup { get; set; } = true;

    /// <summary>Creates the database if it does not exist yet.</summary>
    public bool EnsureDatabaseCreated { get; set; } = true;
}

public sealed class SeedingOptions
{
    public const string SectionName = "Seeding";

    public bool Enabled { get; set; } = true;

    public string AdminUsername { get; set; } = "admin";

    public string AdminPassword { get; set; } = "Admin123!";

    public bool DemoData { get; set; } = true;
}

/// <summary>
/// Applies migrations and seeds the reviewer account plus optional demo applications so the
/// dashboard is not empty on a fresh install.
/// </summary>
public class DbInitializer
{
    private readonly InsuranceDbContext _context;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IDateTimeProvider _clock;
    private readonly DatabaseOptions _databaseOptions;
    private readonly SeedingOptions _seedingOptions;
    private readonly ILogger<DbInitializer> _logger;

    public DbInitializer(
        InsuranceDbContext context,
        IPasswordHasher passwordHasher,
        IDateTimeProvider clock,
        IOptions<DatabaseOptions> databaseOptions,
        IOptions<SeedingOptions> seedingOptions,
        ILogger<DbInitializer> logger)
    {
        _context = context;
        _passwordHasher = passwordHasher;
        _clock = clock;
        _databaseOptions = databaseOptions.Value;
        _seedingOptions = seedingOptions.Value;
        _logger = logger;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        // EnsureCreated and Migrate must never be combined: EnsureCreated bypasses the
        // migrations history table, which makes a later Migrate fail with "already exists".
        if (_databaseOptions.MigrateOnStartup)
        {
            // Migrate also creates the database when it does not exist yet.
            await _context.Database.MigrateAsync(cancellationToken);
        }
        else if (_databaseOptions.EnsureDatabaseCreated)
        {
            await _context.Database.EnsureCreatedAsync(cancellationToken);
        }

        if (!_seedingOptions.Enabled)
        {
            return;
        }

        await SeedAdminAsync(cancellationToken);

        if (_seedingOptions.DemoData)
        {
            await SeedDemoApplicationsAsync(cancellationToken);
        }
    }

    private async Task SeedAdminAsync(CancellationToken cancellationToken)
    {
        var normalized = _seedingOptions.AdminUsername.Trim().ToLowerInvariant();
        var exists = await _context.Users.AnyAsync(x => x.UsernameNormalized == normalized, cancellationToken);
        if (exists)
        {
            return;
        }

        var admin = User.Create(
            _seedingOptions.AdminUsername,
            _passwordHasher.Hash(_seedingOptions.AdminPassword),
            _clock.UtcNow,
            UserRoles.Admin);

        await _context.Users.AddAsync(admin, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Seeded admin user '{Username}'", _seedingOptions.AdminUsername);
    }

    private async Task SeedDemoApplicationsAsync(CancellationToken cancellationToken)
    {
        if (await _context.Applications.AnyAsync(cancellationToken))
        {
            return;
        }

        var customers = new[]
        {
            "Budi Santoso", "Siti Rahma", "Agus Wijaya", "Dewi Lestari", "Rizky Pratama",
            "Maya Anggraini", "Hendra Gunawan", "Putri Amelia", "Fajar Nugroho", "Indah Permata",
            "Bayu Saputra", "Nadia Kusuma", "Eko Prasetyo", "Rina Marlina", "Yoga Aditya",
            "Lina Halim", "Arif Setiawan", "Sari Wulandari", "Dimas Ramadhan", "Tania Putri",
            "Reza Mahendra", "Ayu Safitri", "Fajar Hidayat", "Melati Sari", "Andi Kurniawan"
        };

        var products = new[] { "LIFE-01", "HEALTH-02", "UNIT-03", "EDU-04", "RETIRE-05" };
        var statuses = new[]
        {
            ApplicationStatus.Submitted, ApplicationStatus.Submitted, ApplicationStatus.Submitted,
            ApplicationStatus.Submitted, ApplicationStatus.Submitted, ApplicationStatus.Submitted,
            ApplicationStatus.Underwriting, ApplicationStatus.Underwriting, ApplicationStatus.Underwriting,
            ApplicationStatus.Underwriting, ApplicationStatus.Approved, ApplicationStatus.Approved,
            ApplicationStatus.Approved, ApplicationStatus.Approved, ApplicationStatus.Approved,
            ApplicationStatus.Rejected, ApplicationStatus.Rejected
        };

        var random = new Random(20261208);
        var now = _clock.UtcNow;

        for (var i = 0; i < customers.Length; i++)
        {
            var createdAt = now.AddDays(-(customers.Length - i)).AddMinutes(-random.Next(0, 600));
            var premium = Math.Round((decimal)(random.Next(500, 25000) + random.Next(0, 100) / 100.0), 2);

            var application = InsuranceApplication.Create(
                $"APP-{i + 1:D4}",
                customers[i],
                products[i % products.Length],
                premium,
                createdAt);

            // Walk the status machine so the seeded data always respects the transition rules.
            var target = statuses[i % statuses.Length];
            if (target is ApplicationStatus.Underwriting or ApplicationStatus.Approved or ApplicationStatus.Rejected)
            {
                application.ChangeStatus(ApplicationStatus.Underwriting, createdAt.AddHours(2));
            }

            if (target is ApplicationStatus.Approved or ApplicationStatus.Rejected)
            {
                application.ChangeStatus(target, createdAt.AddHours(6));
            }

            await _context.Applications.AddAsync(application, cancellationToken);
        }

        await _context.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Seeded {Count} demo insurance applications", customers.Length);
    }
}
