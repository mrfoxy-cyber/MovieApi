using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.EntityFrameworkCore;
using MovieAPI.Core.Models;
using MovieAPI.Data;
using Old = Before.Tracking.ChangeTrackerExtensions;
using Current = After.Tracking.ChangeTrackerExtensions;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Console.WriteLine($"{RuntimeInformation.FrameworkDescription} {RuntimeInformation.ProcessArchitecture}, " +
    $"FieldWrite {Unsafe.SizeOf<After.Changes.FieldWrite>()} B, RequiredText " +
    $"{Unsafe.SizeOf<Before.Changes.RequiredText>()} -> {Unsafe.SizeOf<After.Changes.RequiredText>()} B");
using var csv = new StreamWriter(args[0]);
csv.WriteLine("case,fields,iterations,round,before_ns,after_ns,before_alloc_B,after_alloc_B,before_live_B,after_live_B");

Run("Empty tracker", 0, _ => { });
Run("Title", 1, db => db.Attach(new MovieMetadata { Id = 1, Title = "Old" }).Entity.Title = "New");
Run("Birth date", 1, db => db.Attach(new Person { Id = 1, Name = "Ada", LastName = "Lee" })
    .Entity.BirthDate = new DateTime(1985, 8, 20));
foreach (var size in new[] { 20, 5000 })
    Run($"Synopsis ({size})", 1, db => db.Attach(new MovieDetails
    {
        Id = 1, MovieId = 1, BudgetId = 1, LanguageId = 1, Language = null!, Budget = null!, Synopsis = "Old"
    }).Entity.Synopsis = new string('s', size));
Run("Insert movie graph", 19, db => db.Add(new MovieMetadata
{
    Title = "Arrival", Year = 2016, Duration = 6960, GenreId = 1, Country = "US",
    Details = new MovieDetails
    {
        LanguageId = 1, Language = null!, Synopsis = "A linguist makes first contact.",
        Budget = new Budget { Amount = 1000000, CurrencyId = 1 }
    },
    AgeOverrides = [new() { CountryCode = "SE", MinimumAge = 11 }, new() { CountryCode = "EE", MinimumAge = 12 }]
}));
foreach (int count in new[] { 1, 100, 1000 })
{
    Run($"Comment edits ({count})", count, db =>
    {
        for (int i = 1; i <= count; i++)
            db.Attach(new Review { Id = i, MovieId = 1, ReviewerId = i, Rating = Rating.Good })
                .Entity.Comment = "Enjoyed this.";
    });
    Run($"Review inserts ({count})", 5 * count, db =>
    {
        for (int i = 1; i <= count; i++)
            db.Add(new Review { MovieId = 1, ReviewerId = i, Comment = "Enjoyed this.", Rating = Rating.Good });
    });
}

void Run(string name, int expected, Action<MovieContext> stage)
{
    using var db = new MovieContext(new DbContextOptionsBuilder<MovieContext>().UseSqlServer().Options);
    stage(db);
    var tracker = db.ChangeTracker;
    tracker.DetectChanges();
    object BeforeCapture() => Old.CaptureChanges(tracker).Frontier;
    object AfterCapture() => Current.CaptureChanges(tracker).Frontier;
    int fields = Current.CaptureChanges(tracker).Frontier.WrittenFields.Length;
    if (fields != expected) throw new Exception($"{name} expected {expected} field writes, got {fields}");

    // Warm up both paths and choose the same batch size for both.
    int n = 1;
    BeforeCapture();
    while (true)
    {
        var old = Batch(BeforeCapture, n);
        var current = Batch(AfterCapture, n);
        if (Math.Min(old.Ns, current.Ns) * n >= 25_000_000) break;
        n *= 2;
    }

    var pairs = new (Sample Old, Sample Current)[25];
    for (int i = 0; i < pairs.Length; i++)
    {
        if (i % 2 == 0) pairs[i] = (Batch(BeforeCapture, n), Batch(AfterCapture, n));
        else
        {
            var current = Batch(AfterCapture, n);
            pairs[i] = (Batch(BeforeCapture, n), current);
        }
    }

    int copies = Math.Clamp((int)(16_000_000 / pairs[0].Current.Bytes), 16, 4096);
    double oldLive = Median(Enumerable.Range(0, 3).Select(_ => Retained(BeforeCapture, copies)));
    double newLive = Median(Enumerable.Range(0, 3).Select(_ => Retained(AfterCapture, copies)));
    for (int i = 0; i < pairs.Length; i++)
    {
        var (a, b) = pairs[i];
        csv.WriteLine($"{name},{fields},{n},{i + 1},{a.Ns:F2},{b.Ns:F2},{a.Bytes:F2},{b.Bytes:F2},{oldLive:F2},{newLive:F2}");
    }
    csv.Flush();
    Console.WriteLine($"{name,-22} {fields,5} fields | {Median(pairs.Select(p => p.Old.Ns)) / 1000:F3} -> " +
        $"{Median(pairs.Select(p => p.Current.Ns)) / 1000:F3} us ({Median(pairs.Select(p => p.Current.Ns / p.Old.Ns - 1)):P1}) | " +
        $"alloc {Median(pairs.Select(p => p.Old.Bytes)):F0} -> {Median(pairs.Select(p => p.Current.Bytes)):F0} B | " +
        $"live {oldLive:F1} -> {newLive:F1} B");
}

static double Median(IEnumerable<double> values)
{
    var sorted = values.Order().ToArray();
    return sorted[sorted.Length / 2];
}

static Sample Batch(Func<object> capture, int n)
{
    object? last = null;
    long startBytes = GC.GetAllocatedBytesForCurrentThread();
    long start = Stopwatch.GetTimestamp();
    for (int i = 0; i < n; i++) last = capture();
    long ticks = Stopwatch.GetTimestamp() - start;
    long bytes = GC.GetAllocatedBytesForCurrentThread() - startBytes;
    GC.KeepAlive(last);
    return new(ticks * 1e9 / Stopwatch.Frequency / n, (double)bytes / n);
}

// Keep the tracker and source strings alive across both measurements. Only the
// immutable results survive the second GC. The holder array is allocated upfront.
static double Retained(Func<object> capture, int count)
{
    var held = new object[count];
    long start = LiveBytes();
    for (int i = 0; i < count; i++) held[i] = capture();
    long delta = LiveBytes() - start;
    GC.KeepAlive(held);
    GC.KeepAlive(capture);
    return (double)delta / count;
}

static long LiveBytes()
{
    GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
    var heap = GC.GetGCMemoryInfo();
    return heap.HeapSizeBytes - heap.FragmentedBytes;
}

readonly record struct Sample(double Ns, double Bytes);
