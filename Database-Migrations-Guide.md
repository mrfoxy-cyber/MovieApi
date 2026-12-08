# Database migrations: step by step

Use a migration after changing database-related entities or Fluent API configuration.
Changing only a repository, controller, or DTO normally does not need a migration.

Before starting: **Save All** (`Ctrl + Shift + S`) and make sure the solution builds.

In Visual Studio, open:

**Tools → NuGet Package Manager → Package Manager Console**

## 1. Add the migration

Replace `MyChangeName` with a new, descriptive name for your change.

```powershell
Add-Migration MyChangeName -Project MovieAPI.Data -StartupProject MovieAPI.Exercise5 -Context MovieContext
```

This creates files in `MovieAPI.Data/Migrations`. **It does not update the database yet.**

Open the new migration's `.cs` file and check that `Up()` contains the changes you intended.
For example, our delete-protection migration changes foreign keys, without deleting tables or rows.

**Already created the migration? Skip this step.**

## 2. Update the database

Use the same migration name as in step 1:

```powershell
Update-Database MyChangeName -Project MovieAPI.Data -StartupProject MovieAPI.Exercise5 -Context MovieContext
```

This applies the migration to the database configured by the API project's connection string.
Check that the command finishes successfully.

For our existing delete-protection migration, the command is:

```powershell
Update-Database ProtectGenreAndActorDeletion -Project MovieAPI.Data -StartupProject MovieAPI.Exercise5 -Context MovieContext
```

## If something fails

- **Build failed:** open **View → Error List**, fix the first build error, save, and try again.
- **Migration name already exists:** if the migration is already correct, go to step 2 using its name.
- **Unexpected table or column deletions in `Up()`:** review the migration before updating the database.

## What the project options mean

| Option | Meaning |
|---|---|
| `-Project MovieAPI.Data` | The project containing `MovieContext` and the migration files |
| `-StartupProject MovieAPI.Exercise5` | The runnable API project that supplies configuration |
| `-Context MovieContext` | The EF Core context to use |

Reference: [Microsoft's EF Core Package Manager Console documentation](https://learn.microsoft.com/en-us/ef/core/cli/powershell).
