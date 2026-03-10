using Microsoft.AspNetCore.Mvc;
using LTS.Data;

namespace LTS.Controllers;

public class AuthController : BaseController
{
    public AuthController(Db db) : base(db) { }

    [HttpGet] public IActionResult Login() => IsLoggedIn ? Redirect("/") : View();
    [HttpGet] public IActionResult Register() => IsLoggedIn ? Redirect("/") : View();

    [HttpPost]
    public IActionResult Register(string firstName, string lastName, string email, string password, string role, string? phone, string? address)
    {
        if (string.IsNullOrEmpty(firstName) || string.IsNullOrEmpty(lastName) || string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password) || string.IsNullOrEmpty(role))
        { Flash("danger", "All required fields must be filled."); return Redirect("/auth/register"); }
        if (role != "owner" && role != "trainer")
        { Flash("danger", "Invalid role selected."); return Redirect("/auth/register"); }

        var existing = Db.QueryRow("SELECT id FROM users WHERE email=?", email.ToLower().Trim());
        if (existing != null) { Flash("danger", "Email already in use."); return Redirect("/auth/register"); }

        var hash = PasswordHelper.Hash(password);
        var (_, userId) = Db.Execute("INSERT INTO users (firstName,lastName,email,passwordHash,phone,address,role) VALUES (?,?,?,?,?,?,?)",
            firstName.Trim(), lastName.Trim(), email.ToLower().Trim(), hash, phone, address, role);
        if (role == "trainer")
            Db.Execute("INSERT INTO trainer_profiles (userId,specialties,bio,profileImage) VALUES (?,?,?,?)", userId, "", "", "");

        Flash("success", "Registration complete. Log in now.");
        return Redirect("/auth/login");
    }

    [HttpPost]
    public IActionResult Login(string email, string password)
    {
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
        { Flash("danger", "Email and password are required."); return Redirect("/auth/login"); }

        var user = Db.QueryRow("SELECT id,firstName,lastName,email,passwordHash,role FROM users WHERE email=?", email.ToLower().Trim());
        if (user == null || !PasswordHelper.Verify(password, user.Str("passwordHash")))
        { Flash("danger", "Invalid credentials."); return Redirect("/auth/login"); }

        SetUser(user.Int("id"), user.Str("firstName"), user.Str("lastName"), user.Str("email"), user.Str("role"));
        return Redirect(user.Str("role") switch { "owner" => "/owner/dashboard", "trainer" => "/trainer/dashboard", _ => "/admin/dashboard" });
    }

    [HttpGet]
    public IActionResult Logout() { HttpContext.Session.Clear(); return Redirect("/auth/login"); }
}
