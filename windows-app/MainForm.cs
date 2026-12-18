using System.Text.Json;
using ClosedXML.Excel;

namespace MahjongSeating;

public class TotalRow
{
    public string Name;
    public int?[] Per;
    public int Total, Rank, P;   // P = 参加者番号（グラフの色に使う）
}

public class MainForm : Form
{
    Db db;
    AppSettings st = new();
    int mode = 4, tables = 1, k = 4;
    string tName = "", tDate = "";
    List<string> names = new();
    List<GameRow> games = new();
    readonly Random rnd = new();
    bool loading;
    bool syncing;   // 表と卓の図の相互反映中フラグ
    readonly FlowLayoutPanel tablePanel = new();
    readonly Dictionary<(int, int), SeatBox> seatBoxes = new();
    readonly Dictionary<int, (Label sum, Label diff, Label exp)> sumLabels = new();

    readonly Label info = new();
    readonly ComboBox cmbRound = new();
    readonly Button btnSave = new(), btnNext = new(), btnBulk = new();
    readonly Panel chartHost = new();
    readonly PictureBox chartBox = new();
    readonly DataGridView grid = new(), gridTotal = new(), gridMeet = new(), gridRank = new();
    readonly TabControl tabs = new();

    static string AppDir => Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
    static string DataDir => Path.Combine(AppDir, "data");
    static string DefaultSettingsPath => Path.Combine(AppDir, "settings.json");

    ModeSettings Cur() => mode == 3 ? st.M3 : st.M4;
    static string SeatName(int s) => "東南西北"[s].ToString();
    static int? N(object o) => o is DBNull ? null : Convert.ToInt32(o);
    static string Sg(int v) => v > 0 ? "+" + v : v.ToString();

    public MainForm()
    {
        Text = "麻雀 席決め・スコア管理";
        Width = 1000; Height = 700;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Meiryo UI", 10);

        var ms = new MenuStrip();
        var f = new ToolStripMenuItem("ファイル");
        f.DropDownItems.Add("新規大会", null, (s, e) => NewTournament());
        f.DropDownItems.Add("大会を開く", null, (s, e) => OpenTournament());
        f.DropDownItems.Add("Excel出力", null, (s, e) => ExportExcel());
        f.DropDownItems.Add("卓組表を画像で保存（JPG）", null, (s, e) => SaveSeatingImage());
        f.DropDownItems.Add("グラフを画像で保存（JPG）", null, (s, e) => SaveChartImage());
        f.DropDownItems.Add("終了", null, (s, e) => Close());
        ms.Items.Add(f);
        ms.Items.Add(new ToolStripMenuItem("設定", null, (s, e) => ShowSettings()));
        MainMenuStrip = ms;

        try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var tp1 = new TabPage("対局（表）");
        var tpD = new TabPage("対局（卓表示）");
        var tp2 = new TabPage("集計");
        var tpG = new TabPage("グラフ");
        var tp3 = new TabPage("同卓回数");
        var tpK = new TabPage("着順集計");

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(5) };
        cmbRound.DropDownStyle = ComboBoxStyle.DropDownList;
        cmbRound.Width = 70;
        btnSave.Text = "スコア計算・保存"; btnSave.AutoSize = true;
        btnNext.AutoSize = true;
        btnBulk.Text = "まとめて席決め"; btnBulk.AutoSize = true;
        info.AutoSize = true; info.Padding = new Padding(10, 6, 0, 0);
        bar.Controls.Add(new Label { Text = "ラウンド", AutoSize = true, Padding = new Padding(0, 6, 0, 0) });
        bar.Controls.AddRange(new Control[] { cmbRound, btnSave, btnNext, btnBulk, info });

