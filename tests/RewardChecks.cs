#:project ../Polygon/Polygon.csproj
#:property PublishAot=false
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Polygon.Data;
using Polygon.Data.Auth;
using Polygon.Services;
using Polygon.Services.Projects;

static void Check(bool ok, string label)
{
    if (!ok) throw new Exception(label);
}

static async Task Denied(Func<Task> operation)
{
    try { await operation(); }
    catch (UnauthorizedAccessException) { return; }
    catch (ValidationException) { return; }
    throw new Exception("Expected rejection");
}

Check(Rank.From(220) == new Rank(2,1,"Vector",120,200) && Rank.From(220).Percent == 60, "progress");
Check(Rank.From(9999).Level == 9 && Rank.From(12000).Percent == 100, "Apex");
Check(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NEON_DATABASE_URL")) &&
    !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PGPASSWORD")), "Isolation required");
static string Target(string name)
{
    var target = new Npgsql.NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ConnectionStrings__Polygon" + name));
    Check(target.Host == "127.0.0.1" && target.Port == 55873 && target.Username == "polygon_test" &&
        target.Database == $"polygon_{name.ToLowerInvariant()}_dev" && target.Count == 4, "Unexpected database");
    return target.ConnectionString;
}
var main = Target("Main");
var auth = Target("Auth");
var services = new ServiceCollection();
services.AddLogging();
services.AddAuthentication().AddIdentityCookies();
services.AddDbContext<AuthDbContext>(o => o.UseNpgsql(auth).UseSnakeCaseNamingConvention());
services.AddDbContextFactory<AppDbContext>(o => o.UseNpgsql(main).UseSnakeCaseNamingConvention());
services.AddIdentityCore<ApplicationUser>().AddRoles<IdentityRole<Guid>>().AddEntityFrameworkStores<AuthDbContext>().AddSignInManager();
var state = new Session();
services.AddSingleton<AuthenticationStateProvider>(state);
services.AddScoped<CurrentAccountService>();
services.AddScoped<AdminService>();
services.AddSingleton<ExperienceChanges>();
services.AddScoped<RewardService>();
services.AddScoped<TeamService>();
services.AddSingleton<SupportRewards>();
services.AddScoped<ProjectService>();
services.AddScoped<ProjectCreationService>();
await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();
var sp = scope.ServiceProvider;
var db = sp.GetRequiredService<AppDbContext>();
var identity = sp.GetRequiredService<AuthDbContext>();
Check(!(await db.Database.GetAppliedMigrationsAsync()).Any() &&
    !(await identity.Database.GetAppliedMigrationsAsync()).Any(), "Use fresh temporary databases");
await db.Database.MigrateAsync("20261222211604_ProjectCollaboration");
var previousOwner = Guid.NewGuid();
var previousProject = Guid.NewGuid();
var previousReply = Guid.NewGuid();
await db.Database.ExecuteSqlInterpolatedAsync($"""
    INSERT INTO profiles(id,display_name,avatar) VALUES({previousOwner},'Existing',decode('ffd8ffd9','hex'));
    INSERT INTO projects(id,owner_id,title,description,stage,created_at,updated_at,is_hidden,help_id,trailer_url)
        VALUES({previousProject},{previousOwner},'Earlier','Test','Idea',now(),now(),true,{previousProject},'https://example.org/movie');
    INSERT INTO project_interests(project_id,profile_id,supported,following)
        VALUES({previousProject},{previousOwner},true,true);
    INSERT INTO feedback(id,project_id,author_id,body,created_at,is_hidden,help_id,help_topic)
        VALUES({previousReply},{previousProject},{previousOwner},'Answer',now(),true,{previousProject},'Topic');
    INSERT INTO project_updates(id,project_id,author_id,body,created_at,stage,feedback_id,headline)
        VALUES(gen_random_uuid(),{previousProject},{previousOwner},'Post',now(),'Idea',{previousReply},'Title');
    """);
await db.Database.MigrateAsync();
Check(await db.Profiles.AnyAsync(p => p.Id == previousOwner && p.Experience == 0 && p.Vertices == 0 &&
    p.Avatar != null && p.Avatar.Length == 4), "profile migration");
Check(await db.Projects.AnyAsync(p => p.Id == previousProject && p.OwnerId == previousOwner && p.IsHidden &&
    p.HelpId == previousProject && p.TrailerUrl == "https://example.org/movie"), "project migration");
Check(await db.Interests.AnyAsync(i => i.ProjectId == previousProject && i.Supported && i.SupportedAt != null &&
    i.Following && i.ProfileId == previousOwner), "interest migration");
Check(await db.Feedbacks.AnyAsync(f => f.Id == previousReply && f.IsHidden && f.HelpTopic == "Topic") &&
    await db.Updates.AnyAsync(u => u.FeedbackId == previousReply && u.Headline == "Title"), "blog migration");
await identity.Database.MigrateAsync();
await AuthRoleSeeder.SeedAsync(provider);
var manager = sp.GetRequiredService<UserManager<ApplicationUser>>();
var sign = sp.GetRequiredService<SignInManager<ApplicationUser>>();
async Task<ApplicationUser> Create(string name)
{
    var u = new ApplicationUser { UserName = name, EmailConfirmed = true };
    Check((await manager.CreateAsync(u)).Succeeded, "create");
    db.Profiles.Add(new Profile { Id = u.Id, DisplayName = name });
    await db.SaveChangesAsync();
    return u;
}
var admin = await Create("admin");
var owner = await Create("owner");
var helper = await Create("helper");
var member = await Create("member");
Check((await manager.AddToRoleAsync(admin, "Administrator")).Succeeded, "role");
var rewards = sp.GetRequiredService<RewardService>();
var projects = sp.GetRequiredService<ProjectService>();
var balances = new Dictionary<Guid, long>();
sp.GetRequiredService<ExperienceChanges>().Changed += (user, value) => balances[user] = value;
state.User = await sign.CreateUserPrincipalAsync(owner);
var result = await sp.GetRequiredService<ProjectCreationService>().CreateAsync(new() {
    Title = "Проверка проекта", Description = "Проверяем систему наград на тестовом проекте с командой из двух человек" });
Check(result.Succeeded, "project");
var id = result.ProjectId!.Value;
Check(await projects.GetProjectAsync(id) == null && !await db.RewardEntries.AnyAsync(), "moderation");
await Denied(() => rewards.ModerateAsync(id,true,""));
state.User = await sign.CreateUserPrincipalAsync(admin);
await rewards.ModerateAsync(id,true,"");
await Denied(() => rewards.ModerateAsync(id,true,""));
Check(balances.GetValueOrDefault(owner.Id) == 100, "notify open profile menus");
Check(await db.RewardEntries.CountAsync(e => e.ProfileId == owner.Id && e.Experience == 100 && e.Vertices == 50) == 1,"publication");
state.User = await sign.CreateUserPrincipalAsync(owner);
db.ProjectMembers.Add(new ProjectMember { ProjectId = id, ProfileId = member.Id, TeamRole = "Member" });
await db.SaveChangesAsync();
await Denied(() => projects.SetInterestAsync(id, following: true));
state.User = await sign.CreateUserPrincipalAsync(member);
await Denied(() => projects.SetInterestAsync(id, following: true));
state.User = await sign.CreateUserPrincipalAsync(helper);
await projects.SetInterestAsync(id, following: true);
Check((await projects.GetProjectAsync(id))!.Project.Following, "external subscription");
await projects.SetInterestAsync(id, following: true);
Check(await db.ContentEvents.CountAsync(e => e.Action == "Followed" && e.ProjectId == id) == 1, "idempotent subscription event");
await projects.SetInterestAsync(id, following: false);
state.User = await sign.CreateUserPrincipalAsync(admin);
var moderation = sp.GetRequiredService<AdminService>();
await moderation.ChangeContentAsync(id, AdminAction.HideProject);
var hidden = (await moderation.HistoryAsync(0)).First(r => r.Entry.TargetId == id);
Check(hidden.Undo == AdminAction.RestoreProject, "undo available");
await moderation.ChangeContentAsync(id, hidden.Undo!.Value, hidden.Entry.Id);
await moderation.ChangeContentAsync(id, AdminAction.HideProject);
try
{
    await moderation.ChangeContentAsync(id, hidden.Undo.Value, hidden.Entry.Id);
    throw new Exception("Stale action accepted");
}
catch (ContentChangedException) { }
await moderation.ChangeContentAsync(id, AdminAction.RestoreProject);
state.User = await sign.CreateUserPrincipalAsync(owner);
await projects.PublishAsync(id, "Первая версия", ProjectStage.Completed, null, Guid.NewGuid());
await projects.PublishAsync(id, "Продолжаем", ProjectStage.InProgress, null, Guid.NewGuid());
await projects.PublishAsync(id, "Вторая версия", ProjectStage.Completed, null, Guid.NewGuid());
var completion = await db.RewardClaims.AsNoTracking().SingleAsync(c => c.Kind == RewardKind.Completion);
await Denied(() => rewards.ReviewAsync(completion.Id,true,"Проверено"));
await Denied(() => rewards.ReportAsync(null,0,0,null,null,null,null));
await projects.AddTaskAsync(id, new() { Title = "Дизайн", AssigneeId = member.Id, Deadline = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)) });
var task = await db.Tasks.AsNoTracking().SingleAsync();
state.User = await sign.CreateUserPrincipalAsync(member);
await projects.SetTaskStageAsync(id,task.Id,WorkStage.Submitted);
await Denied(() => projects.SetTaskStageAsync(id,task.Id,WorkStage.Completed));
Check(!await db.RewardEntries.AnyAsync(e => e.Kind == RewardKind.Task),"self confirmation");
await projects.SetTaskStageAsync(id,task.Id,WorkStage.InProgress);
await projects.SetTaskStageAsync(id,task.Id,WorkStage.Submitted);
state.User = await sign.CreateUserPrincipalAsync(helper);
var comment = Guid.NewGuid();
await projects.CommentAsync(id,"Нашёл ошибку",comment);
await Denied(() => rewards.MarkAsync(comment,RewardKind.Bug));
await projects.SetInterestAsync(id,true);
await projects.SetInterestAsync(id,following:true);
Check(await db.Interests.AnyAsync(i => i.SupportedAt != null && i.Following && i.Supported),"interest");
state.User = await sign.CreateUserPrincipalAsync(owner);
await projects.SetTaskStageAsync(id,task.Id,WorkStage.Completed);
await Task.WhenAll(rewards.MarkAsync(comment,RewardKind.Bug),rewards.MarkAsync(comment,RewardKind.Feedback));
Check(await db.RewardEntries.CountAsync(e => e.ProfileId == helper.Id) == 1,"duplicate feedback");
Check((await projects.GetProjectAsync(id))!.Comments.Single().Mark != null,"mark");
Check((await projects.GetPublicProfileAsync(helper.Id))!.Vertices == null, "privacy");
state.User = await sign.CreateUserPrincipalAsync(admin);
await rewards.ReviewAsync(completion.Id,true,"Проверено");
await Denied(() => rewards.ReviewAsync(completion.Id,true,"Повтор"));
Check(await db.RewardEntries.CountAsync(e => e.ClaimId == completion.Id && e.Experience == 200 && e.Vertices == 100) == 2,"team");
foreach (var claim in await db.RewardClaims.Where(c => c.Status == RewardStatus.Pending).ToListAsync())
    await rewards.ReviewAsync(claim.Id,true,"Принято");
