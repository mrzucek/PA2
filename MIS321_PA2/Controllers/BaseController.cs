using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using LTS.Data;

namespace LTS.Controllers;

public class BaseController : Controller
{
    protected readonly Db Db;
    public BaseController(Db db) => Db = db;

    protected void Flash(string type, string message)
    {
        HttpContext.Session.SetString("flash", message);
        HttpContext.Session.SetString("flashType", type);
    }

    protected long UserId => long.Parse(HttpContext.Session.GetString("userId") ?? "0");
    protected string? UserRole => HttpContext.Session.GetString("role");
    protected bool IsLoggedIn => HttpContext.Session.GetString("userId") != null;

    protected void SetUser(long id, string firstName, string lastName, string email, string role)
    {
        HttpContext.Session.SetString("userId", id.ToString());
        HttpContext.Session.SetString("firstName", firstName);
        HttpContext.Session.SetString("lastName", lastName);
        HttpContext.Session.SetString("email", email);
        HttpContext.Session.SetString("role", role);
    }

    protected List<Dictionary<string, object?>> GetAds(string placement)
        => Db.QueryAll("SELECT * FROM ads WHERE isActive=1 AND placement=? LIMIT 3", placement);

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        ViewBag.CurrentUser = HttpContext.Items["CurrentUser"] as Dictionary<string, string>;
        ViewBag.Flash = HttpContext.Items["Flash"] as string;
        ViewBag.FlashType = HttpContext.Items["FlashType"] as string;
        base.OnActionExecuting(context);
    }
}

public class RequireAuthAttribute : ActionFilterAttribute
{
    public string? Role { get; set; }
    public override void OnActionExecuting(ActionExecutingContext ctx)
    {
        var session = ctx.HttpContext.Session;
        if (session.GetString("userId") == null)
        {
            session.SetString("flash", "Please log in first.");
            session.SetString("flashType", "warning");
            ctx.Result = new RedirectResult("/auth/login");
            return;
        }
        if (Role != null && session.GetString("role") != Role)
        {
            session.SetString("flash", "You do not have access to that page.");
            session.SetString("flashType", "danger");
            ctx.Result = new RedirectResult("/");
            return;
        }
        base.OnActionExecuting(ctx);
    }
}
