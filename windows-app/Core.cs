using Microsoft.Data.Sqlite;

namespace MahjongSeating;

public class ModeSettings
{
    public int StartPoints { get; set; }          // 持ち点（配給原点）
    public int BasePoints { get; set; }           // 基準点（返し点）
    public bool UseUma { get; set; } = true;
    public int[] Uma { get; set; } = new int[4];  // 1位～4位（3人麻雀は先頭3つ使用）
    public bool UseYakitori { get; set; }
    public int Yakitori { get; set; } = 5;        // 焼き鳥ペナルティ
    public bool UseTobi { get; set; } = true;
    public int Tobi { get; set; } = 10;           // トビペナルティ
}

public class AppSettings
{
    public ModeSettings M3 { get; set; } = new() { StartPoints = 35000, BasePoints = 40000, Uma = new[] { 10, 0, -10, 0 } };
    public ModeSettings M4 { get; set; } = new() { StartPoints = 25000, BasePoints = 30000, Uma = new[] { 20, 10, -10, -20 } };
    public bool PoolToFirst { get; set; } = true; // 焼き鳥・トビの罰点を1位に加算（ゼロサム）
}

public class GameRow
{
    public int Round, Tbl, Seat, Player;
    public int? Raw, Pos, Score;
    public int Yaki;
}

public class Db : IDisposable
{
    readonly SqliteConnection c;

    public Db(string path)
    {
        c = new SqliteConnection($"Data Source={path}");
        c.Open();
        Exec(@"CREATE TABLE IF NOT EXISTS meta(k TEXT PRIMARY KEY, v TEXT);
               CREATE TABLE IF NOT EXISTS players(id INTEGER PRIMARY KEY, name TEXT NOT NULL);
               CREATE TABLE IF NOT EXISTS games(
                   rd INTEGER, tbl INTEGER, seat INTEGER, player INTEGER,
                   raw INTEGER NULL, yaki INTEGER NOT NULL DEFAULT 0,
                   pos INTEGER NULL, score INTEGER NULL,
                   PRIMARY KEY(rd, tbl, seat));");
    }

    SqliteCommand Cmd(string sql, object[] a)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        for (int i = 0; i < a.Length; i++)
            cmd.Parameters.AddWithValue("@p" + i, a[i] ?? DBNull.Value);
        return cmd;
    }

    public void Exec(string sql, params object[] a)
    {
        using var cmd = Cmd(sql, a);
        cmd.ExecuteNonQuery();
    }

    public List<object[]> Rows(string sql, params object[] a)
    {
        using var cmd = Cmd(sql, a);
        using var r = cmd.ExecuteReader();
        var list = new List<object[]>();
        while (r.Read())
        {
            var row = new object[r.FieldCount];
            r.GetValues(row);
            list.Add(row);
        }
        return list;
    }

    public string GetMeta(string k)
    {
        var r = Rows("SELECT v FROM meta WHERE k=@p0", k);
        return r.Count == 0 ? null : (string)r[0][0];
    }

    public void SetMeta(string k, string v) =>
        Exec("INSERT INTO meta(k,v) VALUES(@p0,@p1) ON CONFLICT(k) DO UPDATE SET v=excluded.v", k, v);

    public void Dispose()
    {
        c.Dispose();
        SqliteConnection.ClearAllPools();
    }
}

public static class Scoring
{
    /// <summary>1卓分のスコア計算。配列は席順（東・南・西・北）。</summary>
    public static int[] Calc(int[] raw, bool[] yaki, ModeSettings m, bool pool, out int[] pos)
    {
        int n = raw.Length;
        // 素点の高い順。同点は席順（起家に近い方）が上位
        var order = Enumerable.Range(0, n).OrderByDescending(i => raw[i]).ThenBy(i => i).ToArray();
        pos = new int[n];
        for (int r = 0; r < n; r++) pos[order[r]] = r + 1;

        var s = new int[n];
        int sumOthers = 0;
        for (int r = 1; r < n; r++)
        {
            int i = order[r];
            double d = (raw[i] - m.BasePoints) / 1000.0;
            s[i] = d >= 0 ? (int)Math.Ceiling(d)      // プラスは切り上げ
                          : (int)Math.Truncate(d);    // マイナスは切り捨て（0に近づける）
            sumOthers += s[i];
        }
        s[order[0]] = -sumOthers;                      // 1位 = 2位以下の合計の逆数

        if (m.UseUma)
            for (int r = 0; r < n; r++) s[order[r]] += m.Uma[r];

        int penalty = 0;
        for (int i = 0; i < n; i++)
        {
            if (m.UseYakitori && yaki[i]) { s[i] -= m.Yakitori; penalty += m.Yakitori; }
            if (m.UseTobi && raw[i] < 0) { s[i] -= m.Tobi; penalty += m.Tobi; }
        }
        if (pool) s[order[0]] += penalty;
        return s;
    }
}

public static class Seating
{
    /// <summary>
    /// これまでの同卓回数(meet)を考慮し、同卓回数が偏らないよう席を決める（山登り法）。
    /// 戻り値: [卓][席] = 参加者インデックス
    /// </summary>
    public static int[][] Make(int n, int tables, int k, int[,] meet, Random rnd)
    {
        int best = int.MaxValue;
        int[] bestPerm = null;
        for (int restart = 0; restart < 40; restart++)
        {
            var perm = Enumerable.Range(0, n).OrderBy(_ => rnd.Next()).ToArray();
            int cost = Cost(perm, k, meet);
            for (int it = 0; it < 5000; it++)
            {
                int a = rnd.Next(n), b = rnd.Next(n);
                if (a / k == b / k) continue;
                (perm[a], perm[b]) = (perm[b], perm[a]);
                int nc = Cost(perm, k, meet);
                if (nc <= cost) cost = nc;
                else (perm[a], perm[b]) = (perm[b], perm[a]);
            }
            if (cost < best) { best = cost; bestPerm = (int[])perm.Clone(); }
            if (best == 0) break;
        }

        var result = new int[tables][];
        for (int t = 0; t < tables; t++)
            result[t] = bestPerm.Skip(t * k).Take(k).OrderBy(_ => rnd.Next()).ToArray(); // 席順はランダム
        return result;
    }

    static int Cost(int[] perm, int k, int[,] meet)
    {
        int cost = 0;
        for (int t = 0; t < perm.Length / k; t++)
            for (int i = 0; i < k; i++)
                for (int j = i + 1; j < k; j++)
                {
                    int m = meet[perm[t * k + i], perm[t * k + j]] + 1;
                    cost += m * m;
                }
        return cost;
    }
}