Check(await db.RewardEntries.CountAsync(e => e.Kind == RewardKind.Update) == 1, "update limit");
await rewards.AdjustAsync(admin.Id,Guid.NewGuid(),0,10,"Самому");
Check(await db.RewardEntries.AnyAsync(e => e.ActorId == admin.Id && e.ProfileId == admin.Id && e.Vertices == 10),"admin self adjustment");
await Denied(() => rewards.AdjustAsync(owner.Id,Guid.NewGuid(),0,-999,"Долг"));
var op = Guid.NewGuid();
await Task.WhenAll(Enumerable.Range(0,3).Select(_ => rewards.AdjustAsync(owner.Id,op,100,50,"Поправка")));
var change = (await moderation.HistoryAsync(0)).Single(r => r.Entry.Id == op);
Check(change.RewardUndo == RewardKind.Reversal, "journal links the adjustment");
await rewards.AdjustAsync(owner.Id,Guid.NewGuid(),0,0,"Отмена",change.RewardUndo!.Value,op);
Check((await moderation.HistoryAsync(0)).Single(r => r.Entry.Id == op).RewardUndo == null, "no duplicate reversal");
await Denied(() => rewards.AdjustAsync(owner.Id,Guid.NewGuid(),0,0,"Повтор",RewardKind.Reversal,op));
await rewards.AdjustAsync(owner.Id,Guid.NewGuid(),0,0,"Проверка",RewardKind.Freeze);
var report = await rewards.ReportAsync(owner.Id,RewardStatus.Granted,0,null,null,null,null);
Check(report.Balance is { Experience:320, Vertices:155, Frozen:true }, "balance");
Check(await db.RewardEntries.Where(e => e.ProfileId == member.Id).SumAsync(e => e.Experience) == 230,"member");
var freeze = (await moderation.HistoryAsync(0)).First(r => r.Entry.Action == "Freeze");
Check(freeze.RewardUndo == RewardKind.Unfreeze, "unfreeze from journal");
await rewards.AdjustAsync(owner.Id,Guid.NewGuid(),0,0,"Отмена",RewardKind.Unfreeze,freeze.Entry.Id);
await rewards.AdjustAsync(owner.Id,Guid.NewGuid(),0,0,"Повтор",RewardKind.Freeze);
await Denied(() => rewards.AdjustAsync(owner.Id,Guid.NewGuid(),0,0,"Устарело",RewardKind.Unfreeze,freeze.Entry.Id));
var worker = sp.GetRequiredService<SupportRewards>();
for (int i = 0; i < 5; i++)
{
    var supporter = await Create("support" + i);
    db.Interests.Add(new ProjectInterest { ProjectId = id, ProfileId = supporter.Id, Supported = true,
        SupportedAt = DateTime.UtcNow.AddDays(-2) });
}
await db.SaveChangesAsync();
await worker.ProcessAsync(default);
Check(!await db.RewardClaims.AnyAsync(c => c.Kind == RewardKind.Support5), "young account");
await db.Profiles.ExecuteUpdateAsync(s => s.SetProperty(p => p.RegisteredAt, DateTime.UtcNow.AddDays(-5)));
await worker.ProcessAsync(default);
await worker.ProcessAsync(default);
Check(await db.RewardEntries.Where(e => e.Kind == RewardKind.Support5).SumAsync(e => e.Vertices) == 10, "support limit");
Check(await db.RewardEntries.CountAsync(e => e.Kind == RewardKind.Support5) == 2, "support recipients");
Console.WriteLine("PASS support aging, distribution and idempotence");
var teams = sp.GetRequiredService<TeamService>();
var team = await teams.CreateAsync("Studio");
await teams.InviteAsync(team, "member");
state.User = await sign.CreateUserPrincipalAsync(member);
await teams.RespondAsync(team,true);
var creation = sp.GetRequiredService<ProjectCreationService>();
var draft = new CreateProjectInput { TeamId = team, Title = "Team project", Description = "Проверяем систему наград на тестовом проекте с командой из двух человек" };
var teamProject = (await creation.CreateAsync(draft)).ProjectId!.Value;
var refused = (await creation.CreateAsync(draft)).ProjectId!.Value;
state.User = await sign.CreateUserPrincipalAsync(admin);
await rewards.ModerateAsync(refused,false,"Нет результата");
Check(await projects.GetProjectAsync(refused) == null && !await db.RewardClaims.AnyAsync(c => c.ProjectId == refused && c.Kind == RewardKind.Publication),"refusal");
await rewards.ModerateAsync(teamProject,true,"");
state.User = await sign.CreateUserPrincipalAsync(member);
var job = new NewTaskInput { Title = "Test", Deadline = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)), AssigneeId = member.Id, Stage = WorkStage.Completed };
await Denied(() => projects.AddTaskAsync(teamProject,job));
job.Stage = WorkStage.InProgress;
await projects.AddTaskAsync(teamProject,job);
var jobId = (await projects.GetProjectAsync(teamProject))!.Tasks.Single().Id;
await projects.SetTaskStageAsync(teamProject,jobId,WorkStage.Submitted);
await Denied(() => projects.SetTaskStageAsync(teamProject,jobId,WorkStage.Completed));
state.User = await sign.CreateUserPrincipalAsync(admin);
await projects.SetTaskStageAsync(teamProject,jobId,WorkStage.Completed);
Check(await db.RewardClaims.AnyAsync(c => c.SourceId == jobId && c.ConfirmedBy == admin.Id),"captain");
var own = (await creation.CreateAsync(draft)).ProjectId!.Value;
await rewards.ModerateAsync(own,true,"");
await projects.PublishAsync(own,"Запись",ProjectStage.InProgress,null,Guid.NewGuid());
var ownUpdate = await db.RewardClaims.SingleAsync(c => c.ProjectId == own && c.Kind == RewardKind.Update);
await rewards.ReviewAsync(ownUpdate.Id,true,"Свой проект");
Check(await db.RewardEntries.AnyAsync(e => e.ClaimId == ownUpdate.Id && e.ProfileId == admin.Id),"own approval");
Check(ShopCatalog.Items.Count == 27 && ShopCatalog.Items.Select(x => x.Code).Distinct().Count() == 27, "catalog");
await rewards.AdjustAsync(admin.Id,Guid.NewGuid(),0,1000,"Shop tests");
var before = await rewards.GetShopAsync();
Check(ShopCatalog.LevelFrames.OrderBy(x => x.Level).Select(x => x.Rarity).SequenceEqual(
    [Rarity.Pebble, Rarity.Pebble, Rarity.Pebble, Rarity.Shard, Rarity.Shard,
     Rarity.Crystal, Rarity.Crystal, Rarity.Gem, Rarity.Gem, Rarity.Diamond]), "level rarities");
