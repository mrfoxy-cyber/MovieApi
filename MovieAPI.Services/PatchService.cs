using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;

namespace MovieAPI.Services;

public static class PatchService
{
    /// <summary>Applies field replacements to a DTO copy. Discard the copy if validation fails.</summary>
    public static ValidationResult? Apply<TDto>(
        JsonPatchDocument<TDto> document,
        TDto draft,
        int fieldDepth = 1,
        string invalidOperationMessage = "Use replace with an individual field.") where TDto : class
    {
        // Check the whole document before applying any operations to the draft.
        foreach (var operation in document.Operations)
        {
            if (operation.op != "replace" || operation.path is null ||
                operation.path.Count(character => character == '/') != fieldDepth)
                return new ValidationResult(invalidOperationMessage);
        }

        // ApplyTo resolves property names and converts values using the supplied DTO type.
        string? patchError = null;
        document.ApplyTo(draft, error => patchError = error.ErrorMessage);
        if (patchError is not null) return new ValidationResult(patchError);

        return ValidateFields(draft);
    }

    internal static ValidationResult? ValidateFields(object draft)
    {
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(draft, new ValidationContext(draft), errors, validateAllProperties: true);
        return errors.FirstOrDefault();
    }
}
