using Polygon.Data;

namespace Polygon.Services;

// One app instance serves all open Blazor sessions. Publish only committed balances.
public sealed class ExperienceChanges
{
    public event Action<Guid, long>? Changed;

    internal void Publish(AppDbContext db)
    {
        foreach (var profile in db.Profiles.Local)
            if (db.RewardEntries.Local.Any(e => e.ProfileId == profile.Id && e.Experience != 0))
                Changed?.Invoke(profile.Id, profile.Experience);
    }
}