await Denied(() => rewards.BuyAsync("level-1"));
await Denied(() => rewards.EquipAsync(ShopSlot.Card,"level-1",teamProject));
await Denied(() => rewards.EquipAsync(ShopSlot.Frame,"level-10"));
await rewards.EquipAsync(ShopSlot.Frame,"level-1");
Check((await rewards.GetShopAsync()).Frame == "level-1", "earned frame");
await rewards.EquipAsync(ShopSlot.Frame,null);
await Denied(() => rewards.EquipAsync(ShopSlot.Frame, "polaris5"));
await Denied(() => rewards.BuyAsync("unknown"));
await rewards.AdjustAsync(admin.Id,Guid.NewGuid(),0,0,"Shop tests",RewardKind.Freeze);
await Denied(() => rewards.BuyAsync("polaris5"));
await rewards.AdjustAsync(admin.Id,Guid.NewGuid(),0,0,"Shop tests",RewardKind.Unfreeze);
async Task<bool> TryBuy()
{
    try { await rewards.BuyAsync("polaris5"); return true; }
    catch (ValidationException) { return false; }
}
Check((await Task.WhenAll(TryBuy(), TryBuy())).Count(ok => ok) == 1, "single debit");
var purchased = await rewards.GetShopAsync();
Check(purchased.Balance == before.Balance - 600 && purchased.Experience == before.Experience &&
      purchased.Purchases.Count == 1, "inventory and XP");
