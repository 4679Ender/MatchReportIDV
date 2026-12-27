using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using neo_bpsys_wpf.Core.Abstractions;
using neo_bpsys_wpf.Core.Abstractions.Services;
using neo_bpsys_wpf.Core.Extensions.Registry;
using neo_bpsys_wpf.MatchReport.Services;
using neo_bpsys_wpf.MatchReport.ViewModels;
using neo_bpsys_wpf.MatchReport.Views;

namespace neo_bpsys_wpf.MatchReport;

/// <summary>战报工具插件入口。</summary>
public sealed class MatchReportPlugin : PluginBase
{
    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        services.AddSingleton(sp => new MatchTimelineService(
            sp.GetRequiredService<ISharedDataService>(),
            Path.Combine(PluginConfigFolder, "Reports")));

        // 常驻记录：不打开插件页面也在采集 BP 过程
        services.AddHostedService(sp => sp.GetRequiredService<MatchTimelineService>());

        services.AddBackendPage<MatchReportPage, MatchReportPageViewModel>();
    }
}
