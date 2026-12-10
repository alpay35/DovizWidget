$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$OutExe = Join-Path $Root "DovizWidget.exe"
$FrameworkDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$Csc = Join-Path $FrameworkDir "csc.exe"
$WpfDir = Join-Path $FrameworkDir "WPF"

if (-not (Test-Path $Csc)) {
    throw "csc.exe bulunamadi: $Csc"
}

$Sources = @(
    (Join-Path $Root "src\Models.cs"),
    (Join-Path $Root "src\SettingsService.cs"),
    (Join-Path $Root "src\MarketDataService.cs"),
    (Join-Path $Root "src\NewsService.cs"),
    (Join-Path $Root "src\WallpaperService.cs"),
    (Join-Path $Root "src\IconHelper.cs"),
    (Join-Path $Root "src\WidgetWindow.cs"),
    (Join-Path $Root "src\WidgetSettingsTab.cs"),
    (Join-Path $Root "src\Program.cs")
)

$Refs = @(
    "$WpfDir\PresentationCore.dll",
    "$WpfDir\PresentationFramework.dll",
    "$WpfDir\WindowsBase.dll",
    "System.Xaml.dll",
    "System.Drawing.dll",
    "System.Windows.Forms.dll",
    "System.Net.Http.dll",
    "System.Web.Extensions.dll",
    "System.Xml.dll",
    "System.Xml.Linq.dll"
)

$Args = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/platform:anycpu",
    "/out:$OutExe"
)
foreach ($r in $Refs) { $Args += "/reference:$r" }
$Args += $Sources

& $Csc @Args
if ($LASTEXITCODE -ne 0) {
    throw "Derleme basarisiz oldu (ExitCode=$LASTEXITCODE)"
}

Write-Host "Derleme basarili: $OutExe"
