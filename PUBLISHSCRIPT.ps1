param(
    [ValidateSet("All", "PortableInno", "Portable", "Inno", "Msix")]
    [string]$Target,

    [switch]$SignForSideload,

    [string]$CertThumbprint = ""
)

$ErrorActionPreference = "Stop"

$RepoDir = $PSScriptRoot
$ProjectFile = Join-Path $RepoDir "ProperHush.csproj"
$ManifestTemplate = Join-Path $RepoDir "Package.appxmanifest"
$InnoScriptFile = Join-Path $RepoDir "ProperHush_INNOScript.iss"
$AppIconFile = Join-Path $RepoDir "Assets\ProperHush.ico"
$OutputDir = Join-Path $RepoDir "OutputBuilds"

if (-not (Test-Path $ProjectFile)) {
    throw "Project file not found: $ProjectFile"
}

function Get-ProjectVersion {
    param([string]$CsprojPath)

    [xml]$csproj = Get-Content -Path $CsprojPath -Raw
    $rawVersion = ($csproj.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -First 1)
    if ([string]::IsNullOrWhiteSpace($rawVersion)) {
        return "1.0.0"
    }

    return $rawVersion.Trim()
}

function ConvertTo-MsixVersion {
    param([string]$VersionText)

    $clean = ($VersionText -split '[-+]')[0]
    $parts = $clean -split '\.'
    $major = if ($parts.Count -ge 1 -and $parts[0] -match '^\d+$') { [int]$parts[0] } else { 1 }
    $minor = if ($parts.Count -ge 2 -and $parts[1] -match '^\d+$') { [int]$parts[1] } else { 0 }
    $build = if ($parts.Count -ge 3 -and $parts[2] -match '^\d+$') { [int]$parts[2] } else { 0 }
    return "$major.$minor.$build.0"
}

function Find-WindowsSdkBinDir {
    $kitsRoot = "C:\Program Files (x86)\Windows Kits\10\bin"
    if (-not (Test-Path $kitsRoot)) {
        throw "Windows 10/11 SDK not found at '$kitsRoot'. Install the Windows SDK (makeappx.exe, makepri.exe)."
    }

    $candidates = Get-ChildItem -Path $kitsRoot -Directory |
        Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
        Sort-Object { [version]$_.Name } -Descending

    foreach ($dir in $candidates) {
        $x64Dir = Join-Path $dir.FullName "x64"
        if ((Test-Path (Join-Path $x64Dir "makeappx.exe")) -and
            (Test-Path (Join-Path $x64Dir "makepri.exe"))) {
            return $x64Dir
        }
    }

    throw "Windows SDK x64 tools (makeappx.exe, makepri.exe) not found under '$kitsRoot'."
}

