param(
    [string]$Publisher = "CN=Alpay Atarici",
    [string]$Version = "1.3.0.0",
    [string]$PfxPath = "",
    [string]$PfxPassword = "",
    [string]$CertThumbprint = "",
    [string]$TimestampUrl = "http://timestamp.digicert.com"
)

$ErrorActionPreference = "Stop"

$PkgDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$Root = Split-Path -Parent $PkgDir
$StageDir = Join-Path $PkgDir "stage"
$OutMsix = Join-Path $PkgDir "DovizWidget_$Version.msix"

# 1. Build (and optionally sign) DovizWidget.exe
$BuildScript = Join-Path $Root "build.ps1"
& $BuildScript -PfxPath $PfxPath -PfxPassword $PfxPassword -CertThumbprint $CertThumbprint -TimestampUrl $TimestampUrl

# 2. Prepare staging directory
if (Test-Path $StageDir) { Remove-Item $StageDir -Recurse -Force }
New-Item -ItemType Directory -Path $StageDir | Out-Null
New-Item -ItemType Directory -Path (Join-Path $StageDir "Assets") | Out-Null

Copy-Item (Join-Path $Root "DovizWidget.exe") (Join-Path $StageDir "DovizWidget.exe")
foreach ($png in @("StoreLogo.png", "Square44x44Logo.png", "Square150x150Logo.png", "Wide310x150Logo.png")) {
    Copy-Item (Join-Path $Root "assets\$png") (Join-Path $StageDir "Assets\$png")
}

$ManifestXml = Get-Content (Join-Path $PkgDir "AppxManifest.xml") -Raw -Encoding UTF8
$ManifestXml = $ManifestXml -replace 'Publisher="[^"]+"', ('Publisher="' + $Publisher + '"')
$ManifestXml = $ManifestXml -replace 'Version="[^"]+"', ('Version="' + $Version + '"')
Set-Content -Path (Join-Path $StageDir "AppxManifest.xml") -Value $ManifestXml -Encoding UTF8

# 3. Locate Windows SDK makeappx.exe
$MakeAppx = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin" -Recurse -Filter "makeappx.exe" -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match "\\x64\\" } |
    Sort-Object FullName -Descending |
    Select-Object -First 1 -ExpandProperty FullName

if (-not $MakeAppx) {
    Write-Warning "makeappx.exe (Windows 10/11 SDK) bulunamadi."
    Write-Host "Hazir paketleme klasoru olusturuldu: $StageDir"
    Write-Host "MSIX olusturmak icin Windows SDK kurup tekrar calistirin:"
    Write-Host "  winget install Microsoft.WindowsSDK.10.0.26100"
    exit 1
}

if (Test-Path $OutMsix) { Remove-Item $OutMsix -Force }
& $MakeAppx pack /d $StageDir /p $OutMsix /o
if ($LASTEXITCODE -ne 0) {
    throw "makeappx paketleme basarisiz oldu (ExitCode=$LASTEXITCODE)"
}

Write-Host "MSIX paketi olusturuldu: $OutMsix"

# 4. Optionally sign the MSIX package (Note: Microsoft Store signs MSIX automatically on submission)
if (-not [string]::IsNullOrWhiteSpace($PfxPath) -or -not [string]::IsNullOrWhiteSpace($CertThumbprint)) {
    $SignTool = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin" -Recurse -Filter "signtool.exe" -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match "\\x64\\" } |
        Sort-Object FullName -Descending |
        Select-Object -First 1 -ExpandProperty FullName
    if (-not $SignTool) {
        throw "MSIX imzalamak icin signtool.exe bulunamadi."
    }
    $SignArgs = @("sign", "/fd", "SHA256", "/tr", $TimestampUrl, "/td", "SHA256")
    if (-not [string]::IsNullOrWhiteSpace($PfxPath)) {
        $SignArgs += @("/f", $PfxPath)
        if (-not [string]::IsNullOrWhiteSpace($PfxPassword)) {
            $SignArgs += @("/p", $PfxPassword)
        }
    } else {
        $SignArgs += @("/sha1", $CertThumbprint)
    }
    $SignArgs += $OutMsix
    & $SignTool @SignArgs
    if ($LASTEXITCODE -ne 0) {
        throw "MSIX imzalama basarisiz oldu (ExitCode=$LASTEXITCODE)"
    }
    Write-Host "MSIX paketi imzalandi: $OutMsix"
}
