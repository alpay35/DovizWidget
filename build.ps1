param(
    [string]$PfxPath = "",
    [string]$PfxPassword = "",
    [string]$CertThumbprint = "",
    [string]$TimestampUrl = "http://timestamp.digicert.com"
)

$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$OutExe = Join-Path $Root "DovizWidget.exe"
$IconFile = Join-Path $Root "assets\DovizWidget.ico"
$ManifestFile = Join-Path $Root "app.manifest"
$FrameworkDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$Csc = Join-Path $FrameworkDir "csc.exe"
$WpfDir = Join-Path $FrameworkDir "WPF"

if (-not (Test-Path $Csc)) {
    throw "csc.exe bulunamadi: $Csc"
}

$Sources = @(
    (Join-Path $Root "src\AssemblyInfo.cs"),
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
if (Test-Path $IconFile) { $Args += "/win32icon:$IconFile" }
if (Test-Path $ManifestFile) { $Args += "/win32manifest:$ManifestFile" }
foreach ($r in $Refs) { $Args += "/reference:$r" }
$Args += $Sources

& $Csc @Args
if ($LASTEXITCODE -ne 0) {
    throw "Derleme basarisiz oldu (ExitCode=$LASTEXITCODE)"
}

Write-Host "Derleme basarili: $OutExe"

# Optional Authenticode Code Signing
if (-not [string]::IsNullOrWhiteSpace($PfxPath) -or -not [string]::IsNullOrWhiteSpace($CertThumbprint)) {
    $SignTool = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin" -Recurse -Filter "signtool.exe" -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match "\\x64\\" } |
        Sort-Object FullName -Descending |
        Select-Object -First 1 -ExpandProperty FullName

    if ($SignTool) {
        Write-Host "signtool.exe ile imzalaniyor: $SignTool"
        $SignArgs = @("sign", "/fd", "SHA256", "/tr", $TimestampUrl, "/td", "SHA256")
        if (-not [string]::IsNullOrWhiteSpace($PfxPath)) {
            $SignArgs += @("/f", $PfxPath)
            if (-not [string]::IsNullOrWhiteSpace($PfxPassword)) {
                $SignArgs += @("/p", $PfxPassword)
            }
        } else {
            $SignArgs += @("/sha1", $CertThumbprint)
        }
        $SignArgs += $OutExe
        & $SignTool @SignArgs
        if ($LASTEXITCODE -ne 0) {
            throw "signtool imzalama basarisiz oldu (ExitCode=$LASTEXITCODE)"
        }
        Write-Host "Imzalama tamamlandi (signtool)."
    } else {
        Write-Host "signtool.exe bulunamadi; PowerShell Set-AuthenticodeSignature kullaniliyor..."
        $Cert = $null
        if (-not [string]::IsNullOrWhiteSpace($PfxPath)) {
            $SecurePwd = if ([string]::IsNullOrWhiteSpace($PfxPassword)) { $null } else { ConvertTo-SecureString $PfxPassword -AsPlainText -Force }
            $Cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2
            $Cert.Import($PfxPath, $SecurePwd, [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::DefaultKeySet)
        } else {
            $Cert = Get-ChildItem "Cert:\CurrentUser\My\$CertThumbprint", "Cert:\LocalMachine\My\$CertThumbprint" -ErrorAction SilentlyContinue | Select-Object -First 1
        }
        if (-not $Cert) {
            throw "Imzalama sertifikasi bulunamadi."
        }
        $Sig = Set-AuthenticodeSignature -FilePath $OutExe -Certificate $Cert -HashAlgorithm SHA256 -TimestampServer $TimestampUrl
        if ($Sig.Status -ne "Valid" -and $Sig.Status -ne "UnknownError") {
            Write-Warning ("Imza durumu: " + $Sig.Status + " - " + $Sig.StatusMessage)
        } else {
            Write-Host "Imzalama tamamlandi (Authenticode): $($Sig.Status)"
        }
    }
}
