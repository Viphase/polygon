#:project ../Polygon/Polygon.csproj
#:property PublishAot=false
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Polygon.Data;
using Polygon.Data.Auth;
using Polygon.Services;
using Polygon.Services.Projects;

// Run only from admin_browser.py, against its temporary cluster.
if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NEON_DATABASE_URL")) ||
    Environment.GetEnvironmentVariable("PGUSER") != "polygon_test" ||
    string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PGPASSWORD")))
    throw new InvalidOperationException("Expected isolated test environment.");

string Connection(string key)
{
    var value = Environment.GetEnvironmentVariable("ConnectionStrings__Polygon" + key);
    if (value != $"Host=127.0.0.1;Port=55873;Username=polygon_test;Database=polygon_{key.ToLowerInvariant()}_dev")
        throw new InvalidOperationException("Unexpected target.");
    return value;
}
var main = Connection("Main");
var auth = Connection("Auth");
var services = new ServiceCollection();
services.AddLogging();
services.AddAuthentication().AddIdentityCookies();
services.AddDbContext<AuthDbContext>(o => o.UseNpgsql(auth).UseSnakeCaseNamingConvention());
services.AddDbContextFactory<AppDbContext>(o => o.UseNpgsql(main).UseSnakeCaseNamingConvention());
services.AddIdentityCore<ApplicationUser>(o => o.SignIn.RequireConfirmedAccount = true)
    .AddRoles<IdentityRole<Guid>>().AddEntityFrameworkStores<AuthDbContext>().AddSignInManager();
services.AddScoped<IUserConfirmation<ApplicationUser>, AccountAccess>();
services.AddScoped<CurrentAccountService>();
services.AddScoped<AdminService>();
services.AddSingleton<ExperienceChanges>();
services.AddScoped<RewardService>();
services.AddScoped<TeamService>();
services.AddScoped<ProjectCreationService>();
services.AddScoped<ProjectService>();
var state = new TestSession();
services.AddSingleton<AuthenticationStateProvider>(state);
await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();
var sp = scope.ServiceProvider;
var manager = sp.GetRequiredService<UserManager<ApplicationUser>>();
var signIn = sp.GetRequiredService<SignInManager<ApplicationUser>>();
var service = sp.GetRequiredService<AdminService>();
var admin = await manager.FindByNameAsync("schooladmin") ?? throw new Exception();
var student = await manager.FindByNameAsync("studenttest") ?? throw new Exception();
var principal = await signIn.CreateUserPrincipalAsync(admin);
if (!(await manager.AddLoginAsync(student, new UserLoginInfo("Google", "synthetic", "Google"))).Succeeded)
    throw new Exception("External link failed.");
state.User = await signIn.CreateUserPrincipalAsync(student);
var oldSession = state.User;
await Denied(() => service.AccountsAsync("", 0));
await Denied(() => service.ChangeAccountAsync(admin.Id, AdminAction.PurgeAccount));
await Denied(() => service.ChangeAccountAsync(admin.Id, AdminAction.Block));
await Denied(() => service.ChangeContentAsync(Guid.NewGuid(), AdminAction.HideProject));
await Denied(() => service.ChangeContentAsync(Guid.NewGuid(), AdminAction.PurgeComment));
await Denied(() => service.ChangeContentAsync(Guid.NewGuid(), AdminAction.PurgeProject));
await Denied(() => service.HistoryAsync(0));
await Denied(() => service.SummaryAsync());
if (!(await manager.AddToRoleAsync(student, "Moderator")).Succeeded) throw new Exception();
state.User = await signIn.CreateUserPrincipalAsync(student);
await Denied(() => service.RequireAdminAsync());
state.User = principal;
var visible = (await service.ContentAsync(false, 0)).Single(p => p.Title == "Other");
try
{
    await service.ChangeContentAsync(visible.Id, AdminAction.PurgeProject);
    throw new Exception("Visible project was permanently deleted.");
}
catch (InvalidOperationException) { }
await Denied(() => service.ChangeAccountAsync(admin.Id, AdminAction.Block));
await Denied(() => service.ChangeAccountAsync(admin.Id, AdminAction.DeleteAccount));

await Denied(() => service.ChangeAccountAsync(admin.Id, AdminAction.PurgeAccount));
try
{
    await service.ChangeAccountAsync(student.Id, AdminAction.PurgeAccount);
    throw new Exception("Active account was deleted.");
}
catch (ContentChangedException) { }

foreach (var action in new[] { AdminAction.Block, AdminAction.DeleteAccount })
{
    await service.ChangeAccountAsync(student.Id, action);
    await using var fresh = provider.CreateAsyncScope();
    var external = fresh.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();
    external.Context = new DefaultHttpContext { RequestServices = fresh.ServiceProvider };
    if (!(await external.ExternalLoginSignInAsync("Google", "synthetic", false)).IsNotAllowed)
        throw new Exception("External login was not rejected.");
    await service.ChangeAccountAsync(student.Id,
        action == AdminAction.Block ? AdminAction.Unblock : AdminAction.RestoreAccount);
    state.User = oldSession;
    await Denied(() => sp.GetRequiredService<CurrentAccountService>().RequireUserIdAsync());
    state.User = principal;
}
await using var db = await sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
var teams = sp.GetRequiredService<TeamService>();
var creation = sp.GetRequiredService<ProjectCreationService>();
var projects = sp.GetRequiredService<ProjectService>();
await teams.CreateAsync("Independent");
var teamId = (await teams.ListAsync()).Single(t => t.Name == "Independent").Id;
await teams.InviteAsync(teamId, "studenttest");
await Denied(() => teams.RespondAsync(teamId, true));
await using var studentScope = provider.CreateAsyncScope();
var freshManager = studentScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
var freshSignIn = studentScope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();
state.User = await freshSignIn.CreateUserPrincipalAsync((await freshManager.FindByIdAsync(student.Id.ToString()))!);
await Denied(() => teams.InviteAsync(teamId, "schooladmin"));
var input = new CreateProjectInput { TeamId = teamId, Title = "Test project",
    Description = "This is a valid description of our new team project for testing." };
