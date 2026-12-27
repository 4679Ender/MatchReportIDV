using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using neo_bpsys_wpf.MatchReport.Models;

namespace neo_bpsys_wpf.MatchReport.Services;

/// <summary>
/// 把战报数据渲染成固定 1920×1080（16:9）横版单图。
/// 每局占一行横向卡片，BO3 三行、BO5 五行，行高按局数自动压缩，始终不超出 16:9 画布。
/// 用 DrawingVisual 直接绘制，不依赖宿主的资源字典，避免渲染出空白。
/// </summary>
public static class ReportRenderer
{
    private const double Width = 1920;
    private const double Height = 1080;
    private const double Pad = 64;

    private static readonly Brush Bg = Frozen(Color.FromRgb(0x12, 0x14, 0x1a));
    private static readonly Brush Card = Frozen(Color.FromRgb(0x1c, 0x1f, 0x27));
    private static readonly Brush Line = Frozen(Color.FromRgb(0x2c, 0x31, 0x3c));
    private static readonly Brush Text = Frozen(Color.FromRgb(0xf2, 0xf4, 0xf8));
    private static readonly Brush Sub = Frozen(Color.FromRgb(0x92, 0x9a, 0xa8));
    private static readonly Brush Dim = Frozen(Color.FromRgb(0x86, 0x8f, 0x9e));
    private static readonly Brush Home = Frozen(Color.FromRgb(0x4f, 0xa8, 0xe0));
    private static readonly Brush Away = Frozen(Color.FromRgb(0xe4, 0x55, 0x6a));

