using System.Security.Cryptography;
using Authentication.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MovieAPI.Tests.Configuration;

[Trait("Priority", "High")]
public class JwtSettingsTests
{
    private static IConfigurationSection Settings(int keyBytes = 32)
    {
        var config = new ConfigurationManager();
        var section = config.GetSection("JwtSettings");
        section["Issuer"] = "TestIssuer";
        section["Audience"] = "TestAudience";
        section["Secret"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(keyBytes));
        return section;
    }

    [Theory]
    [InlineData(32)]
    [InlineData(64)]
    public void AcceptsKeysOfAtLeast256Bits(int keyBytes)
    {
        var services = new ServiceCollection();
        services.AddJwtSettings(Settings(keyBytes));
        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(services).Lifetime);
    }

    [Theory]
    [InlineData("Issuer", null)]
    [InlineData("Audience", " ")]
    [InlineData("Secret", null)]
    [InlineData("Secret", "invalid-base64!")]
    public void RejectsInvalidSettingsDuringRegistration(string field, string? value)
    {
        var section = Settings();
        section[field] = value;
        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddJwtSettings(section));
        Assert.Contains($"JwtSettings:{field}", error.Message);
        if (section["Secret"] is string secret)
            Assert.DoesNotContain(secret, error.Message);
    }

    [Fact]
    public void ChecksDecodedByteCountEvenWhenBase64LooksLongEnough()
    {
        var section = Settings(31);
        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddJwtSettings(section));
        Assert.Contains("32 bytes", error.Message);
        Assert.DoesNotContain(section["Secret"]!, error.Message);
    }
}