var debit = await db.RewardEntries.SingleAsync(x => x.ItemCode == "polaris5");
await Denied(() => rewards.AdjustAsync(admin.Id,Guid.NewGuid(),0,0,"Shop tests",RewardKind.Reversal,debit.Id));
await rewards.EquipAsync(ShopSlot.Frame,"polaris5");
Check((await rewards.GetShopAsync()).Frame == "polaris5", "frame");
await rewards.EquipAsync(ShopSlot.Frame,null);
await rewards.BuyAsync("card1");
await rewards.BuyAsync("tasks2");
await Denied(() => rewards.EquipAsync(ShopSlot.Card,"tasks2",teamProject));
await Denied(() => rewards.EquipAsync(ShopSlot.Card,"card1",refused));
await Denied(() => rewards.EquipAsync(ShopSlot.Card,"card1",id));
foreach (var target in new[] { teamProject, own })
    await rewards.EquipAsync(ShopSlot.Card,"card1",target);
await rewards.EquipAsync(ShopSlot.Tasks,"tasks2",teamProject);
var styled = (await projects.GetProjectAsync(teamProject))!.Project;
Check(styled.CardSkin == "card1" && styled.TaskSkin == "tasks2", "project styles");
await rewards.EquipAsync(ShopSlot.Card,null,teamProject);
state.User = await sign.CreateUserPrincipalAsync(member);
await rewards.EquipAsync(ShopSlot.Tasks,null,teamProject);
Check((await projects.GetProjectAsync(teamProject))!.Project.TaskSkin == null, "owner may remove captain skin");
state.User = await sign.CreateUserPrincipalAsync(admin);
await rewards.EquipAsync(ShopSlot.Tasks,"tasks2",teamProject);
state.User = await sign.CreateUserPrincipalAsync(helper);
await Denied(() => rewards.EquipAsync(ShopSlot.Tasks,null,teamProject));
await Denied(() => rewards.BuyAsync("crystal5"));
Check((await rewards.GetShopAsync()).Purchases.Count == 0, "private inventory");
Check((await projects.GetProjectAsync(teamProject))!.Project is { CardSkin: null, TaskSkin: "tasks2" }, "independent skins");
state.User = new ClaimsPrincipal();
await Denied(() => rewards.BuyAsync("onyx1"));
Check(await db.ContentEvents.CountAsync(e => e.Action == "Purchase") == 3, "purchase journal");
Check(await db.ContentEvents.AnyAsync(e => e.Action == "AppearanceChanged" && e.ProjectId == teamProject), "appearance journal");
Console.WriteLine("PASS shop");
state.User = await sign.CreateUserPrincipalAsync(admin);

