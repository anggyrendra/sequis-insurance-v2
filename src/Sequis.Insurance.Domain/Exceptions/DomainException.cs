namespace Sequis.Insurance.Domain.Exceptions;

/// <summary>
/// Base type for expected, business-rule violations. The API layer maps these to
/// RFC 7807 ProblemDetails responses with the appropriate status code.
/// </summary>
public abstract class DomainException : Exception
{
    protected DomainException(string message) : base(message)
    {
    }
}

public sealed class NotFoundException : DomainException
{
    public NotFoundException(string message) : base(message)
    {
    }

    public static NotFoundException For(string entity, object id) =>
        new($"{entity} with id '{id}' was not found.");
}

public sealed class ConflictException : DomainException
{
    public ConflictException(string message) : base(message)
    {
    }
}

public sealed class BusinessRuleException : DomainException
{
    public BusinessRuleException(string message) : base(message)
    {
    }
}

public sealed class AuthenticationFailedException : DomainException
{
    public AuthenticationFailedException(string message = "Invalid username or password.") : base(message)
    {
    }
}

public sealed class ForbiddenException : DomainException
{
    public ForbiddenException(string message = "You do not have permission to perform this action.") : base(message)
    {
    }
}

public sealed class PayloadTooLargeException : DomainException
{
    public PayloadTooLargeException(string message) : base(message)
    {
    }
}

public sealed class UnsupportedFileTypeException : DomainException
{
    public UnsupportedFileTypeException(string message) : base(message)
    {
    }
}
