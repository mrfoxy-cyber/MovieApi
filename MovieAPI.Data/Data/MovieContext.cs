using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using MovieAPI.Core.Models;

namespace MovieAPI.Data;
public class MovieContext(DbContextOptions<MovieContext> options) : DbContext(options)
{
    // A service must not flush or discard unsaved changes staged directly by its caller.
    internal MovieContext CreateWriteScope() => new(options);

    public DbSet<MovieAPI.Core.Models.MovieMetadata> MovieMetadata { get; set; } = default!;
    public DbSet<Actor> Actor => Set<Actor>();
    internal DbSet<MovieAPI.Contracts.DTOs.ActorDTO> ActorView => Set<MovieAPI.Contracts.DTOs.ActorDTO>();
    public DbSet<Review> Review => Set<Review>();
    internal IQueryable<Review> ActiveReviews => Review.Where(r => r.ArchivedAtUtc == null);

    public DbSet<Genre> Genre => Set<Genre>();
    internal DbSet<MovieDetailsViewRow> MovieDetailsView => Set<MovieDetailsViewRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<BusinessRuleSettings>(settings =>
        {
            settings.Property(s => s.Id).ValueGeneratedNever();
            settings.Property(s => s.MaxReviewsPerOlderMovie).HasDefaultValue(5);
            settings.Property(s => s.OlderMovieAgeThreshold).HasDefaultValue(20);
            settings.Property(s => s.ReviewRefreshIntervalMinutes)
                .HasDefaultValue(BusinessRuleSettings.DefaultReviewRefreshIntervalMinutes);
            settings.Property(s => s.AutomaticReviewRefreshEnabled).HasDefaultValue(true);
            settings.Property(s => s.MinMovieBudget).HasColumnType("decimal(18,4)");
            settings.Property(s => s.MaxDocumentaryBudget).HasColumnType("decimal(18,4)");
            settings.ToTable("BusinessRuleSettings", table =>
            {
                // Keep one current row for the validator and triggers. SQL Server archives prior versions.
                table.IsTemporal(history =>
                {
                    history.HasPeriodStart("ValidFromUtc");
                    history.HasPeriodEnd("ValidToUtc");
                    history.UseHistoryTable("BusinessRuleSettingsHistory");
                });
                table.UseSqlOutputClause(false);
                table.HasCheckConstraint("CK_BusinessRuleSettings_SingleRow", "[Id] = 1");
                table.HasCheckConstraint("CK_BusinessRuleSettings_ReviewRefresh",
                    "[OlderMovieAgeThreshold] >= 0 AND [ReviewRefreshIntervalMinutes] > 0");
                table.HasCheckConstraint("CK_BusinessRuleSettings_Counts",
                    "[MaxReviewsPerMovie] > 0 AND [MaxReviewsPerOlderMovie] > 0 AND [MaxActorsPerDocumentary] > 0");
                table.HasCheckConstraint("CK_BusinessRuleSettings_Budgets",
                    "[MinMovieBudget] >= 0 AND [MaxDocumentaryBudget] >= [MinMovieBudget]");
            });
        });

