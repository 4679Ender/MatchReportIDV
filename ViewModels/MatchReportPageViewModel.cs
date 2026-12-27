using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using neo_bpsys_wpf.Core.Abstractions.Services;
using neo_bpsys_wpf.MatchReport.Models;
using neo_bpsys_wpf.MatchReport.Services;

namespace neo_bpsys_wpf.MatchReport.ViewModels;

/// <summary>
/// 战报工具主页面：看当前这场的 BP 记录，导出为 JSON 或战报图。
/// </summary>
public partial class MatchReportPageViewModel : ObservableObject
{
    private readonly MatchTimelineService _timeline;
    private readonly ISharedDataService _shared;

    [ObservableProperty]
    private string _homeTeam = "主队";

    [ObservableProperty]
    private string _awayTeam = "客队";

    [ObservableProperty]
    private string _majorScore = "0 : 0";

    [ObservableProperty]
    private string _modeText = "BO3";

    [ObservableProperty]
    private string _statusText = "等待对局开始…";

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private HalfRecord? _selectedHalf;

    /// <summary>已采集的半场记录。</summary>
    public ObservableCollection<HalfRecord> Halves { get; } = [];

    public MatchReportPageViewModel(MatchTimelineService timeline, ISharedDataService shared)
    {
        _timeline = timeline;
        _shared = shared;
        _timeline.Updated += OnTimelineUpdated;
        Reload();
    }

    private void OnTimelineUpdated(object? sender, EventArgs e) => Reload();

    private void Reload()
    {
        try
        {
            // 取数不通知，避免与服务的事件回环
            _timeline.Capture(notify: false);
            var doc = _timeline.Document;

            HomeTeam = string.IsNullOrWhiteSpace(doc.HomeTeamName) ? "主队" : doc.HomeTeamName;
            AwayTeam = string.IsNullOrWhiteSpace(doc.AwayTeamName) ? "客队" : doc.AwayTeamName;
            MajorScore = string.IsNullOrWhiteSpace(doc.MajorScoreText) ? "0 : 0" : doc.MajorScoreText;
            ModeText = doc.IsBo3 ? "BO3" : "BO5";

            var snapshot = _timeline.SnapshotHalves();
            Halves.Clear();
            foreach (var h in snapshot) Halves.Add(h);

            var live = snapshot.LastOrDefault();
            var liveText = live is null
                ? "还没有采集到 BP 数据，开始一场对局后会自动记录。"
                : $"已采集 {snapshot.Count} 个半场 · 当前 {live.Display}：求生 {live.SurPicks.Count} 人 / 监管 {(live.HunPick is null ? "未选" : "1 人")} · 禁求生 {live.BannedSurvivors.Count} / 禁监管 {live.BannedHunters.Count}";
            StatusText = liveText;
        }
        catch (Exception ex)
        {
            StatusText = "刷新失败：" + ex.Message;
        }
    }

    [RelayCommand]
    private void Refresh() => Reload();

    /// <summary>清空当前记录，准备下一场（不会删除已归档文件）。</summary>
    [RelayCommand]
    private void Reset()
    {
        Halves.Clear();
        _timeline.Document.Halves.Clear();
        StatusText = "已清空当前记录。";
    }

    /// <summary>把当前记录导出成 JSON，便于排查或二次加工。</summary>
    [RelayCommand]
    private void ExportJson()
    {
        try
        {
            Refresh();
            var path = Path.Combine(OutputFolder(), FileNameBase() + ".json");
            File.WriteAllText(path, JsonSerializer.Serialize(_timeline.Document, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }));
            StatusText = "已导出 JSON：" + path;
        }
        catch (Exception ex)
        {
            StatusText = "导出失败：" + ex.Message;
        }
    }

    /// <summary>生成战报长图并打开所在文件夹。</summary>
    [RelayCommand]
    private void GenerateImage()
    {
        try
        {
            Refresh();
            var doc = _timeline.Document;
            if (doc.Halves.Count == 0)
            {
                StatusText = "还没有记录，先打一场再生成。";
                return;
            }

            var path = Path.Combine(OutputFolder(), FileNameBase() + ".png");
            ReportRenderer.Render(doc, TryGetLogo(home: true), TryGetLogo(home: false), path);

            StatusText = "已生成战报图：" + path;
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            }
            catch
            {
                // 打不开资源管理器不影响出图
            }
        }
        catch (Exception ex)
        {
            StatusText = "生成失败：" + ex.Message;
        }
    }

    private static string OutputFolder()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MatchReport");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private string FileNameBase()
    {
        var doc = _timeline.Document;
        var safe = $"{doc.HomeTeamName}vs{doc.AwayTeamName}-{DateTime.Now:yyyyMMdd-HHmmss}";
        foreach (var c in Path.GetInvalidFileNameChars()) safe = safe.Replace(c, '_');
        return safe;
    }

    private ImageSource? TryGetLogo(bool home)
    {
        try
        {
            return home ? _shared.HomeTeam.Logo : _shared.AwayTeam.Logo;
        }
        catch
        {
            return null;
        }
    }
}
