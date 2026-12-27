# 战报工具 Match Report

《第五人格》民间赛事用的 BP 战报插件，挂在 [neo-bpsys-wpf](https://github.com/PLFJY/neo-bpsys-wpf) 上运行。

比赛过程中插件在后台**静默记录**每一半场的 BP（求生者选择、监管者选择、双方禁用、地图、对阵），赛后一键导出 **1920×1080（16:9）** 的战报长图，导播可以直接发群、发公众号、贴直播间。

## 功能

- **自动采集**：不用手动点任何东西。换局、换半场、点「下一局」都会自动跟上，上一局记录不会被清掉
- **整场时间线**：按「第 N 局 · 上/下半场」罗列，每半场独立记录自己的禁用角色
- **战报长图**：固定 1920×1080，BO3 三行、BO5 五行，一张图装完整场比赛
  - 顶部：双方队徽 + 队名、总小比分（读宿主比分面板）、大小分 W/D、赛制、时间
  - 每局一行：局号 + 中文地图、上半场 / 下半场分栏（求生 4 人、监管 1 人、各自禁用）
- **JSON 导出**：原始记录另存一份，方便二次处理或存档
- **多场隔离**：换队伍自动判定为新的一场，不会串记录

## 安装

1. 下载 Release 里的 `MatchReportIDV_V1.0.0.0.zip`
2. 打开 neo-bpsys-wpf → 插件管理 → 导入插件包，选择该 zip
3. 重启宿主，后台管理侧边栏会出现「战报工具」

也可以手动解压到：

```
%APPDATA%\neo-bpsys-wpf\Plugins\top.igal.bpsys.MatchReport\
```

（zip 里的 `manifest.yml`、`icon.png`、`neo-bpsys-wpf.MatchReport.dll`、`.pdb`、`.deps.json` 直接放进去）

## 使用

1. 宿主里导入战队、选好地图，正常打 BP
2. 每打完一半场，正常点「下一局」推进
3. 打完比赛，回到「战报工具」页面：
   - **刷新**：强制重新采一次当前状态
   - **清空本场**：丢掉内存里的记录，重新开始一场
   - **导出 JSON**：把记录存成 json
   - **生成战报长图**：输出 png 到 `我的文档\MatchReport\`，并自动在资源管理器里定位

### 关于比分

图上的大数字是**总小比分**，读的是宿主 `MatchScoreState.HomeTotalMinorScore / AwayTotalMinorScore`，也就是比分面板里两队的半场小分合计；下面一行小字是 `W2 D0 : W1 D0` 这类大小分。两边都没在宿主比分面板录入过分数时，显示 0 : 0。

### 关于禁用

宿主那两个 Ban 列表是按**角色阵营**命名的，不是按「谁禁的」：

- `CurrentSurBannedList` → 被禁掉的求生者 → 图上「禁求生」
- `CurrentHunBannedList` → 被禁掉的监管者 → 图上「禁监管」

## 从源码构建

需要 .NET 10 SDK 和宿主源码（默认找 `..\refs\neo-bpsys-wpf`，可用 `-p:BpsysRepoDir=` 覆盖）：

```powershell
dotnet build .\neo-bpsys-wpf.MatchReport.csproj -c Release
dotnet publish .\neo-bpsys-wpf.MatchReport.csproj -c Release -o .\publish
```

调试版部署到本机宿主：

```powershell
& .\deploy.ps1 -Configuration Debug
```

> 部署前先关掉宿主，否则 dll 被占用会静默失败；`deploy.ps1` 请用 PowerShell 7 执行。

预览版式（用假数据渲图，无需宿主）：

```powershell
cd .\tools\RenderPreview
dotnet run -c Debug
```

输出到 `%TEMP%\matchreport-preview\`。

## 已知边界

- 只读宿主数据，不回写、不干预 BP
- 记录保存在内存里，宿主重启后清空（JSON / 图片才是持久产物）
- 「换新的一场」靠两队队名变化自动判定；同名重赛请手动点「清空本场」

## 许可

GPL-3.0，与 neo-bpsys-wpf 保持一致。

## 作者

IGAL · 广西艺术学院电子竞技网络协会