        modelBuilder.Entity<Actor>().Ignore(actor => actor.DisplayName);
        modelBuilder.Entity<MovieAPI.Contracts.DTOs.ActorDTO>(view =>
        {
            view.HasNoKey();
            view.ToView("vw_Actor", "dbo");
        });
        modelBuilder.Entity<MovieMetadata>().ToTable("MovieMetadata");
        // BR-001 start
        // BR-001 notes: The index uses the same case-insensitive comparison as the title lookup.
        modelBuilder.Entity<MovieMetadata>(movie =>
        {
            movie.Property(m => m.Title).HasMaxLength(MovieAPI.Core.Models.MovieMetadata.MaxTitleLength)
                .UseCollation("SQL_Latin1_General_CP1_CI_AS");
            movie.HasIndex(m => m.Title).IsUnique();
            // Direct SQL must supply the trimmed form that TextCleanup produces for API requests.
            var whitespace = string.Join("+", Enumerable.Range(0, char.MaxValue + 1)
                .Where(code => char.IsWhiteSpace((char)code)).Select(code => $"NCHAR({code})"));
            movie.ToTable(table => table.HasCheckConstraint("CK_MovieMetadata_Title_Trimmed",
                $"DATALENGTH([Title]) = DATALENGTH(TRIM({whitespace} FROM [Title]))"));
        });
        // BR-001 finish
        modelBuilder.Entity<MovieMetadata>().Property(movie => movie.Country)
            .HasMaxLength(MovieAPI.Core.Models.MovieMetadata.MaxCountryLength);
        modelBuilder.Entity<MovieMetadata>().Property(movie => movie.PosterPath).HasMaxLength(256);
        modelBuilder.Entity<MovieMetadata>(movie =>
        {
            // Zero is a valid explicit rating, even when the database default is higher.
            movie.Property(m => m.DefaultMinimumAge).HasDefaultValue(Core.Models.MovieMetadata.InitialMinimumAge)
                .HasSentinel(-1);
            movie.ToTable(table => table.HasCheckConstraint("CK_MovieMetadata_DefaultMinimumAge",
                $"[DefaultMinimumAge] BETWEEN 0 AND {Core.Models.MovieMetadata.MaxMinimumAge}"));
            movie.HasMany(m => m.AgeOverrides).WithOne().HasForeignKey(a => a.MovieId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<MovieAgeOverride>(rating =>
        {
            rating.Property(a => a.CountryCode).HasMaxLength(2).IsUnicode(false);
            rating.HasIndex(a => new { a.MovieId, a.CountryCode }).IsUnique();
            rating.ToTable("MovieAgeOverride", table =>
            {
                table.HasCheckConstraint("CK_MovieAgeOverride_MinimumAge",
                    $"[MinimumAge] BETWEEN 0 AND {Core.Models.MovieMetadata.MaxMinimumAge}");
                table.HasCheckConstraint("CK_MovieAgeOverride_CountryCode",
                    "[CountryCode] COLLATE Latin1_General_100_BIN2 LIKE '[A-Z][A-Z]'");
            });
        });

        modelBuilder.Entity<Person>().Property(person => person.Name).HasMaxLength(TextLimits.PersonName);
        modelBuilder.Entity<Person>().Property(person => person.LastName).HasMaxLength(TextLimits.PersonName);
        modelBuilder.Entity<Actor>().Property(actor => actor.StageName).HasMaxLength(TextLimits.StageName);
        modelBuilder.Entity<Genre>(genre =>
        {
            genre.Property(g => g.Name).HasMaxLength(TextLimits.GenreName)
                .UseCollation("Latin1_General_100_CI_AS_KS_WS");
            genre.HasIndex(g => g.Name).IsUnique();
        });
        modelBuilder.Entity<Languages>().Property(language => language.Name).HasMaxLength(TextLimits.LanguageName);
        modelBuilder.Entity<Currencies>().Property(currency => currency.Name).HasMaxLength(TextLimits.CurrencyCode);
        modelBuilder.Entity<Review>().Property(review => review.Comment).HasMaxLength(TextLimits.ReviewComment);
        // The MovieId prefix also serves reports, which include every retained rating.
        modelBuilder.Entity<Review>().HasIndex(r => new { r.MovieId, r.ArchivedAtUtc, r.CreatedAtUtc, r.Id });
        // SQL Server uses nvarchar(max) above 4,000. DATALENGTH includes trailing spaces.
        modelBuilder.Entity<MovieDetails>().Property(details => details.Synopsis).HasMaxLength(TextLimits.Synopsis);
        modelBuilder.Entity<MovieDetails>().ToTable(table => table.HasCheckConstraint(
            "CK_MovieDetails_Synopsis_Length", $"DATALENGTH([Synopsis]) <= {TextLimits.Synopsis * sizeof(char)}"));

        modelBuilder.Entity<MovieMetadata>()
            .HasMany(movie => movie.Reviews)
            .WithOne()
            .HasForeignKey(review => review.MovieId);

        modelBuilder.Entity<MovieDetailsViewRow>(view =>
        {
            // The view has exactly one row per movie. EF uses its key to group country overrides.
            view.HasKey(row => row.MovieId);
            view.ToView("Movie", "dbo");
            view.Property(row => row.BudgetAmount).HasColumnType("decimal(18,4)");
        });

        // BR-010 start
        // BR-010 notes: FK_MovieMetadata_Genre_GenreId restricts genre deletion.
        modelBuilder.Entity<MovieMetadata>()
            .HasOne(movie => movie.Genre)
            .WithMany()
            .HasForeignKey(movie => movie.GenreId)
            .OnDelete(DeleteBehavior.Restrict);
        // BR-010 finish

        modelBuilder.Entity<MovieDetails>()
            .HasOne(details => details.Language)
            .WithMany()
            .HasForeignKey(details => details.LanguageId);

        modelBuilder.Entity<Budget>()
            .Property(budget => budget.Amount)
            .HasColumnType("decimal(18,4)");

        // BR-008 start
        modelBuilder.Entity<Budget>().ToTable(table =>
            table.HasCheckConstraint("CK_Budget_Amount_NonNegative", "[Amount] >= 0"));
        // BR-008 finish

        modelBuilder.Entity<Actor>()
            .HasOne(actor => actor.Person)
            .WithMany()
            .HasForeignKey("PersonId")
            .IsRequired();

        // SQL Server disallows a bare OUTPUT clause on tables with enabled triggers.
        modelBuilder.Entity<Budget>().ToTable(table => table.UseSqlOutputClause(false));
        modelBuilder.Entity<Review>()
            .HasOne(review => review.Reviewer)
            .WithMany()
            .HasForeignKey(review => review.ReviewerId);

        // BR-007 start
        // BR-007 notes: The one-to-one mapping creates the unique index IX_MovieDetails_BudgetId.
        modelBuilder.Entity<MovieDetails>()
            .HasOne(details => details.Budget)
            .WithOne()
            .HasForeignKey<MovieDetails>(details => details.BudgetId);
        // BR-007 finish

        // BR-004 start
        // BR-004 notes: IX_MovieDetails_MovieId prevents a second details row for the same movie.
        modelBuilder.Entity<MovieMetadata>()
            .HasOne(movie => movie.Details)
            .WithOne()
            .HasForeignKey<MovieDetails>(details => details.MovieId);
        // BR-004 finish

        modelBuilder.Entity<MovieMetadata>()
            .HasMany(movie => movie.Actors)
            .WithMany(actor => actor.Movies)
            .UsingEntity<Dictionary<string, object>>(
                "MovieActor",
                // BR-009 start
                // BR-009 notes: FK_MovieActor_Actor_ActorId restricts actor deletion.
                j => j.HasOne<Actor>().WithMany().HasForeignKey("ActorId").OnDelete(DeleteBehavior.Restrict),
                // BR-009 finish
                j => j.HasOne<MovieMetadata>().WithMany().HasForeignKey("MovieId"),
                j =>
                {
                    // BR-002 start
                    // BR-002 notes: PK_MovieActor makes the movie and actor IDs unique as a pair.
                    j.HasKey("MovieId", "ActorId");
                    // BR-002 finish
                    j.IndexerProperty<DateTimeOffset?>(nameof(TimestampedEntity.CreatedAtUtc));
                });

        // Include the MovieActor join table and skip read-only views.
        foreach (var entity in modelBuilder.Model.GetEntityTypes().Where(e => e.GetViewName() is null))
        {
            var created = entity.GetProperty(nameof(TimestampedEntity.CreatedAtUtc));
            created.SetDefaultValueSql("TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')");
            created.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
            created.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        }
    }
}