var original = (await projects.GetProjectAsync(own))!.Updates.Single();
await projects.DeletePostAsync(own,original);
Check(await db.RewardEntries.AnyAsync(e => e.ClaimId == ownUpdate.Id), "preserve ledger");
var pendingId = Guid.NewGuid();
await projects.PublishAsync(own,"Черновая версия",ProjectStage.InProgress,null,pendingId);
var pending = (await projects.GetProjectAsync(own))!.Updates.Single();
var editable = (await projects.GetOwnedProjectAsync(own))!;
var changes = new CreateProjectInput { Title = "Новое название", Description = draft.Description,
    Website = "https://example.org", Cover = [0xff,0xd8,0xff,0xd9] };
state.User = await sign.CreateUserPrincipalAsync(member);
Check(await projects.GetOwnedProjectAsync(own) == null &&
    !(await creation.EditAsync(own,editable.UpdatedAt,changes,false)).Succeeded, "owner only");
await Denied(() => projects.DeletePostAsync(own,pending));
await Denied(() => projects.EditPostAsync(own,pending,"Чужой текст",null,null));
await Denied(() => teams.DeleteAsync(team));
state.User = await sign.CreateUserPrincipalAsync(admin);
await Denied(() => projects.EditPostAsync(own,pending,"Заголовок",null,"http://example.org"));
await projects.EditPostAsync(own,pending,"Новая версия","Новости","https://example.org");
await Denied(() => projects.DeletePostAsync(own,pending));
var revised = (await projects.GetProjectAsync(own))!.Updates.Single();
Check(revised.Id == pendingId && revised.Headline == "Новости" && revised.Body == "Новая версия", "post edit");
await projects.DeletePostAsync(own,revised);
Check(await db.RewardClaims.AnyAsync(c => c.SourceId == pendingId && c.Status == RewardStatus.Rejected)
    && !await db.Updates.AnyAsync(u => u.Id == pendingId), "withdraw pending claim");
