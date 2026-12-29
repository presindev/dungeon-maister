using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Dm.Core.Campaign;

/// <summary>Shelf entry for one saved campaign branch.</summary>
public sealed record CampaignHeader(
    string CampaignId, string BranchId, string Title, string Summary, long Revision,
    long WorldMinutes, string UpdatedUtc, string RulepackId, string EngineVersion);

public sealed record CheckpointInfo(string CheckpointId, string CampaignId, string BranchId, string Label, long Revision, string CreatedUtc, bool Auto);

public sealed record StoredEvent(long Seq, long Revision, string Type, string Json);

/// <summary>One logged DM turn: what the model was shown, what it answered and what the engine made of it.</summary>
public sealed record TurnLogEntry(long Turn, long Revision, string Task, string ManifestJson, string? ContextText, string? ResponseJson, string? ValidationJson);

public sealed class StaleRevisionException : Exception
{
    public StaleRevisionException(long expected, long actual)
        : base($"Stale revision: expected {expected}, store has {actual}.") { }
}

/// <summary>
/// SQLite persistence for campaigns. The head state of a branch is one JSON document replaced atomically
/// with each commit; events and the transcript are append-only rows; checkpoints are immutable copies of a
/// head state. Restoring a checkpoint whose branch has moved on forks a new branch, so no future is lost.
/// The store knows nothing about the shape of the state: the session layer serialises it.
/// </summary>
public sealed class CampaignStore : IDisposable
{
    public const int SchemaVersion = 1;
    private readonly SqliteConnection _db;

    /// <summary>The database file this store was opened on.</summary>
    public string DatabasePath { get; }

