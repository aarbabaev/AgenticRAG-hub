using Microsoft.Data.Sqlite;
using System.Text.Json;
using System.Diagnostics;

record Reply(string Topic, string[] Topics, string Answer, string[] Sources, string?[] Links, string[] SourceTopics, string? ChatId,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    TraceHop[]? Trace = null);
record Turn(string Question, Reply Result);
record AuditRow(long Time, string Actor, string Action, string Scope, int Status, long Ms);

sealed class WorkspaceStore
{
    readonly string connection;
    readonly int days;
    readonly string adminContact;
    static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;
    SqliteConnection Open()
    {
        var db = new SqliteConnection(connection);
        db.Open();
        return db;
    }

    public WorkspaceStore(IConfiguration config)
    {
        adminContact = $"Arm.AI Hub administrator: {config["AdministratorEmail"]}";
        var path = Path.GetFullPath(config["Workspace:Path"]!);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        connection = new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5, ForeignKeys = true }.ToString();
        days = Math.Clamp(config.GetValue<int>("Workspace:RetentionDays"), 1, 365);
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS Chats(Id TEXT PRIMARY KEY, Owner TEXT, Updated INTEGER, Body TEXT);
            CREATE INDEX IF NOT EXISTS ByOwner ON Chats(Owner,Updated);
            CREATE TABLE IF NOT EXISTS Ratings(
                ChatId TEXT REFERENCES Chats(Id) ON DELETE CASCADE, TurnNo INTEGER,
                Vote INTEGER NOT NULL CHECK(Vote IN (-1,1)), Scope TEXT, Updated INTEGER,
                PRIMARY KEY(ChatId,TurnNo));
            CREATE TABLE IF NOT EXISTS Events(Time INTEGER, Actor TEXT, Action TEXT, Scope TEXT, Status INTEGER, Ms INTEGER);
            CREATE INDEX IF NOT EXISTS Recent ON Events(Time);
            """;
        cmd.ExecuteNonQuery();
        Cleanup();
    }

    public void Cleanup()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "DELETE FROM Chats WHERE Updated<$since; DELETE FROM Events WHERE Time<$since";
        cmd.Parameters.AddWithValue("$since", DateTimeOffset.UtcNow.AddDays(-days).ToUnixTimeMilliseconds());
        cmd.ExecuteNonQuery();
    }

    Turn[]? Read(string body, Topic[] allowed)
    {
        var turns = JsonSerializer.Deserialize<Turn[]>(body, Json)!;
        // Render saved contact cards with the current public label, including older conversations.
        for (int i = 0; i < turns.Length; i++)
        {
            var turn = turns[i];
            if (turn.Result.Topic == "hub" && turn.Result.Topics.Length == 0)
                turns[i] = turn with { Result = turn.Result with { Answer = adminContact } };
        }
        return turns.All(t => t.Result.Topics.All(id => allowed.Any(a => a.Id == id))) ? turns : null;
    }

    public Turn[]? Load(string owner, string id, Topic[] allowed)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Body FROM Chats WHERE Id=$id AND Owner=$owner";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$owner", owner);
        return cmd.ExecuteScalar() is string body ? Read(body, allowed) : null;
    }

    public object? History(string owner, string id, Topic[] allowed)
    {
        var turns = Load(owner, id, allowed);
        if (turns == null) return null;
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT TurnNo,Vote FROM Ratings WHERE ChatId=$id";
        cmd.Parameters.AddWithValue("$id", id);
        using var rows = cmd.ExecuteReader();
        var ratings = new Dictionary<int, int>();
        while (rows.Read()) ratings.Add(rows.GetInt32(0), rows.GetInt32(1));
        return turns.Select((turn, i) => new { turn.Question, turn.Result, rating = ratings.GetValueOrDefault(i) }).ToArray();
    }

    public IResult Rate(string owner, string id, int index, int vote, Topic[] allowed)
    {
        if (vote is < -1 or > 1) return Results.BadRequest(new { error = "Invalid rating." });
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT Body FROM Chats WHERE Id=$id AND Owner=$owner";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$owner", owner);
        if (cmd.ExecuteScalar() is not string body || Read(body, allowed) is not Turn[] turns ||
            index < 0 || index >= turns.Length) return Results.NotFound();
        cmd.CommandText = vote == 0 ? "DELETE FROM Ratings WHERE ChatId=$id AND TurnNo=$index" : """
            INSERT INTO Ratings VALUES($id,$index,$vote,$scope,$now)
            ON CONFLICT(ChatId,TurnNo) DO UPDATE SET Vote=excluded.Vote, Updated=excluded.Updated
            """;
        cmd.Parameters.AddWithValue("$index", index);
        cmd.Parameters.AddWithValue("$vote", vote);
        cmd.Parameters.AddWithValue("$scope", JsonSerializer.Serialize(turns[index].Result.Topics));
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        cmd.ExecuteNonQuery();
        tx.Commit();
        return Results.Ok(new { vote });
    }

    public List<object> List(string owner, Topic[] allowed, string? query = null)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Id,Updated,Body FROM Chats WHERE Owner=$owner ORDER BY Updated DESC";
        cmd.Parameters.AddWithValue("$owner", owner);
        using var r = cmd.ExecuteReader();
        List<object> result = [];
        while (r.Read())
        {
            var turns = Read(r.GetString(2), allowed);
            if (turns == null) continue;
            if (!string.IsNullOrWhiteSpace(query) && !turns.Any(t =>
                t.Question.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                t.Result.Answer.Contains(query, StringComparison.OrdinalIgnoreCase))) continue;
            result.Add(new { id = r[0], updated = r[1], title = turns[0].Question, count = turns.Length });
        }
        return result;
    }

    public bool Delete(string owner, string id)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "DELETE FROM Chats WHERE Id=$id AND Owner=$owner";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$owner", owner);
        return cmd.ExecuteNonQuery() == 1;
    }

    public bool Save(string owner, Turn[] previous, Turn turn)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = previous.Length == 0
            ? "INSERT INTO Chats VALUES($id,$owner,$now,$body)"
            : "UPDATE Chats SET Body=$body,Updated=$now WHERE Owner=$owner AND Id=$id AND Body=$old";
        cmd.Parameters.AddWithValue("$id", turn.Result.ChatId!);
        cmd.Parameters.AddWithValue("$owner", owner);
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        cmd.Parameters.AddWithValue("$body", JsonSerializer.Serialize(previous.Append(turn), Json));
        if (previous.Length > 0) cmd.Parameters.AddWithValue("$old", JsonSerializer.Serialize(previous, Json));
        return cmd.ExecuteNonQuery() == 1;
    }

    public void Log(string actor, string action, string scope, int status, long ms)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT INTO Events VALUES($time,$actor,$action,$scope,$status,$ms)";
        cmd.Parameters.AddWithValue("$time", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        cmd.Parameters.AddWithValue("$actor", actor);
        cmd.Parameters.AddWithValue("$action", action);
        cmd.Parameters.AddWithValue("$scope", scope);
        cmd.Parameters.AddWithValue("$status", status);
        cmd.Parameters.AddWithValue("$ms", ms);
        cmd.ExecuteNonQuery();
    }

    public async Task<object> Report(CancellationToken ct)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT * FROM Events WHERE Time >= $since ORDER BY Time DESC LIMIT 10000";
        cmd.Parameters.AddWithValue("$since", DateTimeOffset.UtcNow.AddHours(-24).ToUnixTimeMilliseconds());
        using var r = cmd.ExecuteReader();
        List<AuditRow> rows = [];
        while (r.Read()) rows.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4), r.GetInt64(5)));
        r.Close();
        cmd.CommandText = """
            SELECT topic.value, SUM(Vote=1), SUM(Vote=-1)
            FROM Ratings, json_each(Scope) AS topic
            WHERE Updated >= $since GROUP BY topic.value ORDER BY SUM(Vote=-1) DESC
            """;
        List<object> feedback = [];
        using (var votes = cmd.ExecuteReader())
            while (votes.Read()) feedback.Add(new { id = votes.GetString(0), helpful = votes.GetInt32(1), unhelpful = votes.GetInt32(2) });
        var asks = rows.Where(e => e.Action == "ask").ToArray();
        var times = asks.Where(e => e.Status == 200).Select(e => e.Ms).Order().ToArray();
        return new
        {
            feedback,
            count = asks.Length,
            errors = asks.Count(e => e.Status >= 400),
            denied = rows.Count(e => e.Status == 403),
            p95 = times.Length > 0 ? times[(int)Math.Ceiling(times.Length * .95) - 1] : 0,
            topics = asks.SelectMany(e => e.Scope.Split(',', StringSplitOptions.RemoveEmptyEntries)).GroupBy(t => t)
                .Select(g => new { id = g.Key, count = g.Count() }).OrderByDescending(g => g.count),
            recent = rows.Take(25),
            gpu = await Gpu(ct)
        };
    }

    static async Task<int[]?> Gpu(CancellationToken ct)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo("nvidia-smi", "--query-gpu=utilization.gpu,memory.used,memory.total --format=csv,noheader,nounits")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            })!;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(2000);
            try
            {
                var line = await proc.StandardOutput.ReadLineAsync(deadline.Token);
                return line?.Split(',').Select(int.Parse).ToArray();
            }
            finally { if (!proc.HasExited) proc.Kill(); }
        }
        catch (Exception) { return null; }
    }
}
sealed class Retention(WorkspaceStore store) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (await timer.WaitForNextTickAsync(ct)) store.Cleanup();
    }
}