changes.Description = "Коротко";
Check(!(await creation.EditAsync(own,editable.UpdatedAt,changes,false)).Succeeded, "description length");
changes.Description = draft.Description;
Check((await creation.EditAsync(own,editable.UpdatedAt,changes,false)).Succeeded, "project edit");
Check(!(await creation.EditAsync(own,editable.UpdatedAt,changes,true)).Succeeded, "stale project");
var saved = (await projects.GetOwnedProjectAsync(own))!;
Check(saved.HasCover && saved.Title == changes.Title && saved.Website == changes.Website &&
    saved.TeamName == "Studio" && saved.Stage == ProjectStage.InProgress, "preserve ownership and stage");
changes.Cover = null;
Check((await creation.EditAsync(own,saved.UpdatedAt,changes,true)).Succeeded &&
    !(await projects.GetOwnedProjectAsync(own))!.HasCover, "remove cover");
await teams.InviteAsync(team,"helper");
await teams.DeleteAsync(team);
await Denied(() => teams.DeleteAsync(team));
Check(!await db.TeamMembers.AnyAsync(m => m.TeamId == team) && !await db.Projects.AnyAsync(p => p.TeamId == team)
    && await db.Projects.AnyAsync(p => p.Id == refused && p.IsHidden), "remove team and invitations");
