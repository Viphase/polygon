using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Polygon.Services.Projects;
using Polygon.Components;
using Polygon.Data;
using Polygon.Data.Auth;
using Polygon.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Polygon.Components.Account;

var builder = WebApplication.CreateBuilder(args);

// Логирование SQL-запросов во время разработки.
if (builder.Environment.IsDevelopment())
{
    builder.Logging.AddFilter(
        "Microsoft.EntityFrameworkCore.Database.Command",
        LogLevel.Information);
}

// ========================================
// 1. Подключение основной базы polygon_main
// ========================================

var neon = NeonConnection.Parse(builder.Configuration["NEON_DATABASE_URL"]);
var mainConnectionString = neon ?? builder.Configuration
    .GetConnectionString("PolygonMain")
    ?? throw new InvalidOperationException(
        "Не задана строка подключения PolygonMain.");

builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseNpgsql(mainConnectionString)
           .UseSnakeCaseNamingConvention());

// Существующий сервис ленты.
builder.Services.AddScoped<ProjectService>();
builder.Services.AddSingleton<ExperienceChanges>();
builder.Services.AddScoped<RewardService>();
builder.Services.AddHostedService<SupportRewards>();
builder.Services.AddScoped<TeamService>();
builder.Services.AddScoped<ProfileService>();
builder.Services.AddScoped<AdminService>();
// Сервис регистрации пользователей.
builder.Services.AddScoped<AccountRegistrationService>();
builder.Services.AddScoped<CurrentAccountService>();
builder.Services.AddScoped<ProjectCreationService>();

// ========================================
// 2. Подключение базы авторизации polygon_auth
// ========================================

var authConnectionString = neon ?? builder.Configuration
    .GetConnectionString("PolygonAuth")
    ?? throw new InvalidOperationException(
        "Не задана строка подключения PolygonAuth.");

builder.Services.AddDbContext<AuthDbContext>(options =>
    options.UseNpgsql(authConnectionString, postgres =>
    {
        if (neon is not null) postgres.MigrationsHistoryTable("__AuthMigrationsHistory");
    })
           .UseSnakeCaseNamingConvention());

// ========================================
// 3. Настройка аутентификации
// ========================================

var authentication = builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultScheme =
            IdentityConstants.ApplicationScheme;

        options.DefaultSignInScheme =
            IdentityConstants.ExternalScheme;
    });
authentication.AddIdentityCookies();
authentication.AddPolygonGoogle(builder.Configuration);

// ========================================
// 4. Настройка ASP.NET Core Identity
// ========================================


builder.Services
    .AddIdentityCore<ApplicationUser>(options =>
    {
        // Почта не обязательна.
        options.User.RequireUniqueEmail = false;

        // Стандартные допустимые символы логина.
        // Символ @ сохранён для совместимости
        // со старыми тестовыми аккаунтами.
        options.User.AllowedUserNameCharacters =
            "abcdefghijklmnopqrstuvwxyz" +
            "ABCDEFGHIJKLMNOPQRSTUVWXYZ" +
            "0123456789-._@+";

        // Подтверждение почты не требуется.
        options.SignIn.RequireConfirmedEmail = false;
        options.SignIn.RequireConfirmedAccount = true;
        options.SignIn.RequireConfirmedPhoneNumber = false;

        options.Password.RequiredLength = AccountRegistrationService.MinimumPasswordLength;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;

        // Ограничиваем попытки подбора пароля.
        options.Lockout.DefaultLockoutTimeSpan =
            TimeSpan.FromMinutes(15);

        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<AuthDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

// ========================================
// 5. Cookie и разрешения
// ========================================

builder.Services.AddScoped<IUserConfirmation<ApplicationUser>, AccountAccess>();
builder.Services.Configure<SecurityStampValidatorOptions>(options =>
    options.ValidationInterval = TimeSpan.Zero);

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/account/login";
    options.AccessDeniedPath = "/account/access-denied";

    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;

    options.SlidingExpiration = true;
});


builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(
        "ModerateContent",
        policy => policy.RequireRole(
            "Moderator",
            "Administrator"));
});

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<
    AuthenticationStateProvider,
    IdentityRevalidatingAuthenticationStateProvider>();
// ========================================
// 6. Blazor
// ========================================

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

// Explicit server console command only. Do not start HTTP or run migrations here.
if (args is ["--grant-admin", var login])
{
    await AdminGrant.RunAsync(app.Services, login);
    return;
}

if (neon is not null)
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Database.MigrateAsync();
}

// Render terminates TLS and redirects public HTTP to HTTPS at the edge.
if (app.Configuration["RENDER"] == "true")
{
    app.Use((context, next) =>
    {
        context.Request.Scheme = "https";
        return next(context);
    });
}

// Подготавливаем стандартные роли Polygon.
await AuthRoleSeeder.SeedAsync(app.Services);

// ========================================
// 7. Тестовые данные основной базы
// ========================================

#if DEBUG
if (app.Environment.IsDevelopment())
{
    var dbFactory = app.Services
        .GetRequiredService<IDbContextFactory<AppDbContext>>();

    await DbSeeder.SeedAsync(dbFactory);
}
#endif

// ========================================
// 8. HTTP middleware
// ========================================

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler(
        "/Error",
        createScopeForErrors: true);

    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute(
    "/not-found",
    createScopeForStatusCodePages: true);

app.UseHttpsRedirection();

app.UseRouting();

// Определяем текущего пользователя по cookie.
app.UseAuthentication();

// Проверяем права пользователя.
app.UseAuthorization();

// Защита форм от подделки запросов.
app.UseAntiforgery();

// ========================================
// 9. Маршруты приложения
// ========================================

app.MapGet("/health", () => Results.Ok());
app.MapStaticAssets();
app.MapPolygonGoogle();
app.MapGet("/profiles/{id:guid}/avatar", async (Guid id, ProfileService profiles, HttpContext http) =>
{
    var image = await profiles.GetAvatarAsync(id);
    http.Response.Headers.XContentTypeOptions = "nosniff";
    http.Response.Headers.CacheControl = "private, no-cache";
    if (image is null) return Results.Redirect("/images/avatar-orbit.png");
    var version = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image));
    return Results.File(image, "image/jpeg", entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{version}\""));
});

app.MapGet("/projects/{id:guid}/cover", async (Guid id, IDbContextFactory<AppDbContext> factory, HttpContext http) =>
{
    await using var db = await factory.CreateDbContextAsync();
    var cover = await db.Projects.Where(p => p.Id == id && !p.IsHidden)
        .Select(p => p.Cover).SingleOrDefaultAsync();
    http.Response.Headers.XContentTypeOptions = "nosniff";
    return cover is null ? Results.NotFound() : Results.File(cover, "image/jpeg");
});

// Безопасный выход из аккаунта Polygon.
app.MapPost(
    "/account/logout",
    async (
        HttpContext context,
        IAntiforgery antiforgery,
        SignInManager<ApplicationUser> signInManager) =>
    {
        // Проверяем защиту от подделки запроса.
        try
        {
            await antiforgery.ValidateRequestAsync(context);
        }
        catch (AntiforgeryValidationException)
        {
            return Results.BadRequest();
        }

        // Удаляем cookie текущей сессии.
        await signInManager.SignOutAsync();

        return Results.LocalRedirect("/");
    })
    .RequireAuthorization();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
