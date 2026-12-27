using System.IO;
using neo_bpsys_wpf.MatchReport.Models;
using neo_bpsys_wpf.MatchReport.Services;

namespace RenderPreview;

/// <summary>用假数据渲染战报长图，检查版式。</summary>
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var doc = SampleBo3();
        var outDir = Path.Combine(Path.GetTempPath(), "matchreport-preview");
        Directory.CreateDirectory(outDir);

        var bo3 = Path.Combine(outDir, "bo3.png");
        ReportRenderer.Render(doc, null, null, bo3);
        Console.WriteLine("BO3: " + bo3);

        var bo5 = Path.Combine(outDir, "bo5.png");
        ReportRenderer.Render(SampleBo5(), null, null, bo5);
        Console.WriteLine("BO5: " + bo5);
    }

    private static MatchReportDocument SampleBo3() => new()
    {
        HomeTeamName = "广西艺术学院 GXA",
        AwayTeamName = "南宁理工学院 NNLG",
        MajorScoreText = "W2 D0 : W1 D0",
        MinorScoreText = "14 : 9",
        IsBo3 = true,
        StartedAt = new DateTime(2026, 12, 27, 19, 30, 0),
        Halves =
        [
            new HalfRecord
            {
                GameIndex = 1, HalfLabel = "上半场", ProgressValue = 0,
                SurTeamName = "广西艺术学院 GXA", HunTeamName = "南宁理工学院 NNLG",
                MapName = "TheRedChurch", IsSealed = true,
                SurPicks = ["医生", "前锋", "空军", "祭司"],
                HunPick = "小丑",
                BannedSurvivors = ["佣兵", "律师"],
                BannedHunters = ["红蝶", "雕刻家"]
            },
            new HalfRecord
            {
                GameIndex = 1, HalfLabel = "下半场", ProgressValue = 1,
                SurTeamName = "南宁理工学院 NNLG", HunTeamName = "广西艺术学院 GXA",
                MapName = "TheRedChurch", IsSealed = true,
                SurPicks = ["机械师", "调香师", "慈善家", "邮差"],
                HunPick = "孽蜥",
                BannedSurvivors = ["咒术师"],
                BannedHunters = ["爱哭鬼"]
            },
            new HalfRecord
            {
                GameIndex = 2, HalfLabel = "上半场", ProgressValue = 2,
                SurTeamName = "广西艺术学院 GXA", HunTeamName = "南宁理工学院 NNLG",
                MapName = "MoonlitRiverPark", IsSealed = true,
                SurPicks = ["玩具商", "古董商", "教授", "小女孩"],
                HunPick = "宿伞之魂",
                BannedSurvivors = ["野人", "幸运儿"],
                BannedHunters = ["黄衣之主", "梦之女巫"]
            },
            new HalfRecord
            {
                GameIndex = 2, HalfLabel = "下半场", ProgressValue = 3,
                SurTeamName = "南宁理工学院 NNLG", HunTeamName = "广西艺术学院 GXA",
                MapName = "MoonlitRiverPark", IsSealed = true,
                SurPicks = ["囚徒", "画家", "空军", "调酒师"],
                HunPick = "破轮",
                BannedSurvivors = [],
                BannedHunters = ["蜘蛛"]
            },
            new HalfRecord
            {
                GameIndex = 3, HalfLabel = "上半场", ProgressValue = 4,
                SurTeamName = "广西艺术学院 GXA", HunTeamName = "南宁理工学院 NNLG",
                MapName = "SacredHeartHospital", IsSealed = true,
                SurPicks = ["昆虫学者", "杂技演员", "大副", "病患"],
                HunPick = "渔女",
                BannedSurvivors = ["盲女"],
                BannedHunters = ["小提琴家", "红夫人"]
            },
            new HalfRecord
            {
                GameIndex = 3, HalfLabel = "下半场", ProgressValue = 5,
                SurTeamName = "南宁理工学院 NNLG", HunTeamName = "广西艺术学院 GXA",
                MapName = "SacredHeartHospital", IsSealed = false,
                SurPicks = ["守墓人", "先知", "调香师", "玩具商"],
                HunPick = "博士",
                BannedSurvivors = ["律师"],
                BannedHunters = []
            }
        ]
    };

    private static MatchReportDocument SampleBo5()
    {
        var doc = SampleBo3();
        doc.IsBo3 = false;
        doc.MajorScoreText = "W3 D0 : W2 D0";
        doc.MinorScoreText = "22 : 15";
        doc.AwayTeamName = "南宁理工学院 NNLG";
        for (var i = 3; i <= 4; i++)
        {
            for (var half = 0; half < 2; half++)
            {
                doc.Halves.Add(new HalfRecord
                {
                    GameIndex = i + 1,
                    HalfLabel = half == 0 ? "上半场" : "下半场",
                    ProgressValue = i * 2 + half,
                    SurTeamName = half == 0 ? doc.HomeTeamName : doc.AwayTeamName,
                    HunTeamName = half == 0 ? doc.AwayTeamName : doc.HomeTeamName,
                    MapName = half == 0 ? "TheRedChurch" : "MoonlitRiverPark",
                    IsSealed = true,
                    SurPicks = ["医生", "前锋", "空军", "祭司"],
                    HunPick = "小丑",
                    BannedSurvivors = ["佣兵"],
                    BannedHunters = ["红蝶"]
                });
            }
        }
        return doc;
    }
}