state.User = await sign.CreateUserPrincipalAsync(member);
var retained = (await projects.GetProjectAsync(teamProject))!;
Check(retained.Project.CanConfirm && retained.Tasks.Single().AssigneeId == member.Id &&
    (await projects.GetProjectAsync(own))!.Project.CanEdit, "retain assignments and project membership");
await Denied(() => moderation.HistoryAsync(0));
state.User = await sign.CreateUserPrincipalAsync(admin);
var audit = await moderation.HistoryAsync(0, 300);
var postEvents = audit.Where(r => r.Entry.TargetId == pendingId).ToArray();
Check(postEvents.Select(e => e.Entry.Action).SequenceEqual(new[] { "PostDeleted", "PostEdited", "PostAdded" })
    && postEvents.All(e => e.Entry.ActorId == admin.Id && e.Entry.ProjectId == own &&
        e.Target == changes.Title && e.Entry.Detail == null), "blog lifecycle and failed attempts");
Check(audit.Any(e => e.Entry.Action == "TeamDeleted" && e.Entry.Detail == "Studio" && e.Entry.TargetId == team)
    && audit.Count(e => e.Entry.Action == "ProjectEdited" && e.Entry.ProjectId == own) == 2
    && audit.Any(e => e.Entry.Action == "TaskStageChanged" && e.Entry.TargetId == jobId)
    && audit.Any(e => e.Entry.Action == "CommentAdded" && e.Entry.TargetId == comment)
    && audit.Any(e => e.Entry.Action == "BalanceChanged" && e.Entry.TargetId == owner.Id), "user and reward events");
var deletion = audit.Single(e => e.Entry.Action == "TeamDeleted" && e.Entry.TargetId == team);
Check(deletion.Undo == AdminAction.RestoreTeam, "can recover a dissolved team");
state.User = await sign.CreateUserPrincipalAsync(member);
await Denied(() => moderation.RestoreTeamAsync(deletion.Entry.Id));
state.User = await sign.CreateUserPrincipalAsync(admin);
await moderation.RestoreTeamAsync(deletion.Entry.Id);
Check(await db.TeamMembers.CountAsync(m => m.TeamId == team && m.Accepted) == 2 &&
    await db.TeamMembers.AnyAsync(m => m.TeamId == team && !m.Accepted && m.ProfileId == helper.Id) &&
    await db.Projects.AnyAsync(p => p.Id == own && p.TeamId == team) &&
    !await db.TeamRecoveries.AnyAsync(r => r.Id == deletion.Entry.Id), "recover team, invitations and projects");
try { await moderation.RestoreTeamAsync(deletion.Entry.Id); throw new Exception("Repeated team restore"); }
catch (ContentChangedException) { }
var oldTeamEvent = (await moderation.HistoryAsync(0, 300)).Single(e => e.Entry.Id == deletion.Entry.Id);
Check(oldTeamEvent.Undo == null && oldTeamEvent.State == "Восстановлена", "team restoration status");
Check(postEvents[0].Undo == AdminAction.UndoRevision && postEvents.Skip(1).All(e => e.Undo == null), "restore newest only");
async Task RejectStale(Guid eventId)
{
    try { await moderation.UndoRevisionAsync(eventId); throw new Exception("Stale revision accepted"); }
    catch (ContentChangedException) { }
}
state.User = await sign.CreateUserPrincipalAsync(member);
await Denied(() => moderation.UndoRevisionAsync(postEvents[0].Entry.Id));
state.User = await sign.CreateUserPrincipalAsync(admin);
await RejectStale(postEvents[1].Entry.Id);
await moderation.UndoRevisionAsync(postEvents[0].Entry.Id);
await RejectStale(postEvents[0].Entry.Id);
Check((await projects.GetProjectAsync(own))!.Updates.Single() == revised &&
    await db.RewardClaims.CountAsync(c => c.SourceId == pendingId && c.Status == RewardStatus.Pending) == 1, "restore exact post and claim");
