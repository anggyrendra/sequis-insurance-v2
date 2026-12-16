using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Sequis.Insurance.Api.Filters;

/// <summary>
/// Runs the FluentValidation validator registered for each action argument and short-circuits
/// with a 400 ProblemDetails (including an "errors" object) when validation fails.
/// </summary>
public class ValidationFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null)
            {
                continue;
            }

            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (context.HttpContext.RequestServices.GetService(validatorType) is not IValidator validator)
            {
                continue;
            }

            var validationContext = new ValidationContext<object>(argument);
            var result = await validator.ValidateAsync(validationContext, context.HttpContext.RequestAborted);

            if (result.IsValid)
            {
                continue;
            }

            var errors = result.Errors
                .GroupBy(e => Middleware.ExceptionHandlingMiddleware.ToCamelCase(
                    string.IsNullOrWhiteSpace(e.PropertyName) ? "request" : e.PropertyName))
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray());

            context.Result = Http.ProblemJsonResult.Validation(
                errors,
                context.HttpContext,
                detail: "The request payload failed validation.");
            return;
        }

        await next();
    }
}
