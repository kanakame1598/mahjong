namespace MahjongSeating;

public class NewForm : Form
{
    readonly TextBox txtName = new();
    readonly TextBox txtPlayers = new();
    readonly DateTimePicker dtp = new();
    readonly RadioButton r3 = new(), r4 = new();
    readonly NumericUpDown numT = new();
    readonly Label lblCount = new();

    public string TName, TDate;
    public int Mode, Tables;
    public List<string> Names;

    public NewForm()
    {
        Text = "新規大会";
        ClientSize = new Size(440, 520);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        Font = new Font("Meiryo UI", 10);

        Controls.Add(new Label { Text = "大会名", Left = 15, Top = 18, Width = 80 });
        txtName.SetBounds(100, 15, 320, 26);
        Controls.Add(txtName);

        Controls.Add(new Label { Text = "日付", Left = 15, Top = 53, Width = 80 });
        dtp.Format = DateTimePickerFormat.Custom;
        dtp.CustomFormat = "yyyy-MM-dd";
        dtp.SetBounds(100, 50, 140, 26);
        Controls.Add(dtp);

        Controls.Add(new Label { Text = "種類", Left = 15, Top = 90, Width = 80 });
        r4.Text = "4人麻雀"; r4.Checked = true; r4.SetBounds(100, 88, 90, 26);
        r3.Text = "3人麻雀"; r3.SetBounds(200, 88, 90, 26);
        Controls.AddRange(new Control[] { r4, r3 });

        Controls.Add(new Label { Text = "麻雀卓の数", Left = 15, Top = 125, Width = 85 });
        numT.SetBounds(100, 122, 70, 26);
        numT.Minimum = 1; numT.Maximum = 50; numT.Value = 2;
        Controls.Add(numT);

        Controls.Add(new Label { Text = "参加者（1行に1人）", Left = 15, Top = 160, Width = 200 });
        txtPlayers.SetBounds(15, 185, 405, 240);
        txtPlayers.Multiline = true;
        txtPlayers.ScrollBars = ScrollBars.Vertical;
        Controls.Add(txtPlayers);

        lblCount.SetBounds(15, 432, 405, 24);
        Controls.Add(lblCount);

        var ok = new Button { Text = "作成", Left = 235, Top = 470, Width = 90 };
        var cancel = new Button { Text = "キャンセル", Left = 330, Top = 470, Width = 90, DialogResult = DialogResult.Cancel };
        ok.Click += (s, e) => OnOk();
        Controls.AddRange(new Control[] { ok, cancel });
        CancelButton = cancel;

        txtPlayers.TextChanged += (s, e) => UpdateCount();
        numT.ValueChanged += (s, e) => UpdateCount();
        r3.CheckedChanged += (s, e) => UpdateCount();
        UpdateCount();
    }

    List<string> ParseNames() =>
        txtPlayers.Lines.Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

    int K => r3.Checked ? 3 : 4;

    void UpdateCount()
    {
        int need = (int)numT.Value * K, have = ParseNames().Count;
        lblCount.Text = $"参加者 {have}人 / 必要人数 {need}人（{numT.Value}卓 × {K}人）";
        lblCount.ForeColor = have == need ? Color.Black : Color.Red;
    }