    private static readonly Typeface Bold = new(
        new FontFamily("Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    private static readonly Typeface Regular = new(
        new FontFamily("Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    /// <summary>
    /// 渲染战报图并写到 <paramref name="outputPath"/>。固定 1920×1080。
    /// </summary>
    public static string Render(
        MatchReportDocument doc,
        ImageSource? homeLogo,
        ImageSource? awayLogo,
        string outputPath,
        string footerText = "IGAL · 战报工具")
    {
        // 宿主"下一局"会先产生一条空 BP 的瞬时记录，出图前统一丢掉
        var games = doc.Halves
            .Where(h => !IsBlank(h))
            .OrderBy(h => h.GameIndex)
            .ThenBy(h => h.ProgressValue)
            .GroupBy(h => h.GameIndex)
            .Where(g => g.Key > 0 && g.Any())
            .ToList();

        const double headerHeight = 236;
        const double footerHeight = 86;
        const double gap = 14;
        const double rowCap = 152;

        var count = Math.Max(games.Count, 1);
        var avail = Height - (Pad + headerHeight) - (footerHeight + 8);
        var rowHeight = Math.Min(rowCap, Math.Max(110, (avail - gap * (count - 1)) / count));

        // 局数少时行高到上限，剩余空间上下平分，卡片整体居中
        var totalHeight = rowHeight * count + gap * (count - 1);
        var blockStart = Pad + headerHeight + Math.Max(0, (avail - totalHeight) / 2);

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Bg, null, new Rect(0, 0, Width, Height));
            DrawBackgroundGlow(dc);

            DrawHeader(dc, doc, homeLogo, awayLogo, Pad);

            if (games.Count == 0)
            {
                var empty = Text2("本场还没有采集到 BP 记录", 34, Sub, Bold);
                dc.DrawText(empty, new Point(Pad, blockStart + 120));
            }

            var y = blockStart;
            foreach (var group in games)
            {
                DrawGameRow(dc, group.Key, [.. group], y, rowHeight);
                y += rowHeight + gap;
            }

            DrawFooter(dc, footerText);
        }

        var rtb = new RenderTargetBitmap((int)Width, (int)Height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        using (var fs = File.Create(outputPath))
        {
            encoder.Save(fs);
        }

        return outputPath;
    }

    private static void DrawBackgroundGlow(DrawingContext dc)
    {
        // 左上主队氛围色
        var left = new LinearGradientBrush(
            Color.FromArgb(0x50, 0x4f, 0xa8, 0xe0),
            Color.FromArgb(0x00, 0x12, 0x14, 0x1a),
            new Point(0, 0), new Point(1, 1));
        dc.DrawRectangle(left, null, new Rect(0, 0, Width / 2, 420));

        // 右上客队氛围色
        var right = new LinearGradientBrush(
            Color.FromArgb(0x50, 0xe4, 0x55, 0x6a),
            Color.FromArgb(0x00, 0x12, 0x14, 0x1a),
            new Point(1, 0), new Point(0, 1));
        dc.DrawRectangle(right, null, new Rect(Width / 2, 0, Width / 2, 420));

        // 底部渐隐
        var bottom = new LinearGradientBrush(
            Color.FromArgb(0x00, 0x12, 0x14, 0x1a),
            Color.FromArgb(0xff, 0x0c, 0x0d, 0x12),
            new Point(0, 1), new Point(0, 0));
        dc.DrawRectangle(bottom, null, new Rect(0, Height - 200, Width, 200));
    }

    private static void DrawHeader(
        DrawingContext dc, MatchReportDocument doc,
        ImageSource? homeLogo, ImageSource? awayLogo, double y)
    {
        const double logoSize = 104;
        var homeName = string.IsNullOrWhiteSpace(doc.HomeTeamName) ? "主队" : doc.HomeTeamName;
        var awayName = string.IsNullOrWhiteSpace(doc.AwayTeamName) ? "客队" : doc.AwayTeamName;

        // 主队：logo 在左，队名在右
        DrawLogo(dc, homeLogo, new Rect(Pad, y, logoSize, logoSize), Home, homeName);
        var hn = Text2(Fit(homeName, 430, 34, Bold), 34, Text, Bold);
        dc.DrawText(hn, new Point(Pad + logoSize + 26, y + 14));
        var hc = Text2("HOME · 主队", 15, Sub, Regular);
        dc.DrawText(hc, new Point(Pad + logoSize + 26, y + 62));

        // 客队：logo 在右，队名在左（右对齐到 logo 左侧）
        var awayLogoX = Width - Pad - logoSize;
        DrawLogo(dc, awayLogo, new Rect(awayLogoX, y, logoSize, logoSize), Away, awayName);
        var an = Text2(Fit(awayName, 430, 34, Bold), 34, Text, Bold);
        dc.DrawText(an, new Point(awayLogoX - 26 - an.Width, y + 14));
        var ac = Text2("AWAY · 客队", 15, Sub, Regular);
        dc.DrawText(ac, new Point(awayLogoX - 26 - ac.Width, y + 62));

        // 中间：总小比分（大字）+ 大比分局分（小字）
        var minor = string.IsNullOrWhiteSpace(doc.MinorScoreText) ? "0 : 0" : NormalizeScore(doc.MinorScoreText);
        var sc = Text2(minor, 76, Text, Bold);
        dc.DrawText(sc, new Point((Width - sc.Width) / 2, y + 2));

        var major = string.IsNullOrWhiteSpace(doc.MajorScoreText) ? "" : doc.MajorScoreText.Trim();
        if (major.Length > 0)
        {
            var mj = Text2(major, 19, Sub, Regular);
            dc.DrawText(mj, new Point((Width - mj.Width) / 2, y + 96));
        }

        var vs = Text2(doc.IsBo3 ? "BO3" : "BO5", 22, Dim, Bold);
        dc.DrawText(vs, new Point((Width - vs.Width) / 2, y + 126));

        var time = Text2(doc.StartedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), 16, Dim, Regular);
        dc.DrawText(time, new Point((Width - time.Width) / 2, y + 160));

        dc.DrawRectangle(Line, null, new Rect(Pad, y + 186, Width - Pad * 2, 1));
    }

    private static void DrawLogo(
        DrawingContext dc, ImageSource? logo, Rect rect, Brush accent, string teamName)
    {
        var round = (double)Math.Min(rect.Width, rect.Height) / 2;
        if (logo is not null)
        {
            dc.PushClip(new EllipseGeometry(new Point(rect.X + round, rect.Y + round), round, round));
            dc.DrawImage(logo, rect);
            dc.Pop();
            dc.DrawEllipse(null, new Pen(accent, 2), new Point(rect.X + round, rect.Y + round), round - 1, round - 1);
            return;
        }

        dc.DrawEllipse(accent, null, new Point(rect.X + round, rect.Y + round), round, round);
        var initial = teamName.Length == 0 ? "?" : teamName[..1];
        var t = Text2(initial, 44, Bg, Bold);
        dc.DrawText(t, new Point(rect.X + round - t.Width / 2, rect.Y + round - t.Height / 2));
    }

    /// <summary>一局画成一行横向卡片：左侧局号+地图，中间上下半场各占一半。</summary>
    private static void DrawGameRow(DrawingContext dc, int gameIndex, List<HalfRecord> halves, double y, double rowHeight)
    {
        const double innerPad = 26;
        const double leftW = 202;

        var cardWidth = Width - Pad * 2;
        var contentX = Pad + innerPad + leftW;
        var contentW = cardWidth - innerPad * 2 - leftW;

        dc.DrawRoundedRectangle(Card, null, new Rect(Pad, y, cardWidth, rowHeight), 16, 16);

        // 左：局号 + 地图
        var title = Text2($"第 {gameIndex} 局", 28, Text, Bold);
        dc.DrawText(title, new Point(Pad + innerPad, y + rowHeight / 2 - 42));

        var mapName = halves.Select(h => h.MapName).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));
        var mapText = string.IsNullOrWhiteSpace(mapName) ? "地图 · —" : "地图 · " + MapLabel(mapName!);
        var map = Text2(Fit(mapText, leftW - 10, 19, Regular), 19, Sub, Regular);
        dc.DrawText(map, new Point(Pad + innerPad, y + rowHeight / 2 + 4));

