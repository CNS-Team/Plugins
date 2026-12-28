using Microsoft.Data.Sqlite;
using TShockAPI;

namespace PlayerReward;

// Reuse the TShock database for all three worlds. Never create a second database.
internal sealed class SponsorStore
{
    private readonly string connectionString;
    internal SponsorStore(string file, bool create = true)
    {
        connectionString = new SqliteConnectionStringBuilder {
            DataSource = file, Mode = SqliteOpenMode.ReadWrite, DefaultTimeout = 2, Pooling = false
        }.ToString();
        using var db = Open();
        using var schema = db.CreateCommand();
        schema.CommandText = """
            CREATE TABLE IF NOT EXISTS PlayerRewardClaim (
              PlayerName VARCHAR(200) NOT NULL,
              PackType VARCHAR(32) NOT NULL,
              PackName VARCHAR(200) NOT NULL,
              ClaimedAt DATETIME NOT NULL,
              PRIMARY KEY(PlayerName,PackType,PackName)
            )
            """;
        if (create) schema.ExecuteNonQuery();
        schema.CommandText = "SELECT PlayerName, PackType, PackName, ClaimedAt FROM PlayerRewardClaim LIMIT 0";
        using (schema.ExecuteReader()) { }
        schema.CommandText = "SELECT name FROM pragma_table_info('PlayerRewardClaim') WHERE pk>0 ORDER BY pk";
        using (var columns = schema.ExecuteReader())
        {
            var key = new List<string>();
            while (columns.Read()) key.Add(columns.GetString(0));
            if (!key.SequenceEqual(["PlayerName", "PackType", "PackName"], StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("领取记录主键不匹配，已停止发放。");
        }
        schema.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='PlayerReward' COLLATE NOCASE";
        legacy = (long)schema.ExecuteScalar()! != 0;
        // Check the legacy layout now. A read error must never be treated as an empty claim history.
        if (legacy) {
            schema.CommandText = "SELECT Name,obtained_sponsor_packs FROM PlayerReward LIMIT 0";
            using var probe = schema.ExecuteReader();
        }
    }

    private readonly bool legacy;
    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connectionString);
        try { db.Open(); return db; }
        catch { db.Dispose(); throw; }
    }

    // 领取记录沿用首次发布的包名，回退旧版本也不能重复领取。
    private static readonly Dictionary<string, string> ClaimKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["萤火"] = "会员", ["萤火(困难)"] = "会员(困难)",
        ["银辉"] = "流银", ["银辉(困难)"] = "流银(困难)",
        ["金曜"] = "流金", ["金曜(困难)"] = "流金(困难)",
        ["星冕"] = "流星", ["星冕(困难)"] = "流星(困难)",
        ["苍穹"] = "流尊", ["苍穹(困难)"] = "流尊(困难)",
    };
    internal static string ClaimKey(string pack) => ClaimKeys.GetValueOrDefault(pack, pack);

    internal HashSet<string> Read(string name)
    {
        using var db=Open();
        return Read(db,null,name);
    }

    private HashSet<string> Read(SqliteConnection db, SqliteTransaction? tx, string name)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var cmd=db.CreateCommand();
        cmd.Transaction=tx;
        cmd.Parameters.AddWithValue("$name",name);
        cmd.CommandText="SELECT PackName FROM PlayerRewardClaim WHERE PlayerName=$name COLLATE NOCASE AND PackType='Sponsor'";
        using (var rd=cmd.ExecuteReader()) while(rd.Read()) result.Add(rd.GetString(0));
        if(legacy) {
            cmd.CommandText="SELECT obtained_sponsor_packs FROM PlayerReward WHERE Name=$name COLLATE NOCASE";
            using var rd=cmd.ExecuteReader();
            while(rd.Read()) if(!rd.IsDBNull(0))
                result.UnionWith(rd.GetString(0).Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries));
        }
        foreach (var (label, key) in ClaimKeys)
        {
            if (result.Contains(key)) result.Add(label);
            else if (result.Contains(label)) result.Add(key);
        }
        return result;
    }

    internal bool TryClaim(string name,string pack)
    {
        using var db=Open();
        using var tx=db.BeginTransaction(deferred:false);
        if(Read(db,tx,name).Contains(pack)) return false;
        using var cmd=db.CreateCommand();
        cmd.Transaction=tx;
        cmd.CommandText="INSERT INTO PlayerRewardClaim (PlayerName,PackType,PackName,ClaimedAt) VALUES ($name,'Sponsor',$pack,datetime('now','localtime'))";
        cmd.Parameters.AddWithValue("$name",name);
        cmd.Parameters.AddWithValue("$pack",ClaimKey(pack));
        if(cmd.ExecuteNonQuery()!=1) return false;
        tx.Commit();
        return true;
    }
}
