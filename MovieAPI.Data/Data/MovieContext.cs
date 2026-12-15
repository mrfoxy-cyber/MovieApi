using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.Models;

namespace MovieAPI.Data;
public class MovieContext(DbContextOptions<MovieContext> options) : DbContext(options)
{
    public DbSet<MovieAPI.Core.Models.MovieMetadata> MovieMetadata { get; set; } = default!;
    public DbSet<Actor> Actor => Set<Actor>();
    internal DbSet<MovieAPI.Core.DTOs.ActorDTO> ActorView => Set<MovieAPI.Core.DTOs.ActorDTO>();
    public DbSet<Review> Review => Set<Review>();

    public DbSet<Genre> Genre => Set<Genre>();
    internal DbSet<MovieDetailsViewRow> MovieDetailsView => Set<MovieDetailsViewRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<MovieAPI.Core.DTOs.ActorDTO>(view =>
        {
            view.HasNoKey();
            view.ToView("vw_Actor", "dbo");
        });
        modelBuilder.Entity<MovieMetadata>().ToTable("MovieMetadata");
        modelBuilder.Entity<MovieMetadata>().Property(movie => movie.Country).HasMaxLength(100);
        modelBuilder.Entity<MovieMetadata>()
            .HasMany(movie => movie.Reviews)
            .WithOne()
            .HasForeignKey(review => review.MovieId);

        modelBuilder.Entity<MovieDetailsViewRow>(view =>
        {
            view.HasNoKey();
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

        modelBuilder.Entity<Actor>()
            .HasOne(actor => actor.Person)
            .WithMany()
            .HasForeignKey("PersonId")
            .IsRequired();

        // SQL Server disallows a bare OUTPUT clause on tables with enabled triggers.
        modelBuilder.Entity<Review>().ToTable(table => table.UseSqlOutputClause(false));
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
                });


    }
}

