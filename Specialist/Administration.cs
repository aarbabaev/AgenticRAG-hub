using Microsoft.Data.Sqlite;
using System.Net.Mail;
using System.Text.RegularExpressions;

internal sealed partial class People
{
    public void InitializeAdmin(bool demo)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Administrators(Subject TEXT PRIMARY KEY REFERENCES Identities(Subject));
            CREATE TABLE IF NOT EXISTS Banks(Id TEXT PRIMARY KEY, Title TEXT NOT NULL UNIQUE COLLATE NOCASE);
            """;
        if (demo) cmd.CommandText += "INSERT OR IGNORE INTO Administrators VALUES ('demo-anna');";
        cmd.ExecuteNonQuery();
    }

    public void InitializeLocal(string admin, string reader)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "CREATE TABLE IF NOT EXISTS LocalSetup(Id INTEGER PRIMARY KEY); INSERT OR IGNORE INTO LocalSetup VALUES(1);";
        if (cmd.ExecuteNonQuery() == 0) return;
        cmd.CommandText = """
            INSERT INTO Identities(Subject,EmployeeId) VALUES ($admin,2),($reader,5);
            INSERT INTO Administrators VALUES ($admin);
            INSERT OR IGNORE INTO TopicGrants VALUES
                (2,'people'),(2,'policy'),(2,'hr'),(2,'bank-zpb'),(5,'people'),(5,'hr');
            """;
        cmd.Parameters.AddWithValue("$admin",Guid.Parse(admin).ToString());
        cmd.Parameters.AddWithValue("$reader",Guid.Parse(reader).ToString());
        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    public object AccessFor(string subject)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT count(*) FROM Administrators JOIN Identities USING(Subject) WHERE Subject=$id AND Enabled=1";
        cmd.Parameters.AddWithValue("$id", subject);
        bool admin = (long)cmd.ExecuteScalar()! > 0;
        cmd.CommandText = "SELECT Id,Title FROM Banks";
        using var rows = cmd.ExecuteReader();
        Dictionary<string,string> banks = [];
        while (rows.Read()) banks.Add(rows.GetString(0),rows.GetString(1));
        return new { admin, banks, grants = Grants(subject) };
    }

    public List<object> Employees()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT e.Id,FirstName,LastName,Email,JobTitle,
              (SELECT group_concat(TopicId) FROM TopicGrants WHERE EmployeeId=e.Id),
              EXISTS(SELECT 1 FROM Identities WHERE EmployeeId=e.Id)
            FROM Employees e ORDER BY LastName, FirstName
            """;
        using var rows = cmd.ExecuteReader();
        List<object> result = [];
        while (rows.Read()) result.Add(new {
            id = rows.GetInt32(0), name = $"{rows[1]} {rows[2]}", email = rows[3], jobTitle = rows[4],
            grants = rows.IsDBNull(5) ? Array.Empty<string>() : rows.GetString(5).Split(','),
            linked = rows.GetBoolean(6)
        });
        return result;
    }

    public IResult Change(Change request)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        static bool Valid(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 120;
        static IResult Invalid() => Results.BadRequest(new { error = "Check the supplied details." });
        cmd.Parameters.AddWithValue("$id", request.Id);
        cmd.Parameters.AddWithValue("$topic", request.Topic ?? "");
        try
        {
            switch (request.Action)
            {
                case "bank":
                    if (!Valid(request.Title) || !Regex.IsMatch(request.Topic ?? "", "^bank-[a-z0-9-]+$")) return Invalid();
                    cmd.CommandText = "INSERT INTO Banks VALUES ($topic,$title)";
                    cmd.Parameters.AddWithValue("$title", request.Title!.Trim());
                    break;
                case "grant":
                    if (!Valid(request.Topic)) return Invalid();
                    cmd.CommandText = request.Allow
                        ? "INSERT OR IGNORE INTO TopicGrants VALUES ($id,$topic)"
                        : "DELETE FROM TopicGrants WHERE EmployeeId=$id AND TopicId=$topic";
                    break;
                case "create":
                    if (!Valid(request.FirstName) || !Valid(request.LastName) || !Valid(request.JobTitle)
                        || !Valid(request.Email) || !MailAddress.TryCreate(request.Email,out var mail)
                        || mail.Address != request.Email) return Invalid();
                    cmd.CommandText = """
                        INSERT INTO Employees(FirstName,LastName,Email,JobTitle,ManagerId,Alias)
                        VALUES ($first,$last,$email,$job,$manager,$first)
                        """;
                    cmd.Parameters.AddWithValue("$first",request.FirstName!.Trim());
                    cmd.Parameters.AddWithValue("$last",request.LastName!.Trim());
                    cmd.Parameters.AddWithValue("$email",mail.Address.ToLowerInvariant());
                    cmd.Parameters.AddWithValue("$job",request.JobTitle!.Trim());
                    cmd.Parameters.AddWithValue("$manager",(object?)request.ManagerId ?? DBNull.Value);
                    break;
                case "link":
                    if (!Guid.TryParse(request.Subject, out var oid) || oid == Guid.Empty) return Invalid();
                    cmd.CommandText = """
                        INSERT INTO Identities(Subject,EmployeeId)
                        SELECT $oid,$id WHERE NOT EXISTS (SELECT 1 FROM Identities WHERE EmployeeId=$id)
                        """;
                    cmd.Parameters.AddWithValue("$oid",oid.ToString());
                    break;
                default: return Invalid();
            }
            if (cmd.ExecuteNonQuery() == 0 && request.Action == "link") return Invalid();
            tx.Commit();
            return Results.Ok(new { saved = true });
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            return Results.Conflict(new { error = "Duplicate or invalid record. Refresh and check the details." });
        }
    }
}
internal record Change(string Action, int Id, string? Topic, bool Allow, string? Title, string? FirstName,
    string? LastName, string? JobTitle, string? Email, int? ManagerId, string? Subject);
