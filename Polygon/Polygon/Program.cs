using Polygon.Data;
using Polygon.Services;
using Microsoft.EntityFrameworkCore;
using Polygon.Components;

var builder = WebApplication.CreateBuilder(args);

// Логируем SQL-запросы только при разработке.
if (builder.Environment.IsDevelopment())
{
    builder.Logging.AddFilter(
        "Microsoft.EntityFrameworkCore.Database.Command",
        LogLevel.Information);
}

// Подключение основной базы Polygon.
var connectionString = builder.Configuration
    .GetConnectionString("PolygonMain")
    ?? throw new InvalidOperationException(
        "Не задана строка подключения PolygonMain.");

// Фабрика контекстов для Blazor Interactive Server.
builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseNpgsql(connectionString)
           .UseSnakeCaseNamingConvention());

// Сервис для получения проектов.
builder.Services.AddScoped<ProjectService>();

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();


// Добавляем тестовые данные при запуске в режиме разработки
if (app.Environment.IsDevelopment())
{
    var dbFactory = app.Services
        .GetRequiredService<IDbContextFactory<AppDbContext>>();

    await DbSeeder.SeedAsync(dbFactory);
}   

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
