using System.Security.Claims;
using Asp.Versioning;
using Authentication.Authorization;
using Authentication.Configuration;
using Authentication.Login;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MovieAPI.BackgroundServices;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.Services;
using MovieAPI.Data;
using MovieAPI.Data.Extensions;
using MovieAPI.Login;
using MovieAPI.Presentation;
using MovieAPI.Presentation.Controllers;
using MovieAPI.Services;

namespace MovieAPI
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            builder.Services.AddSingleton(TimeProvider.System);
            var jwt = builder.Configuration.GetSection("JwtSettings");
            var remote = jwt["Mode"] switch
            {
                null or "Local" => false,
                "Remote" => true,
                _ => throw new InvalidOperationException("JwtSettings:Mode must be Local or Remote.")
            };
            if (remote)
                builder.Services.AddRemoteJwtValidation(jwt);
            else
            {
                builder.Services.AddJwtAuthentication(jwt);
                builder.Services.AddJwtLogin<DemoCredentialVerifier>();
                builder.Services.AddScoped<AuthenticateUser>(sp => sp.GetRequiredService<IJwtLogin>().AuthenticateAsync);
            }

            builder.Services.AddAuthorization(options =>
            {
                options.AddPolicy("HasUserId", policy => policy.RequireAuthenticatedUser()
                    .RequireClaim(ClaimTypes.NameIdentifier));
            });
            builder.Services.AddScoped<IRoleLookup, DemoRoleLookup>();
            builder.Services.AddScoped<IAuthorizationHandler, RoleAuthorizationHandler>();

            var connectionString = builder.Configuration.GetConnectionString("MovieContext") ?? throw new InvalidOperationException("Connection string 'MovieContext' not found.");

            builder.Services.AddDbContext<MovieContext>(options => options.UseSqlServer(connectionString));
            if (builder.Configuration.GetValue("ReviewRefresh:Enabled", true))
                builder.Services.AddHostedService<ReviewRefreshService>();
            builder.Services.AddMovieUnitOfWork();
            builder.Services.AddScoped<IPersonService>(sp => sp.GetRequiredService<IServiceManager>().Persons);
            builder.Services.AddScoped<IActorService>(sp => sp.GetRequiredService<IServiceManager>().Actors);
            builder.Services.AddScoped<IMovieService>(sp => sp.GetRequiredService<IServiceManager>().Movies);
            builder.Services.AddScoped<IReviewService>(sp => sp.GetRequiredService<IServiceManager>().Reviews);
            builder.Services.AddScoped<IGenreService>(sp => sp.GetRequiredService<IServiceManager>().Genres);
            builder.Services.AddScoped<IReportService>(sp => sp.GetRequiredService<IServiceManager>().Reports);
            builder.Services.AddScoped<IServiceManager>(sp => ServiceManager.Create(sp.GetRequiredService<IUnitOfwork>()));

            builder.Services.AddControllers(options =>
            {
                if (remote) options.Conventions.Add(new ExternalLoginConvention());
                options.ReturnHttpNotAcceptable = true;
                options.Filters.Add<ControllerTimingFilter>();
                options.Filters.Add(new ProducesResponseTypeAttribute(typeof(ProblemDetails), StatusCodes.Status406NotAcceptable));
            }).AddMovieJson().AddMovieWriteValidation();
            var versioning = builder.Services.AddApiVersioning(options =>
            {
                options.DefaultApiVersion = new ApiVersion(2, 0);
                options.AssumeDefaultVersionWhenUnspecified = true;
                options.ReportApiVersions = true;
                options.ApiVersionReader = new UrlSegmentApiVersionReader();
            })
            .AddMvc()
            .AddApiExplorer(options =>
            {
                options.GroupNameFormat = "'v'VVV";
                options.SubstituteApiVersionInUrl = true;
            });

            if (builder.Environment.IsDevelopment())
                versioning.AddOpenApi(MovieDocumentation.Configure);

            var app = builder.Build();

            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.MapMovieDocumentation();
                await app.Services.SeedDataAsync();
            }

            app.UseHttpsRedirection();
            // Serve posters listed in the build manifest. Rebuild after adding a poster.
            // appsettings.json disables the static asset fallback because it made POST requests
            // to missing API routes return 405 instead of 404, including login in remote mode.
            app.MapStaticAssets();

            app.UseStatusCodePages(async context =>
            {
                if (context.HttpContext.Response.StatusCode == StatusCodes.Status406NotAcceptable)
                {
                    await Results.Problem(
                        statusCode: StatusCodes.Status406NotAcceptable,
                        title: ApiMessages.NotAcceptableTitle,
                        detail: ApiMessages.ResponseFormatNotSupported)
                        .ExecuteAsync(context.HttpContext);
                }
            });

            app.UseAuthentication();
            app.UseAuthorization();

            if (remote) app.MapSigningKeyReadiness();
            // Development seeding finishes before the host listens. Check SQL without loading the catalog.
            app.MapGet("/health/ready", async (MovieContext db, CancellationToken token) =>
                await db.Database.CanConnectAsync(token)
                    ? Results.NoContent()
                    : Results.StatusCode(StatusCodes.Status503ServiceUnavailable))
                .ExcludeFromDescription();
            app.MapControllers();

            await app.RunAsync();
        }
    }
}
