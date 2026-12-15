using Microsoft.Data.Sqlite;

internal sealed partial class People(string connectionString, bool postgres = false)
{
    private System.Data.Common.DbConnection Open()
    {
        System.Data.Common.DbConnection db = postgres ? new Npgsql.NpgsqlConnection(connectionString) : new SqliteConnection(connectionString);
        db.Open();
        return db;
    }

    public string[] Grants(string subject)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT g.TopicId FROM Identities i
            JOIN TopicGrants g ON g.EmployeeId = i.EmployeeId
            WHERE i.Subject = @subject AND i.Enabled = 1
            """;
        cmd.Bind("@subject", subject);
        using var reader = cmd.ExecuteReader();
        List<string> topics = [];
        while (reader.Read()) topics.Add(reader.GetString(0));
        return topics.ToArray();
    }

    public void Initialize(bool seedDemo)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Employees (
                Id INTEGER PRIMARY KEY,
                FirstName TEXT NOT NULL,
                LastName TEXT NOT NULL,
                Email TEXT NOT NULL UNIQUE,
                PasswordHash TEXT NULL,
                JobTitle TEXT NOT NULL,
                ManagerId INTEGER REFERENCES Employees(Id),
                Alias TEXT NOT NULL
            );
            INSERT OR IGNORE INTO Employees(Id,FirstName,LastName,Email,JobTitle,ManagerId,Alias)
            VALUES
                (1,'Maria','Sokolova','maria.sokolova@example.com','Director',NULL,'Mary'),
                (2,'Anna','Volkova','anna.volkova@example.com','Head of Projects',1,'Ann'),
                (3,'Vasya','Pupkin','vasya.pupkin@example.com','Project Manager',2,'Vasily'),
                (4,'Elena','Orlova','elena.orlova@example.com','Lead Analyst',2,'Lena'),
                (5,'Ivan','Petrov','ivan.petrov@example.com','Developer',3,'Vanya'),
                (6,'Alexey','Kuznetsov','alexey.kuznetsov@example.com','QA Engineer',3,'Alex'),
                (7,'Olga','Ivanova','olga.ivanova@example.com','HR Partner',1,'Olya'),
                (8,'Denis','Morozov','denis.morozov@example.com','Analyst',4,'Dennis');
            CREATE TABLE IF NOT EXISTS Identities (
                Subject TEXT PRIMARY KEY,
                EmployeeId INTEGER NOT NULL REFERENCES Employees(Id),
                Enabled INTEGER NOT NULL DEFAULT 1
            );
            CREATE TABLE IF NOT EXISTS TopicGrants (
                EmployeeId INTEGER NOT NULL REFERENCES Employees(Id),
                TopicId TEXT NOT NULL,
                PRIMARY KEY(EmployeeId, TopicId)
            );
            """;
        using var transaction = db.BeginTransaction();
        cmd.Transaction = transaction;
        cmd.ExecuteNonQuery();
        if (seedDemo)
        {
            // Seed once so a restart never restores revoked permissions.
            cmd.CommandText = """
                SELECT count(*) FROM Identities WHERE Subject LIKE 'demo-%'
                """;
            if ((long)cmd.ExecuteScalar()! == 0)
            {
                cmd.CommandText = """
                    INSERT INTO Identities(Subject,EmployeeId) VALUES ('demo-anna',2),('demo-ivan',5);
                    INSERT OR IGNORE INTO TopicGrants VALUES
                        (2,'people'),(2,'policy'),(2,'hr'),(2,'bank-zpb'),
                        (5,'people'),(5,'hr');
                    """;
                cmd.ExecuteNonQuery();
            }
        }
        transaction.Commit();
    }

    public void InitializeGuest()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Identities(Subject,EmployeeId) VALUES ('guest',5) ON CONFLICT(Subject) DO NOTHING;
            INSERT INTO TopicGrants VALUES (5,'people'),(5,'policy'),(5,'hr'),(5,'bank-zpb')
                ON CONFLICT(EmployeeId,TopicId) DO NOTHING;
            """;
        cmd.ExecuteNonQuery();
    }

    public IEnumerable<Document> Profiles()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        // Match a person by their own name only. A manager can appear in several answers.
        cmd.CommandText = """
            SELECT e.FirstName, e.LastName, e.Email, e.JobTitle, e.Alias,
                coalesce(m.FirstName || ' ' || m.LastName, 'none'),
                coalesce(string_agg(r.FirstName || ' ' || r.LastName, ', '), 'none')
            FROM Employees e
            LEFT JOIN Employees m ON e.ManagerId = m.Id
            LEFT JOIN Employees r ON r.ManagerId = e.Id
            GROUP BY e.Id,m.FirstName,m.LastName ORDER BY e.Id;
            """;
        using var rows = cmd.ExecuteReader();
        while (rows.Read())
        {
            string name = $"{rows[0]} {rows[1]}";
            yield return new Document($"Directory · {name}",
                $"{name} — {rows[3]}. Email — {rows[2]}. Manager — {rows[5]}. Direct reports — {rows[6]}.",
                [rows.GetString(0), rows.GetString(1), rows.GetString(4), rows.GetString(2)]);
        }
    }
}
