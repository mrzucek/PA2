using Microsoft.AspNetCore.Mvc;
using LTS.Data;

namespace LTS.Controllers;

[RequireAuth(Role = "trainer")]
public class TrainerController : BaseController
{
    public TrainerController(Db db) : base(db) { }

    public IActionResult Dashboard()
    {
        ViewBag.Upcoming = Db.QueryAll(@"SELECT s.title,s.type,sch.date,sch.startTime,sch.endTime FROM sessions s
            JOIN schedules sch ON sch.sessionId=s.id WHERE s.trainerId=? AND sch.date>=date('now')
            ORDER BY sch.date,sch.startTime LIMIT 8", UserId);
        ViewBag.RecentBookings = Db.QueryAll(@"SELECT b.status,b.paymentAmount,sch.date,s.title,
            u.firstName||' '||u.lastName AS ownerName,p.name AS petName FROM bookings b
            JOIN sessions s ON s.id=b.sessionId JOIN schedules sch ON sch.id=b.scheduleId
            JOIN users u ON u.id=b.ownerId LEFT JOIN pets p ON p.id=b.petId
            WHERE s.trainerId=? ORDER BY b.bookingDate DESC LIMIT 10", UserId);
        ViewBag.AvgRating = Db.QueryRow("SELECT COALESCE(AVG(rating),0) AS r FROM reviews WHERE trainerId=? AND isFlagged=0", UserId)!.Dbl("r");
        return View();
    }

    [HttpGet]
    public IActionResult Profile()
    {
        ViewBag.User = Db.QueryRow("SELECT id,firstName,lastName,email,phone,address FROM users WHERE id=?", UserId);
        ViewBag.Profile = Db.QueryRow("SELECT specialties,bio,profileImage FROM trainer_profiles WHERE userId=?", UserId);
        return View();
    }

    [HttpPost]
    public IActionResult Profile(string firstName, string lastName, string? phone, string? address, string? specialties, string? bio, string? profileImage)
    {
        Db.Execute("UPDATE users SET firstName=?,lastName=?,phone=?,address=? WHERE id=?", firstName.Trim(), lastName.Trim(), phone, address, UserId);
        Db.Execute("UPDATE trainer_profiles SET specialties=?,bio=?,profileImage=? WHERE userId=?", specialties, bio, profileImage, UserId);
        HttpContext.Session.SetString("firstName", firstName.Trim());
        HttpContext.Session.SetString("lastName", lastName.Trim());
        Flash("success", "Profile updated.");
        return Redirect("/trainer/profile");
    }

    public IActionResult Sessions()
    {
        ViewBag.Sessions = Db.QueryAll("SELECT * FROM sessions WHERE trainerId=? ORDER BY createdAt DESC", UserId);
        ViewBag.Packages = Db.QueryAll(@"SELECT p.*,s.title AS sessionTitle FROM packages p
            JOIN sessions s ON s.id=p.sessionId WHERE p.trainerId=? ORDER BY p.id DESC", UserId);
        return View();
    }

    [HttpPost("trainer/sessions/create")]
    public IActionResult SessionsCreate(string title, string? description, string type, string price, string? minEnrollment, string? maxCapacity, string? breedRestrictions, string? durationMinutes)
    {
        if (!double.TryParse(price, out var p) || p < 30 || string.IsNullOrEmpty(title) || string.IsNullOrEmpty(type))
        { Flash("danger", "Title/type required and price must be at least $30."); return Redirect("/trainer/sessions"); }
        bool isGroup = type == "group";
        Db.Execute(@"INSERT INTO sessions (trainerId,title,description,type,price,minEnrollment,maxCapacity,breedRestrictions,durationMinutes,status)
            VALUES (?,?,?,?,?,?,?,?,?,'active')", UserId, title.Trim(), description, type, p,
            isGroup ? (long)Math.Max(1, int.TryParse(minEnrollment, out var me) ? me : 1) : 1L,
            isGroup ? (long)Math.Max(1, int.TryParse(maxCapacity, out var mc) ? mc : 1) : 1L,
            breedRestrictions, (long)(int.TryParse(durationMinutes, out var dm) ? dm : 60));
        Flash("success", "Session created.");
        return Redirect("/trainer/sessions");
    }

    [HttpPost("trainer/packages/create")]
    public IActionResult PackagesCreate(long sessionId, string name, string? description, string sessionsIncluded, string discountPercent)
    {
        var session = Db.QueryRow("SELECT * FROM sessions WHERE id=? AND trainerId=?", sessionId, UserId);
        if (session == null) { Flash("danger", "Invalid session for package."); return Redirect("/trainer/sessions"); }
        int count = Math.Max(2, int.TryParse(sessionsIncluded, out var si) ? si : 2);
        double discount = Math.Min(80, Math.Max(0, double.TryParse(discountPercent, out var dp) ? dp : 0));
        double total = Math.Round(session.Dbl("price") * count * (1 - discount / 100), 2);
        Db.Execute("INSERT INTO packages (trainerId,sessionId,name,description,sessionsIncluded,totalPrice,discountPercent) VALUES (?,?,?,?,?,?,?)",
            UserId, sessionId, name.Trim(), description, (long)count, total, discount);
        Flash("success", "Package created.");
        return Redirect("/trainer/sessions");
    }

    public IActionResult Schedule()
    {
        ViewBag.Sessions = Db.QueryAll("SELECT id,title,durationMinutes FROM sessions WHERE trainerId=? ORDER BY title", UserId);
        ViewBag.Schedules = Db.QueryAll(@"SELECT sch.*,s.title FROM schedules sch JOIN sessions s ON s.id=sch.sessionId
            WHERE s.trainerId=? ORDER BY sch.date,sch.startTime", UserId);
        return View();
    }

    [HttpPost("trainer/schedule/add")]
    public IActionResult ScheduleAdd(long sessionId, string date, string startTime, string endTime, string? dayOfWeek, string? isRecurring)
    {
        var session = Db.QueryRow("SELECT id FROM sessions WHERE id=? AND trainerId=?", sessionId, UserId);
        if (session == null) { Flash("danger", "Invalid session selection."); return Redirect("/trainer/schedule"); }
        Db.Execute("INSERT INTO schedules (sessionId,date,startTime,endTime,dayOfWeek,isRecurring) VALUES (?,?,?,?,?,?)",
            sessionId, date, startTime, endTime, dayOfWeek, string.IsNullOrEmpty(isRecurring) ? 0L : 1L);
        Flash("success", "Schedule slot added.");
        return Redirect("/trainer/schedule");
    }

    [HttpPost("trainer/schedule/{id}/update")]
    public IActionResult ScheduleUpdate(long id, string date, string startTime, string endTime)
    {
        var row = Db.QueryRow("SELECT sch.id FROM schedules sch JOIN sessions s ON s.id=sch.sessionId WHERE sch.id=? AND s.trainerId=?", id, UserId);
        if (row == null) { Flash("danger", "Schedule row not found."); return Redirect("/trainer/schedule"); }
        Db.Execute("UPDATE schedules SET date=?,startTime=?,endTime=? WHERE id=?", date, startTime, endTime, id);
        var bookingCount = Db.QueryRow("SELECT COUNT(*) AS c FROM bookings WHERE scheduleId=?", id)!.Int("c");
        Flash(bookingCount > 0 ? "warning" : "success",
            bookingCount > 0 ? "Schedule adjusted. Existing bookings remain active and should be notified." : "Schedule updated.");
        return Redirect("/trainer/schedule");
    }

    [HttpGet("trainer/my-bookings")]
    public IActionResult MyBookings()
    {
        ViewBag.Bookings = Db.QueryAll(@"SELECT b.*,s.title,sch.date,sch.startTime,sch.endTime,
            u.firstName||' '||u.lastName AS ownerName,p.name AS petName,p.breed FROM bookings b
            JOIN sessions s ON s.id=b.sessionId JOIN schedules sch ON sch.id=b.scheduleId
            JOIN users u ON u.id=b.ownerId LEFT JOIN pets p ON p.id=b.petId
            WHERE s.trainerId=? ORDER BY sch.date DESC,sch.startTime DESC", UserId);
        return View();
    }
}