function New-MsixVisualAssets {
    param(
        [string]$SourceIcoPath,
        [string]$DestinationAssetsDir
    )

    if (-not (Test-Path $SourceIcoPath)) {
        throw "Application icon not found: $SourceIcoPath"
    }

    New-Item -ItemType Directory -Path $DestinationAssetsDir -Force | Out-Null

    $escapedIco = $SourceIcoPath.Replace("'", "''")
    $escapedDest = $DestinationAssetsDir.Replace("'", "''")

    $renderScript = @"
`$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

`$stream = [System.IO.File]::OpenRead('$escapedIco')
try {
    `$decoder = New-Object System.Windows.Media.Imaging.IconBitmapDecoder(
        `$stream,
        [System.Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,
        [System.Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
    `$bestFrame = `$decoder.Frames | Sort-Object PixelWidth -Descending | Select-Object -First 1
} finally {
    `$stream.Dispose()
}

`$specs = @(
    @{ Name = 'StoreLogo.scale-100.png'; Width = 50; Height = 50; Scale = 0.88 },
    @{ Name = 'StoreLogo.scale-200.png'; Width = 100; Height = 100; Scale = 0.88 },
    @{ Name = 'Square44x44Logo.scale-100.png'; Width = 44; Height = 44; Scale = 0.90 },
    @{ Name = 'Square44x44Logo.scale-200.png'; Width = 88; Height = 88; Scale = 0.90 },
    @{ Name = 'Square44x44Logo.targetsize-16_altform-unplated.png'; Width = 16; Height = 16; Scale = 1.0 },
    @{ Name = 'Square44x44Logo.targetsize-24_altform-unplated.png'; Width = 24; Height = 24; Scale = 1.0 },
    @{ Name = 'Square44x44Logo.targetsize-32_altform-unplated.png'; Width = 32; Height = 32; Scale = 1.0 },
    @{ Name = 'Square44x44Logo.targetsize-48_altform-unplated.png'; Width = 48; Height = 48; Scale = 1.0 },
    @{ Name = 'Square44x44Logo.targetsize-256_altform-unplated.png'; Width = 256; Height = 256; Scale = 1.0 },
    @{ Name = 'Square150x150Logo.scale-100.png'; Width = 150; Height = 150; Scale = 0.62 },
    @{ Name = 'Square150x150Logo.scale-200.png'; Width = 300; Height = 300; Scale = 0.62 },
    @{ Name = 'Wide310x150Logo.scale-100.png'; Width = 310; Height = 150; Scale = 0.62 },
    @{ Name = 'Wide310x150Logo.scale-200.png'; Width = 620; Height = 300; Scale = 0.62 }
)

foreach (`$spec in `$specs) {
    `$w = [int]`$spec.Width
    `$h = [int]`$spec.Height
    `$iconSize = [Math]::Floor([Math]::Min(`$w, `$h) * [double]`$spec.Scale)
    `$x = [Math]::Floor((`$w - `$iconSize) / 2.0)
    `$y = [Math]::Floor((`$h - `$iconSize) / 2.0)

    `$visual = New-Object System.Windows.Media.DrawingVisual
    [System.Windows.Media.RenderOptions]::SetBitmapScalingMode(`$visual, [System.Windows.Media.BitmapScalingMode]::HighQuality)
    `$dc = `$visual.RenderOpen()
    try {
        `$rect = New-Object System.Windows.Rect(`$x, `$y, `$iconSize, `$iconSize)
        `$dc.DrawImage(`$bestFrame, `$rect)
    } finally {
        `$dc.Close()
    }

    `$rtb = New-Object System.Windows.Media.Imaging.RenderTargetBitmap(`$w, `$h, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    `$rtb.Render(`$visual)

    `$encoder = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    `$encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create(`$rtb))
    `$outPath = Join-Path '$escapedDest' `$spec.Name
    `$outStream = [System.IO.File]::Create(`$outPath)
    try {
        `$encoder.Save(`$outStream)
    } finally {
        `$outStream.Dispose()
    }
}
"@

    $encoded = [Convert]::ToBase64String([System.Text.Encoding]::Unicode.GetBytes($renderScript))
    & powershell.exe -NoProfile -NonInteractive -STA -EncodedCommand $encoded
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to generate MSIX visual assets from $SourceIcoPath (exit code $LASTEXITCODE)."
    }
}

function Assert-LicenseFilesPresent {
    param([string]$DirectoryPath)

    foreach ($fileName in @("LICENSE.txt", "THIRD_PARTY_LICENSES.txt")) {
        $fullPath = Join-Path $DirectoryPath $fileName
        if (-not (Test-Path $fullPath)) {
            throw "Required license file missing from publish output: $fullPath"
        }
    }
}

function Select-BuildTarget {
    Write-Host ""
    Write-Host "Select build output:"
    Write-Host "  [1] Portable + Inno Setup"
    Write-Host "  [2] MSIX only"
    Write-Host "  [3] Both (Portable + Inno Setup + MSIX)"

    while ($true) {
        $choice = (Read-Host "Enter choice (1-3)").Trim()
        switch ($choice) {
            "1" { return "PortableInno" }
            "2" { return "Msix" }
            "3" { return "All" }
            default { Write-Host "Invalid selection. Enter 1, 2, or 3." }
        }
    }
}

function Find-InnoSetupCompiler {
    $cmd = Get-Command "ISCC.exe" -ErrorAction SilentlyContinue
    if ($null -ne $cmd -and -not [string]::IsNullOrWhiteSpace($cmd.Source) -and (Test-Path $cmd.Source)) {
        return $cmd.Source
    }

    $candidates = @(
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        "C:\Program Files\Inno Setup 6\ISCC.exe"
    )

    if (-not [string]::IsNullOrWhiteSpace($env:LOCALAPPDATA)) {
        $candidates += (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe")
    }

    foreach ($regPath in @(
        "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1",
        "HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1",
        "HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1"
    )) {
        if (Test-Path $regPath) {
            $installLoc = (Get-ItemProperty -Path $regPath -Name "InstallLocation" -ErrorAction SilentlyContinue).InstallLocation
            if (-not [string]::IsNullOrWhiteSpace($installLoc)) {
                $candidates += (Join-Path $installLoc "ISCC.exe")
            }
        }
    }

    foreach ($candidate in $candidates) {
        if (Test-Path $candidate) {
            return $candidate
        }
    }

    throw "Inno Setup compiler (ISCC.exe) not found. Install Inno Setup 6 or add ISCC.exe to PATH."
}

function Play-CompletionSound {
    try {
        [System.Media.SystemSounds]::Asterisk.Play()
        Start-Sleep -Milliseconds 400
    } catch {
        try {
            [Console]::Beep(880, 120)
            [Console]::Beep(1175, 180)
        } catch {
        }
    }
}

try {
if (-not $PSBoundParameters.ContainsKey("Target") -or [string]::IsNullOrWhiteSpace($Target)) {
    $Target = Select-BuildTarget
}

$BuildPortable = $Target -in @("All", "PortableInno", "Portable")
$BuildInno = $Target -in @("All", "PortableInno", "Inno")
$BuildMsix = $Target -in @("All", "Msix")

$AppVersion = Get-ProjectVersion -CsprojPath $ProjectFile
$MsixVersion = ConvertTo-MsixVersion -VersionText $AppVersion

New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null

if ($BuildPortable) {
    $PortableStagingDir = Join-Path $RepoDir "obj\publish-portable-win-x64"
    if (Test-Path $PortableStagingDir) {
        Remove-Item -Path $PortableStagingDir -Recurse -Force
    }

    dotnet publish $ProjectFile `
        -f net10.0-windows `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -o $PortableStagingDir

    if ($LASTEXITCODE -ne 0) {
        throw "Portable dotnet publish failed with exit code $LASTEXITCODE"
    }

    $PublishedExe = Join-Path $PortableStagingDir "ProperHush.exe"
    if (-not (Test-Path $PublishedExe)) {
        throw "Expected output executable not found: $PublishedExe"
    }

    $DestinationExe = Join-Path $OutputDir "ProperHush.exe"
    Copy-Item -Path $PublishedExe -Destination $DestinationExe -Force
    Remove-Item -Path $PortableStagingDir -Recurse -Force

    Write-Host "Portable build published to: $DestinationExe"
}

if ($BuildInno) {
    if (-not (Test-Path $InnoScriptFile)) {
        throw "Inno Setup script not found: $InnoScriptFile"
    }

    $IsccExe = Find-InnoSetupCompiler
    $InnoStagingDir = Join-Path $RepoDir "obj\publish-inno-win-x64"
    if (Test-Path $InnoStagingDir) {
        Remove-Item -Path $InnoStagingDir -Recurse -Force
    }

    dotnet publish $ProjectFile `
        -f net10.0-windows `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=false `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -o $InnoStagingDir

    if ($LASTEXITCODE -ne 0) {
        throw "Inno Setup dotnet publish failed with exit code $LASTEXITCODE"
    }

    Assert-LicenseFilesPresent -DirectoryPath $InnoStagingDir

    & $IsccExe $InnoScriptFile
    if ($LASTEXITCODE -ne 0) {
        throw "Inno Setup compilation failed with exit code $LASTEXITCODE"
    }

    $InnoOutputPath = Join-Path $OutputDir "ProperHush_${AppVersion}_Setup_x64.exe"
    if (Test-Path $InnoOutputPath) {
        Write-Host "Inno Setup installer published to: $InnoOutputPath"
    } else {
        Write-Host "Inno Setup installer published to: $OutputDir"
    }
}

if ($BuildMsix) {
    if (-not (Test-Path $ManifestTemplate)) {
        throw "MSIX manifest template not found: $ManifestTemplate"
    }

    $SdkBinDir = Find-WindowsSdkBinDir
    $MakeAppxExe = Join-Path $SdkBinDir "makeappx.exe"
    $MakePriExe = Join-Path $SdkBinDir "makepri.exe"
    $SignToolExe = Join-Path $SdkBinDir "signtool.exe"

    $MsixStagingDir = Join-Path $RepoDir "obj\publish-msix-win-x64"
    $PriStagingDir = Join-Path $RepoDir "obj\publish-msix-pri-win-x64"
    $PriConfigPath = Join-Path $RepoDir "obj\publish-msix-priconfig.xml"

    foreach ($path in @($MsixStagingDir, $PriStagingDir, $PriConfigPath)) {
        if (Test-Path $path) {
            Remove-Item -Path $path -Recurse -Force
        }
    }

    dotnet publish $ProjectFile `
        -f net10.0-windows10.0.19041.0 `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=false `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -o $MsixStagingDir

    if ($LASTEXITCODE -ne 0) {
        throw "MSIX dotnet publish failed with exit code $LASTEXITCODE"
    }

    Assert-LicenseFilesPresent -DirectoryPath $MsixStagingDir

    # Stamp AppxManifest.xml with the current project version
    [xml]$manifestXml = Get-Content -Path $ManifestTemplate -Raw
    $manifestXml.Package.Identity.Version = $MsixVersion
    $PublisherSubject = $manifestXml.Package.Identity.Publisher
    $StagedManifest = Join-Path $MsixStagingDir "AppxManifest.xml"
    $manifestXml.Save($StagedManifest)

    # Generate visual PNG assets in an isolated folder so makepri only indexes Assets\
    $PriAssetsDir = Join-Path $PriStagingDir "Assets"
    New-MsixVisualAssets -SourceIcoPath $AppIconFile -DestinationAssetsDir $PriAssetsDir

    $StagedAssetsDir = Join-Path $MsixStagingDir "Assets"
    New-Item -ItemType Directory -Path $StagedAssetsDir -Force | Out-Null
    Copy-Item -Path (Join-Path $PriAssetsDir "*") -Destination $StagedAssetsDir -Force

    # Build a single self-contained resources.pri (disable autoResourcePackage splitting)
    & $MakePriExe createconfig /cf $PriConfigPath /dq en-US /pv 10.0.0 /o | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "makepri createconfig failed with exit code $LASTEXITCODE"
    }

    [xml]$priConfigXml = Get-Content -Path $PriConfigPath -Raw
    $packagingNode = $priConfigXml.SelectSingleNode("/resources/packaging")
    if ($null -ne $packagingNode) {
        $null = $packagingNode.ParentNode.RemoveChild($packagingNode)
    }
    $priConfigXml.Save($PriConfigPath)

    $PriOutputPath = Join-Path $MsixStagingDir "resources.pri"
    & $MakePriExe new /pr $PriStagingDir /cf $PriConfigPath /mn $StagedManifest /of $PriOutputPath /o | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "makepri new failed with exit code $LASTEXITCODE"
    }

    $MsixOutputPath = Join-Path $OutputDir "ProperHush_${AppVersion}_x64.msix"
    if (Test-Path $MsixOutputPath) {
        Remove-Item -Path $MsixOutputPath -Force
    }

    & $MakeAppxExe pack /d $MsixStagingDir /p $MsixOutputPath /o
    if ($LASTEXITCODE -ne 0) {
        throw "makeappx pack failed with exit code $LASTEXITCODE"
    }

    if (-not (Test-Path $SignToolExe)) {
        throw "signtool.exe not found in '$SdkBinDir'."
    }

    $signingCert = $null
    $thumbprintToUse = $CertThumbprint.Trim()
    if ([string]::IsNullOrWhiteSpace($thumbprintToUse)) {
        $signingCert = Get-ChildItem -Path Cert:\CurrentUser\My |
            Where-Object { $_.Subject -eq $PublisherSubject -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date) } |
            Sort-Object NotAfter -Descending |
            Select-Object -First 1

        if ($null -eq $signingCert) {
            $signingCert = New-SelfSignedCertificate `
                -Type Custom `
                -Subject $PublisherSubject `
                -KeyUsage DigitalSignature `
                -FriendlyName "ProperHush Local Sideload Dev Cert" `
                -CertStoreLocation "Cert:\CurrentUser\My" `
                -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")
            Write-Host "Created self-signed sideload cert ($($signingCert.Thumbprint))."
        }

        $thumbprintToUse = $signingCert.Thumbprint
    } else {
        $signingCert = Get-ChildItem -Path Cert:\CurrentUser\My, Cert:\LocalMachine\My -ErrorAction SilentlyContinue |
            Where-Object { $_.Thumbprint -eq $thumbprintToUse } |
            Select-Object -First 1
    }

    $signToolArgs = @("sign", "/fd", "SHA256", "/sha1", $thumbprintToUse)
    if ($null -ne $signingCert -and $signingCert.PSPath -like "*LocalMachine*") {
        $signToolArgs += "/sm"
    }

    $signRootMsix = $SignForSideload -or -not [string]::IsNullOrWhiteSpace($CertThumbprint)
    if ($signRootMsix) {
        & $SignToolExe @($signToolArgs + $MsixOutputPath)
        if ($LASTEXITCODE -ne 0) {
            throw "signtool sign failed with exit code $LASTEXITCODE"
        }
    }

    $MsixTestDir = Join-Path $OutputDir "ProperHush_${AppVersion}_x64_Test"
    if (Test-Path $MsixTestDir) {
        Remove-Item -Path $MsixTestDir -Recurse -Force
    }
    New-Item -ItemType Directory -Path $MsixTestDir -Force | Out-Null

    $TestMsixPath = Join-Path $MsixTestDir "ProperHush_${AppVersion}_x64.msix"
    Copy-Item -Path $MsixOutputPath -Destination $TestMsixPath -Force

    if (-not $signRootMsix) {
        & $SignToolExe @($signToolArgs + $TestMsixPath)
        if ($LASTEXITCODE -ne 0) {
            throw "signtool sign failed for test MSIX with exit code $LASTEXITCODE"
        }
    }

    if ($null -ne $signingCert) {
        $TestCerPath = Join-Path $MsixTestDir "ProperHush_${AppVersion}_x64.cer"
        [System.IO.File]::WriteAllBytes(
            $TestCerPath,
            $signingCert.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert)
        )
    }

    $InstallScriptContent = @'
$ErrorActionPreference = "Stop"
$exitCode = 0

try {
    $MsixFile = Get-ChildItem -Path $PSScriptRoot -Filter "*.msix" | Select-Object -First 1
    $CerFile = Get-ChildItem -Path $PSScriptRoot -Filter "*.cer" | Select-Object -First 1

    if ($null -eq $MsixFile) {
        throw "No .msix package found in $PSScriptRoot"
    }

    if ($null -ne $CerFile) {
        $cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($CerFile.FullName)
        $trustedStorePath = "Cert:\LocalMachine\TrustedPeople\$($cert.Thumbprint)"

        if (-not (Test-Path $trustedStorePath)) {
            Write-Host "Installing test signing certificate into LocalMachine\TrustedPeople..."
            $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
                [Security.Principal.WindowsBuiltInRole]::Administrator
            )

            if ($isAdmin) {
                & certutil.exe -addstore TrustedPeople $CerFile.FullName
                if ($LASTEXITCODE -ne 0) {
                    throw "certutil failed to install certificate (exit code $LASTEXITCODE)."
                }
            } else {
                $proc = Start-Process -FilePath "certutil.exe" `
                    -ArgumentList @("-addstore", "TrustedPeople", "`"$($CerFile.FullName)`"") `
                    -Verb RunAs -Wait -PassThru
                if ($proc.ExitCode -ne 0) {
                    throw "Failed to install certificate into LocalMachine\TrustedPeople (exit code $($proc.ExitCode))."
                }
            }

            if (-not (Test-Path $trustedStorePath)) {
                throw "Certificate was not found in LocalMachine\TrustedPeople after installation."
            }
        } else {
            Write-Host "Test signing certificate is already trusted."
        }
    }

    Write-Host "Installing $($MsixFile.Name)..."
    Add-AppxPackage -Path $MsixFile.FullName -ForceApplicationShutdown
    Write-Host "Installed $($MsixFile.Name) successfully."
} catch {
    Write-Error $_
    $exitCode = 1
}

Read-Host -Prompt "Press Enter to exit"
exit $exitCode
'@

    $TestInstallScriptPath = Join-Path $MsixTestDir "Install.ps1"
    Set-Content -Path $TestInstallScriptPath -Value $InstallScriptContent -Encoding UTF8

    foreach ($path in @($MsixStagingDir, $PriStagingDir, $PriConfigPath)) {
        if (Test-Path $path) {
            Remove-Item -Path $path -Recurse -Force
        }
    }

    Write-Host "MSIX package published to: $MsixOutputPath"
    Write-Host "MSIX sideload test folder published to: $MsixTestDir"
}

Play-CompletionSound
Write-Host ""
Read-Host -Prompt "Press Enter to exit"
} catch {
    Write-Host ""
    Write-Host "BUILD FAILED:" -ForegroundColor Red
    Write-Host ($_ | Out-String) -ForegroundColor Red
    Read-Host "Press Enter to exit"
    exit 1
}