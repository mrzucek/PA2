using Microsoft.AspNetCore.Mvc;
using LTS.Data;

namespace LTS.Controllers;

[RequireAuth(Role = "admin")]
public class AdminController : BaseController
{
    public AdminController(Db db) : base(db) { }

    public IActionResult Dashboard()
    {
        ViewBag.TotalBookings = Db.QueryRow("SELECT COUNT(*) AS c FROM bookings")!.Int("c");
        ViewBag.TotalRevenue = Db.QueryRow("SELECT COALESCE(SUM(paymentAmount),0) AS t FROM bookings WHERE status!='canceled'")!.Dbl("t");
        ViewBag.ActiveTrainers = Db.QueryRow("SELECT COUNT(*) AS c FROM users WHERE role='trainer'")!.Int("c");
        ViewBag.TotalPets = Db.QueryRow("SELECT COUNT(*) AS c FROM pets")!.Int("c");
        return View();
    }

    (string where, List<object?> parms, Dictionary<string, string?> filters) BuildFilters(string? dateFrom, string? dateTo, string? trainerId, string? sessionType, string? breed)
    {
        var filters = new Dictionary<string, string?> { ["dateFrom"]=dateFrom,["dateTo"]=dateTo,["trainerId"]=trainerId,["sessionType"]=sessionType,["breed"]=breed };
        var clauses = new List<string>(); var p = new List<object?>();
        if (!string.IsNullOrEmpty(dateFrom)) { clauses.Add("sch.date>=?"); p.Add(dateFrom); }
        if (!string.IsNullOrEmpty(dateTo)) { clauses.Add("sch.date<=?"); p.Add(dateTo); }
        if (!string.IsNullOrEmpty(trainerId)) { clauses.Add("s.trainerId=?"); p.Add(long.Parse(trainerId)); }
        if (!string.IsNullOrEmpty(sessionType)) { clauses.Add("s.type=?"); p.Add(sessionType); }
        if (!string.IsNullOrEmpty(breed)) { clauses.Add("(p.breed=? OR p.breed IS NULL)"); p.Add(breed); }
        var where = clauses.Count > 0 ? "WHERE " + string.Join(" AND ", clauses) : "";
        return (where, p, filters);
    }

    void SetSelectData()
    {
        ViewBag.Trainers = Db.QueryAll("SELECT id,firstName||' '||lastName AS name FROM users WHERE role='trainer' ORDER BY firstName");
        ViewBag.Breeds = Db.QueryAll("SELECT DISTINCT breed FROM pets ORDER BY breed");
    }