await moderation.UndoRevisionAsync(postEvents[1].Entry.Id);
Check((await projects.GetProjectAsync(own))!.Updates.Single() == pending, "restore post text");
await moderation.UndoRevisionAsync(postEvents[2].Entry.Id);
Check(!await db.Updates.AnyAsync(u => u.Id == pendingId), "undo publication");
var edits = audit.Where(e => e.Entry.Action == "ProjectEdited" && e.Entry.ProjectId == own).ToArray();
await RejectStale(edits[1].Entry.Id);
await moderation.UndoRevisionAsync(edits[0].Entry.Id);
Check((await projects.GetOwnedProjectAsync(own))!.HasCover, "recover cover");
await moderation.UndoRevisionAsync(edits[1].Entry.Id);
Check((await projects.GetOwnedProjectAsync(own))!.Title == editable.Title, "recover original title");
var input = await moderation.ReadProjectAsync(own);
input.Title = "Административная правка";
await moderation.EditProjectAsync(own, input);
var adminEdit = (await moderation.HistoryAsync(0)).First(r => r.Entry.Action == "EditProject");
Check(adminEdit.Undo == AdminAction.UndoRevision, "admin edit available");
await moderation.UndoRevisionAsync(adminEdit.Entry.Id);
Check((await moderation.ReadProjectAsync(own)).Title == editable.Title, "undo admin edit");
async Task UndoLatest(string action, Guid target)
{
    var record = (await moderation.HistoryAsync(0, 300)).First(e => e.Entry.Action == action && e.Entry.TargetId == target);
    Check(record.Undo == AdminAction.UndoRevision, $"available {action}");
    await moderation.UndoRevisionAsync(record.Entry.Id);
}
await UndoLatest("ProjectDeclined", refused);
Check(await db.RewardClaims.AnyAsync(c => c.ProjectId == refused && c.Kind == RewardKind.Moderation &&
    c.Status == RewardStatus.Pending), "reopen moderation");
Check((await moderation.HistoryAsync(0, 300)).Any(e => e.Entry.TargetId == refused &&
    e.Undo == AdminAction.WithdrawSubmission), "withdraw pending submission");
await projects.SetTaskPriorityAsync(teamProject, jobId, TaskPriority.High);
await UndoLatest("PriorityChanged", jobId);
Check(await db.Tasks.AnyAsync(t => t.Id == jobId && t.Priority == TaskPriority.Normal), "undo priority");
await projects.SaveTrailerAsync(own, "https://example.org/demo");
await UndoLatest("TrailerChanged", own);
Check((await moderation.ReadProjectAsync(own)).TrailerUrl == editable.TrailerUrl, "undo trailer");
var emptyTeam = await teams.CreateAsync("Проверка");
await teams.InviteAsync(emptyTeam, "helper");
state.User = await sign.CreateUserPrincipalAsync(helper);
await teams.RespondAsync(emptyTeam, true);
state.User = await sign.CreateUserPrincipalAsync(admin);
await UndoLatest("InvitationAccepted", emptyTeam);
await UndoLatest("InvitationSent", helper.Id);
await UndoLatest("TeamCreated", emptyTeam);
Check(!await db.Teams.AnyAsync(t => t.Id == emptyTeam), "undo joining, invite, team");
var fresh = await Create("fresh");
var registration = new AdminEvent { TargetId = fresh.Id, ActorId = fresh.Id, Action = "AccountCreated" };
db.ContentEvents.Add(registration);
await db.SaveChangesAsync();
Check((await moderation.HistoryAsync(0)).Single(r => r.Entry.Id == registration.Id).Undo == AdminAction.DeleteAccount,
    "registration reversible");
await moderation.ChangeAccountAsync(fresh.Id, AdminAction.DeleteAccount, registration.Id);
var removed = (await moderation.HistoryAsync(0)).First(r => r.Entry.TargetId == fresh.Id);
Check(removed.Undo == AdminAction.RestoreAccount, "recover account after registration undo");
await moderation.ChangeAccountAsync(fresh.Id, AdminAction.RestoreAccount, removed.Entry.Id);
Console.WriteLine("PASS revision order, stale requests, author and admin edits, cover, blog and claim recovery");
Console.WriteLine("PASS activity journal and authorization");
Console.WriteLine("PASS edit project, blog, team removal, live balance");
Console.WriteLine("PASS migration, ranks, privacy, authorization, concurrency, limits, task, project, ledger");
sealed class Session : AuthenticationStateProvider
{
    public ClaimsPrincipal User { get; set; } = new();
    public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(User));
}
