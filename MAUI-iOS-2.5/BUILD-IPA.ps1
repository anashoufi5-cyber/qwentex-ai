[CmdletBinding()]
param(
    [string]$MacSshTarget = $env:QWENTEX_MAC_SSH_TARGET,
    [string]$MacBuildHost = $env:QWENTEX_MAC_HOST,
    [string]$MacBuildUser = $env:QWENTEX_MAC_USER,
    [string]$MacBuildPassword = $env:QWENTEX_MAC_PASSWORD,
    [int]$TcpPort = 58181,
    [string]$RemoteDotNetRoot = $env:QWENTEX_REMOTE_DOTNET_ROOT,
    [string]$CodesignKey = $(if ($env:QWENTEX_IOS_CODESIGN_KEY) { $env:QWENTEX_IOS_CODESIGN_KEY } else { "Apple Development" }),
    [string]$ProvisioningProfile = $(if ($env:QWENTEX_IOS_PROVISIONING_PROFILE) { $env:QWENTEX_IOS_PROVISIONING_PROFILE } else { "Automatic" })
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $root "QwentexMobile.csproj"
$framework = Join-Path $root "Platforms\iOS\native\llama.xcframework"

if (!(Test-Path $project)) { throw "QwentexMobile.csproj was not found. Run this script from the extracted project ZIP." }
if ([string]::IsNullOrWhiteSpace($MacBuildHost) -or [string]::IsNullOrWhiteSpace($MacBuildUser)) { throw "A Mac build host is required. Provide -MacBuildHost and -MacBuildUser (and optionally -MacBuildPassword), after pairing this Mac in Visual Studio 2026." }

Write-Host "Preparing patched LLamaSharp source..." -ForegroundColor Cyan
& (Join-Path $root "PREPARE-IOS.ps1")
if (-not $?) { throw "PREPARE-IOS.ps1 failed." }

if ([string]::IsNullOrWhiteSpace($MacSshTarget) -and $MacBuildHost -and $MacBuildUser) { $MacSshTarget = "$MacBuildUser@$MacBuildHost" }
if (!(Test-Path $framework)) {
    if ([string]::IsNullOrWhiteSpace($MacSshTarget)) {
        throw @"
The iOS Metal/MTMD native framework has not been built yet.
An iOS IPA cannot be compiled on Windows alone: Xcode on a Mac is required.
Option A: On a paired Mac, run: bash Platforms/iOS/build-native.sh
          Then copy Platforms/iOS/native/llama.xcframework into this project.
Option B: Enable SSH on your Mac and rerun with -MacSshTarget user@mac-address.
"@
    }
    Write-Host "Building the iOS Metal + MTMD framework on $MacSshTarget..." -ForegroundColor Cyan
    $remote = @'
set -euo pipefail
WORK="$HOME/qwentex-ios-native-build"
COMMIT="815a2a5915f22ce6a760c676389c5dfe8535c08f"
if [ ! -d "$WORK/.git" ]; then git clone https://github.com/ggml-org/llama.cpp.git "$WORK"; fi
git -C "$WORK" fetch --depth 1 origin "$COMMIT"
git -C "$WORK" checkout --detach "$COMMIT"
git -C "$WORK" submodule update --init --recursive
cd "$WORK"
./build-xcframework.sh ios-device
cd build-apple
tar -czf "$HOME/qwentex-llama-xcframework.tar.gz" llama.xcframework
'@
    $remote | ssh $MacSshTarget "bash -s"
    if ($LASTEXITCODE -ne 0) { throw "Remote llama.cpp iOS framework build failed." }
    $tempTar = Join-Path $env:TEMP "qwentex-llama-xcframework.tar.gz"
    scp "${MacSshTarget}:qwentex-llama-xcframework.tar.gz" $tempTar
    if ($LASTEXITCODE -ne 0) { throw "Could not copy llama.xcframework from the Mac." }
    $tempOut = Join-Path $env:TEMP "qwentex-llama-xcframework"
    if (Test-Path $tempOut) { Remove-Item $tempOut -Recurse -Force }
    New-Item -ItemType Directory -Force $tempOut | Out-Null
    tar -xzf $tempTar -C $tempOut
    $dest = Join-Path $root "Platforms\iOS\native"
    New-Item -ItemType Directory -Force $dest | Out-Null
    if (Test-Path $framework) { Remove-Item $framework -Recurse -Force }
    Copy-Item (Join-Path $tempOut "llama.xcframework") $dest -Recurse
}

# IPA publishing must be signed and is executed by the paired Mac/Xcode host.
$buildArgs = @(
    "publish", $project,
    "-f", "net10.0-ios",
    "-c", "Release",
    "-p:RuntimeIdentifier=ios-arm64",
    "-p:BuildIpa=true",
    "-p:ArchiveOnBuild=true",
    "-p:PublishTrimmed=false",
    "-p:CodesignKey=$CodesignKey",
    "-p:CodesignProvision=$ProvisioningProfile",
    "-p:SkipDownloadReleaseBinaries=true"
)
if ($MacBuildHost) { $buildArgs += "-p:ServerAddress=$MacBuildHost" }
if ($MacBuildUser) { $buildArgs += "-p:ServerUser=$MacBuildUser" }
if ($MacBuildPassword) { $buildArgs += "-p:ServerPassword=$MacBuildPassword" }
if ($MacBuildHost) { $buildArgs += "-p:TcpPort=$TcpPort" }
if ($MacBuildUser) {
    if ([string]::IsNullOrWhiteSpace($RemoteDotNetRoot)) {
        $RemoteDotNetRoot = "/Users/$MacBuildUser/Library/Caches/maui/PairToMac/SDKs/dotnet/"
    }
    $buildArgs += "-p:_DotNetRootRemoteDirectory=$RemoteDotNetRoot"
}

$log = Join-Path $root "ios-build-log.txt"
Write-Host "Publishing Qwentex iOS IPA via the paired Mac..." -ForegroundColor Cyan
& dotnet @buildArgs *> $log
$exit = $LASTEXITCODE
Get-Content $log -Tail 35
if ($exit -ne 0) {
    throw "iOS IPA build failed (exit $exit). Full log: $log. Check Pair to Mac, Xcode, signing identity and provisioning profile."
}

$ipa = Get-ChildItem (Join-Path $root "bin\Release\net10.0-ios") -Filter "*.ipa" -Recurse -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (!$ipa) { throw "dotnet publish completed but no IPA was found. Check $log and the Mac archive output." }
$desktop = [Environment]::GetFolderPath("Desktop")
$copy = Join-Path $desktop "Qwentex-iOS-2.2.ipa"
Copy-Item $ipa.FullName $copy -Force
Write-Host "IPA CREATED: $copy" -ForegroundColor Green
