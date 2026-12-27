param(
    [string]$Configuration = "Debug",
    [switch]$NoBuild
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSCommandPath
$proj = Join-Path $root "neo-bpsys-wpf.MatchReport.csproj"

if (-not $NoBuild) {
    dotnet build $proj -c $Configuration
    if ($LASTEXITCODE -ne 0) { throw "构建失败，未部署。" }
}

$bin = Join-Path $root "bin\$Configuration\net10.0-windows"
$target = Join-Path $env:APPDATA "neo-bpsys-wpf\Plugins\top.igal.bpsys.MatchReport"
New-Item -ItemType Directory -Path $target -Force | Out-Null

$files = @(
    "neo-bpsys-wpf.MatchReport.dll",
    "neo-bpsys-wpf.MatchReport.pdb"
)
foreach ($f in $files) {
    Copy-Item (Join-Path $bin $f) (Join-Path $target $f) -Force
}
Copy-Item (Join-Path $root "manifest.yml") (Join-Path $target "manifest.yml") -Force
Copy-Item (Join-Path $root "icon.png") (Join-Path $target "icon.png") -Force

Write-Output "已部署到 $target"
Get-ChildItem $target | Select-Object Name, Length