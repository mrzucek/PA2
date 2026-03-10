using LTS.Data;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o => { o.IdleTimeout = TimeSpan.FromHours(8); o.Cookie.HttpOnly = true; o.Cookie.IsEssential = true; });
builder.Services.AddHttpContextAccessor();

var dbPath = Path.Combine(builder.Environment.ContentRootPath, "lts.db");
var db = new Db(dbPath);
DbInit.Initialize(db);
DbInit.RunMinimumEnrollmentAutoCancel(db);
builder.Services.AddSingleton(db);

var app = builder.Build();
app.UseStaticFiles();
app.UseRouting();
app.UseSession();

// Middleware to set ViewBag user info
app.Use(async (ctx, next) =>
{
    var session = ctx.Session;
    await session.LoadAsync();
    ctx.Items["CurrentUser"] = session.GetString("userId") != null ? new Dictionary<string, string>
    {
        ["id"] = session.GetString("userId")!,
        ["firstName"] = session.GetString("firstName") ?? "",
        ["lastName"] = session.GetString("lastName") ?? "",
        ["email"] = session.GetString("email") ?? "",
        ["role"] = session.GetString("role") ?? ""
    } : null;
    ctx.Items["Flash"] = session.GetString("flash");
    ctx.Items["FlashType"] = session.GetString("flashType");
    session.Remove("flash");
    session.Remove("flashType");
    await next();
});

app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.MapControllerRoute("auth", "auth/{action}", new { controller = "Auth" });
app.MapControllerRoute("owner", "owner/{action}/{id?}", new { controller = "Owner" });
app.MapControllerRoute("trainer", "trainer/{action}/{id?}", new { controller = "Trainer" });
app.MapControllerRoute("admin", "admin/{action}/{id?}", new { controller = "Admin" });

app.MapGet("/", (HttpContext ctx) =>
{
    var role = ctx.Session.GetString("role");
    if (role == null) return Results.Redirect("/auth/login");
    return Results.Redirect(role switch { "owner" => "/owner/dashboard", "trainer" => "/trainer/dashboard", _ => "/admin/dashboard" });
});

app.Run("http://0.0.0.0:3000");
