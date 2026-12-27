namespace neo_bpsys_wpf.MatchReport.Models;

/// <summary>
/// 一个半场的 BP 记录。赛事里"一局"包含上下半场，两队各打一次求生与监管。
/// </summary>
public sealed class HalfRecord
{
    /// <summary>
    /// 所属对局的对局 GUID（宿主每"下一局"会新建一个）。
    /// 记录去重的 key 必须带上它，否则新对局的空 BP 会覆盖上一局。
    /// </summary>
    public string GameGuid { get; set; } = string.Empty;

    /// <summary>赛事口径的第几局，1 起。按宿主对局对象出现的顺序编号。</summary>
    public int GameIndex { get; set; }

    /// <summary>上半场 / 下半场。</summary>
    public string HalfLabel { get; set; } = string.Empty;

    /// <summary>宿主 GameProgress 枚举名，用于同一局内去重。</summary>
    public string ProgressKey { get; set; } = string.Empty;

    /// <summary>枚举数值，仅用于同一局内排序。</summary>
    public int ProgressValue { get; set; }

    /// <summary>该半场打求生的一方。</summary>
    public string SurTeamName { get; set; } = string.Empty;

    /// <summary>该半场打监管的一方。</summary>
    public string HunTeamName { get; set; } = string.Empty;

    /// <summary>该半场的地图。</summary>
    public string? MapName { get; set; }

    /// <summary>
    /// 被禁掉的<b>求生者</b>角色。
    /// 对应宿主 <c>Game.CurrentSurBannedList</c>（按角色所属阵营命名，不是"谁在禁"）。
    /// </summary>
    public List<string> BannedSurvivors { get; set; } = [];

    /// <summary>
    /// 被禁掉的<b>监管者</b>角色。
    /// 对应宿主 <c>Game.CurrentHunBannedList</c>。
    /// </summary>
    public List<string> BannedHunters { get; set; } = [];

    /// <summary>该半场上场的求生者角色。</summary>
    public List<string> SurPicks { get; set; } = [];

    /// <summary>该半场上场的监管者角色。</summary>
    public string? HunPick { get; set; }

    /// <summary>该半场的比分文本（两队小分）。</summary>
    public string ScoreText { get; set; } = string.Empty;

    /// <summary>最后一次采集时间。</summary>
    public DateTime CapturedAt { get; set; }

    /// <summary>是否已封存（对应的半场已经结束）。</summary>
    public bool IsSealed { get; set; }

    /// <summary>列表展示用标题。</summary>
    public string Display => $"第 {GameIndex} 局 · {HalfLabel}";

    /// <summary>BP 摘要，用一句话概括这个半场。</summary>
    public string Summary
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(MapName)) parts.Add($"地图 {MapName}");
            if (BannedSurvivors.Count > 0) parts.Add($"禁求生 {string.Join("、", BannedSurvivors)}");
            if (BannedHunters.Count > 0) parts.Add($"禁监管 {string.Join("、", BannedHunters)}");
            if (SurPicks.Count > 0) parts.Add($"求生 {string.Join("、", SurPicks)}");
            if (!string.IsNullOrWhiteSpace(HunPick)) parts.Add($"监管 {HunPick}");
            return parts.Count == 0 ? "（尚未采集到 BP 数据）" : string.Join("  |  ", parts);
        }
    }
}

/// <summary>
/// 单场对局的完整战报数据。
/// </summary>
public sealed class MatchReportDocument
{
    /// <summary>主队名（宿主 HomeTeam）。</summary>
    public string HomeTeamName { get; set; } = string.Empty;

    /// <summary>客队名（宿主 AwayTeam）。</summary>
    public string AwayTeamName { get; set; } = string.Empty;

    /// <summary>主队队徽 URI。</summary>
    public string? HomeLogoUri { get; set; }

    /// <summary>客队队徽 URI。</summary>
    public string? AwayLogoUri { get; set; }

    /// <summary>主队颜色。</summary>
    public string HomeColorHex { get; set; } = "#FF337FB9";

    /// <summary>客队颜色。</summary>
    public string AwayColorHex { get; set; } = "#FFE34341";

    /// <summary>大比分文本，如 2 : 1。</summary>
    public string MajorScoreText { get; set; } = string.Empty;

    /// <summary>总小比分（宿主比分面板里的两队小分合计），例如 "12 : 8"。</summary>
    public string MinorScoreText { get; set; } = string.Empty;

    /// <summary>是否 BO3 模式。</summary>
    public bool IsBo3 { get; set; }

    /// <summary>采集开始时间。</summary>
    public DateTime StartedAt { get; set; } = DateTime.Now;

    /// <summary>全部半场记录。</summary>
    public List<HalfRecord> Halves { get; set; } = [];

    /// <summary>按局分组后的记录，供版式渲染使用。</summary>
    public IEnumerable<IGrouping<int, HalfRecord>> GroupedHalves =>
        Halves
            .OrderBy(h => h.GameIndex)
            .ThenBy(h => h.ProgressValue)
            .GroupBy(h => h.GameIndex);
}