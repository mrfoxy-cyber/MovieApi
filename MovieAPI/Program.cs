using Microsoft.EntityFrameworkCore;

using MovieAPI.Data;
using MovieAPI.Data.Extensions;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Data.Repositories;

using MovieAPI.Contracts.Services;
using MovieAPI.Services;

namespace MovieAPI
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            var connectionString = builder.Configuration.GetConnectionString("MovieContext") ?? throw new InvalidOperationException("Connection string 'MovieContext' not found.");

            builder.Services.AddDbContext<MovieContext>(options => options.UseSqlServer(connectionString));
            builder.Services.AddScoped<IUnitOfwork, UnitOfWork>();
            builder.Services.AddScoped<IPersonService, PersonService>();
            builder.Services.AddScoped<IActorService, ActorService>();
            builder.Services.AddScoped<IMovieService>(sp => MovieServiceInterceptor.Create(sp.GetRequiredService<IUnitOfwork>()));
            builder.Services.AddScoped<IReviewService, ReviewService>();
            builder.Services.AddScoped<IGenreService, GenreService>();
            builder.Services.AddScoped<IServiceManager, ServiceManager>();

            // Add services to the container.

            builder.Services.AddControllers(options => options.ReturnHttpNotAcceptable = true);
            // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
            builder.Services.AddOpenApi();

            var app = builder.Build();

            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi();
                app.Services.SeedData();
            }

            app.UseHttpsRedirection();

            app.UseStatusCodePages(async context =>
            {
                if (context.HttpContext.Response.StatusCode == StatusCodes.Status406NotAcceptable)
                {
                    await Results.Problem(
                        statusCode: StatusCodes.Status406NotAcceptable,
                        title: "Not Acceptable",
                        detail: "The requested response format is unavailable. Use Accept: application/json.")
                        .ExecuteAsync(context.HttpContext);
                }
            });

            app.UseAuthorization();


            app.MapControllers();

            app.Run();
        }
    }
}
