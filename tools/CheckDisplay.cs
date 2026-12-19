#:project ../MovieApi.Blazor.Services/MovieApi.Blazor.Services.csproj

// Run from the repository root with dotnet run --file tools/CheckDisplay.cs
using MovieApi.Blazor.Services.Mapping;

Check(Display.Text("Sweden"), "Sweden");
Check(Display.Text(null), "Missing");
Check(Display.Text(""), "Missing");
Check(Display.Text(" \t "), "Missing");
Check(Display.Text(null, "No synopsis yet."), "No synopsis yet.");
Check(Display.Text("  ", "Unknown country"), "Unknown country");
Check(Display.Text("Drama", "Unknown genre"), "Drama");

Check(Display.Duration(-1), "Missing");
Check(Display.Duration(0), "Missing");
Check(Display.Duration(59), "59s");
Check(Display.Duration(60), "1m");
Check(Display.Duration(3599), "59m");
Check(Display.Duration(3600), "1h");
Check(Display.Duration(5400), "1h 30m");
Check(Display.Duration(6000), "1h 40m");

static void Check(string actual, string expected)
{
    if (actual != expected)
        throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
    Console.WriteLine($"Passed  {actual}");
}