        // 中：上半场 / 下半场左右分栏，各自的禁选也留在自己栏里
        var halfW = contentW / 2 - 24;
        var first = halves.OrderBy(h => h.ProgressValue).FirstOrDefault();
        var second = halves.OrderBy(h => h.ProgressValue).Skip(1).FirstOrDefault();

        if (first is not null) DrawHalfBlock(dc, first, contentX, y, rowHeight, halfW);
        if (second is not null) DrawHalfBlock(dc, second, contentX + contentW / 2 + 12, y, rowHeight, halfW);
    }

    /// <summary>栏内一个半场：标签 / 求生 / 监管 / 禁求生 / 禁监管，禁选只属于本半场。</summary>
    private static void DrawHalfBlock(
        DrawingContext dc, HalfRecord h, double x, double cardTop, double rowHeight, double width)
    {
        const double tagW = 44;
        const double teamW = 226;
        const double sepW = 20;

        const double gap1 = 26;
        const double gap2 = 23;
        const double gap3 = 23;
        const double gap4 = 19;
        var contentH = gap1 + gap2 + gap3 + gap4 + 20;
        var startY = cardTop + rowHeight / 2 - contentH / 2;

        var label = Text2(h.HalfLabel, 15, Dim, Bold);
        dc.DrawText(label, new Point(x, startY));

        var surTeam = string.IsNullOrWhiteSpace(h.SurTeamName) ? "求生方" : h.SurTeamName;
        var hunTeam = string.IsNullOrWhiteSpace(h.HunTeamName) ? "监管方" : h.HunTeamName;

        // 求生行
        var sy = startY + gap1;
        dc.DrawText(Text2("求生", 15, Home, Bold), new Point(x, sy + 2));
        dc.DrawText(Text2(Fit(surTeam, teamW, 17, Bold), 17, Text, Bold), new Point(x + tagW, sy));
        dc.DrawText(Text2("｜", 15, Line, Regular), new Point(x + tagW + teamW, sy + 2));
        var picks = h.SurPicks.Count > 0 ? string.Join("·", h.SurPicks) : "—";
        var picksW = width - tagW - teamW - sepW;
        dc.DrawText(Text2(Fit(picks, picksW, 16, Regular), 16, Sub, Regular),
            new Point(x + tagW + teamW + sepW, sy + 1));

        // 监管行
        var hy = sy + gap2;
        dc.DrawText(Text2("监管", 15, Away, Bold), new Point(x, hy + 2));
        dc.DrawText(Text2(Fit(hunTeam, teamW, 17, Bold), 17, Text, Bold), new Point(x + tagW, hy));
        dc.DrawText(Text2("｜", 15, Line, Regular), new Point(x + tagW + teamW, hy + 2));
        var hunPick = string.IsNullOrWhiteSpace(h.HunPick) ? "—" : h.HunPick!;
        dc.DrawText(Text2(Fit(hunPick, picksW, 16, Regular), 16, Sub, Regular),
            new Point(x + tagW + teamW + sepW, hy + 1));

        // 本半场禁选
        var by1 = hy + gap3;
        var banSur = h.BannedSurvivors.Count > 0 ? string.Join("·", h.BannedSurvivors) : "—";
        dc.DrawText(Text2("禁求生", 14, Home, Bold), new Point(x, by1 + 1));
        dc.DrawText(Text2(Fit(banSur, width - tagW, 14, Regular), 14, Dim, Regular),
            new Point(x + tagW, by1));

        var by2 = by1 + gap4;
        var banHun = h.BannedHunters.Count > 0 ? string.Join("·", h.BannedHunters) : "—";
        dc.DrawText(Text2("禁监管", 14, Away, Bold), new Point(x, by2 + 1));
        dc.DrawText(Text2(Fit(banHun, width - tagW, 14, Regular), 14, Dim, Regular),
            new Point(x + tagW, by2));
    }

    private static void DrawFooter(DrawingContext dc, string footerText)
    {
        var brand = Text2("neo-bpsys-wpf · 战报工具", 19, Dim, Bold);
        dc.DrawText(brand, new Point(Pad, Height - 62));

        var right = Text2(footerText, 17, Dim, Regular);
        right.TextAlignment = TextAlignment.Right;
        right.MaxTextWidth = 620;
        dc.DrawText(right, new Point(Width - Pad - 620, Height - 60));
    }

    /// <summary>BP 一个角色都没有的半场，出图时不占位置。</summary>
    private static bool IsBlank(HalfRecord h) =>
        h.SurPicks.Count == 0
        && string.IsNullOrWhiteSpace(h.HunPick)
        && h.BannedSurvivors.Count == 0
        && h.BannedHunters.Count == 0;

    /// <summary>宿主地图枚举是英文，出图时换成中文。</summary>
    private static string MapLabel(string raw)
    {
        var key = raw.Trim();
        return key switch
        {
            "ArmsFactory" => "军工厂",
            "TheRedChurch" => "红教堂",
            "SacredHeartHospital" => "圣心医院",
            "LeosMemory" => "里奥的回忆",
            "MoonlitRiverPark" => "月亮河公园",
            "LakesideVillage" => "湖景村",
            "EversleepingTown" => "永眠镇",
            "ChinaTown" => "唐人街",
            "Darkwoods" => "不归林",
            _ => key
        };
    }

    /// <summary>把宿主的 "W2 D1 : W1 D0" 之类文本压成清爽的 "2 : 1"。</summary>
    private static string NormalizeScore(string raw)
    {
        var parts = raw.Split(':', StringSplitOptions.TrimEntries);
        if (parts.Length < 2) return raw;

        static string Pick(string s)
        {
            var digits = new string([.. s.Where(char.IsDigit)]);
            return digits.Length == 0 ? s.Trim() : digits;
        }

        return $"{Pick(parts[0])} : {Pick(parts[1])}";
    }

    private static FormattedText Text2(string text, double size, Brush brush, Typeface typeface) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, size, brush, 1.0);

    /// <summary>按估算宽度截断并补省略号，避免文字压到别的区域。</summary>
    private static string Fit(string text, double maxWidth, double size, Typeface typeface)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var width = new FormattedText(
            text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, size, Brushes.White, 1.0).Width;
        if (width <= maxWidth) return text;

        var keep = text;
        while (keep.Length > 1)
        {
            keep = keep[..^1];
            var w = new FormattedText(
                keep + "…", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, size, Brushes.White, 1.0).Width;
            if (w <= maxWidth) return keep + "…";
        }
        return "…";
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}


