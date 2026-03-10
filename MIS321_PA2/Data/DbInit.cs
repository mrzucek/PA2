namespace LTS.Data;

public static class DbInit
{
    static readonly Random _rng = new();

    public static void Initialize(Db db)
    {
        db.Exec(@"
            CREATE TABLE IF NOT EXISTS users (
                id INTEGER PRIMARY KEY AUTOINCREMENT, firstName TEXT NOT NULL, lastName TEXT NOT NULL,
                email TEXT UNIQUE NOT NULL, passwordHash TEXT NOT NULL, phone TEXT, address TEXT,
                role TEXT NOT NULL CHECK(role IN ('admin','trainer','owner')), createdAt DATETIME DEFAULT CURRENT_TIMESTAMP);
            CREATE TABLE IF NOT EXISTS trainer_profiles (
                id INTEGER PRIMARY KEY AUTOINCREMENT, userId INTEGER UNIQUE NOT NULL,
                specialties TEXT, bio TEXT, profileImage TEXT, FOREIGN KEY (userId) REFERENCES users(id));
            CREATE TABLE IF NOT EXISTS pets (
                id INTEGER PRIMARY KEY AUTOINCREMENT, ownerId INTEGER NOT NULL, name TEXT NOT NULL,
                breed TEXT NOT NULL, age INTEGER, isSpayedNeutered INTEGER DEFAULT 0, notes TEXT,
                FOREIGN KEY (ownerId) REFERENCES users(id));
            CREATE TABLE IF NOT EXISTS sessions (
                id INTEGER PRIMARY KEY AUTOINCREMENT, trainerId INTEGER NOT NULL, title TEXT NOT NULL,
                description TEXT, type TEXT NOT NULL CHECK(type IN ('group','individual')),
                price REAL NOT NULL CHECK(price >= 30), minEnrollment INTEGER DEFAULT 1,
                maxCapacity INTEGER DEFAULT 1, breedRestrictions TEXT,
                durationMinutes INTEGER NOT NULL DEFAULT 60,
                status TEXT DEFAULT 'active' CHECK(status IN ('active','canceled','completed')),
                createdAt DATETIME DEFAULT CURRENT_TIMESTAMP, FOREIGN KEY (trainerId) REFERENCES users(id));
            CREATE TABLE IF NOT EXISTS schedules (
                id INTEGER PRIMARY KEY AUTOINCREMENT, sessionId INTEGER NOT NULL,
                date TEXT NOT NULL, startTime TEXT NOT NULL, endTime TEXT NOT NULL,
                dayOfWeek TEXT, isRecurring INTEGER DEFAULT 0, FOREIGN KEY (sessionId) REFERENCES sessions(id));
            CREATE TABLE IF NOT EXISTS bookings (
                id INTEGER PRIMARY KEY AUTOINCREMENT, ownerId INTEGER NOT NULL,
                sessionId INTEGER NOT NULL, scheduleId INTEGER NOT NULL, petId INTEGER,
                status TEXT DEFAULT 'confirmed' CHECK(status IN ('confirmed','canceled','completed')),
                paymentAmount REAL NOT NULL, commissionAmount REAL NOT NULL,
                bookingDate DATETIME DEFAULT CURRENT_TIMESTAMP,
                FOREIGN KEY (ownerId) REFERENCES users(id), FOREIGN KEY (sessionId) REFERENCES sessions(id),
                FOREIGN KEY (scheduleId) REFERENCES schedules(id), FOREIGN KEY (petId) REFERENCES pets(id));
            CREATE TABLE IF NOT EXISTS packages (
                id INTEGER PRIMARY KEY AUTOINCREMENT, trainerId INTEGER NOT NULL,
                sessionId INTEGER NOT NULL, name TEXT NOT NULL, description TEXT,
                sessionsIncluded INTEGER NOT NULL, totalPrice REAL NOT NULL, discountPercent REAL DEFAULT 0,
                FOREIGN KEY (trainerId) REFERENCES users(id), FOREIGN KEY (sessionId) REFERENCES sessions(id));
            CREATE TABLE IF NOT EXISTS package_purchases (
                id INTEGER PRIMARY KEY AUTOINCREMENT, packageId INTEGER NOT NULL,
                ownerId INTEGER NOT NULL, sessionsRemaining INTEGER NOT NULL,
                purchaseDate DATETIME DEFAULT CURRENT_TIMESTAMP,
                FOREIGN KEY (packageId) REFERENCES packages(id), FOREIGN KEY (ownerId) REFERENCES users(id));
            CREATE TABLE IF NOT EXISTS reviews (
                id INTEGER PRIMARY KEY AUTOINCREMENT, ownerId INTEGER NOT NULL,
                trainerId INTEGER NOT NULL, sessionId INTEGER, rating INTEGER NOT NULL CHECK(rating BETWEEN 1 AND 5),
                comment TEXT, isFlagged INTEGER DEFAULT 0, flagReason TEXT,
                createdAt DATETIME DEFAULT CURRENT_TIMESTAMP,
                FOREIGN KEY (ownerId) REFERENCES users(id), FOREIGN KEY (trainerId) REFERENCES users(id),
                FOREIGN KEY (sessionId) REFERENCES sessions(id));
            CREATE TABLE IF NOT EXISTS ads (
                id INTEGER PRIMARY KEY AUTOINCREMENT, productName TEXT NOT NULL,
                imageURL TEXT, linkURL TEXT,
                placement TEXT DEFAULT 'sidebar' CHECK(placement IN ('sidebar','banner','inline')),
                isActive INTEGER DEFAULT 1);
        ");

        var count = db.QueryRow("SELECT COUNT(*) AS c FROM users")!.Int("c");
        if (count == 0) Seed(db);
    }

    public static void RunMinimumEnrollmentAutoCancel(Db db)
    {
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        var rows = db.QueryAll(
            @"SELECT s.id, s.minEnrollment, sch.id AS scheduleId, sch.date FROM sessions s
              JOIN schedules sch ON sch.sessionId = s.id
              WHERE s.type = 'group' AND s.status = 'active' AND sch.date <= ?", today);
        foreach (var r in rows)
        {
            var enrolled = db.QueryRow(
                "SELECT COUNT(*) AS c FROM bookings WHERE scheduleId = ? AND status IN ('confirmed','completed')",
                r.Int("scheduleId"))!.Int("c");
            if (enrolled < r.Int("minEnrollment"))
            {
                db.Execute("UPDATE sessions SET status = 'canceled' WHERE id = ?", r.Int("id"));
                db.Execute("UPDATE bookings SET status = 'canceled' WHERE scheduleId = ?", r.Int("scheduleId"));
            }
        }
    }

    static void Seed(Db db)
    {
        var hash = PasswordHelper.Hash("password123");

        string[][] admins = [["Avery","Cole","admin1@lts.com"],["Jordan","Lee","admin2@lts.com"],["Casey","Morgan","admin3@lts.com"]];
        string[][] trainers = [["Mia","Hart","mia.trainer@lts.com","Puppy Obedience, Socialization 101"],
            ["Noah","Quinn","noah.trainer@lts.com","Agility Training, Advanced Obedience"],
            ["Emma","Rivers","emma.trainer@lts.com","Behavioral Correction, Anxiety Support"],
            ["Liam","Brooks","liam.trainer@lts.com","Service Dog Prep, Public Access Skills"],
            ["Sophia","Stone","sophia.trainer@lts.com","Reactive Dog Work, Leash Manners"]];
        string[][] owners = [["Olivia","Bennett","owner1@lts.com"],["Ethan","Turner","owner2@lts.com"],
            ["Isla","Hayes","owner3@lts.com"],["Mason","Parker","owner4@lts.com"],["Ava","Reed","owner5@lts.com"],
            ["Logan","Ward","owner6@lts.com"],["Harper","Cook","owner7@lts.com"],["James","Bell","owner8@lts.com"],
            ["Amelia","Gray","owner9@lts.com"],["Lucas","Shaw","owner10@lts.com"]];

        foreach (var a in admins)
            db.Execute("INSERT INTO users (firstName,lastName,email,passwordHash,phone,address,role) VALUES (?,?,?,?,?,?,?)",
                a[0], a[1], a[2], hash, "555-0100", $"{a[0]} {a[1]} Ave", "admin");

        var trainerIds = new List<long>();
        foreach (var t in trainers)
        {
            var (_, id) = db.Execute("INSERT INTO users (firstName,lastName,email,passwordHash,phone,address,role) VALUES (?,?,?,?,?,?,?)",
                t[0], t[1], t[2], hash, "555-0200", $"{t[0]} {t[1]} Training Center", "trainer");
            trainerIds.Add(id);
            db.Execute("INSERT INTO trainer_profiles (userId,specialties,bio,profileImage) VALUES (?,?,?,?)",
                id, t[3], $"{t[0]} has 8+ years helping dogs and owners build confidence and consistency.",
                $"/images/trainers/{t[0].ToLower()}.jpg");
        }

        var ownerIds = new List<long>();
        foreach (var o in owners)
        {
            var (_, id) = db.Execute("INSERT INTO users (firstName,lastName,email,passwordHash,phone,address,role) VALUES (?,?,?,?,?,?,?)",
                o[0], o[1], o[2], hash, "555-0300", $"{_rng.Next(100, 999)} Main St", "owner");
            ownerIds.Add(id);
        }

        string[] petNames = ["Max","Luna","Bella","Rocky","Charlie","Milo","Nala","Daisy","Cooper","Zoe"];
        string[] breeds = ["Golden Retriever","German Shepherd","Labrador","Beagle","Poodle","Bulldog","Husky","Border Collie","Australian Shepherd","Boxer"];
        var petIdsByOwner = new Dictionary<long, List<long>>();
        int petIdx = 0;
        foreach (var oid in ownerIds)
        {
            petIdsByOwner[oid] = new();
            int count = _rng.Next(1, 4);
            for (int i = 0; i < count; i++)
            {
                var (_, pid) = db.Execute("INSERT INTO pets (ownerId,name,breed,age,isSpayedNeutered,notes) VALUES (?,?,?,?,?,?)",
                    oid, $"{petNames[petIdx % 10]}{i + 1}", breeds[(petIdx + i) % 10],
                    (long)_rng.Next(1, 11), _rng.NextDouble() > 0.35 ? 1L : 0L, "Friendly, active, eager to learn.");
                petIdsByOwner[oid].Add(pid);
                petIdx++;
            }
        }

        object?[][] sessionTemplates = [
            ["Puppy Basics","group",45,4,12,null],["Advanced Obedience","group",70,3,10,null],
            ["Agility Fundamentals","group",80,5,10,"Border Collie,Husky,Australian Shepherd"],
            ["Socialization 101","group",55,4,15,null],["Behavioral Assessment","individual",95,1,1,null],
            ["One-on-One Obedience","individual",120,1,1,null],["Anxiety Management","individual",130,1,1,null],
            ["Loose-Leash Essentials","group",50,3,9,null]];

        var sessionIds = new List<long>();
        for (int i = 0; i < 18; i++)
        {
            var t = sessionTemplates[i % 8];
            var tid = trainerIds[i % 5];
            int dur = _rng.NextDouble() > 0.55 ? 90 : 60;
            double price = Math.Max(30, (int)t[2]! + _rng.Next(-10, 26));
            var (_, sid) = db.Execute(
                @"INSERT INTO sessions (trainerId,title,description,type,price,minEnrollment,maxCapacity,breedRestrictions,durationMinutes,status)
                  VALUES (?,?,?,?,?,?,?,?,?,?)",
                tid, (string)t[0]!, $"{t[0]} focused on practical drills and owner coaching.",
                (string)t[1]!, price, (int)t[3]!, (int)t[4]!, t[5], (long)dur, "active");
            sessionIds.Add(sid);
        }

        string[] weekdaySlots = ["09:00","10:30","13:00","15:00","17:30","19:00"];
        string[] satSlots = ["08:00","09:30","11:00","13:00"];
        string[] sunSlots = ["10:00","12:00"];
        string[] dayNames = ["Sunday","Monday","Tuesday","Wednesday","Thursday","Friday","Saturday"];

        var scheduleIds = new List<long>();
        foreach (var sid in sessionIds)
        {
            int total = _rng.Next(2, 5);
            for (int i = 0; i < total; i++)
            {
                var dt = DateTime.Now.AddDays(_rng.Next(1, 29));
                int dow = (int)dt.DayOfWeek;
                var slots = dow == 0 ? sunSlots : dow == 6 ? satSlots : weekdaySlots;
                var start = slots[_rng.Next(slots.Length)];
                var sess = db.QueryRow("SELECT durationMinutes FROM sessions WHERE id = ?", sid);
                var end = AddMinutes(start, (int)sess!.Int("durationMinutes"));
                var (_, schId) = db.Execute(
                    "INSERT INTO schedules (sessionId,date,startTime,endTime,dayOfWeek,isRecurring) VALUES (?,?,?,?,?,?)",
                    sid, dt.ToString("yyyy-MM-dd"), start, end, dayNames[dow], _rng.NextDouble() > 0.7 ? 1L : 0L);
                scheduleIds.Add(schId);
            }
        }

        string[] statuses = ["confirmed", "completed", "canceled"];
        for (int i = 0; i < 36; i++)
        {
            var oid = ownerIds[i % ownerIds.Count];
            var schId = scheduleIds[_rng.Next(scheduleIds.Count)];
            var sch = db.QueryRow("SELECT sch.sessionId, s.price FROM schedules sch JOIN sessions s ON s.id=sch.sessionId WHERE sch.id=?", schId);
            var pets = petIdsByOwner.GetValueOrDefault(oid, new());
            var petId = pets.Count > 0 ? (object)pets[_rng.Next(pets.Count)] : null;
            double pay = Math.Round((double)sch!.Dbl("price"), 2);
            double comm = Math.Round(pay * 0.03, 2);
            db.Execute("INSERT INTO bookings (ownerId,sessionId,scheduleId,petId,status,paymentAmount,commissionAmount) VALUES (?,?,?,?,?,?,?)",
                oid, sch.Int("sessionId"), schId, petId, statuses[_rng.Next(3)], pay, comm);
        }

        var packageIds = new List<long>();
        for (int i = 0; i < 7; i++)
        {
            var sid = sessionIds[_rng.Next(sessionIds.Count)];
            var s = db.QueryRow("SELECT trainerId,title,price FROM sessions WHERE id=?", sid)!;
            int cnt = new[] { 3, 5, 8 }[i % 3];
            int disc = new[] { 10, 15, 20 }[i % 3];
            double total = Math.Round(s.Dbl("price") * cnt * (1 - disc / 100.0), 2);
            var (_, pid) = db.Execute("INSERT INTO packages (trainerId,sessionId,name,description,sessionsIncluded,totalPrice,discountPercent) VALUES (?,?,?,?,?,?,?)",
                s.Int("trainerId"), sid, $"{cnt}-Session {s.Str("title")} Bundle", $"Save {disc}% with a structured training bundle.", (long)cnt, total, (double)disc);
            packageIds.Add(pid);
        }

        for (int i = 0; i < 16; i++)
        {
            var pkgId = packageIds[_rng.Next(packageIds.Count)];
            var oid = ownerIds[_rng.Next(ownerIds.Count)];
            var pkg = db.QueryRow("SELECT sessionsIncluded FROM packages WHERE id=?", pkgId)!;
            db.Execute("INSERT INTO package_purchases (packageId,ownerId,sessionsRemaining) VALUES (?,?,?)",
                pkgId, oid, (long)_rng.Next(1, (int)pkg.Int("sessionsIncluded") + 1));
        }

        string[] comments = ["Great pacing and clear coaching.","Helped my dog with focus quickly.",
            "Schedule shifted, but trainer communicated well.","Did not match expectations for behavior support.",
            "Super practical and easy homework drills.","Noticeable improvement in leash behavior."];
        for (int i = 0; i < 18; i++)
        {
            var b = db.QueryRow("SELECT b.ownerId, s.trainerId, b.sessionId FROM bookings b JOIN sessions s ON s.id=b.sessionId WHERE b.status='completed' ORDER BY RANDOM() LIMIT 1");
            if (b == null) continue;
            int rating = _rng.Next(1, 6);
            int flagged = rating == 1 || _rng.NextDouble() > 0.85 ? 1 : 0;
            db.Execute("INSERT INTO reviews (ownerId,trainerId,sessionId,rating,comment,isFlagged,flagReason) VALUES (?,?,?,?,?,?,?)",
                b.Int("ownerId"), b.Int("trainerId"), b.Int("sessionId"), (long)rating, comments[i % 6],
                (long)flagged, flagged == 1 ? "Low rating or policy concern." : null);
        }

        object?[][] adRows = [
            ["PawPremium Kibble","https://picsum.photos/seed/pawpremium/420/240","https://example.com/pawpremium","sidebar",1L],
            ["NutriCanine Gold","https://picsum.photos/seed/nutricanine/420/240","https://example.com/nutricanine","sidebar",1L],
            ["FreshBite Naturals","https://picsum.photos/seed/freshbite/420/240","https://example.com/freshbite","inline",1L],
            ["TailFuel Blend","https://picsum.photos/seed/tailfuel/420/240","https://example.com/tailfuel","banner",1L],
            ["K9Vital Mix","https://picsum.photos/seed/k9vital/420/240","https://example.com/k9vital","sidebar",1L],
            ["PrimePaws Protein","https://picsum.photos/seed/primepaws/420/240","https://example.com/primepaws","inline",1L]];
        foreach (var a in adRows)
            db.Execute("INSERT INTO ads (productName,imageURL,linkURL,placement,isActive) VALUES (?,?,?,?,?)", a);

        Console.WriteLine("Database seeded. Login password for all users: password123");
    }

    static string AddMinutes(string startTime, int duration)
    {
        var parts = startTime.Split(':');
        int total = int.Parse(parts[0]) * 60 + int.Parse(parts[1]) + duration;
        return $"{total / 60:D2}:{total % 60:D2}";
    }
}