    void OnOk()
    {
        if (string.IsNullOrWhiteSpace(txtName.Text))
        {
            MessageBox.Show("大会名を入力してください。", "入力エラー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var names = ParseNames();
        int need = (int)numT.Value * K;
        if (names.Count != need)
        {
            MessageBox.Show($"麻雀卓の数と参加者の数が合いません。\n\n参加者: {names.Count}人\n必要人数: {need}人（{numT.Value}卓 × {K}人）",
                "警告", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (names.Distinct().Count() != names.Count)
        {
            MessageBox.Show("同じ名前の参加者がいます。区別できる名前にしてください。", "入力エラー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        TName = txtName.Text.Trim();
        TDate = dtp.Value.ToString("yyyy-MM-dd");
        Mode = K;
        Tables = (int)numT.Value;
        Names = names;
        DialogResult = DialogResult.OK;
    }
}

public class SettingsForm : Form
{
    public AppSettings Result;
    readonly ModePanel p3, p4;
    readonly CheckBox chkPool = new() { Text = "焼鳥・トビの罰点を1位に加算する（ゼロサム）", AutoSize = true, Left = 15, Top = 395 };

    public SettingsForm(AppSettings s)
    {
        Text = "設定";
        ClientSize = new Size(420, 480);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        Font = new Font("Meiryo UI", 10);

        p4 = new ModePanel(s.M4, 4);
        p3 = new ModePanel(s.M3, 3);
        var tabs = new TabControl { Left = 10, Top = 10, Width = 400, Height = 375 };
        var t4 = new TabPage("4人麻雀"); t4.Controls.Add(p4);
        var t3 = new TabPage("3人麻雀"); t3.Controls.Add(p3);
        tabs.TabPages.Add(t4);
        tabs.TabPages.Add(t3);
        Controls.Add(tabs);

        chkPool.Checked = s.PoolToFirst;
        Controls.Add(chkPool);

        var ok = new Button { Text = "保存", Left = 225, Top = 435, Width = 90 };
        var cancel = new Button { Text = "キャンセル", Left = 320, Top = 435, Width = 90, DialogResult = DialogResult.Cancel };
        ok.Click += (s2, e) => OnOk();
        Controls.AddRange(new Control[] { ok, cancel });
        CancelButton = cancel;
    }

    void OnOk()
    {
        var r = new AppSettings { M3 = p3.Get(), M4 = p4.Get(), PoolToFirst = chkPool.Checked };
        foreach (var (name, m, k) in new[] { ("4人麻雀", r.M4, 4), ("3人麻雀", r.M3, 3) })
        {
            if (m.UseUma && m.Uma.Take(k).Sum() != 0)
            {
                var a = MessageBox.Show($"{name}のウマの合計が0ではありません。このまま保存しますか？",
                    "確認", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (a != DialogResult.Yes) return;
            }
        }
        Result = r;
        DialogResult = DialogResult.OK;
    }
}

class ModePanel : Panel
{
    readonly int k, startY;
    int y = 10;
    readonly NumericUpDown start, basep, yaki, tobi;
    readonly NumericUpDown[] uma;
    readonly CheckBox cu, cy, ct;

    public ModePanel(ModeSettings m, int k)
    {
        this.k = k;
        Dock = DockStyle.Fill;
        start = Add("持ち点", 0, 200000, m.StartPoints);
        basep = Add("基準点（返し点）", 0, 200000, m.BasePoints);

        cu = new CheckBox { Text = "ウマを採用する", Checked = m.UseUma, Left = 10, Top = y, AutoSize = true };
        Controls.Add(cu); y += 28;
        uma = new NumericUpDown[k];
        for (int i = 0; i < k; i++) uma[i] = Add($"ウマ {i + 1}位", -999, 999, m.Uma[i]);

        cy = new CheckBox { Text = "焼鳥を採用する", Checked = m.UseYakitori, Left = 10, Top = y, AutoSize = true };
        Controls.Add(cy); y += 28;
        yaki = Add("焼鳥ペナルティ", 0, 999, m.Yakitori);

        ct = new CheckBox { Text = "トビを採用する（素点がマイナス）", Checked = m.UseTobi, Left = 10, Top = y, AutoSize = true };
        Controls.Add(ct); y += 28;
        tobi = Add("トビペナルティ", 0, 999, m.Tobi);
        startY = y;
    }

    NumericUpDown Add(string label, int min, int max, int val)
    {
        Controls.Add(new Label { Text = label, Left = 25, Top = y + 3, Width = 150 });
        var n = new NumericUpDown { Left = 180, Top = y, Width = 100, Minimum = min, Maximum = max, Value = Math.Clamp(val, min, max) };
        Controls.Add(n);
        y += 30;
        return n;
    }

    public ModeSettings Get()
    {
        var u = new int[4];
        for (int i = 0; i < k; i++) u[i] = (int)uma[i].Value;
        return new ModeSettings
        {
            StartPoints = (int)start.Value, BasePoints = (int)basep.Value,
            UseUma = cu.Checked, Uma = u,
            UseYakitori = cy.Checked, Yakitori = (int)yaki.Value,
            UseTobi = ct.Checked, Tobi = (int)tobi.Value
        };
    }
}
