using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.Models;

namespace MovieAPI.Data;
public class MovieContext(DbContextOptions<MovieContext> options) : DbContext(options)
{
    public DbSet<MovieAPI.Core.Models.Movie> Movie { get; set; } = default!;
    public DbSet<Actor> Actor => Set<Actor>();
    public DbSet<Review> Review => Set<Review>();

    public DbSet<Genre> Genre => Set<Genre>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Movie>()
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

        modelBuilder.Entity<Budget>()
            .ToTable(table => table.HasCheckConstraint("CK_Budget_Amount_NonNegative", "[Amount] >= 0"));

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
            .WithMany()
            .HasForeignKey(details => details.BudgetId);

        modelBuilder.Entity<Movie>()
            .HasOne(movie => movie.Details)
            .WithOne()
            .HasForeignKey<MovieDetails>(details => details.MovieId);   

        modelBuilder.Entity<Movie>()
            .HasMany(movie => movie.Actors)
            .WithMany(actor => actor.Movies)
            .UsingEntity<Dictionary<string, object>>(
                "MovieActor",
                j => j.HasOne<Actor>().WithMany().HasForeignKey("ActorId").OnDelete(DeleteBehavior.Restrict),
                j => j.HasOne<Movie>().WithMany().HasForeignKey("MovieId"),
                j =>
                {
                    j.HasKey("MovieId", "ActorId");
                });


    }
}

