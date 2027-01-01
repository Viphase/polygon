using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Polygon.Data;
using Polygon.Data.Auth;
using Polygon.Services.Projects;

namespace Polygon.Services;

public record TeamPerson(Guid Id, string Name, bool Accepted, long Experience = 0, string? Frame = null);
public record TeamInfo(Guid Id, string Name, Guid? OwnerId, bool IsOwner, bool Accepted, List<TeamPerson> People);

public sealed class TeamService(IDbContextFactory<AppDbContext> factory, CurrentAccountService account,
    IServiceScopeFactory scopes)
{
    public async Task<List<TeamInfo>> ListAsync()
    {
        var id = await account.RequireUserIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        return await db.TeamMembers.Where(m => m.ProfileId == id)
            .OrderBy(m => m.Accepted).ThenBy(m => m.Team.Name).ThenBy(m => m.TeamId)
            .Select(m => new TeamInfo(m.TeamId, m.Team.Name, m.Team.OwnerId, m.Team.OwnerId == id, m.Accepted,
                m.Team.Members.Where(p => p.Accepted || m.Team.OwnerId == id)
                    .OrderByDescending(p => p.ProfileId == m.Team.OwnerId).ThenBy(p => p.Profile.DisplayName)
                    .Select(p => new TeamPerson(p.ProfileId, p.Profile.DisplayName, p.Accepted, p.Profile.Experience, p.Profile.AvatarFrame)).ToList()))
            .ToListAsync();
    }

    public async Task<Guid> CreateAsync(string name)
    {
        var id = await account.RequireUserIdAsync();
        name = name.Trim();
        if (name.Length is < 2 or > 60 || !ProjectText.IsAllowed(name))
            throw new ValidationException("Проверьте название команды. Допустимо от 2 до 60 символов без ненормативной лексики.");
        await using var db = await factory.CreateDbContextAsync();
        var team = new Team { OwnerId = id, Name = name, Members = [new TeamMember { ProfileId = id, Accepted = true }] };
        db.Teams.Add(team);
        db.Remember(db.Record(id, team.Id, ActivityKind.TeamCreated, detail: name), "team", team.Id, true, profile: id);
        await db.SaveChangesAsync();
        return team.Id;
    }

    public async Task DeleteAsync(Guid teamId)
    {
        var viewer = await account.RequireUserIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockAsync(db, teamId);
        var name = await db.Teams.Where(t => t.Id == teamId && t.OwnerId == viewer)
            .Select(t => t.Name).SingleOrDefaultAsync() ?? throw new UnauthorizedAccessException();

        var members = await db.TeamMembers.Where(m => m.TeamId == teamId)
            .Select(m => new { m.ProfileId, m.Accepted }).ToListAsync();
        var deletion = Guid.NewGuid();
        db.TeamRecoveries.Add(new TeamRecovery
        {
            Id = deletion,
            Members = members.Where(m => m.Accepted).Select(m => m.ProfileId).ToArray(),
            Invitations = members.Where(m => !m.Accepted).Select(m => m.ProfileId).ToArray(),
            Projects = await db.Projects.Where(p => p.TeamId == teamId).Select(p => p.Id).ToArrayAsync()
        });

        // Project membership and task assignments survive dissolution, including pending projects.
        await db.Projects.Where(p => p.TeamId == teamId)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.TeamId, (Guid?)null));
        await db.Teams.Where(t => t.Id == teamId).ExecuteDeleteAsync();
        db.Record(viewer, teamId, ActivityKind.TeamDeleted, detail: name, eventId: deletion);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    public async Task InviteAsync(Guid teamId, string login)
    {
        var id = await account.RequireUserIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        var name = await db.Teams.Where(t => t.Id == teamId && t.OwnerId == id)
            .Select(t => t.Name).SingleOrDefaultAsync() ?? throw new UnauthorizedAccessException();

        login = login.Trim().TrimStart('@');
        if (login.Length is < 3 or > 256) throw new ValidationException("Введите логин участника.");
        await using var scope = scopes.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await manager.FindByNameAsync(login);
        if (user is not { IsDeleted: false, IsBlocked: false } || !await db.Profiles.AnyAsync(p => p.Id == user.Id))
            throw new ValidationException("Пользователь недоступен. Проверьте логин.");
        if (user.Id == id) throw new ValidationException("Вы уже в команде.");
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockAsync(db, teamId);
        var added = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO team_members (team_id, profile_id, accepted)
            SELECT id, {user.Id}, false FROM teams WHERE id = {teamId} AND owner_id = {id}
            ON CONFLICT DO NOTHING
            """);
        if (added == 0) throw new ValidationException("Пользователь уже в команде или приглашён.");
        db.Remember(db.Record(id, user.Id, ActivityKind.InvitationSent, detail: name),
            "invite", teamId, Array.Empty<Guid>(), profile: user.Id);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    // Serialize acceptance with project creation to include every accepted member exactly once.
    internal static async Task LockAsync(AppDbContext db, Guid teamId)
    {
        var locked = await db.Database.SqlQuery<Guid?>($"""
            SELECT id AS "Value" FROM teams WHERE id = {teamId} FOR UPDATE
            """).SingleOrDefaultAsync();
        if (locked is null) throw new UnauthorizedAccessException();
    }

    public async Task RespondAsync(Guid teamId, bool accept)
    {
        var id = await account.RequireUserIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockAsync(db, teamId);
        var invitation = await db.TeamMembers.Include(m => m.Team).SingleOrDefaultAsync(m => m.TeamId == teamId &&
            m.ProfileId == id && !m.Accepted) ?? throw new UnauthorizedAccessException();
        var addedProjects = accept ? await db.Projects.Where(p => p.TeamId == teamId &&
            !p.Members.Any(m => m.ProfileId == id)).Select(p => p.Id).ToArrayAsync() : [];
        db.Remember(db.Record(id, teamId, accept ? ActivityKind.InvitationAccepted : ActivityKind.InvitationDeclined,
            detail: invitation.Team.Name), "invite", teamId, addedProjects, profile: id);
        if (!accept) db.TeamMembers.Remove(invitation);
        else
        {
            invitation.Accepted = true;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO project_members (project_id, profile_id, team_role, joined_at)
                SELECT id, {id}, 'Member', now() FROM projects WHERE team_id = {teamId}
                ON CONFLICT DO NOTHING
                """);
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
}
