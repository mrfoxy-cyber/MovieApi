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

        modelBuilder.Entity<MovieMetadata>()
            .HasOne(movie => movie.Genre)
            .WithMany()
            .HasForeignKey(movie => movie.GenreId)
            .OnDelete(DeleteBehavior.Restrict);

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

        modelBuilder.Entity<Review>()
            .HasOne(review => review.Reviewer)
            .WithMany()
            .HasForeignKey(review => review.ReviewerId);

        modelBuilder.Entity<MovieDetails>()
            .HasOne(details => details.Budget)
            .WithOne()
            .HasForeignKey<MovieDetails>(details => details.BudgetId);

        modelBuilder.Entity<MovieMetadata>()
            .HasOne(movie => movie.Details)
            .WithOne()
            .HasForeignKey<MovieDetails>(details => details.MovieId);   

        modelBuilder.Entity<MovieMetadata>()
            .HasMany(movie => movie.Actors)
            .WithMany(actor => actor.Movies)
            .UsingEntity<Dictionary<string, object>>(
                "MovieActor",
                j => j.HasOne<Actor>().WithMany().HasForeignKey("ActorId").OnDelete(DeleteBehavior.Restrict),
                j => j.HasOne<MovieMetadata>().WithMany().HasForeignKey("MovieId"),
                j =>
                {
                    j.HasKey("MovieId", "ActorId");
                });


    }
}

