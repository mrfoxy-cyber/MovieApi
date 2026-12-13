using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using MovieAPI.Core.DTOs;
using MovieAPI.Services;
using Xunit;

namespace MovieAPI.Tests;

public class PatchServiceTests
{
    [Theory]
    [InlineData("Comedy", true)]
    [InlineData("   ", false)]
    public void FlatDtoUsesItsOwnFieldAndValidationRules(string name, bool valid)
    {
        var draft = new GenreWriteDTO { Name = "Drama" };
        var patch = new JsonPatchDocument<GenreWriteDTO>();
        patch.Replace(genre => genre.Name, name);

        var error = PatchService.Apply(patch, draft);

        if (valid)
        {
            Assert.Null(error);
            Assert.Equal(name, draft.Name);
        }
        else
        {
            Assert.NotNull(error);
            Assert.Contains(nameof(GenreWriteDTO.Name), error.MemberNames);
        }
    }
}