if ((await creation.CreateAsync(input)).Succeeded) throw new Exception("Pending member created project.");
await teams.RespondAsync(teamId, false);
await Denied(() => teams.RespondAsync(teamId, true));
state.User = principal;
await teams.InviteAsync(teamId, "studenttest");
var studentPrincipal = await freshSignIn.CreateUserPrincipalAsync((await freshManager.FindByIdAsync(student.Id.ToString()))!);
state.User = studentPrincipal;
await teams.RespondAsync(teamId, true);
var shared = await creation.CreateAsync(input);
if (!shared.Succeeded || await db.ProjectMembers.CountAsync(m => m.ProjectId == shared.ProjectId) != 2)
    throw new Exception("Missing team member.");
input.TeamId = null;
var personal = await creation.CreateAsync(input);
if (!personal.Succeeded || await db.ProjectMembers.CountAsync(m => m.ProjectId == personal.ProjectId) != 1)
    throw new Exception("Personal project leaked.");
state.User = principal;
var reviews = sp.GetRequiredService<RewardService>();
await reviews.ModerateAsync(shared.ProjectId!.Value, true, "");
await reviews.ModerateAsync(personal.ProjectId!.Value, true, "");
await projects.PublishAsync(shared.ProjectId!.Value, "News", ProjectStage.Testing, null, Guid.NewGuid());
await Denied(() => projects.PublishAsync(personal.ProjectId!.Value, "News", ProjectStage.Testing, null, Guid.NewGuid()));
Console.WriteLine("PASS team authorization and personal isolation");
var work = new Project { OwnerId = student.Id, Title = "Shared work", Description = "Synthetic" };
db.Projects.Add(work);
db.ProjectMembers.Add(new ProjectMember { ProjectId = work.Id, ProfileId = student.Id });
db.ProjectMembers.Add(new ProjectMember { ProjectId = work.Id, ProfileId = admin.Id });
db.Tasks.Add(new ProjectTask { ProjectId = work.Id, AssigneeId = student.Id, Title = "Test", DueAt = DateTime.UtcNow.AddDays(1) });
db.Feedbacks.Add(new Feedback { ProjectId = work.Id, AuthorId = student.Id, Body = "Test" });
db.Interests.Add(new ProjectInterest { ProjectId = work.Id, ProfileId = student.Id, Following = true });
db.Reports.Add(new Report { ProjectId = work.Id, ReporterId = student.Id, Reason = "Test" });
db.Updates.Add(new ProjectUpdate { ProjectId = work.Id, AuthorId = student.Id, Body = "News" });
await db.SaveChangesAsync();
db.ChangeTracker.Clear();
await service.ChangeAccountAsync(student.Id, AdminAction.DeleteAccount);
await service.ChangeAccountAsync(student.Id, AdminAction.PurgeAccount);
var authDb = sp.GetRequiredService<AuthDbContext>();
var owner = await db.Projects.Where(p => p.Id == work.Id).Select(p => p.Owner).SingleAsync();
if (await authDb.Users.AnyAsync(u => u.Id == student.Id) ||
    await authDb.UserLogins.AnyAsync(u => u.UserId == student.Id) ||
    await authDb.UserRoles.AnyAsync(u => u.UserId == student.Id) ||
    await db.Profiles.AnyAsync(p => p.Id == student.Id) ||
    owner.DisplayName != "Удалённый пользователь" ||
    !await db.Tasks.AnyAsync(t => t.ProjectId == work.Id && t.AssigneeId == null) ||
    !await db.Feedbacks.AnyAsync(f => f.AuthorId == owner.Id) ||
    !await db.Updates.AnyAsync(u => u.AuthorId == owner.Id) ||
    !await db.Reports.AnyAsync(r => r.ReporterId == owner.Id) ||
    await db.Interests.AnyAsync(i => i.ProfileId == student.Id) ||
    await db.ProjectMembers.AnyAsync(m => m.ProfileId == student.Id) ||
    !await db.ProjectMembers.AnyAsync(m => m.ProfileId == admin.Id))
    throw new Exception("Account purge integrity failure.");
Console.WriteLine("PASS service permissions, self protection, stale sessions and external login");

static async Task Denied(Func<Task> operation)
{
    try { await operation(); }
    catch (UnauthorizedAccessException) { return; }
    throw new Exception("Expected access denial.");
}

sealed class TestSession : AuthenticationStateProvider
{
    public ClaimsPrincipal User { get; set; } = new();
    public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(User));
}
