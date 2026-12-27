using System.IO;
using System.Text.Json;
using System.Threading;
using Microsoft.Extensions.Hosting;
using neo_bpsys_wpf.Core.Abstractions.Services;
using neo_bpsys_wpf.Core.Enums;
using neo_bpsys_wpf.Core.Models;
using neo_bpsys_wpf.MatchReport.Models;

namespace neo_bpsys_wpf.MatchReport.Services;

/// <summary>
/// 静默记录整场 BP 过程。常驻后台，不依赖用户打开插件页面。
///
/// 两个关键事实（都来自宿主源码/实测）：
/// 1. 宿主**没有**"选中角色 / 禁掉角色"事件，BP 变化只能靠定时轮询抓。
/// 2. 宿主"下一局" = <c>NewGame()</c>（新建对局对象、BP 清空）+ 进度换档。
///    新对局的进度同样会落在 <c>Game1FirstHalf</c>，所以记录 key **必须带上
///    对局 GUID**，否则新对局的空值会覆盖上一局的记录。
/// </summary>
public sealed class MatchTimelineService : IHostedService, IDisposable
{
    private const int PollIntervalMs = 500;

    private readonly ISharedDataService _shared;
    private readonly string _archiveFolder;
    private readonly object _gate = new();

    /// <summary>
    /// 已经打完、并且宿主进度又重新从第 1 局开始的那些局数。
    /// 宿主进度里的"局序"就是赛事局号，回落说明本场从头重开。
    /// </summary>
    private int _gameOffset;

    /// <summary>上一次采样时，宿主进度落在它内部第几局（1..5）。</summary>
    private int _lastLocalIndex;

    /// <summary>当前跟踪的对局 GUID，以及它第一次被看到的时间。</summary>
    private Guid _lastGuid = Guid.Empty;
    private DateTime _lastGuidFirstSeen = DateTime.MinValue;

    private string _matchHome = string.Empty;
    private string _matchAway = string.Empty;
    private string _lastSignature = string.Empty;
    private Timer? _timer;

    /// <summary>记录发生变化时触发。</summary>
    public event EventHandler? Updated;

    /// <summary>当前这场的战报数据。</summary>
    public MatchReportDocument Document { get; } = new();

    public MatchTimelineService(ISharedDataService shared, string archiveFolder)
    {
        _shared = shared;
        _archiveFolder = archiveFolder;
        Directory.CreateDirectory(_archiveFolder);
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _shared.CurrentGameChanged += OnGameChanged;
        _shared.GameProgressChanged += OnProgressChanged;
        _shared.PickedMapChanged += OnProgressChanged;
        _shared.TeamSwapped += OnProgressChanged;

        // 兜底轮询：宿主不广播 BP 变化事件，只能自己看一眼
        _timer = new Timer(_ => SafeCapture(), null, 800, PollIntervalMs);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _shared.CurrentGameChanged -= OnGameChanged;
        _shared.GameProgressChanged -= OnProgressChanged;
        _shared.PickedMapChanged -= OnProgressChanged;
        _shared.TeamSwapped -= OnProgressChanged;

        _timer?.Dispose();
        _timer = null;
        return Task.CompletedTask;
    }

    public void Dispose() => _timer?.Dispose();

    private void SafeCapture()
    {
        try
        {
            Capture(notify: true);
        }
        catch
        {
            // 轮询线程里任何异常都不允许把宿主带崩
        }
    }

    private void OnGameChanged(object? sender, EventArgs e) => SafeCapture();

    private void OnProgressChanged(object? sender, EventArgs e) => SafeCapture();

