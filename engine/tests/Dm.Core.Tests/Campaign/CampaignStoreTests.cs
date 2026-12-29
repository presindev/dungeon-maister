using Dm.Core.Campaign;
using Xunit;

namespace Dm.Core.Tests.Campaign;

public sealed class CampaignStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dm-store-" + Guid.NewGuid().ToString("N"));
    private string DbPath => Path.Combine(_dir, "campaigns.sqlite");
    private static CampaignHeader Header(long rev = 0) => new("c1", "main", "Title", "Summary", rev, 0, "", "srd-5.2.1", "0.1");

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void A_file_in_an_older_format_is_refused_and_left_untouched()
    {
        Directory.CreateDirectory(_dir);
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={DbPath};Pooling=False"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "CREATE TABLE branches (campaign TEXT, branch TEXT, state TEXT, hash TEXT); INSERT INTO branches VALUES ('old','main','{}','x');";
            cmd.ExecuteNonQuery();
        }
        byte[] before = File.ReadAllBytes(DbPath);
        Assert.Throws<InvalidDataException>(() => new CampaignStore(DbPath));
        Assert.Equal(before, File.ReadAllBytes(DbPath));
    }

    [Fact]
    public void Commit_advances_revision_and_survives_reopen()
    {
        using (var s = new CampaignStore(DbPath))
        {
            s.Create(Header(), "{\"a\":1}", "t0");
            long r = s.Commit(Header(), 0, "{\"a\":2}", new[] { ("x", "{}"), ("y", "{}") }, "req1", "in", "{\"ok\":true}", "t1");
            Assert.Equal(1, r);
        }
        using var s2 = new CampaignStore(DbPath);
        var (h, json) = s2.Load("c1", "main");
        Assert.Equal(1, h.Revision);
        Assert.Equal("{\"a\":2}", json);
        Assert.Equal(2, s2.ReadEvents("c1", "main").Count);
        Assert.Equal("{\"ok\":true}", s2.FindRequest("c1", "main", "req1", "in"));
    }

    [Fact]
    public void Stale_revision_is_rejected_and_nothing_changes()
    {
        using var s = new CampaignStore(DbPath);
        s.Create(Header(), "{}", "t0");
        s.Commit(Header(), 0, "{\"n\":1}", Array.Empty<(string, string)>(), null, null, null, "t1");
        Assert.Throws<StaleRevisionException>(() => s.Commit(Header(), 0, "{\"n\":9}", new[] { ("x", "{}") }, null, null, null, "t2"));
        Assert.Equal("{\"n\":1}", s.Load("c1", "main").StateJson);
        Assert.Empty(s.ReadEvents("c1", "main"));
    }

    [Fact]
    public void Request_id_reuse_with_other_input_throws()
    {
        using var s = new CampaignStore(DbPath);
        s.Create(Header(), "{}", "t0");
        s.Commit(Header(), 0, "{}", Array.Empty<(string, string)>(), "r", "sha-a", "{}", "t1");
        Assert.Throws<InvalidOperationException>(() => s.FindRequest("c1", "main", "r", "sha-b"));
        Assert.Null(s.FindRequest("c1", "main", "other", "sha-a"));
    }

    [Fact]
    public void Restore_reuses_unchanged_branch_and_forks_when_moved_on()
    {
        using var s = new CampaignStore(DbPath);
        s.Create(Header(), "{\"n\":0}", "t0");
        s.Commit(Header(), 0, "{\"n\":1}", new[] { ("e1", "{}") }, null, null, null, "t1");
        s.CreateCheckpoint("c1", "main", "before the bridge", false, "cp1", "t1");
        Assert.Equal("main", s.RestoreCheckpoint("cp1", "b2", "t2"));
        s.Commit(Header(), 1, "{\"n\":2}", new[] { ("e2", "{}") }, null, null, null, "t3");
        Assert.Equal("b2", s.RestoreCheckpoint("cp1", "b2", "t4"));
        Assert.Equal("{\"n\":1}", s.Load("c1", "b2").StateJson);
        Assert.Equal(1, s.Load("c1", "b2").Header.Revision);
        Assert.Single(s.ReadEvents("c1", "b2"));
        Assert.Equal("{\"n\":2}", s.Load("c1", "main").StateJson);
        Assert.Equal(2, s.ReadEvents("c1", "main").Count);
    }

    [Fact]
    public void Delete_removes_only_that_campaign()
    {
        using var s = new CampaignStore(DbPath);
        s.Create(Header(), "{}", "t0");
        s.Create(Header() with { CampaignId = "c2" }, "{}", "t0");
        s.CreateCheckpoint("c1", "main", "x", true, "cp", "t0");
        s.DeleteCampaign("c1");
        Assert.Single(s.ListCampaigns());
        Assert.Empty(s.ListCheckpoints("c1"));
        Assert.Throws<KeyNotFoundException>(() => s.Load("c1", "main"));
    }
}
