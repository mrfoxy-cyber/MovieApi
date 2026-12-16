using Microsoft.EntityFrameworkCore.Migrations;

namespace MovieAPI.Data.Migrations;

internal static class MigrationScripts
{
    public static void InstallScript(this MigrationBuilder builder, string script)
    {
        var resource = $"MovieAPI.Data.{script}.sql";
        using var stream = typeof(MigrationScripts).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Missing embedded SQL script {resource}.");
        using var reader = new StreamReader(stream);
        builder.Sql(reader.ReadToEnd());
    }
}
