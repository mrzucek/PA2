using Microsoft.AspNetCore.Mvc;
using LTS.Data;

namespace LTS.Controllers;

[RequireAuth(Role = "owner")]
public class OwnerController : BaseController
{
    public OwnerController(Db db) : base(db) { }

    public IActionResult Dashboard()
    {
        var upcoming = Db.QueryAll(@"SELECT b.id,b.status,s.title,s.type,s.price,sch.date,sch.startTime,
            u.firstName||' '||u.lastName AS trainerName FROM bookings b JOIN sessions s ON s.id=b.sessionId
            JOIN schedules sch ON sch.id=b.scheduleId JOIN users u ON u.id=s.trainerId
            WHERE b.ownerId=? AND sch.date>=date('now') ORDER BY sch.date,sch.startTime LIMIT 5", UserId);
        ViewBag.UpcomingBookings = upcoming;
        ViewBag.TotalBookings = Db.QueryRow("SELECT COUNT(*) AS c FROM bookings WHERE ownerId=?", UserId)!.Int("c");
        ViewBag.ActivePets = Db.QueryRow("SELECT COUNT(*) AS c FROM pets WHERE ownerId=?", UserId)!.Int("c");
        ViewBag.TotalSpent = Db.QueryRow("SELECT COALESCE(SUM(paymentAmount),0) AS t FROM bookings WHERE ownerId=? AND status!='canceled'", UserId)!.Dbl("t");
        ViewBag.Ads = GetAds("sidebar");
        return View();
    }

    [HttpGet("owner/my-pets")]
    public IActionResult MyPets()
    {
        ViewBag.Pets = Db.QueryAll("SELECT * FROM pets WHERE ownerId=? ORDER BY name", UserId);
        return View();
    }

    [HttpPost("owner/pets/add")]
    public IActionResult PetsAdd(string name, string breed, string? age, string? isSpayedNeutered, string? notes)
    {
        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(breed))
        { Flash("danger", "Name and breed are required."); return Redirect("/owner/my-pets"); }
        Db.Execute("INSERT INTO pets (ownerId,name,breed,age,isSpayedNeutered,notes) VALUES (?,?,?,?,?,?)",
            UserId, name.Trim(), breed.Trim(), string.IsNullOrEmpty(age) ? null : (object)long.Parse(age),
            string.IsNullOrEmpty(isSpayedNeutered) ? 0L : 1L, notes);
        Flash("success", "Pet added.");
        return Redirect("/owner/my-pets");
    }

    [HttpPost("owner/pets/{id}/update")]
    public IActionResult PetsUpdate(long id, string name, string breed, string? age, string? isSpayedNeutered)
    {
        Db.Execute("UPDATE pets SET name=?,breed=?,age=?,isSpayedNeutered=? WHERE id=? AND ownerId=?",
            name.Trim(), breed.Trim(), string.IsNullOrEmpty(age) ? null : (object)long.Parse(age),
            string.IsNullOrEmpty(isSpayedNeutered) ? 0L : 1L, id, UserId);
        Flash("success", "Pet updated.");
        return Redirect("/owner/my-pets");
    }

    [HttpPost("owner/pets/{id}/delete")]
    public IActionResult PetsDelete(long id)
    {
        Db.Execute("DELETE FROM pets WHERE id=? AND ownerId=?", id, UserId);
        Flash("success", "Pet removed.");
        return Redirect("/owner/my-pets");
    }

    public IActionResult Browse(string? breed, string? type, string? trainerId, string? minPrice, string? maxPrice, string? dayOfWeek)
    {
        var sql = @"SELECT s.*,u.firstName||' '||u.lastName AS trainerName,
            COALESCE(AVG(CASE WHEN r.isFlagged=0 THEN r.rating END),0) AS avgRating
            FROM sessions s JOIN users u ON u.id=s.trainerId LEFT JOIN reviews r ON r.trainerId=s.trainerId WHERE s.status='active'";
        var p = new List<object?>();
        if (!string.IsNullOrEmpty(type)) { sql += " AND s.type=?"; p.Add(type); }
        if (!string.IsNullOrEmpty(trainerId)) { sql += " AND s.trainerId=?"; p.Add(long.Parse(trainerId)); }
        if (!string.IsNullOrEmpty(minPrice)) { sql += " AND s.price>=?"; p.Add(double.Parse(minPrice)); }
        if (!string.IsNullOrEmpty(maxPrice)) { sql += " AND s.price<=?"; p.Add(double.Parse(maxPrice)); }
        if (!string.IsNullOrEmpty(breed)) { sql += " AND (s.breedRestrictions IS NULL OR s.breedRestrictions='' OR s.breedRestrictions LIKE ?)"; p.Add($"%{breed}%"); }
        if (!string.IsNullOrEmpty(dayOfWeek)) { sql += " AND EXISTS (SELECT 1 FROM schedules sch WHERE sch.sessionId=s.id AND sch.dayOfWeek=?)"; p.Add(dayOfWeek); }
        sql += " GROUP BY s.id ORDER BY s.createdAt DESC";

        ViewBag.Sessions = Db.QueryAll(sql, p.ToArray());
        ViewBag.Trainers = Db.QueryAll("SELECT id,firstName||' '||lastName AS name FROM users WHERE role='trainer'");
        ViewBag.Breeds = Db.QueryAll("SELECT DISTINCT breed FROM pets ORDER BY breed");
        ViewBag.Ads = GetAds("sidebar");
        ViewBag.Filters = new Dictionary<string, string?> {
            ["breed"]=breed,["type"]=type,["trainerId"]=trainerId,["minPrice"]=minPrice,["maxPrice"]=maxPrice,["dayOfWeek"]=dayOfWeek };
        return View();
    }

