using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace MahjongSeating;

/// <summary>卓組表・スコア推移グラフの画像を作る（JPG出力と画面表示で共用）</summary>
public static class ImageRender
{
    // 参加者ごとの線の色（13人目以降は同じ色を破線で使う）
    public static readonly Color[] Pal =
    {
        Color.FromArgb(31, 119, 180), Color.FromArgb(214, 39, 40), Color.FromArgb(44, 160, 44),
        Color.FromArgb(255, 127, 14), Color.FromArgb(148, 103, 189), Color.FromArgb(140, 86, 75),
        Color.FromArgb(227, 119, 194), Color.FromArgb(23, 190, 207), Color.FromArgb(188, 189, 34),
        Color.FromArgb(127, 127, 127), Color.FromArgb(57, 59, 121), Color.FromArgb(173, 73, 74)
    };

    static readonly Color Navy = Color.FromArgb(30, 50, 110);
    static readonly Color Felt = Color.FromArgb(28, 110, 70);

    static Font F(float px, bool bold = false) =>
        new("Meiryo UI", px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);

    static Graphics Prep(Bitmap bmp, float scale)
    {
        var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.White);
        g.ScaleTransform(scale, scale);
        return g;
    }

    /// <summary>1行に並べる卓の数（スマホで読みやすいよう最大3列）</summary>
    public static int SeatCols(int tables) => tables <= 3 ? tables : tables == 4 ? 2 : 3;

    /// <summary>卓組表（全ラウンド分）。games は席決め済みの全行。</summary>
    public static Bitmap Seating(string title, string date, List<GameRow> games, List<string> names, int tables, int k)
    {
        const int M = 24, Gap = 14, CW = 250, HH = 40, LH = 38, TH = 46;
        const float S = 2f;
        int R = games.Count == 0 ? 0 : games.Max(g => g.Round);
        int cols = SeatCols(tables), rowsPer = (tables + cols - 1) / cols;
        int CH = HH + k * LH + 8;
        int W = M * 2 + cols * CW + (cols - 1) * Gap;
        int H = 92 + R * (TH + rowsPer * (CH + Gap) + 6) + M;

        var bmp = new Bitmap((int)(W * S), (int)(H * S));
        using var g = Prep(bmp, S);
        using var fTitle = F(26, true);
        using var fSub = F(15);
        using var fRound = F(19, true);
        using var fTbl = F(17, true);
        using var fWind = F(16, true);
        using var fName = F(19, true);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var left = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        using var border = new Pen(Color.FromArgb(170, 170, 170));

        g.DrawString(title, fTitle, Brushes.Black, M, 16);
        g.DrawString($"{date}　卓組表", fSub, Brushes.DimGray, M + 2, 56);

        int y = 92;
        using var navy = new SolidBrush(Navy);
        using var felt = new SolidBrush(Felt);
        using var windBg = new SolidBrush(Color.FromArgb(232, 236, 246));
        for (int r = 1; r <= R; r++)
        {
            g.FillRectangle(navy, M, y, W - 2 * M, TH - 8);
            g.DrawString($"第{r}戦", fRound, Brushes.White, new RectangleF(M + 12, y, W - 2 * M - 24, TH - 8), left);
            y += TH;
            for (int t = 0; t < tables; t++)
            {
                int cx = M + (t % cols) * (CW + Gap), cy = y + (t / cols) * (CH + Gap);
                g.FillRectangle(felt, cx, cy, CW, HH);
                g.DrawString($"第{t + 1}卓", fTbl, Brushes.White, new RectangleF(cx, cy, CW, HH), center);
                var seats = games.Where(x => x.Round == r && x.Tbl == t).OrderBy(x => x.Seat).ToList();
                for (int i = 0; i < seats.Count; i++)
                {
                    int ly = cy + HH + 4 + i * LH;
                    g.FillRectangle(windBg, cx + 8, ly + 5, 28, 28);
                    g.DrawString("東南西北"[seats[i].Seat].ToString(), fWind, navy, new RectangleF(cx + 8, ly + 5, 28, 28), center);
                    g.DrawString(names[seats[i].Player], fName, Brushes.Black, new RectangleF(cx + 44, ly, CW - 50, LH), left);
                }
                g.DrawRectangle(border, cx, cy, CW, CH);
            }
            y += rowsPer * (CH + Gap) + 6;
        }
        return bmp;
    }

    static double Nice(double x)
    {
        if (x <= 0) return 1;
        double e = Math.Pow(10, Math.Floor(Math.Log10(x))), f = x / e;
        return (f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10) * e;
    }

    /// <summary>スコア推移グラフ（縦軸＝累計スコア、横軸＝対戦回数、参加者ごとに色分け）。width は論理ピクセル。</summary>
    public static Bitmap Chart(string title, string date, List<TotalRow> tot, int width, float S)
    {
        // 各参加者の点列：(0,0) から、スコアが入った戦ごとに累計
        var series = tot.Select(t =>
        {
            var pts = new List<(int x, int y)> { (0, 0) };
            int c = 0;
            for (int r = 0; r < t.Per.Length; r++)
                if (t.Per[r] != null) { c += t.Per[r].Value; pts.Add((r + 1, c)); }
            return (row: t, pts);
        }).ToList();

        int X = Math.Max(1, series.Count == 0 ? 1 : series.Max(s => s.pts[^1].x));
        double lo = Math.Min(0, series.Count == 0 ? 0 : series.Min(s => s.pts.Min(p => p.y)));
        double hi = Math.Max(0, series.Count == 0 ? 0 : series.Max(s => s.pts.Max(p => p.y)));
        double step = Nice((hi - lo) / 6);
        if (hi - lo == 0) step = 10;
        lo = Math.Floor(lo / step) * step;
        hi = Math.Ceiling(hi / step) * step;
        if (hi == lo) hi = lo + step;

        int W = Math.Max(360, width);
        int lc = Math.Max(1, (W - 40) / 200), lr = (series.Count + lc - 1) / lc;
        int PH = Math.Min(440, Math.Max(240, (int)(W * 0.5)));
        int top = 70, L = 58, Rm = 24, B = top + PH;
        int H = B + 52 + lr * 28 + 16;

        var bmp = new Bitmap((int)(W * S), (int)(H * S));
        using var g = Prep(bmp, S);
        using var fTitle = F(22, true);
        using var fSub = F(14);
        using var fAx = F(13);
        using var fLeg = F(15, true);
        using var rightAl = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near };
        using var left = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

        g.DrawString($"{title}　スコア推移", fTitle, Brushes.Black, 20, 12);
        g.DrawString($"{date}　縦軸：累計スコア／横軸：対戦回数", fSub, Brushes.DimGray, 22, 44);

        float PX(double x) => L + (float)(x / X * (W - L - Rm));
        float PY(double v) => B - (float)((v - lo) / (hi - lo) * PH);

        using var gridPen = new Pen(Color.FromArgb(225, 225, 225));
        using var zeroPen = new Pen(Color.FromArgb(120, 120, 120), 1.5f);
        for (double v = lo; v <= hi + 1e-9; v += step)
        {
            float yy = PY(v);
            g.DrawLine(Math.Abs(v) < 1e-9 ? zeroPen : gridPen, L, yy, W - Rm, yy);
            string s = v > 0 ? "+" + v : v.ToString();
            g.DrawString(s, fAx, Brushes.DimGray, new RectangleF(0, yy - 10, L - 6, 20), rightAl);
        }
        int xs = X <= 15 ? 1 : (int)Nice(X / 15.0);
        for (int x = 0; x <= X; x += xs)
        {
            float xx = PX(x);
            g.DrawLine(gridPen, xx, top, xx, B);
            g.DrawString(x.ToString(), fAx, Brushes.DimGray, new RectangleF(xx - 20, B + 4, 40, 18), center);
        }
        g.DrawString("対戦回数", fAx, Brushes.DimGray, new RectangleF(L, B + 22, W - L - Rm, 18), center);
        g.DrawRectangle(Pens.Gray, L, top, W - L - Rm, PH);

        foreach (var (row, pts) in series)
        {
            var col = Pal[row.P % Pal.Length];
            using var pen = new Pen(col, 2.5f) { LineJoin = LineJoin.Round };
            if (row.P >= Pal.Length) pen.DashPattern = new[] { 4f, 2f };
            var pp = pts.Select(p => new PointF(PX(p.x), PY(p.y))).ToArray();
            if (pp.Length > 1) g.DrawLines(pen, pp);
            using var br = new SolidBrush(col);
            foreach (var p in pp.Skip(1)) g.FillEllipse(br, p.X - 3.5f, p.Y - 3.5f, 7, 7);
        }

        // 凡例（順位順）
        int cw = (W - 40) / lc;
        for (int i = 0; i < series.Count; i++)
        {
            var t = series[i].row;
            float lx = 20 + (i % lc) * cw, ly = B + 50 + (i / lc) * 28;
            using var pen = new Pen(Pal[t.P % Pal.Length], 4f);
            if (t.P >= Pal.Length) pen.DashPattern = new[] { 2f, 1f };
            g.DrawLine(pen, lx, ly + 12, lx + 24, ly + 12);
            string tv = t.Total > 0 ? "+" + t.Total : t.Total.ToString();
            g.DrawString($"{t.Rank}位 {t.Name}  {tv}", fLeg, Brushes.Black, new RectangleF(lx + 30, ly, cw - 34, 24), left);
        }
        return bmp;
    }

    public static void SaveJpeg(Bitmap bmp, string path)
    {
        var enc = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var ps = new EncoderParameters(1);
        ps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L);
        bmp.Save(path, enc, ps);
    }
}