    /// <summary>
    /// 采集一次当前状态。页面打开时用 <c>notify:false</c> 取数，避免通知回环。
    /// </summary>
    /// <returns>这次采集是否产生了可见变化。</returns>
    public bool Capture(bool notify = true)
    {
        var changed = false;

        lock (_gate)
        {
            Game? game;
            try
            {
                game = _shared.CurrentGame;
            }
            catch
            {
                return false;
            }

            if (game is null) return false;

            // ── 换比赛：两队都变了才归档重开（读不到队名时保守不清空）──
            var home = ReadTeamName(isHome: true);
            var away = ReadTeamName(isHome: false);
            if (!string.IsNullOrWhiteSpace(home) && !string.IsNullOrWhiteSpace(away)
                && _matchHome.Length > 0 && _matchAway.Length > 0
                && (_matchHome != home || _matchAway != away))
            {
                if (Document.Halves.Count > 0) ArchiveCurrent();
                Document.Halves.Clear();
                Document.StartedAt = DateTime.Now;
                _gameOffset = 0;
                _lastLocalIndex = 0;
                _lastSignature = string.Empty;
                changed = true;
                Log($"NEW MATCH '{home}' vs '{away}' (was '{_matchHome}' vs '{_matchAway}')");
            }

            if (!string.IsNullOrWhiteSpace(home)) _matchHome = home;
            if (!string.IsNullOrWhiteSpace(away)) _matchAway = away;

            // ── 新对局对象：只记时间，不改局号（宿主每换一个半场都会 NewGame）──
            var guidKey = game.Guid.ToString();
            if (game.Guid != _lastGuid)
            {
                _lastGuid = game.Guid;
                _lastGuidFirstSeen = DateTime.UtcNow;
                changed = true;
                Log($"NEW GAME OBJECT guid={guidKey} progress={game.GameProgress} " +
                    $"halves={Document.Halves.Count} offset={_gameOffset} lastLocal={_lastLocalIndex}");
            }

            var progress = game.GameProgress;
            var localIndex = LocalGameIndexOf(progress);

            // ── 局号 = 已重开的局数 + 宿主进度里的局序 ──
            if (localIndex != 0)
            {
                if (_lastLocalIndex != 0 && localIndex < _lastLocalIndex)
                {
                    // 进度回落 = 宿主把本场从头重开，把之前打过的局数计入偏移
                    _gameOffset += _lastLocalIndex;
                    Log($"  progress fell back {_lastLocalIndex} -> {localIndex}, offset={_gameOffset}");
                }

                _lastLocalIndex = localIndex;
            }

            var gameNo = _gameOffset + (localIndex == 0 ? 1 : localIndex);

            RefreshHeader(game);

            // 宿主 NewGame 的瞬间会保留上一个半场的进度和地图，但 BP 已经清空。
            // 这种"一个角色都没有"的半场不建记录：既不产生幽灵页，也不会重复复制上一局。
            var bpEmpty = GameBpIsEmpty(game);

            if (progress == GameProgress.Free)
            {
                // 空闲：只同步队伍/比分，不落半场条目
                changed |= UpdateSignature();
            }
            else
            {
                // key = 对局 GUID + 进度，新对局的同名进度不会命中旧记录
                var existing = Document.Halves.FirstOrDefault(h =>
                    h.GameGuid == guidKey && h.ProgressKey == progress.ToString());

                if (existing is null && bpEmpty)
                {
                    // 还没开始 BP，先不建记录，等第一个角色落下来再建
                    changed |= UpdateSignature();
                }
                else
                {
                    var record = existing ?? CreateRecord(gameNo, progress, guidKey);
                    record.GameIndex = gameNo;
                    Fill(record, game);

                    if (existing is null)
                    {
                        Document.Halves.Add(record);
                        changed = true;
                        Log($"  + record {record.Display} guid={guidKey} progress={progress}");
                    }

                    changed |= UpdateSignature();
                }
            }

#if DEBUG
            if (changed) DumpGame("changed", game);
#endif
        }

        if (changed && notify) RaiseUpdated();
        return changed;
    }

    /// <summary>把当前文档的最新状态同步到界面集合。</summary>
    public IReadOnlyList<HalfRecord> SnapshotHalves()
    {
        lock (_gate)
        {
            return [.. Document.Halves.OrderBy(h => h.GameIndex).ThenBy(h => h.ProgressValue)];
        }
    }

    /// <summary>
    /// 宿主当前这一半场是否一个角色都没选、一个都没禁。
    /// 注意：宿主的 Ban 列表里放的是"空角色对象"而不是 null，
    /// 所以这里必须按角色名判断，和渲染器的 IsBlank 同一口径。
    /// </summary>
    private static bool GameBpIsEmpty(Game game)
    {
        try
        {
            var anyPick = game.SurPlayerList.Any(p => !string.IsNullOrWhiteSpace(p?.Character?.Name))
                          || !string.IsNullOrWhiteSpace(game.HunPlayer?.Character?.Name);
            var anyBan = game.CurrentSurBannedList.Any(c => !string.IsNullOrWhiteSpace(c?.Name))
                         || game.CurrentHunBannedList.Any(c => !string.IsNullOrWhiteSpace(c?.Name));
            return !anyPick && !anyBan;
        }
        catch
        {
            return false;
        }
    }

