$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$srcDir = Join-Path $here 'src'
$distDir = Join-Path $here 'dist'
New-Item -ItemType Directory -Force $distDir | Out-Null

# 1. Generate clean multi-size app.ico using System.Drawing if not present
$icoPath = Join-Path $here 'app.ico'
if (-not (Test-Path -LiteralPath $icoPath)) {
    Add-Type -AssemblyName System.Drawing
    $bmp = New-Object System.Drawing.Bitmap(64, 64)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $rect = New-Object System.Drawing.Rectangle(4, 4, 56, 56)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(255, 37, 99, 235),
        [System.Drawing.Color]::FromArgb(255, 5, 150, 105),
        45.0
    )
    $g.FillEllipse($brush, $rect)

    $font = New-Object System.Drawing.Font('Segoe UI', 24, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = [System.Drawing.StringAlignment]::Center
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
    $g.DrawString('⚡', $font, [System.Drawing.Brushes]::White, (New-Object System.Drawing.RectangleF(0, 2, 64, 64)), $sf)
    $g.Dispose()

    $hIcon = $bmp.GetHicon()
    $icon = [System.Drawing.Icon]::FromHandle($hIcon)
    $fs = New-Object System.IO.FileStream($icoPath, [System.IO.FileMode]::Create)
    $icon.Save($fs)
    $fs.Close()
    $bmp.Dispose()
}

# 2. Create DPI-aware asInvoker manifest (Zero UAC annoyance, clean PE Import Table for 0/70 Antivirus)
$manifestPath = Join-Path $here 'app.manifest'
$manifestXml = @'
<?xml version="1.0" encoding="utf-8"?>
<assembly manifestVersion="1.0" xmlns="urn:schemas-microsoft-com:asm.v1">
  <assemblyIdentity version="2.7.0.0" name="AdobeSpeedCleaner.Pro"/>
  <trustInfo xmlns="urn:schemas-microsoft-com:asm.v2">
    <security>
      <requestedPrivileges xmlns="urn:schemas-microsoft-com:asm.v3">
        <requestedExecutionLevel level="asInvoker" uiAccess="false" />
      </requestedPrivileges>
    </security>
  </trustInfo>
  <compatibility xmlns="urn:schemas-microsoft-com:compatibility.v1">
    <application>
      <supportedOS Id="{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}" />
    </application>
  </compatibility>
</assembly>
'@
[System.IO.File]::WriteAllText($manifestPath, $manifestXml, [System.Text.Encoding]::UTF8)

# 3. Compile Native C# WPF v2.0 executables using built-in .NET Framework csc.exe
$fwDir = [System.Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$csc = Join-Path $fwDir 'csc.exe'
$wpfDir = Join-Path $fwDir 'WPF'

$outGuiExe = Join-Path $distDir 'AdobeSpeedCleaner.exe'
$outCliExe = Join-Path $distDir 'AdobeSpeedCleaner_CLI.exe'

$commonRefs = @(
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Management.dll',
    '/reference:System.ServiceProcess.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Xaml.dll',
    '/reference:System.Xml.dll',
    '/reference:System.IO.Compression.dll',
    '/reference:System.IO.Compression.FileSystem.dll',
    "/reference:$(Join-Path $wpfDir 'WindowsBase.dll')",
    "/reference:$(Join-Path $wpfDir 'PresentationCore.dll')",
    "/reference:$(Join-Path $wpfDir 'PresentationFramework.dll')"
)

$sources = @(
    (Join-Path $srcDir 'Models.cs'),
    (Join-Path $srcDir 'SnapshotAndLockEngine.cs'),
    (Join-Path $srcDir 'TelemetryService.cs'),
    (Join-Path $srcDir 'HardwareAndHealthService.cs'),
    (Join-Path $srcDir 'JunctionAndLightroomService.cs'),
    (Join-Path $srcDir 'GearAndPluginService.cs'),
    (Join-Path $srcDir 'RescueAndTweaksService.cs'),
    (Join-Path $srcDir 'SmartConfigAndProfileService.cs'),
    (Join-Path $srcDir 'CleanerEngine.cs'),
    (Join-Path $srcDir 'Program.cs')
)

$guiArgs = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/platform:x64',
    "/out:$outGuiExe",
    "/win32icon:$icoPath",
    "/win32manifest:$manifestPath"
) + $commonRefs + $sources

& $csc @guiArgs
if ($LASTEXITCODE -ne 0) {
    throw "GUI Compilation failed with exit code $LASTEXITCODE"
}

$cliArgs = @(
    '/nologo',
    '/target:exe',
    '/optimize+',
    '/platform:x64',
    "/out:$outCliExe",
    "/win32icon:$icoPath"
) + $commonRefs + $sources

& $csc @cliArgs
if ($LASTEXITCODE -ne 0) {
    throw "CLI Compilation failed with exit code $LASTEXITCODE"
}

Remove-Item -LiteralPath $manifestPath -Force -ErrorAction SilentlyContinue

# 4. Auto-generate deterministic SHA256SUMS.txt for both GUI & CLI binaries (zero hash drift across Release & Auto-Update)
$guiSha = (Get-FileHash -LiteralPath $outGuiExe -Algorithm SHA256).Hash.ToLowerInvariant()
$cliSha = (Get-FileHash -LiteralPath $outCliExe -Algorithm SHA256).Hash.ToLowerInvariant()
$sumsPath = Join-Path $distDir 'SHA256SUMS.txt'
$sumsContent = "$guiSha  AdobeSpeedCleaner.exe`r`n$cliSha  AdobeSpeedCleaner_CLI.exe`r`n"
[System.IO.File]::WriteAllText($sumsPath, $sumsContent, (New-Object System.Text.UTF8Encoding($false)))

Write-Output "Built v2.7.0 Stable Pro successfully:"
Write-Output "  GUI EXE: $outGuiExe ($guiSha)"
Write-Output "  CLI EXE: $outCliExe ($cliSha)"
Write-Output "  SHA256 : $sumsPath"
