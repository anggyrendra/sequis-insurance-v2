using Sequis.Insurance.Application.Interfaces;

namespace Sequis.Insurance.Infrastructure.Services;

public class SystemDateTimeProvider : IDateTimeProvider
{
    public DateTime UtcNow => DateTime.UtcNow;
}