    public IActionResult Bookings(string? dateFrom, string? dateTo, string? trainerId, string? sessionType, string? breed)
    {
        var (w, p, f) = BuildFilters(dateFrom, dateTo, trainerId, sessionType, breed);
        ViewBag.Bookings = Db.QueryAll($@"SELECT b.*,s.title,s.type,sch.date,sch.startTime,p.name AS petName,
            owner.firstName||' '||owner.lastName AS ownerName,trainer.firstName||' '||trainer.lastName AS trainerName
            FROM bookings b JOIN sessions s ON s.id=b.sessionId JOIN schedules sch ON sch.id=b.scheduleId
            LEFT JOIN pets p ON p.id=b.petId JOIN users owner ON owner.id=b.ownerId
            JOIN users trainer ON trainer.id=s.trainerId {w} ORDER BY sch.date DESC,sch.startTime DESC", p.ToArray());
        ViewBag.Filters = f; SetSelectData();
        return View();
    }

    [HttpPost("admin/bookings/{id}/status")]
    public IActionResult BookingsStatus(long id, string status)
    {
        if (status != "confirmed" && status != "canceled" && status != "completed") return Redirect("/admin/bookings");
        Db.Execute("UPDATE bookings SET status=? WHERE id=?", status, id);
        Flash("success", "Booking status updated.");
        return Redirect("/admin/bookings");
    }

    [HttpGet("admin/revenue-report")]
    public IActionResult RevenueReport(string? dateFrom, string? dateTo, string? trainerId, string? sessionType, string? breed)
    {
        var (w, p, f) = BuildFilters(dateFrom, dateTo, trainerId, sessionType, breed);
        var extra = string.IsNullOrEmpty(w) ? "WHERE" : w + " AND";
        ViewBag.Rows = Db.QueryAll($@"SELECT sch.date,s.title,s.type,trainer.firstName||' '||trainer.lastName AS trainerName,
            SUM(b.paymentAmount) AS grossAmount,SUM(b.commissionAmount) AS ltsCommission
            FROM bookings b JOIN sessions s ON s.id=b.sessionId JOIN schedules sch ON sch.id=b.scheduleId
            JOIN users trainer ON trainer.id=s.trainerId LEFT JOIN pets p ON p.id=b.petId
            {extra} b.status='confirmed' GROUP BY sch.date,s.id ORDER BY sch.date", p.ToArray());
        ViewBag.Filters = f; SetSelectData();
        return View();
    }

    [HttpGet("admin/trainer-report")]
    public IActionResult TrainerReport(string? dateFrom, string? dateTo, string? trainerId, string? sessionType, string? breed)
    {
        var (w, p, f) = BuildFilters(dateFrom, dateTo, trainerId, sessionType, breed);
        ViewBag.Rows = Db.QueryAll($@"SELECT trainer.id AS trainerId,trainer.firstName||' '||trainer.lastName AS trainerName,
            s.title,s.type,s.price,s.minEnrollment,s.maxCapacity,
            GROUP_CONCAT(DISTINCT sch.date||' '||sch.startTime) AS scheduleList,COUNT(DISTINCT b.id) AS bookingCount
            FROM sessions s JOIN users trainer ON trainer.id=s.trainerId
            LEFT JOIN schedules sch ON sch.sessionId=s.id LEFT JOIN bookings b ON b.sessionId=s.id
            LEFT JOIN pets p ON p.id=b.petId {w} GROUP BY s.id ORDER BY trainerName,s.title", p.ToArray());
        ViewBag.Filters = f; SetSelectData();
        return View();
    }

    [HttpGet("admin/financial-report")]
    public IActionResult FinancialReport(string? dateFrom, string? dateTo, string? trainerId, string? sessionType, string? breed)
    {
        var (w, p, f) = BuildFilters(dateFrom, dateTo, trainerId, sessionType, breed);
        ViewBag.Rows = Db.QueryAll($@"SELECT trainer.id AS trainerId,trainer.firstName||' '||trainer.lastName AS trainerName,
            SUM(CASE WHEN b.status!='canceled' THEN b.paymentAmount ELSE 0 END) AS grossEarnings,
            SUM(CASE WHEN b.status!='canceled' THEN b.commissionAmount ELSE 0 END) AS commissionWithheld,
            SUM(CASE WHEN b.status!='canceled' THEN b.paymentAmount-b.commissionAmount ELSE 0 END) AS netPayout
            FROM bookings b JOIN sessions s ON s.id=b.sessionId JOIN schedules sch ON sch.id=b.scheduleId
            JOIN users trainer ON trainer.id=s.trainerId LEFT JOIN pets p ON p.id=b.petId
            {w} GROUP BY trainer.id ORDER BY netPayout DESC", p.ToArray());
        ViewBag.Filters = f; SetSelectData();
        return View();
    }

    [HttpGet("admin/pet-report")]
    public IActionResult PetReport(string? dateFrom, string? dateTo, string? trainerId, string? sessionType, string? breed)
    {
        // Pet report uses slightly different filter logic
        var filters = new Dictionary<string, string?> { ["dateFrom"]=dateFrom,["dateTo"]=dateTo,["trainerId"]=trainerId,["sessionType"]=sessionType,["breed"]=breed };
        var clauses = new List<string>(); var p = new List<object?>();
        if (!string.IsNullOrEmpty(breed)) { clauses.Add("p.breed=?"); p.Add(breed); }
        if (!string.IsNullOrEmpty(dateFrom)) { clauses.Add("(sch.date>=? OR sch.date IS NULL)"); p.Add(dateFrom); }
        if (!string.IsNullOrEmpty(dateTo)) { clauses.Add("(sch.date<=? OR sch.date IS NULL)"); p.Add(dateTo); }
        if (!string.IsNullOrEmpty(trainerId)) { clauses.Add("(s.trainerId=? OR s.trainerId IS NULL)"); p.Add(long.Parse(trainerId)); }
        if (!string.IsNullOrEmpty(sessionType)) { clauses.Add("(s.type=? OR s.type IS NULL)"); p.Add(sessionType); }
        var w = clauses.Count > 0 ? "WHERE " + string.Join(" AND ", clauses) : "";
        ViewBag.Rows = Db.QueryAll($@"SELECT p.breed,COUNT(*) AS totalPets,
            SUM(CASE WHEN p.isSpayedNeutered=1 THEN 1 ELSE 0 END) AS spayedNeuteredCount,
            COUNT(DISTINCT p.ownerId) AS ownerCount FROM pets p
            LEFT JOIN bookings b ON b.petId=p.id LEFT JOIN sessions s ON s.id=b.sessionId
            LEFT JOIN schedules sch ON sch.id=b.scheduleId {w} GROUP BY p.breed ORDER BY totalPets DESC", p.ToArray());
        ViewBag.Filters = filters; SetSelectData();
        return View();
    }

    [HttpGet("admin/customer-report")]
    public IActionResult CustomerReport(string? dateFrom, string? dateTo, string? trainerId, string? sessionType, string? breed)
    {
        var (w, p, f) = BuildFilters(dateFrom, dateTo, trainerId, sessionType, breed);
        ViewBag.Rows = Db.QueryAll($@"SELECT owner.id AS ownerId,owner.firstName||' '||owner.lastName AS ownerName,owner.email,
            COUNT(b.id) AS bookingCount,SUM(CASE WHEN b.status!='canceled' THEN b.paymentAmount ELSE 0 END) AS totalSpending
            FROM bookings b JOIN users owner ON owner.id=b.ownerId JOIN sessions s ON s.id=b.sessionId
            JOIN schedules sch ON sch.id=b.scheduleId LEFT JOIN pets p ON p.id=b.petId
            {w} GROUP BY owner.id ORDER BY bookingCount DESC,totalSpending DESC", p.ToArray());
        ViewBag.Filters = f; SetSelectData();
        return View();
    }

    [HttpGet("admin/flagged-reviews")]
    public IActionResult FlaggedReviews()
    {
        ViewBag.Rows = Db.QueryAll(@"SELECT r.*,owner.firstName||' '||owner.lastName AS ownerName,
            trainer.firstName||' '||trainer.lastName AS trainerName,s.title AS sessionTitle
            FROM reviews r JOIN users owner ON owner.id=r.ownerId JOIN users trainer ON trainer.id=r.trainerId
            LEFT JOIN sessions s ON s.id=r.sessionId WHERE r.isFlagged=1 ORDER BY r.createdAt DESC");
        return View();
    }

    [HttpPost("admin/reviews/{id}/unflag")]
    public IActionResult ReviewsUnflag(long id)
    {
        Db.Execute("UPDATE reviews SET isFlagged=0,flagReason=NULL WHERE id=?", id);
        Flash("success", "Review unflagged.");
        return Redirect("/admin/flagged-reviews");
    }

    [HttpPost("admin/reviews/{id}/delete")]
    public IActionResult ReviewsDelete(long id)
    {
        Db.Execute("DELETE FROM reviews WHERE id=?", id);
        Flash("success", "Review removed.");
        return Redirect("/admin/flagged-reviews");
    }
}