    /// <summary>Saves of an earlier program keep other columns in tables of the same names. They are left exactly as they are.</summary>
    private void RefuseForeignFile(string path)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT (SELECT COUNT(*) FROM pragma_table_info('branches')), (SELECT COUNT(*) FROM pragma_table_info('branches') WHERE name IN ('campaign_id','state_json'))";
        using var r = cmd.ExecuteReader();
        r.Read();
        if (r.GetInt32(0) == 0 || r.GetInt32(1) == 2) return;
        r.Close();
        _db.Dispose();
        throw new InvalidDataException($"{path} holds saves of an earlier version in another format. It was not changed; choose another file.");
    }

    public CampaignStore(string path)
    {
        DatabasePath = path;
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
        _db.Open();
        RefuseForeignFile(path);   // before anything is written to it
        Exec("PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL; PRAGMA foreign_keys=ON;");
        Exec("""
            CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS branches (
              campaign_id TEXT NOT NULL, branch_id TEXT NOT NULL, title TEXT NOT NULL, summary TEXT NOT NULL,
              revision INTEGER NOT NULL, world_minutes INTEGER NOT NULL, updated_utc TEXT NOT NULL,
              rulepack_id TEXT NOT NULL, engine_version TEXT NOT NULL, state_json TEXT NOT NULL, state_sha TEXT NOT NULL,
              parent_branch TEXT, parent_revision INTEGER,
              PRIMARY KEY (campaign_id, branch_id));
            CREATE TABLE IF NOT EXISTS events (
              campaign_id TEXT NOT NULL, branch_id TEXT NOT NULL, seq INTEGER NOT NULL, revision INTEGER NOT NULL,
              type TEXT NOT NULL, json TEXT NOT NULL,
              PRIMARY KEY (campaign_id, branch_id, seq));
            CREATE TABLE IF NOT EXISTS requests (
              campaign_id TEXT NOT NULL, branch_id TEXT NOT NULL, request_id TEXT NOT NULL, revision INTEGER NOT NULL,
              input_sha TEXT NOT NULL, result_json TEXT NOT NULL,
              PRIMARY KEY (campaign_id, branch_id, request_id));
            CREATE TABLE IF NOT EXISTS checkpoints (
              checkpoint_id TEXT PRIMARY KEY, campaign_id TEXT NOT NULL, branch_id TEXT NOT NULL, label TEXT NOT NULL,
              revision INTEGER NOT NULL, created_utc TEXT NOT NULL, auto INTEGER NOT NULL,
              state_json TEXT NOT NULL, state_sha TEXT NOT NULL, event_seq INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS turn_log (
              campaign_id TEXT NOT NULL, branch_id TEXT NOT NULL, turn INTEGER NOT NULL, revision INTEGER NOT NULL,
              task TEXT NOT NULL, manifest_json TEXT NOT NULL, context_text TEXT, response_json TEXT, validation_json TEXT,
              PRIMARY KEY (campaign_id, branch_id, turn));
            """);
        var v = Scalar("SELECT value FROM meta WHERE key='schema'");
        if (v is null) Exec($"INSERT INTO meta(key,value) VALUES('schema','{SchemaVersion}')");
        else if (int.Parse((string)v) > SchemaVersion)
            throw new InvalidOperationException($"Save file schema {v} is newer than this build supports ({SchemaVersion}).");
    }

    public static string Sha(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    public IReadOnlyList<CampaignHeader> ListCampaigns()
    {
        var list = new List<CampaignHeader>();
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT campaign_id, branch_id, title, summary, revision, world_minutes, updated_utc, rulepack_id, engine_version FROM branches ORDER BY updated_utc DESC";
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new CampaignHeader(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt64(4), r.GetInt64(5), r.GetString(6), r.GetString(7), r.GetString(8)));
        return list;
    }

    /// <summary>Creates a campaign's first branch. Fails if it already exists.</summary>
    public void Create(CampaignHeader header, string stateJson, string utcNow)
    {
        using var tx = _db.BeginTransaction();
        Run(tx, """
            INSERT INTO branches(campaign_id, branch_id, title, summary, revision, world_minutes, updated_utc, rulepack_id, engine_version, state_json, state_sha)
            VALUES ($c,$b,$t,$s,$r,$w,$u,$rp,$ev,$j,$sha)
            """, ("$c", header.CampaignId), ("$b", header.BranchId), ("$t", header.Title), ("$s", header.Summary), ("$r", header.Revision),
            ("$w", header.WorldMinutes), ("$u", utcNow), ("$rp", header.RulepackId), ("$ev", header.EngineVersion), ("$j", stateJson), ("$sha", Sha(stateJson)));
        tx.Commit();
    }

    /// <summary>Loads the head state, verifying its checksum.</summary>
    public (CampaignHeader Header, string StateJson) Load(string campaignId, string branchId)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT title, summary, revision, world_minutes, updated_utc, rulepack_id, engine_version, state_json, state_sha FROM branches WHERE campaign_id=$c AND branch_id=$b";
        cmd.Parameters.AddWithValue("$c", campaignId);
        cmd.Parameters.AddWithValue("$b", branchId);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) throw new KeyNotFoundException($"No campaign {campaignId}/{branchId}.");
        var json = r.GetString(7);
        if (Sha(json) != r.GetString(8)) throw new InvalidDataException($"Save {campaignId}/{branchId} failed its checksum; restore a checkpoint.");
        return (new CampaignHeader(campaignId, branchId, r.GetString(0), r.GetString(1), r.GetInt64(2), r.GetInt64(3), r.GetString(4), r.GetString(5), r.GetString(6)), json);
    }

    /// <summary>The stored result of an earlier commit with this request id, or null. A reused id with different input throws.</summary>
    public string? FindRequest(string campaignId, string branchId, string requestId, string inputSha)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT input_sha, result_json FROM requests WHERE campaign_id=$c AND branch_id=$b AND request_id=$q";
        cmd.Parameters.AddWithValue("$c", campaignId);
        cmd.Parameters.AddWithValue("$b", branchId);
        cmd.Parameters.AddWithValue("$q", requestId);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        if (r.GetString(0) != inputSha) throw new InvalidOperationException($"Request id {requestId} was already used for a different command.");
        return r.GetString(1);
    }

    /// <summary>
    /// Atomically replaces the head state and appends events. <paramref name="expectedRevision"/> must equal the
    /// stored revision; the new revision is expected+1. Returns the new revision.
    /// </summary>
    public long Commit(CampaignHeader header, long expectedRevision, string stateJson, IReadOnlyList<(string Type, string Json)> events,
        string? requestId, string? inputSha, string? resultJson, string utcNow)
    {
        using var tx = _db.BeginTransaction(deferred: false);
        var current = Scalar("SELECT revision FROM branches WHERE campaign_id=$c AND branch_id=$b", tx, ("$c", header.CampaignId), ("$b", header.BranchId));
        if (current is null) throw new KeyNotFoundException($"No campaign {header.CampaignId}/{header.BranchId}.");
        if ((long)current != expectedRevision) throw new StaleRevisionException(expectedRevision, (long)current);
        long next = expectedRevision + 1;
        Run(tx, """
            UPDATE branches SET title=$t, summary=$s, revision=$r, world_minutes=$w, updated_utc=$u, state_json=$j, state_sha=$sha
            WHERE campaign_id=$c AND branch_id=$b
            """, ("$t", header.Title), ("$s", header.Summary), ("$r", next), ("$w", header.WorldMinutes), ("$u", utcNow),
            ("$j", stateJson), ("$sha", Sha(stateJson)), ("$c", header.CampaignId), ("$b", header.BranchId));
        long seq = (long)(Scalar("SELECT COALESCE(MAX(seq),0) FROM events WHERE campaign_id=$c AND branch_id=$b", tx, ("$c", header.CampaignId), ("$b", header.BranchId)) ?? 0L);
        foreach (var (type, json) in events)
            Run(tx, "INSERT INTO events(campaign_id, branch_id, seq, revision, type, json) VALUES ($c,$b,$q,$r,$t,$j)",
                ("$c", header.CampaignId), ("$b", header.BranchId), ("$q", ++seq), ("$r", next), ("$t", type), ("$j", json));
        if (requestId is not null)
            Run(tx, "INSERT INTO requests(campaign_id, branch_id, request_id, revision, input_sha, result_json) VALUES ($c,$b,$q,$r,$i,$j)",
                ("$c", header.CampaignId), ("$b", header.BranchId), ("$q", requestId), ("$r", next), ("$i", inputSha ?? ""), ("$j", resultJson ?? "{}"));
        tx.Commit();
        return next;
    }

    public IReadOnlyList<StoredEvent> ReadEvents(string campaignId, string branchId, long afterSeq = 0, int limit = 10000)
    {
        var list = new List<StoredEvent>();
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT seq, revision, type, json FROM events WHERE campaign_id=$c AND branch_id=$b AND seq>$a ORDER BY seq LIMIT $l";
        cmd.Parameters.AddWithValue("$c", campaignId);
        cmd.Parameters.AddWithValue("$b", branchId);
        cmd.Parameters.AddWithValue("$a", afterSeq);
        cmd.Parameters.AddWithValue("$l", limit);
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add(new StoredEvent(r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.GetString(3)));
        return list;
    }

    public CheckpointInfo CreateCheckpoint(string campaignId, string branchId, string label, bool auto, string checkpointId, string utcNow)
    {
        using var tx = _db.BeginTransaction();
        using var cmd = _db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT revision, state_json, state_sha FROM branches WHERE campaign_id=$c AND branch_id=$b";
        cmd.Parameters.AddWithValue("$c", campaignId);
        cmd.Parameters.AddWithValue("$b", branchId);
        long rev; string json, sha;
        using (var r = cmd.ExecuteReader())
        {
            if (!r.Read()) throw new KeyNotFoundException($"No campaign {campaignId}/{branchId}.");
            rev = r.GetInt64(0); json = r.GetString(1); sha = r.GetString(2);
        }
        long seq = (long)(Scalar("SELECT COALESCE(MAX(seq),0) FROM events WHERE campaign_id=$c AND branch_id=$b", tx, ("$c", campaignId), ("$b", branchId)) ?? 0L);
        Run(tx, "INSERT INTO checkpoints(checkpoint_id, campaign_id, branch_id, label, revision, created_utc, auto, state_json, state_sha, event_seq) VALUES ($i,$c,$b,$l,$r,$u,$a,$j,$s,$q)",
            ("$i", checkpointId), ("$c", campaignId), ("$b", branchId), ("$l", label), ("$r", rev), ("$u", utcNow), ("$a", auto ? 1 : 0), ("$j", json), ("$s", sha), ("$q", seq));
        tx.Commit();
        return new CheckpointInfo(checkpointId, campaignId, branchId, label, rev, utcNow, auto);
    }

    public IReadOnlyList<CheckpointInfo> ListCheckpoints(string campaignId)
    {
        var list = new List<CheckpointInfo>();
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT checkpoint_id, branch_id, label, revision, created_utc, auto FROM checkpoints WHERE campaign_id=$c ORDER BY created_utc DESC";
        cmd.Parameters.AddWithValue("$c", campaignId);
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add(new CheckpointInfo(r.GetString(0), campaignId, r.GetString(1), r.GetString(2), r.GetInt64(3), r.GetString(4), r.GetInt64(5) != 0));
        return list;
    }

    /// <summary>
    /// Returns the branch to continue from a checkpoint. If its branch is still at the checkpoint's state the same
    /// branch is reused; otherwise a new branch is forked from the checkpoint (events up to it are copied) and the
    /// original future stays intact.
    /// </summary>
    public string RestoreCheckpoint(string checkpointId, string newBranchId, string utcNow)
    {
        using var tx = _db.BeginTransaction(deferred: false);
        string campaignId, branchId, json, sha; long rev, seq;
        using (var cmd = _db.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT campaign_id, branch_id, revision, state_json, state_sha, event_seq FROM checkpoints WHERE checkpoint_id=$i";
            cmd.Parameters.AddWithValue("$i", checkpointId);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) throw new KeyNotFoundException($"No checkpoint {checkpointId}.");
            campaignId = r.GetString(0); branchId = r.GetString(1); rev = r.GetInt64(2); json = r.GetString(3); sha = r.GetString(4); seq = r.GetInt64(5);
        }
        if (Sha(json) != sha) throw new InvalidDataException($"Checkpoint {checkpointId} failed its checksum.");
        var headSha = Scalar("SELECT state_sha FROM branches WHERE campaign_id=$c AND branch_id=$b", tx, ("$c", campaignId), ("$b", branchId)) as string;
        if (headSha == sha) { tx.Commit(); return branchId; }
        Run(tx, """
            INSERT INTO branches(campaign_id, branch_id, title, summary, revision, world_minutes, updated_utc, rulepack_id, engine_version, state_json, state_sha, parent_branch, parent_revision)
            SELECT campaign_id, $nb, title, summary, $r, world_minutes, $u, rulepack_id, engine_version, $j, $s, branch_id, $r FROM branches WHERE campaign_id=$c AND branch_id=$b
            """, ("$nb", newBranchId), ("$r", rev), ("$u", utcNow), ("$j", json), ("$s", sha), ("$c", campaignId), ("$b", branchId));
        Run(tx, "INSERT INTO events(campaign_id, branch_id, seq, revision, type, json) SELECT campaign_id, $nb, seq, revision, type, json FROM events WHERE campaign_id=$c AND branch_id=$b AND seq<=$q",
            ("$nb", newBranchId), ("$c", campaignId), ("$b", branchId), ("$q", seq));
        tx.Commit();
        return newBranchId;
    }

    public void LogTurn(string campaignId, string branchId, long revision, string task, string manifestJson, string? contextText, string? responseJson, string? validationJson)
    {
        using var tx = _db.BeginTransaction();
        long turn = (long)(Scalar("SELECT COALESCE(MAX(turn),0) FROM turn_log WHERE campaign_id=$c AND branch_id=$b", tx, ("$c", campaignId), ("$b", branchId)) ?? 0L) + 1;
        Run(tx, "INSERT INTO turn_log(campaign_id, branch_id, turn, revision, task, manifest_json, context_text, response_json, validation_json) VALUES ($c,$b,$t,$r,$k,$m,$x,$p,$v)",
            ("$c", campaignId), ("$b", branchId), ("$t", turn), ("$r", revision), ("$k", task), ("$m", manifestJson),
            ("$x", (object?)contextText ?? DBNull.Value), ("$p", (object?)responseJson ?? DBNull.Value), ("$v", (object?)validationJson ?? DBNull.Value));
        tx.Commit();
    }

    /// <summary>The most recent logged turns of a branch, newest first.</summary>
    public IReadOnlyList<TurnLogEntry> ReadTurns(string campaignId, string branchId, int limit = 1)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT turn, revision, task, manifest_json, context_text, response_json, validation_json FROM turn_log WHERE campaign_id=$c AND branch_id=$b ORDER BY turn DESC LIMIT $n";
        cmd.Parameters.AddWithValue("$c", campaignId);
        cmd.Parameters.AddWithValue("$b", branchId);
        cmd.Parameters.AddWithValue("$n", limit);
        using var r = cmd.ExecuteReader();
        var list = new List<TurnLogEntry>();
        while (r.Read())
            list.Add(new TurnLogEntry(r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.GetString(3),
                r.IsDBNull(4) ? null : r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5), r.IsDBNull(6) ? null : r.GetString(6)));
        return list;
    }

    public TurnLogEntry? ReadLastTurn(string campaignId, string branchId) => ReadTurns(campaignId, branchId, 1).FirstOrDefault();

    /// <summary>Deletes one checkpoint (an immutable copy; branches and events are untouched). False when it does not exist.</summary>
    public bool DeleteCheckpoint(string campaignId, string checkpointId)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "DELETE FROM checkpoints WHERE campaign_id=$c AND checkpoint_id=$i";
        cmd.Parameters.AddWithValue("$c", campaignId);
        cmd.Parameters.AddWithValue("$i", checkpointId);
        return cmd.ExecuteNonQuery() > 0;
    }

    /// <summary>When and where each checkpoint of a campaign was taken (read from the stored state; for a save browser).</summary>
    public IReadOnlyDictionary<string, (long WorldMinutes, string LocationName)> CheckpointPlaces(string campaignId)
    {
        var map = new Dictionary<string, (long, string)>();
        using var cmd = _db.CreateCommand();
        cmd.CommandText = """
            SELECT checkpoint_id, json_extract(state_json,'$.world_minutes'),
                   json_extract(state_json, '$.locations."' || json_extract(state_json,'$.current_location_id') || '".name')
            FROM checkpoints WHERE campaign_id=$c
            """;
        cmd.Parameters.AddWithValue("$c", campaignId);
        using var r = cmd.ExecuteReader();
        while (r.Read()) map[r.GetString(0)] = (r.IsDBNull(1) ? 0 : r.GetInt64(1), r.IsDBNull(2) ? "" : r.GetString(2));
        return map;
    }

    /// <summary>Deletes one campaign with all its branches, events and checkpoints. Other campaigns are untouched.</summary>
    public void DeleteCampaign(string campaignId)
    {
        using var tx = _db.BeginTransaction();
        foreach (var table in new[] { "branches", "events", "requests", "checkpoints", "turn_log" })
            Run(tx, $"DELETE FROM {table} WHERE campaign_id=$c", ("$c", campaignId));
        tx.Commit();
    }

    private void Exec(string sql)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private object? Scalar(string sql, SqliteTransaction? tx = null, params (string, object)[] args)
    {
        using var cmd = _db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (k, v) in args) cmd.Parameters.AddWithValue(k, v);
        var result = cmd.ExecuteScalar();
        return result is DBNull ? null : result;
    }

    private void Run(SqliteTransaction tx, string sql, params (string, object)[] args)
    {
        using var cmd = _db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (k, v) in args) cmd.Parameters.AddWithValue(k, v);
        cmd.ExecuteNonQuery();
    }

    public void Dispose()
    {
        SqliteConnection.ClearPool(_db);
        _db.Dispose();
    }
}
