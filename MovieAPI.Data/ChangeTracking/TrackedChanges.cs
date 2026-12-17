using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using MovieAPI.Contracts.BusinessRules;
using MovieAPI.Core.Changes;
using MovieAPI.Core.Models;

namespace MovieAPI.Data.ChangeTracking;

/// <summary>Capture one save attempt. Only Data retains EF handles for keys that SQL has yet to assign.</summary>
internal sealed class TrackedChanges
{
    private readonly Dictionary<(Type Type, int Key), PropertyEntry> generated;

    public ChangeFrontier Frontier { get; }
    public bool SettingsChanged { get; }

    public TrackedChanges(ChangeTracker tracker)
    {
        var builder = new ChangeFrontierBuilder();
        foreach (var entry in tracker.Entries())
        {
            if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                builder.Capture(entry);
        }

        Frontier = builder.Build();
        SettingsChanged = builder.SettingsChanged;
        generated = builder.GeneratedKeys;
    }

    public int Resolve<T>(int key) => generated.TryGetValue((typeof(T), key), out var property)
        ? (int)property.CurrentValue! : key;

    public void ResolveGeneratedKeys(ReviewRefreshPlan plan)
    {
        if (generated.Count == 0) return;
        foreach (var key in plan.MovieIds.Where(id => id < 0).ToArray())
        {
            var id = Resolve<MovieMetadata>(key);
            if (plan.MovieIds.Remove(key)) plan.MovieIds.Add(id);
            if (plan.ProtectedMovies.Remove(key)) plan.ProtectedMovies.Add(id);
        }
    }
}
