# Database migrations

Use this guide to set up a local database or ship a schema, procedure or trigger change.
A response rename or a change to a C# rule normally needs only a rebuild.
Changing a configured value in `dbo.BusinessRuleSettings` is a data update.

## Apply existing migrations

Start here for a fresh checkout. Check `ConnectionStrings:MovieContext` in the
[API configuration](MovieAPI/appsettings.json) and any environment overrides.
Choose a development database. The API seeds sample data in Development and
expects the schema and procedures to be installed before startup.

In Visual Studio, open [MovieAPI.slnx](MovieAPI/MovieAPI.slnx), save your changes and
build the solution. Open **Tools > NuGet Package Manager > Package Manager Console**.
List migrations, then apply pending ones through the latest version.

```powershell
Get-Migration -Project MovieAPI.Data -StartupProject MovieAPI.Exercise5 -Context MovieContext
Update-Database -Project MovieAPI.Data -StartupProject MovieAPI.Exercise5 -Context MovieContext
```

Alternatively, with `dotnet ef` available, run this from the repository root.

```powershell
dotnet ef database update --project MovieAPI.Data --startup-project MovieAPI/MovieAPI.Exercise5.csproj --context MovieContext
```

Use one method. A named target selects a specific version. Selecting an older
migration can roll back later changes and remove data. Leave the target out for routine updates.

## Add a migration

1. Edit the model or mapping, save and build. In Package Manager Console, replace
   `MyChangeName` with a descriptive name.

   ```powershell
   Add-Migration MyChangeName -Project MovieAPI.Data -StartupProject MovieAPI.Exercise5 -Context MovieContext
   ```

2. Inspect `Up()`, `Down()` and the snapshot in [Migrations](MovieAPI.Data/Migrations).
   Check for unintended drops, data loss, changes to constraints and assumptions
   about existing rows. Generating files leaves the database unchanged.
3. For custom SQL, include the installation and rollback steps described below.
4. [Apply the migration](#apply-existing-migrations) to a development database.
   Check both a clean install and the upgrade from the previous version when changing existing data.

## Change a stored procedure or trigger

[MovieAPI.Data.csproj](MovieAPI.Data/MovieAPI.Data.csproj) embeds the [SQL files](MovieAPI.Data/Sql).
[MigrationScripts.InstallScript](MovieAPI.Data/Migrations/MigrationScripts.cs) reads
the named resource and adds its SQL to the migration. Editing a script and rebuilding
does not rerun an already applied migration.

For example, [MoveReviewPolicyToUnitOfWork](MovieAPI.Data/Migrations/20261216131431_MoveReviewPolicyToUnitOfWork.cs)
replaces the review triggers, installs the procedures and two remaining triggers,
then refreshes existing movies once. Its `Up()` includes this call.

```csharp
migrationBuilder.InstallScript("Sql.Procedures.RefreshActiveReviews");
```

For a later change, keep the script referenced by the previous migration available
with its original behavior. Give the revised definition a new resource name and
install it in a new migration. A SQL-only migration may initially have empty
methods. Add the new script in `Up()` and restore the previous definition in
`Down()`. This keeps fresh installs and upgrades consistent when a procedure
signature or an earlier backfill depends on the old version.

For review changes, verify the [procedure](MovieAPI.Data/Sql/Procedures/RefreshActiveReviews.sql)
and [caller](MovieAPI.Data/Repositories/ReviewRefresh.cs) together. The input is
a JSON array of `MovieId` and `ActiveLimit` pairs. Each changed row returns `Id`,
`MovieId` and `ArchivedAtUtc`. The [service rules](MovieAPI.Services/BusinessRules/ReviewRules.cs)
calculate limits and check the result before the transaction commits.

## Verify the installation

Run these read-only checks in the target database. Expect the intended migration,
a procedure ID and one settings row.

```sql
SELECT TOP (1) MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId DESC;
SELECT OBJECT_ID(N'dbo.RefreshActiveReviews', N'P') AS ReviewProcedureId;
SELECT Id, MaxReviewsPerMovie, MaxReviewsPerOlderMovie, OlderMovieAgeThreshold,
       AutomaticReviewRefreshEnabled, ReviewRefreshIntervalMinutes
FROM dbo.BusinessRuleSettings WHERE Id = 1;
```

Run the integration suite from the repository root on Windows with LocalDB.
Each database fixture applies migrations to a separate temporary database.

```powershell
dotnet test MovieAPI.Tests --filter "Category=Integration"
```

## Troubleshooting

| Symptom | Check |
|---|---|
| Build failed | Fix the first build error and save all files. The startup project also builds the business rules guide. |
| Migration name already exists | Inspect the existing migration and its applied status before creating another. |
| Missing table or procedure at startup | Check the database selected by the API and the migration command, then list pending migrations. |
| Missing embedded SQL script | Match the resource name, path and casing under `MovieAPI.Data/Sql`. Omit the `.sql` extension in `InstallScript`. |
| Review counts lag after a direct SQL edit | See [review visibility](MovieAPI/ReadMe.md#how-review-visibility-works). A scheduled run or manual unit of work refresh reconciles the stored rows. |

[EF Core Package Manager Console reference](https://learn.microsoft.com/en-us/ef/core/cli/powershell) | [Local setup](README.md#run-locally)