        SetupGrid(grid, false);
        grid.EditMode = DataGridViewEditMode.EditOnEnter;
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "tbl", HeaderText = "卓", ReadOnly = true, FillWeight = 40 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "seat", HeaderText = "席", ReadOnly = true, FillWeight = 40 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "name", HeaderText = "参加者", ReadOnly = true, FillWeight = 120 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "raw", HeaderText = "素点", FillWeight = 80 });
        grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "yaki", HeaderText = "焼鳥", FillWeight = 50 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "pos", HeaderText = "順位", ReadOnly = true, FillWeight = 50 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "score", HeaderText = "スコア", ReadOnly = true, FillWeight = 70 });
        tp1.Controls.Add(grid);

        tablePanel.Dock = DockStyle.Fill;
        tablePanel.AutoScroll = true;
        tablePanel.BackColor = Color.FromArgb(240, 240, 240);
        tpD.Controls.Add(tablePanel);

        SetupGrid(gridTotal, true);
        tp2.Controls.Add(gridTotal);
        chartHost.Dock = DockStyle.Fill;
        chartHost.AutoScroll = true;
        chartHost.BackColor = Color.White;
        chartBox.SizeMode = PictureBoxSizeMode.Normal;
        chartBox.Location = new Point(0, 0);
        chartHost.Controls.Add(chartBox);
        chartHost.Resize += (s, e) => RefreshChart();
        tpG.Controls.Add(chartHost);

        SetupGrid(gridMeet, true);
        tp3.Controls.Add(gridMeet);
        SetupGrid(gridRank, true);
        tpK.Controls.Add(gridRank);

        tabs.Dock = DockStyle.Fill;
        tabs.TabPages.AddRange(new[] { tp1, tpD, tp2, tpG, tpK, tp3 });
        tabs.SelectedIndex = 1;   // 起動時は「対局（卓表示）」
        tabs.Enabled = false;
        Controls.Add(tabs);
        Controls.Add(bar);   // ラウンド選択・保存ボタンは全タブ共通
        Controls.Add(ms);

        grid.CellValueChanged += GridCellChanged;
        grid.CurrentCellDirtyStateChanged += (s, e) =>
        {
            if (grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewCheckBoxCell)
                grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };

        info.Text = "「ファイル」→「新規大会」または「大会を開く」から始めてください。";
        btnSave.Enabled = btnNext.Enabled = btnBulk.Enabled = false;

        cmbRound.SelectedIndexChanged += (s, e) => { if (!loading) RefreshGrid(); };
        btnSave.Click += (s, e) => SaveScores();
        btnNext.Click += (s, e) => NewRound();
        btnBulk.Click += (s, e) => BulkSeating();
        FormClosed += (s, e) => db?.Dispose();
    }

    static void SetupGrid(DataGridView g, bool ro)
    {
        g.Dock = DockStyle.Fill;
        g.AllowUserToAddRows = false;
        g.AllowUserToDeleteRows = false;
        g.RowHeadersVisible = false;
        g.ReadOnly = ro;
        g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        // 列見出しクリックによる並べ替えは無効（文字列と数値が混在する行があり、例外になるため）
        g.ColumnAdded += (s, e) => e.Column.SortMode = DataGridViewColumnSortMode.NotSortable;
    }

    // ---------- 大会の作成・読み込み ----------

    void NewTournament()
    {
        using var f = new NewForm();
        if (f.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            Directory.CreateDirectory(DataDir);
            string safe = string.Concat(f.TName.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
            string path = Path.Combine(DataDir, $"{safe}_{f.TDate}.db");
            if (File.Exists(path))
            {
                MessageBox.Show("同じ大会名・日付のファイルが既にあります。\n大会名か日付を変えてください。", "確認", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            db?.Dispose();
            db = new Db(path);
            st = LoadDefaultSettings();
            db.SetMeta("name", f.TName);
            db.SetMeta("date", f.TDate);
            db.SetMeta("mode", f.Mode.ToString());
            db.SetMeta("tables", f.Tables.ToString());
            db.SetMeta("settings", JsonSerializer.Serialize(st));
            for (int i = 0; i < f.Names.Count; i++)
                db.Exec("INSERT INTO players(id,name) VALUES(@p0,@p1)", i, f.Names[i]);
            LoadTournament();
        }
        catch (Exception ex)
        {
            MessageBox.Show("大会の作成に失敗しました。\n" + ex.Message, "エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void OpenTournament()
    {
        Directory.CreateDirectory(DataDir);
        using var ofd = new OpenFileDialog { InitialDirectory = DataDir, Filter = "大会ファイル (*.db)|*.db" };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            db?.Dispose();
            db = new Db(ofd.FileName);
            if (db.GetMeta("name") == null) throw new Exception("大会ファイルではありません。");
            LoadTournament();
        }
        catch (Exception ex)
        {
            MessageBox.Show("大会ファイルを開けませんでした。\n" + ex.Message, "エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    static AppSettings LoadDefaultSettings()
    {
        try
        {
            if (File.Exists(DefaultSettingsPath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(DefaultSettingsPath)) ?? new AppSettings();
        }
        catch { }
        return new AppSettings();
    }

    void LoadTournament()
    {
        tName = db.GetMeta("name");
        tDate = db.GetMeta("date");
        mode = int.Parse(db.GetMeta("mode"));
        k = mode;
        tables = int.Parse(db.GetMeta("tables"));
        try { st = JsonSerializer.Deserialize<AppSettings>(db.GetMeta("settings")) ?? new AppSettings(); }
        catch { st = new AppSettings(); }
        names = db.Rows("SELECT name FROM players ORDER BY id").Select(r => (string)r[0]).ToList();
        Text = $"麻雀 席決め・スコア管理 - {tName} ({tDate})";
        tabs.Enabled = true;
        RefreshAll();
    }

    // ---------- 設定 ----------

    void ShowSettings()
    {
        using var f = new SettingsForm(st);
        if (f.ShowDialog(this) != DialogResult.OK) return;
        st = f.Result;
        var json = JsonSerializer.Serialize(st);
        try { File.WriteAllText(DefaultSettingsPath, json); } catch { }   // 次回以降の新規大会の初期値
        if (db != null)
        {
            db.SetMeta("settings", json);
            RecalcAll();      // 入力済みの対局も新しい設定で再計算
            RefreshAll();
        }
    }

    // ---------- データ読み込み・再計算 ----------

    void LoadGames()
    {
        games.Clear();
        foreach (var r in db.Rows("SELECT rd,tbl,seat,player,raw,yaki,pos,score FROM games ORDER BY rd,tbl,seat"))
            games.Add(new GameRow
            {
                Round = Convert.ToInt32(r[0]), Tbl = Convert.ToInt32(r[1]), Seat = Convert.ToInt32(r[2]),
                Player = Convert.ToInt32(r[3]), Raw = N(r[4]), Yaki = Convert.ToInt32(r[5]),
                Pos = N(r[6]), Score = N(r[7])
            });
    }

    void RecalcTable(List<GameRow> rows)
    {
        if (rows.Any(r => r.Raw == null)) return;
        var sc = Scoring.Calc(rows.Select(r => r.Raw.Value).ToArray(),
                              rows.Select(r => r.Yaki == 1).ToArray(),
                              Cur(), st.PoolToFirst, out var pos);
        for (int i = 0; i < rows.Count; i++)
            db.Exec("UPDATE games SET pos=@p0, score=@p1 WHERE rd=@p2 AND tbl=@p3 AND seat=@p4",
                    pos[i], sc[i], rows[i].Round, rows[i].Tbl, rows[i].Seat);
    }

    void RecalcAll()
    {
        LoadGames();
        foreach (var grp in games.GroupBy(g => (g.Round, g.Tbl)).ToList())
            RecalcTable(grp.OrderBy(g => g.Seat).ToList());
    }

    int MaxRound => games.Count == 0 ? 0 : games.Max(g => g.Round);

    bool LatestRoundComplete =>
        games.Count == 0 || games.Where(g => g.Round == MaxRound).All(g => g.Score != null);

    // ---------- 画面更新 ----------

    void RefreshAll()
    {
        LoadGames();
        loading = true;
        int keep = cmbRound.SelectedItem is int x ? x : 0;
        cmbRound.Items.Clear();
        for (int r = 1; r <= MaxRound; r++) cmbRound.Items.Add(r);
        if (cmbRound.Items.Count > 0)
            cmbRound.SelectedItem = (keep >= 1 && keep <= MaxRound) ? keep : MaxRound;
        loading = false;

        info.Text = $"{mode}人麻雀 / {tables}卓 / 参加者{names.Count}人";
        btnNext.Text = games.Count == 0 ? "席決め実行（第1ラウンド）" : $"次の席決め（第{MaxRound + 1}ラウンド）";
        btnNext.Enabled = LatestRoundComplete;
        btnSave.Enabled = games.Count > 0;
        btnBulk.Enabled = games.All(g => g.Raw == null);   // 素点を入力する前だけ使える
        RefreshGrid();
        RefreshTotals();
        RefreshChart();
        RefreshRanks();
        RefreshMeet();
    }

    void RefreshGrid()
    {
        syncing = true;
        grid.Rows.Clear();
        grid.Columns["yaki"].Visible = Cur().UseYakitori;
        int rd = cmbRound.SelectedItem is int x ? x : 0;
        foreach (var g in games.Where(g => g.Round == rd))
        {
            int i = grid.Rows.Add(g.Tbl + 1, SeatName(g.Seat), names[g.Player],
                g.Raw?.ToString() ?? "", g.Yaki == 1, g.Pos?.ToString() ?? "",
                g.Score == null ? "" : Sg(g.Score.Value));
            grid.Rows[i].Tag = g;
            grid.Rows[i].DefaultCellStyle.BackColor = g.Tbl % 2 == 0 ? Color.White : Color.FromArgb(232, 243, 255);
        }
        syncing = false;
        BuildDiagram();
    }

    // ---------- 卓表示（麻雀卓の図）と表の連動 ----------

    static Point SeatPos(int seat) => seat switch
    {
        0 => new Point(144, 224),  // 東：手前
        1 => new Point(283, 114),  // 南：右
        2 => new Point(144, 4),    // 西：奥
        _ => new Point(5, 114)     // 北：左
    };

    static Image[] windImgs;
    static Image WindImage(int i)
    {
        windImgs ??= new Image[4];
        if (windImgs[i] == null)
        {
            using var st = typeof(MainForm).Assembly.GetManifestResourceStream($"wind{i}.png");
            if (st != null) { using var tmp = Image.FromStream(st); windImgs[i] = new Bitmap(tmp); }
        }
        return windImgs[i];
    }

    // 緑の卓：中央に「第N卓」、四方に東南西北の牌（席の位置に対応）
    Panel MakeFelt(int tbl, int seats)
    {
        var felt = new Panel { Bounds = new Rectangle(149, 90, 130, 130), BackColor = Color.FromArgb(28, 110, 70) };
        felt.Controls.Add(new Label
        {
            Text = $"第{tbl + 1}卓",
            Bounds = new Rectangle(38, 45, 54, 40),
            ForeColor = Color.White,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Meiryo UI", 10, FontStyle.Bold)
        });
        var pos = new[] { new Point(48, 88), new Point(93, 45), new Point(48, 3), new Point(3, 45) }; // 東南西北
        for (int i = 0; i < seats; i++)
            felt.Controls.Add(new PictureBox
            {
                Bounds = new Rectangle(pos[i].X, pos[i].Y, 34, 39),
                Image = WindImage(i),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent
            });
        return felt;
    }

    // 卓ごとの素点合計と検算（持ち点×人数との差）
    void UpdateSum(int tbl)
    {
        if (!sumLabels.TryGetValue(tbl, out var l)) return;
        int total = 0, filled = 0, cnt = 0;
        foreach (var kv in seatBoxes.Where(kv => kv.Key.Item1 == tbl))
        {
            cnt++;
            if (int.TryParse(kv.Value.Raw.Text.Trim().Replace(",", ""), out int v)) { total += v; filled++; }
        }
        int expect = Cur().StartPoints * cnt;
        l.sum.Text = $"素点合計 {total:N0}";
        l.exp.Text = $"持ち点×人数 {expect:N0}";
        if (filled < cnt)
        {
            l.diff.Text = "検算 入力中…";
            l.diff.ForeColor = Color.Gray;
        }
        else
        {
            int d = total - expect;
            l.diff.Text = d == 0 ? "検算 差 0（OK）" : $"検算 差 {(d > 0 ? "+" : "")}{d:N0}（NG）";
            l.diff.ForeColor = d == 0 ? Color.SeaGreen : Color.Firebrick;
        }
    }

    DataGridViewRow FindRow(int tbl, int seat) =>
        grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Tag is GameRow g && g.Tbl == tbl && g.Seat == seat);

    void BuildDiagram()
    {
        tablePanel.SuspendLayout();
        foreach (Control c in tablePanel.Controls.Cast<Control>().ToList()) c.Dispose();
        tablePanel.Controls.Clear();
        seatBoxes.Clear();
        sumLabels.Clear();
        syncing = true;
        var m = Cur();
        int rd = cmbRound.SelectedItem is int x ? x : 0;
        foreach (var tg in games.Where(g => g.Round == rd).GroupBy(g => g.Tbl))
        {
            var tp = new Panel { Width = 428, Height = 312, Margin = new Padding(8), BorderStyle = BorderStyle.FixedSingle, BackColor = Color.FromArgb(250, 250, 250) };
            tp.Controls.Add(MakeFelt(tg.Key, tg.Count()));
            var lSum = new Label { Bounds = new Rectangle(288, 226, 134, 22), TextAlign = ContentAlignment.MiddleRight, Font = new Font("Meiryo UI", 10, FontStyle.Bold) };
            var lDiff = new Label { Bounds = new Rectangle(288, 248, 134, 22), TextAlign = ContentAlignment.MiddleRight, Font = new Font("Meiryo UI", 10, FontStyle.Bold) };
            var lExp = new Label { Bounds = new Rectangle(288, 272, 134, 18), TextAlign = ContentAlignment.MiddleRight, Font = new Font("Meiryo UI", 8.5f), ForeColor = Color.Gray };
            tp.Controls.AddRange(new Control[] { lSum, lDiff, lExp });
            sumLabels[tg.Key] = (lSum, lDiff, lExp);
            foreach (var g in tg)
            {
                var sb = new SeatBox(SeatName(g.Seat), names[g.Player]) { Location = SeatPos(g.Seat) };
                sb.Raw.Text = g.Raw?.ToString() ?? "";
                sb.Yaki.Checked = g.Yaki == 1;
                sb.Yaki.Visible = m.UseYakitori;
                sb.SetResult(g.Pos, g.Score);
                int tbl = g.Tbl, seat = g.Seat;
                sb.Raw.TextChanged += (s, e) =>
                {
                    UpdateSum(tbl);
                    if (syncing) return;
                    syncing = true;
                    var row = FindRow(tbl, seat);
                    if (row != null) row.Cells["raw"].Value = sb.Raw.Text;
                    syncing = false;
                };
                sb.Yaki.CheckedChanged += (s, e) =>
                {
                    if (syncing) return;
                    syncing = true;
                    var row = FindRow(tbl, seat);
                    if (row != null) row.Cells["yaki"].Value = sb.Yaki.Checked;
                    syncing = false;
                };
                tp.Controls.Add(sb);
                seatBoxes[(tbl, seat)] = sb;
            }
            tablePanel.Controls.Add(tp);
            UpdateSum(tg.Key);
        }
        syncing = false;
        tablePanel.ResumeLayout();
    }

    // 表 → 卓の図
    void GridCellChanged(object s, DataGridViewCellEventArgs e)
    {
        if (syncing || e.RowIndex < 0) return;
        var row = grid.Rows[e.RowIndex];
        if (row.Tag is not GameRow g || !seatBoxes.TryGetValue((g.Tbl, g.Seat), out var sb)) return;
        syncing = true;
        string col = grid.Columns[e.ColumnIndex].Name;
        if (col == "raw") sb.Raw.Text = row.Cells["raw"].Value?.ToString() ?? "";
        else if (col == "yaki") sb.Yaki.Checked = (bool)(row.Cells["yaki"].Value ?? false);
        syncing = false;
        UpdateSum(g.Tbl);
    }

    List<TotalRow> Totals()
    {
        var list = new List<TotalRow>();
        for (int p = 0; p < names.Count; p++)
        {
            var per = new int?[MaxRound];
            foreach (var g in games.Where(g => g.Player == p && g.Score != null))
                per[g.Round - 1] = g.Score;
            list.Add(new TotalRow { Name = names[p], Per = per, Total = per.Sum(v => v ?? 0), P = p });
        }
        foreach (var t in list) t.Rank = 1 + list.Count(o => o.Total > t.Total);
        return list.OrderBy(t => t.Rank).ToList();
    }

    void RefreshTotals()
    {
        gridTotal.Columns.Clear();
        gridTotal.Rows.Clear();
        var tot = Totals();   // 順位順
        gridTotal.Columns.Add("lbl", "");
        for (int i = 0; i < tot.Count; i++) gridTotal.Columns.Add("p" + i, tot[i].Name);
        for (int r = 1; r <= MaxRound; r++)
            gridTotal.Rows.Add(new object[] { $"第{r}戦" }
                .Concat(tot.Select(t => (object)(t.Per[r - 1] == null ? "" : Sg(t.Per[r - 1].Value)))).ToArray());
        int a = gridTotal.Rows.Add(new object[] { "合計" }.Concat(tot.Select(t => (object)Sg(t.Total))).ToArray());
        int b = gridTotal.Rows.Add(new object[] { "順位" }.Concat(tot.Select(t => (object)t.Rank)).ToArray());
        foreach (int i in new[] { a, b })
        {
            gridTotal.Rows[i].DefaultCellStyle.Font = new Font(Font, FontStyle.Bold);
            gridTotal.Rows[i].DefaultCellStyle.BackColor = Color.FromArgb(255, 248, 220);
        }
        // スコアの色分け：プラスは青、マイナスは赤（順位の行は対象外）
        foreach (DataGridViewRow row in gridTotal.Rows)
        {
            if (row.Index == b) continue;
            for (int c = 1; c < row.Cells.Count; c++)
                if (int.TryParse(row.Cells[c].Value?.ToString(), out int v))
                    row.Cells[c].Style.ForeColor = v > 0 ? Color.RoyalBlue : v < 0 ? Color.Firebrick : Color.Black;
        }
    }

    // 着順集計：各着順の回数（割合＝回数÷そのプレイヤーの対局数）
    void RefreshRanks()
    {
        gridRank.Columns.Clear();
        gridRank.Rows.Clear();
        gridRank.Columns.Add("name", "参加者");
        gridRank.Columns.Add("played", "対局数");
        for (int pos = 1; pos <= k; pos++) gridRank.Columns.Add("pos" + pos, $"{pos}位");
        for (int p = 0; p < names.Count; p++)
        {
            var mine = games.Where(g => g.Player == p && g.Pos != null).ToList();
            var cells = new List<object> { names[p], mine.Count };
            for (int pos = 1; pos <= k; pos++)
            {
                int cnt = mine.Count(g => g.Pos == pos);
                cells.Add(mine.Count == 0 ? "-" : $"{cnt}回 ({(double)cnt / mine.Count:P1})");
            }
            gridRank.Rows.Add(cells.ToArray());
        }
        foreach (DataGridViewColumn c in gridRank.Columns)
            if (c.Index > 0) c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
    }

    int[,] Meet()
    {
        int n = names.Count;
        var m = new int[n, n];
        foreach (var grp in games.GroupBy(g => (g.Round, g.Tbl)))
        {
            var ps = grp.Select(g => g.Player).ToList();
            foreach (int a in ps) foreach (int b in ps) if (a != b) m[a, b]++;
        }
        return m;
    }

    void RefreshMeet()
    {
        gridMeet.Columns.Clear();
        gridMeet.Rows.Clear();
        gridMeet.Columns.Add("n", "");
        foreach (var nm in names) gridMeet.Columns.Add("c" + nm, nm);
        var m = Meet();
        for (int a = 0; a < names.Count; a++)
        {
            var cells = new List<object> { names[a] };
            for (int b = 0; b < names.Count; b++) cells.Add(a == b ? "-" : m[a, b].ToString());
            gridMeet.Rows.Add(cells.ToArray());
        }
    }

    // ---------- 席決め ----------

    void NewRound()
    {
        if (!LatestRoundComplete)
        {
            MessageBox.Show("現在のラウンドの全員のスコアを入力・保存してください。", "確認", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        int n = names.Count;
        if (n != tables * k)
        {
            MessageBox.Show("麻雀卓の数と参加者の数が合いません。", "警告", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var seating = Seating.Make(n, tables, k, Meet(), rnd);
        int rd = MaxRound + 1;
        for (int t = 0; t < tables; t++)
            for (int s = 0; s < k; s++)
                db.Exec("INSERT INTO games(rd,tbl,seat,player) VALUES(@p0,@p1,@p2,@p3)", rd, t, s, seating[t][s]);
        cmbRound.SelectedItem = null;
        RefreshAll();
        cmbRound.SelectedItem = rd;
        tabs.SelectedIndex = 1;
    }

    // まとめて席決め：指定した戦数分を先に決める（同卓回数が偏らないよう1戦ずつ積み上げ）
    void BulkSeating()
    {
        int n = names.Count;
        if (n != tables * k)
        {
            MessageBox.Show("麻雀卓の数と参加者の数が合いません。", "警告", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (games.Any(g => g.Raw != null))
        {
            MessageBox.Show("素点の入力を始めた後は、まとめて席決めはできません。\n「次の席決め」で1戦ずつ追加してください。",
                "確認", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        int rounds = AskRounds(Math.Max(MaxRound, 4));
        if (rounds <= 0) return;
        if (games.Count > 0 &&
            MessageBox.Show($"今の席決め（第1〜{MaxRound}戦）を消して、{rounds}戦分を決め直します。よろしいですか？",
                "確認", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

        Cursor = Cursors.WaitCursor;
        try
        {
            db.Exec("DELETE FROM games");
            LoadGames();
            for (int rd = 1; rd <= rounds; rd++)
            {
                var seating = Seating.Make(n, tables, k, Meet(), rnd);
                for (int t = 0; t < tables; t++)
                    for (int s = 0; s < k; s++)
                        db.Exec("INSERT INTO games(rd,tbl,seat,player) VALUES(@p0,@p1,@p2,@p3)", rd, t, s, seating[t][s]);
                LoadGames();
            }
        }
        finally { Cursor = Cursors.Default; }
        cmbRound.SelectedItem = null;
        RefreshAll();
        cmbRound.SelectedItem = 1;
        tabs.SelectedIndex = 1;
        if (MessageBox.Show($"{rounds}戦分の席を決めました。\n卓組表を画像（JPG）で保存しますか？", "完了",
                MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            SaveSeatingImage();
    }

    int AskRounds(int initial)
    {
        using var f = new Form
        {
            Text = "まとめて席決め", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false, MaximizeBox = false, ClientSize = new Size(300, 120), Font = Font
        };
        var num = new NumericUpDown { Minimum = 1, Maximum = 30, Value = Math.Min(30, initial), Bounds = new Rectangle(150, 20, 80, 28) };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Bounds = new Rectangle(110, 70, 80, 32) };
        var cancel = new Button { Text = "キャンセル", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(196, 70, 90, 32) };
        f.Controls.AddRange(new Control[] { new Label { Text = "何戦分を決めますか", Bounds = new Rectangle(16, 22, 134, 28) }, num, ok, cancel });
        f.AcceptButton = ok; f.CancelButton = cancel;
        return f.ShowDialog(this) == DialogResult.OK ? (int)num.Value : 0;
    }

    // ---------- 画像出力（卓組表・グラフ） ----------

    void RefreshChart()
    {
        if (db == null) return;
        int w = Math.Max(360, chartHost.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4);
        var old = chartBox.Image;
        chartBox.Image = ImageRender.Chart(tName, tDate, Totals(), w, 1f);
        chartBox.Size = chartBox.Image.Size;
        old?.Dispose();
    }

    string AskJpegPath(string fileName)
    {
        using var sfd = new SaveFileDialog { Filter = "JPEG画像 (*.jpg)|*.jpg", FileName = fileName };
        return sfd.ShowDialog(this) == DialogResult.OK ? sfd.FileName : null;
    }

    void SaveSeatingImage()
    {
        if (db == null || games.Count == 0)
        {
            MessageBox.Show("席決めをしてから実行してください。", "確認", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        string path = AskJpegPath($"{tName}_{tDate}_卓組表.jpg");
        if (path == null) return;
        try
        {
            using var bmp = ImageRender.Seating(tName, tDate, games, names, tables, k);
            ImageRender.SaveJpeg(bmp, path);
            MessageBox.Show("卓組表を保存しました。", "完了", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("画像の保存に失敗しました。\n" + ex.Message, "エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void SaveChartImage()
    {
        if (db == null)
        {
            MessageBox.Show("大会を開いてから実行してください。", "確認", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        string path = AskJpegPath($"{tName}_{tDate}_グラフ.jpg");
        if (path == null) return;
        try
        {
            using var bmp = ImageRender.Chart(tName, tDate, Totals(), 900, 2f);
            ImageRender.SaveJpeg(bmp, path);
            MessageBox.Show("グラフを保存しました。", "完了", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("画像の保存に失敗しました。\n" + ex.Message, "エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // ---------- スコア保存 ----------

    void SaveScores()
    {
        grid.EndEdit();
        int rd = cmbRound.SelectedItem is int x ? x : 0;
        if (rd == 0) return;
        var m = Cur();
        var rows = grid.Rows.Cast<DataGridViewRow>().ToList();
        var raws = new Dictionary<DataGridViewRow, int>();
        foreach (var row in rows)
        {
            string s = (row.Cells["raw"].Value?.ToString() ?? "").Trim().Replace(",", "");
            if (!int.TryParse(s, out int v))
            {
                MessageBox.Show("素点が未入力、または数値ではない欄があります。\n全員分の素点を入力してください。",
                    "入力エラー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            raws[row] = v;
        }

        var bad = rows.GroupBy(r => ((GameRow)r.Tag).Tbl)
                      .Where(g => g.Sum(r => raws[r]) != m.StartPoints * k)
                      .Select(g => g.Key + 1).ToList();
        if (bad.Count > 0)
        {
            var a = MessageBox.Show(
                $"{string.Join("・", bad)}卓の素点の合計が {m.StartPoints * k} 点になっていません。\nこのまま保存しますか？",
                "確認", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (a != DialogResult.Yes) return;
        }

        foreach (var row in rows)
        {
            var g = (GameRow)row.Tag;
            bool y = (bool)(row.Cells["yaki"].Value ?? false);
            db.Exec("UPDATE games SET raw=@p0, yaki=@p1 WHERE rd=@p2 AND tbl=@p3 AND seat=@p4",
                    raws[row], y ? 1 : 0, g.Round, g.Tbl, g.Seat);
        }
        LoadGames();
        foreach (var grp in games.Where(g => g.Round == rd).GroupBy(g => g.Tbl))
            RecalcTable(grp.OrderBy(g => g.Seat).ToList());
        RefreshAll();
    }

    // ---------- Excel出力 ----------

    void ExportExcel()
    {
        if (db == null)
        {
            MessageBox.Show("大会を開いてから実行してください。", "確認", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var sfd = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = $"{tName}_{tDate}.xlsx" };
        if (sfd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            using var wb = new XLWorkbook();

            var ws = wb.AddWorksheet("集計");
            ws.Cell(1, 1).Value = tName;
            ws.Cell(2, 1).Value = tDate;
            var tot = Totals();
            int hr = 4;
            for (int i = 0; i < tot.Count; i++) ws.Cell(hr, i + 2).Value = tot[i].Name;
            for (int r = 1; r <= MaxRound; r++)
            {
                ws.Cell(hr + r, 1).Value = $"第{r}戦";
                for (int i = 0; i < tot.Count; i++)
                    if (tot[i].Per[r - 1] != null) ws.Cell(hr + r, i + 2).Value = tot[i].Per[r - 1].Value;
            }
            int tr = hr + MaxRound + 1;
            ws.Cell(tr, 1).Value = "合計";
            ws.Cell(tr + 1, 1).Value = "順位";
            for (int i = 0; i < tot.Count; i++)
            {
                ws.Cell(tr, i + 2).Value = tot[i].Total;
                ws.Cell(tr + 1, i + 2).Value = tot[i].Rank;
            }
            ws.Row(hr).Style.Font.Bold = true;
            ws.Row(tr).Style.Font.Bold = true;
            ws.Row(tr + 1).Style.Font.Bold = true;
            ws.Columns().AdjustToContents();

            // 着順集計：プレイヤーごとの各着順の回数と割合（割合＝回数÷そのプレイヤーの対局数）
            var wk = wb.AddWorksheet("着順集計");
            wk.Cell(1, 1).Value = tName;
            wk.Cell(2, 1).Value = tDate;
            wk.Cell(4, 1).Value = "参加者";
            wk.Cell(4, 2).Value = "対局数";
            wk.Range(4, 1, 5, 1).Merge();
            wk.Range(4, 2, 5, 2).Merge();
            for (int pos = 1; pos <= k; pos++)
            {
                int c0 = 1 + pos * 2;
                wk.Cell(4, c0).Value = $"{pos}位";
                wk.Range(4, c0, 4, c0 + 1).Merge();
                wk.Cell(5, c0).Value = "回数";
                wk.Cell(5, c0 + 1).Value = "割合";
            }
            int kr = 6;
            for (int p = 0; p < names.Count; p++)
            {
                var mine = games.Where(g => g.Player == p && g.Pos != null).ToList();
                wk.Cell(kr, 1).Value = names[p];
                wk.Cell(kr, 2).Value = mine.Count;
                for (int pos = 1; pos <= k; pos++)
                {
                    int c0 = 1 + pos * 2;
                    int cnt = mine.Count(g => g.Pos == pos);
                    wk.Cell(kr, c0).Value = cnt;
                    if (mine.Count > 0) wk.Cell(kr, c0 + 1).Value = (double)cnt / mine.Count;
                    wk.Cell(kr, c0 + 1).Style.NumberFormat.Format = "0.0%";
                }
                kr++;
            }
            var kh = wk.Range(4, 1, 5, 2 + 2 * k);
            kh.Style.Font.Bold = true;
            kh.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            kh.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            wk.Columns().AdjustToContents();

            var wd = wb.AddWorksheet("対局詳細");
            string[] hd = { "ラウンド", "卓", "席", "参加者", "素点", "焼鳥", "順位", "スコア" };
            for (int i = 0; i < hd.Length; i++) wd.Cell(1, i + 1).Value = hd[i];
            int rr = 2;
            foreach (var g in games)
            {
                wd.Cell(rr, 1).Value = g.Round;
                wd.Cell(rr, 2).Value = g.Tbl + 1;
                wd.Cell(rr, 3).Value = SeatName(g.Seat);
                wd.Cell(rr, 4).Value = names[g.Player];
                if (g.Raw != null) wd.Cell(rr, 5).Value = g.Raw.Value;
                wd.Cell(rr, 6).Value = g.Yaki == 1 ? "○" : "";
                if (g.Pos != null) wd.Cell(rr, 7).Value = g.Pos.Value;
                if (g.Score != null) wd.Cell(rr, 8).Value = g.Score.Value;
                rr++;
            }
            wd.Row(1).Style.Font.Bold = true;
            wd.Columns().AdjustToContents();

            var wm = wb.AddWorksheet("同卓回数");
            var meet = Meet();
            for (int i = 0; i < names.Count; i++)
            {
                wm.Cell(1, i + 2).Value = names[i];
                wm.Cell(i + 2, 1).Value = names[i];
                for (int j = 0; j < names.Count; j++)
                    if (i != j) wm.Cell(i + 2, j + 2).Value = meet[i, j];
            }
            wm.Row(1).Style.Font.Bold = true;
            wm.Columns().AdjustToContents();

            wb.SaveAs(sfd.FileName);
            MessageBox.Show("Excelに出力しました。", "完了", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Excel出力に失敗しました。\n（ファイルをExcelで開いていないか確認してください）\n" + ex.Message,
                "エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}


/// <summary>麻雀卓の図に置く1席分のパーツ（名前・素点・焼鳥・結果）</summary>
public class SeatBox : Panel
{
    public readonly TextBox Raw = new();
    public readonly CheckBox Yaki = new();
    readonly Label head = new(), result = new();

    public SeatBox(string seat, string name)
    {
        Size = new Size(140, 82);
        BackColor = Color.White;
        BorderStyle = BorderStyle.FixedSingle;

        // プレイヤー名：濃い帯に白の太字で目立たせる（長い名前は文字を小さく）
        head.Text = name;
        head.Bounds = new Rectangle(0, 0, 138, 28);
        head.BackColor = Color.FromArgb(30, 50, 110);
        head.ForeColor = Color.White;
        head.TextAlign = ContentAlignment.MiddleCenter;
        head.AutoEllipsis = true;
        float size = name.Length <= 6 ? 13f : name.Length <= 8 ? 11f : 9f;
        head.Font = new Font("Meiryo UI", size, FontStyle.Bold);

        Raw.Bounds = new Rectangle(4, 32, 78, 24);
        Raw.Font = new Font("Meiryo UI", 11);
        Raw.TextAlign = HorizontalAlignment.Right;
        Raw.PlaceholderText = "素点";

        Yaki.Text = "焼鳥";
        Yaki.Font = new Font("Meiryo UI", 8.5f);
        Yaki.Bounds = new Rectangle(84, 32, 54, 24);

        result.Bounds = new Rectangle(4, 59, 130, 18);
        result.TextAlign = ContentAlignment.MiddleRight;
        result.Font = new Font("Meiryo UI", 10, FontStyle.Bold);

        Controls.AddRange(new Control[] { head, Raw, Yaki, result });
    }

    public void SetResult(int? pos, int? score)
    {
        if (pos == null || score == null) { result.Text = ""; return; }
        result.Text = $"{pos}位  {(score > 0 ? "+" : "")}{score}";
        result.ForeColor = score > 0 ? Color.RoyalBlue : score < 0 ? Color.Firebrick : Color.Black;
    }
}
