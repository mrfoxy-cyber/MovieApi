using MovieApi.Blazor.Application;
using MovieApi.Blazor.Components;
using MovieApi.Blazor.Contracts;
using MovieApi.Blazor.Presentation.Pages;
using MovieApi.Blazor.Services;
using Shared.Blazor.Application.Startup;

namespace MovieApi.Blazor
{
    public class Program
    {
        // Both routing systems need to discover pages in the Razor class library.
        internal static readonly System.Reflection.Assembly[] PageAssemblies = [typeof(Movies).Assembly];

        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.
            builder.Services.AddRazorComponents()
                .AddInteractiveServerComponents();

            builder.Services.AddHttpClient("MovieApi", client =>
            {
                client.BaseAddress = new Uri(
                    builder.Configuration["MovieApi:BaseUrl"]
                    ?? throw new InvalidOperationException(
                        "MovieApi BaseUrl is missing."));
            });

            builder.Services.AddSingleton(new StartupOptions(
                Timeout: TimeSpan.FromSeconds(15), PollInterval: TimeSpan.FromMilliseconds(500)));
            builder.Services.AddScoped<IStartupProbe, MovieApiStartupProbe>();
            builder.Services.AddScoped<StartupCoordinator>();
            builder.Services.AddScoped<IMovieService, MovieService>();
            // A circuit may visit the page more than once. Each visit gets fresh state.
            builder.Services.AddTransient<MovieCoordinator>();

            var app = builder.Build();

            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
            app.UseHttpsRedirection();

            app.UseAntiforgery();

            app.MapStaticAssets();
            app.MapRazorComponents<App>()
                .AddInteractiveServerRenderMode()
                .AddAdditionalAssemblies(PageAssemblies);

            app.Run();
        }
    }
}
