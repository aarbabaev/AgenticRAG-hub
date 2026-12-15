using Microsoft.Data.Sqlite;
using System.Text.RegularExpressions;
using System.Text.Json;

internal sealed class FileIndex
{
    readonly string connection;
    readonly Uri endpoint;
    readonly string model;
    readonly SemaphoreSlim writer = new(1);
    static readonly HttpClient Client = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false });

    public FileIndex(string topic, IConfiguration config)
    {
        var folder = config["DocumentStore"]!;
        Directory.CreateDirectory(folder);
        connection = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(folder, topic + ".db"),
            ForeignKeys = true
        }.ToString();
        endpoint = new Uri(new Uri(config["Embeddings:Endpoint"]!), "/api/embed");
        if (endpoint.Scheme != "http" || !(endpoint.IsLoopback || endpoint.Host == "host.docker.internal"))
            throw new InvalidOperationException("Local embeddings required.");
        model = config["Embeddings:Model"]!;
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Files (
                Id TEXT PRIMARY KEY, Name TEXT COLLATE NOCASE UNIQUE, Version INTEGER, Model TEXT, Content BLOB
            );
            CREATE TABLE IF NOT EXISTS Chunks (
                FileId TEXT REFERENCES Files(Id) ON DELETE CASCADE,
                Seq INTEGER, Locator TEXT, Body TEXT, Page INTEGER, Vector BLOB,
                PRIMARY KEY(FileId,Seq)
            );
            """;
        cmd.ExecuteNonQuery();
    }

    SqliteConnection Open()
    {
        var db = new SqliteConnection(connection);
        db.Open();
        return db;
    }

    async Task<float[][]> Embed(string[] input, CancellationToken ct)
    {
        using var response = await Client.PostAsJsonAsync(endpoint, new { model, input, truncate = false }, ct);
        response.EnsureSuccessStatusCode();
        using var json = await response.Content.ReadFromJsonAsync<JsonDocument>(ct);
        var vectors = json!.RootElement.GetProperty("embeddings").Deserialize<float[][]>()!;
        if (vectors.Length != input.Length || vectors.Any(v => v.Length == 0)) throw new InvalidDataException();
        return vectors;
    }

    public List<object> List()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT Id,Name,Version,COUNT(*) FROM Files JOIN Chunks ON Id=FileId GROUP BY Id ORDER BY Name
            """;
        using var reader = cmd.ExecuteReader();
        List<object> result = [];
        while (reader.Read()) result.Add(new { id = reader[0], name = reader[1], version = reader[2], chunks = reader[3] });
        return result;
    }

    public async Task<IResult> Upload(string name, HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength is null or <= 0 or > 10485760 ||
            !Regex.IsMatch(name, @"\A[^/\\\x00-\x1f]{1,115}\.(pdf|docx|xlsx)\z", RegexOptions.IgnoreCase))
            return Results.BadRequest(new { error = "Choose a PDF, DOCX or XLSX up to 10 MiB." });
        if (!await writer.WaitAsync(0, ct))
            return Results.Conflict(new { error = "Another file is being indexed. Try again shortly." });
        try
        {
            using var buffer = new MemoryStream();
            await request.Body.CopyToAsync(buffer, ct);
            var bytes = buffer.ToArray();
            Passage[] parts;
            try { parts = Extraction.Read(name, bytes); }
            catch (Exception) { return Results.BadRequest(new { error = "Unsupported, damaged, encrypted or oversized file." }); }
            if (parts.Length == 0) return Results.BadRequest(new { error = "No readable text. Scanned PDFs require OCR first." });
            List<float[]> vectors = [];
            try
            {
                foreach (var batch in parts.Chunk(16))
                    vectors.AddRange(await Embed(batch.Select(p => "search_document: " + p.Text).ToArray(), ct));
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                return Results.Json(new { error = "Embedding failed. Check Ollama and the embedding model." }, statusCode: 503);
            }
            ct.ThrowIfCancellationRequested();
            using var db = Open();
            using var tx = db.BeginTransaction();
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            var id = Guid.NewGuid().ToString("N");
            cmd.CommandText = "SELECT coalesce(max(Version),0)+1 FROM Files WHERE Name=$name";
            cmd.Parameters.AddWithValue("$name", name);
            var version = (long)cmd.ExecuteScalar()!;
            cmd.CommandText = "DELETE FROM Files WHERE Name=$name; INSERT INTO Files VALUES($id,$name,$v,$model,$bytes)";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$v", version);
            cmd.Parameters.AddWithValue("$model", model);
            cmd.Parameters.AddWithValue("$bytes", bytes);
            cmd.ExecuteNonQuery();
            for (int i = 0; i < parts.Length; i++)
            {
                var part = parts[i];
                cmd.Parameters.Clear();
                cmd.CommandText = "INSERT INTO Chunks VALUES($id,$seq,$loc,$body,$page,$vec)";
                cmd.Parameters.AddWithValue("$id", id);
                cmd.Parameters.AddWithValue("$seq", i);
                cmd.Parameters.AddWithValue("$loc", part.Locator);
                cmd.Parameters.AddWithValue("$body", part.Text);
                cmd.Parameters.AddWithValue("$page", (object?)part.Page ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$vec", System.Runtime.InteropServices.MemoryMarshal.AsBytes(vectors[i].AsSpan()).ToArray());
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
            return Results.Ok(new { id, version, chunks = parts.Length });
        }
        finally { writer.Release(); }
    }

    public IResult Delete(string id)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "DELETE FROM Files WHERE Id=$id";
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteNonQuery() == 1 ? Results.Ok(new { deleted = true }) : Results.NotFound();
    }

    public IResult Source(string id, int? seq)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.Parameters.AddWithValue("$id", id);
        cmd.CommandText = "SELECT Name,Content FROM Files WHERE Id=$id";
        using var row = cmd.ExecuteReader();
        if (!row.Read()) return Results.NotFound();
        var name = row.GetString(0);
        if (name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            return Results.Bytes((byte[])row[1], "application/pdf");
        if (seq == null) return Results.File((byte[])row[1], "application/octet-stream", name);
        row.Close();
        cmd.Parameters.AddWithValue("$seq", seq);
        cmd.CommandText = "SELECT Locator,Body FROM Chunks WHERE FileId=$id AND Seq=$seq";
        using var part = cmd.ExecuteReader();
        return part.Read() ? Results.Text($"{name} — {part[0]}\n\n{part[1]}", "text/plain") : Results.NotFound();
    }

    static readonly HashSet<string> Stop = "the and are this what when does which for how with from who can our has that will was".Split(' ').ToHashSet();

    static HashSet<string> Tokens(string text) => Regex.Matches(text.ToLowerInvariant(), @"[\p{L}\d]+")
        .Select(m => m.Value).Where(w => w.Length > 2 && !Stop.Contains(w)).ToHashSet();

    public async Task<Document[]> Search(string question, CancellationToken ct)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT EXISTS(SELECT 1 FROM Files)";
        if ((long)cmd.ExecuteScalar()! == 0) return [];
        var tokens = Tokens(question);
        var query = (await Embed(["search_query: " + question], ct))[0];
        cmd.CommandText = """
            SELECT Id,Name,Version,Seq,Locator,Body,Page,Vector
            FROM Files JOIN Chunks ON FileId=Id WHERE Model=$model
            """;
        cmd.Parameters.AddWithValue("$model", model);
        using var rows = cmd.ExecuteReader();
        List<(double Score, Document Hit)> matches = [];
        while (rows.Read())
        {
            ct.ThrowIfCancellationRequested();
            var body = rows.GetString(5);
            var vector = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(((byte[])rows[7]).AsSpan());
            if (vector.Length != query.Length) continue;
            // Ollama /api/embed returns unit vectors.
            double cosine = 0;
            for (int i = 0; i < query.Length; i++) cosine += vector[i] * query[i];
            var words = Tokens(body);
            int shared = tokens.Count(words.Contains);
            double score = cosine + 0.24 * shared / Math.Max(1.0, tokens.Count);
            if (score < 0.56 || shared == 0 && cosine < 0.64) continue;
            var suffix = rows.IsDBNull(6) ? "?seq=" + rows[3] : "#page=" + rows[6];
            matches.Add((score, new Document($"{rows[1]} · v{rows[2]} · {rows[4]}", body, [], rows.GetString(0) + suffix)));
        }
        if (matches.Count == 0) return [];
        if (tokens.Contains("projects"))
        {
            var portfolio = matches.Where(m => m.Hit.Text.Contains("Project:", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(m=>m.Score).Take(6).Select(m=>m.Hit).ToArray();
            if (portfolio.Length > 0) return portfolio;
        }
        var threshold = matches.Max(m => m.Score) - 0.095;
        return matches.Where(m => m.Score >= threshold).OrderByDescending(m => m.Score).Take(3).Select(m => m.Hit).ToArray();
    }
}
