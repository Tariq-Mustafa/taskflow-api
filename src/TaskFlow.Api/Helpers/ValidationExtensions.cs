using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;

namespace TaskFlow.Api.Helpers;

public static class ValidationExtensions
{
    public static async Task<ActionResult?> ValidateAsync<T>(
        this ControllerBase controller, IValidator<T> validator, T model)
    {
        ValidationResult result = await validator.ValidateAsync(model);

        if (result.IsValid)
        {
            return null;
        }

        foreach (var error in result.Errors)
        {
            controller.ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
        }

        return new BadRequestObjectResult(controller.ModelState);
    }
}