    private string ReadTeamName(bool isHome)    {
        try
        {
            return isHome ? _shared.HomeTeam.Name : _shared.AwayTeam.Name;
        }
        catch
        {
            return string.Empty;
        }
    }

    private void RaiseUpdated()
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            Updated?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            dispatcher.BeginInvoke(new Action(() => Updated?.Invoke(this, EventArgs.Empty)));
        }
    }

    /// <summary>宿主的 GameProgress 落在它自己内部的第几局（1..5）。</summary>
    private static int LocalGameIndexOf(GameProgress progress) => progress switch
    {
        GameProgress.Game1FirstHalf or GameProgress.Game1SecondHalf => 1,
        GameProgress.Game2FirstHalf or GameProgress.Game2SecondHalf => 2,
        GameProgress.Game3FirstHalf or GameProgress.Game3SecondHalf => 3,
        (GameProgress)6 or (GameProgress)7 or GameProgress.Game4FirstHalf or GameProgress.Game4SecondHalf => 4,
        GameProgress.Game5FirstHalf or GameProgress.Game5SecondHalf or (GameProgress)10 or (GameProgress)11 => 5,
        _ => 0
    };

    private HalfRecord CreateRecord(int gameNo, GameProgress progress, string guid)
    {
        var (_, half) = Describe(progress);
        return new HalfRecord
        {
            GameGuid = guid,
            GameIndex = gameNo,
            HalfLabel = half,
            ProgressKey = progress.ToString(),
            ProgressValue = (int)progress
        };
    }

    /// <summary>把 GameProgress 翻译成"上半场 / 下半场"。</summary>
    private static (int Index, string Half) Describe(GameProgress progress) => progress switch
    {
        GameProgress.Game1FirstHalf or GameProgress.Game2FirstHalf or GameProgress.Game3FirstHalf
            or GameProgress.Game4FirstHalf or GameProgress.Game5FirstHalf => (0, "上半场"),
        GameProgress.Game1SecondHalf or GameProgress.Game2SecondHalf or GameProgress.Game3SecondHalf
            or GameProgress.Game4SecondHalf or GameProgress.Game5SecondHalf => (0, "下半场"),
        (GameProgress)6 or (GameProgress)10 => (0, "加赛上半场"),
        (GameProgress)7 or (GameProgress)11 => (0, "加赛下半场"),
        _ => (0, progress.ToString())
    };

    private void Fill(HalfRecord record, Game game)
    {
        Try(() => record.SurTeamName = game.SurTeam.Name);
        Try(() => record.HunTeamName = game.HunTeam.Name);
        Try(() => record.MapName = game.PickedMap?.ToString());

        // 宿主这两个列表按「角色所属阵营」命名，实测已核对：
        //   CurrentSurBannedList → 被禁掉的求生者角色（显示「禁求生」）
        //   CurrentHunBannedList → 被禁掉的监管者角色（显示「禁监管」）
        Try(() => record.BannedSurvivors =
        [
            .. game.CurrentSurBannedList
                .Where(c => c is not null && !string.IsNullOrWhiteSpace(c.Name))
                .Select(c => c!.Name)
        ]);

        Try(() => record.BannedHunters =
        [
            .. game.CurrentHunBannedList
                .Where(c => c is not null && !string.IsNullOrWhiteSpace(c.Name))
                .Select(c => c!.Name)
        ]);

        Try(() => record.SurPicks =
        [
            .. game.SurPlayerList
                .Select(p => p.Character?.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => n!)
        ]);

        Try(() =>
        {
            var hunName = game.HunPlayer.Character?.Name;
            record.HunPick = string.IsNullOrWhiteSpace(hunName) ? null : hunName;
        });

        Try(() => record.ScoreText =
            $"{game.MatchScore.CurrentSurTeamMinorScoreText} : {game.MatchScore.CurrentHunTeamMinorScoreText}");

        record.CapturedAt = DateTime.Now;
    }

    private static void Try(Action action)
    {
        try
        {
            action();
        }
        catch
        {
            // 单个字段拿不到不影响其他字段
        }
    }

    private void RefreshHeader(Game game)
    {
        Try(() => Document.HomeTeamName = _shared.HomeTeam.Name);
        Try(() => Document.AwayTeamName = _shared.AwayTeam.Name);
        Try(() => Document.HomeLogoUri = _shared.HomeTeam.ImageUri);
        Try(() => Document.AwayLogoUri = _shared.AwayTeam.ImageUri);
        Try(() => Document.HomeColorHex = _shared.HomeTeam.ColorHex);
        Try(() => Document.AwayColorHex = _shared.AwayTeam.ColorHex);
        Try(() => Document.IsBo3 = _shared.IsBo3Mode);
        Try(() => Document.MajorScoreText = $"{game.MatchScore.HomeMajorText} : {game.MatchScore.AwayMajorText}");
        // 总小比分：宿主比分面板里两队已记录半场的小分合计
        Try(() => Document.MinorScoreText =
            $"{game.MatchScore.HomeTotalMinorScore} : {game.MatchScore.AwayTotalMinorScore}");
    }

    /// <summary>用内容摘要判断是否真有变化，避免每 500ms 就把界面刷一遍。</summary>
    private bool UpdateSignature()
    {
        var sig = string.Join("|", Document.Halves
            .OrderBy(h => h.GameIndex).ThenBy(h => h.ProgressValue)
            .Select(h => string.Join(",",
                h.GameGuid,
                h.GameIndex,
                h.IsSealed ? "S" : "O",
                h.HalfLabel,
                h.SurTeamName,
                h.HunTeamName,
                h.MapName,
                string.Join("/", h.SurPicks),
                h.HunPick,
                string.Join("/", h.BannedHunters),
                string.Join("/", h.BannedSurvivors),
                h.ScoreText)));

        if (sig == _lastSignature) return false;
        _lastSignature = sig;
        return true;
    }

    private void ArchiveCurrent()
    {
        try
        {
            var name = $"{Document.StartedAt:yyyyMMdd-HHmmss}-{Document.HomeTeamName}vs{Document.AwayTeamName}.json";
            foreach (var c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');

            var path = Path.Combine(_archiveFolder, name);
            var json = JsonSerializer.Serialize(Document, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            File.WriteAllText(path, json);
            Log($"ARCHIVED {path}");
        }
        catch
        {
            // 归档失败不影响记录本身
        }
    }

    /// <summary>把判定依据写进插件目录下的 timeline.log。仅 Debug 构建保留，发行包不写盘。</summary>
    private void Log(string message)
    {
#if DEBUG
        try
        {
            File.AppendAllText(
                Path.Combine(_archiveFolder, "timeline.log"),
                $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}");
        }
        catch
        {
            // 日志失败不影响记录
        }
#endif
    }

    /// <summary>
    /// 把宿主 Game 里跟 BP 有关的原始字段全打出来，
    /// 便于对照"记录里的"和"宿主里的"到底差在哪。仅 Debug 构建保留。
    /// </summary>
    private void DumpGame(string tag, Game game)
    {
#if DEBUG
        try
        {
            var surPicks = string.Join("/", game.SurPlayerList.Select(p => p.Character?.Name ?? "-"));
            var surBans = string.Join("/", game.CurrentSurBannedList.Select(c => c?.Name ?? "-"));
            var hunBans = string.Join("/", game.CurrentHunBannedList.Select(c => c?.Name ?? "-"));
            Log($"[DUMP {tag}] guid={game.Guid} progress={game.GameProgress} map={game.PickedMap?.ToString() ?? "-"} " +
                $"surPlayers=[{surPicks}] hunPlayer={game.HunPlayer.Character?.Name ?? "-"} " +
                $"surBans=[{surBans}] hunBans=[{hunBans}] " +
                $"records={Document.Halves.Count}");
        }
        catch (Exception ex)
        {
            Log($"[DUMP {tag}] FAILED: {ex.Message}");
        }
#endif
    }
}