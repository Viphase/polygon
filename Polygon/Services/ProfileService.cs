using Microsoft.EntityFrameworkCore;
using Polygon.Data;

namespace Polygon.Services;

public record ProfileHeader(Guid Id, string Name, bool HasAvatar, long Experience, long Vertices, bool Frozen);

public sealed class ProfileService(IDbContextFactory<AppDbContext> factory, CurrentAccountService account)
{
    public async Task<ProfileHeader?> GetHeaderAsync()
    {
        var id = await account.RequireUserIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        return await db.Profiles.Where(p => p.Id == id)
            .Select(p => new ProfileHeader(p.Id, p.DisplayName, p.Avatar != null, p.Experience, p.Vertices, p.SpendingFrozen)).SingleOrDefaultAsync();
    }

    public async Task<byte[]?> GetAvatarAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Profiles.Where(p => p.Id == id).Select(p => p.Avatar).SingleOrDefaultAsync();
    }

    public async Task SetAvatarAsync(byte[]? jpeg)
    {
        var id = await account.RequireUserIdAsync();
        if (jpeg != null && (jpeg.Length > 400_000 || jpeg is not [0xff, 0xd8, 0xff, .., 0xff, 0xd9]))
            throw new InvalidDataException();
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var rows = await db.Profiles.Where(p => p.Id == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Avatar, jpeg));
        if (rows != 1) throw new InvalidOperationException();
        db.Record(id, id, jpeg == null ? ActivityKind.AvatarRemoved : ActivityKind.AvatarChanged);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
}