    public IActionResult Calendar()
    {
        ViewBag.Events = Db.QueryAll(@"SELECT sch.id,sch.date,sch.startTime,sch.endTime,sch.dayOfWeek,s.title,s.type,s.price,
            u.firstName||' '||u.lastName AS trainerName FROM schedules sch JOIN sessions s ON s.id=sch.sessionId
            JOIN users u ON u.id=s.trainerId WHERE s.status='active' ORDER BY sch.date,sch.startTime");
        return View();
    }

    [HttpGet("owner/booking/{sessionId}")]
    public IActionResult Booking(long sessionId)
    {
        var session = Db.QueryRow("SELECT s.*,u.firstName||' '||u.lastName AS trainerName FROM sessions s JOIN users u ON u.id=s.trainerId WHERE s.id=?", sessionId);
        if (session == null) return Redirect("/owner/browse");
        ViewBag.Session = session;
        ViewBag.Schedules = Db.QueryAll("SELECT * FROM schedules WHERE sessionId=? ORDER BY date,startTime", sessionId);
        ViewBag.Pets = Db.QueryAll("SELECT * FROM pets WHERE ownerId=? ORDER BY name", UserId);
        ViewBag.InlineAds = GetAds("inline");
        return View();
    }

    [HttpPost("owner/booking")]
    public IActionResult BookingPost(long sessionId, long scheduleId, long petId)
    {
        var session = Db.QueryRow("SELECT * FROM sessions WHERE id=? AND status='active'", sessionId);
        if (session == null) { Flash("danger", "Session is unavailable."); return Redirect("/owner/browse"); }

        var schedule = Db.QueryRow("SELECT * FROM schedules WHERE id=? AND sessionId=?", scheduleId, sessionId);
        if (schedule == null) { Flash("danger", "Invalid time slot."); return Redirect($"/owner/booking/{sessionId}"); }

        var pet = Db.QueryRow("SELECT * FROM pets WHERE id=? AND ownerId=?", petId, UserId);
        if (pet == null) { Flash("danger", "Please pick one of your pets."); return Redirect($"/owner/booking/{sessionId}"); }

        var restrictions = session.Str("breedRestrictions");
        if (!string.IsNullOrEmpty(restrictions))
        {
            var allowed = restrictions.Split(',').Select(x => x.Trim().ToLower()).Where(x => x.Length > 0).ToList();
            if (allowed.Count > 0 && !allowed.Contains(pet.Str("breed").ToLower()))
            { Flash("danger", $"Breed restriction: {pet.Str("breed")} is not eligible for this session."); return Redirect($"/owner/booking/{sessionId}"); }
        }

        var enrolled = Db.QueryRow("SELECT COUNT(*) AS c FROM bookings WHERE scheduleId=? AND status='confirmed'", scheduleId)!.Int("c");
        if (enrolled >= session.Int("maxCapacity"))
        { Flash("warning", "That slot is already full."); return Redirect($"/owner/booking/{sessionId}"); }

        var pay = Math.Round(session.Dbl("price"), 2);
        var comm = Math.Round(pay * 0.03, 2);
        Db.Execute("INSERT INTO bookings (ownerId,sessionId,scheduleId,petId,status,paymentAmount,commissionAmount) VALUES (?,?,?,?,?,?,?)",
            UserId, sessionId, scheduleId, petId, "confirmed", pay, comm);
        Flash("success", "Booking confirmed.");
        return Redirect("/owner/my-bookings");
    }

    public IActionResult Packages()
    {
        ViewBag.Packages = Db.QueryAll(@"SELECT p.*,s.title AS sessionTitle,u.firstName||' '||u.lastName AS trainerName
            FROM packages p JOIN sessions s ON s.id=p.sessionId JOIN users u ON u.id=p.trainerId ORDER BY p.id DESC");
        ViewBag.Purchases = Db.QueryAll(@"SELECT pp.*,p.name,p.totalPrice FROM package_purchases pp
            JOIN packages p ON p.id=pp.packageId WHERE pp.ownerId=? ORDER BY pp.purchaseDate DESC", UserId);
        return View();
    }

    [HttpPost("owner/packages/purchase")]
    public IActionResult PackagePurchase(long packageId)
    {
        var pkg = Db.QueryRow("SELECT * FROM packages WHERE id=?", packageId);
        if (pkg == null) return Redirect("/owner/packages");
        Db.Execute("INSERT INTO package_purchases (packageId,ownerId,sessionsRemaining) VALUES (?,?,?)",
            packageId, UserId, pkg.Int("sessionsIncluded"));
        Flash("success", "Package purchased successfully.");
        return Redirect("/owner/packages");
    }

    [HttpGet("owner/my-bookings")]
    public IActionResult MyBookings()
    {
        ViewBag.Bookings = Db.QueryAll(@"SELECT b.*,s.title,s.type,sch.date,sch.startTime,p.name AS petName,
            u.firstName||' '||u.lastName AS trainerName FROM bookings b JOIN sessions s ON s.id=b.sessionId
            JOIN schedules sch ON sch.id=b.scheduleId LEFT JOIN pets p ON p.id=b.petId
            JOIN users u ON u.id=s.trainerId WHERE b.ownerId=? ORDER BY sch.date DESC,sch.startTime DESC", UserId);
        return View();
    }

    [HttpPost("owner/bookings/{id}/cancel")]
    public IActionResult BookingsCancel(long id)
    {
        Db.Execute("UPDATE bookings SET status='canceled' WHERE id=? AND ownerId=?", id, UserId);
        Flash("success", "Booking canceled.");
        return Redirect("/owner/my-bookings");
    }

    [HttpGet("owner/rate-trainer")]
    public IActionResult RateTrainer()
    {
        ViewBag.CompletedBookings = Db.QueryAll(@"SELECT b.id AS bookingId,b.sessionId,s.title,s.trainerId,
            u.firstName||' '||u.lastName AS trainerName FROM bookings b JOIN sessions s ON s.id=b.sessionId
            JOIN users u ON u.id=s.trainerId WHERE b.ownerId=? AND b.status='completed' ORDER BY b.bookingDate DESC", UserId);
        return View();
    }

    [HttpPost("owner/reviews")]
    public IActionResult Reviews(long sessionId, long trainerId, int rating, string? comment)
    {
        if (rating < 1 || rating > 5) { Flash("danger", "Rating must be 1 to 5."); return Redirect("/owner/rate-trainer"); }
        var completed = Db.QueryRow("SELECT b.id FROM bookings b WHERE b.ownerId=? AND b.sessionId=? AND b.status='completed' LIMIT 1", UserId, sessionId);
        if (completed == null) { Flash("danger", "You can only rate completed sessions."); return Redirect("/owner/rate-trainer"); }
        int flagged = rating == 1 ? 1 : 0;
        Db.Execute("INSERT INTO reviews (ownerId,trainerId,sessionId,rating,comment,isFlagged,flagReason) VALUES (?,?,?,?,?,?,?)",
            UserId, trainerId, sessionId, (long)rating, comment, (long)flagged, flagged == 1 ? "Auto-flagged due to 1-star review." : null);
        Flash("success", "Review submitted.");
        return Redirect("/owner/rate-trainer");
    }

    [HttpGet]
    public IActionResult Profile()
    {
        ViewBag.Profile = Db.QueryRow("SELECT id,firstName,lastName,email,phone,address FROM users WHERE id=?", UserId);
        return View();
    }

    [HttpPost]
    public IActionResult Profile(string firstName, string lastName, string? phone, string? address)
    {
        Db.Execute("UPDATE users SET firstName=?,lastName=?,phone=?,address=? WHERE id=?",
            firstName.Trim(), lastName.Trim(), phone, address, UserId);
        HttpContext.Session.SetString("firstName", firstName.Trim());
        HttpContext.Session.SetString("lastName", lastName.Trim());
        Flash("success", "Profile updated.");
        return Redirect("/owner/profile");
    }
}
