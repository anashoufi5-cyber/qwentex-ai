$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$thirdParty = Join-Path $root "third_party"
$sourceRoot = Join-Path $thirdParty "LLamaSharp"
$projectFile = Join-Path $sourceRoot "LLama\LLamaSharp.csproj"
$loadFile = Join-Path $sourceRoot "LLama\Native\NativeApi.Load.cs"
$archive = Join-Path $env:TEMP "LLamaSharp-v0.30.0.zip"

if (!(Test-Path $projectFile)) {
    New-Item -ItemType Directory -Force $thirdParty | Out-Null
    $url = "https://codeload.github.com/SciSharp/LLamaSharp/zip/refs/tags/v0.30.0"
    Write-Host "Downloading LLamaSharp 0.30.0 source..."
    Invoke-WebRequest -Uri $url -OutFile $archive
    $extract = Join-Path $env:TEMP "LLamaSharp-v0.30.0-source"
    if (Test-Path $extract) { Remove-Item $extract -Recurse -Force }
    Expand-Archive -Path $archive -DestinationPath $extract -Force
    $top = Get-ChildItem $extract -Directory | Select-Object -First 1
    if (!$top) { throw "Could not locate extracted LLamaSharp source." }
    if (Test-Path $sourceRoot) { Remove-Item $sourceRoot -Recurse -Force }
    Move-Item $top.FullName $sourceRoot
}

if (!(Test-Path $loadFile)) { throw "LLamaSharp NativeApi.Load.cs not found at $loadFile" }
$content = Get-Content $loadFile -Raw
$marker = 'NativeLibrary.SetDllImportResolver(typeof(NativeApi).Assembly, (name, _, _) =>' 
$insert = @'
NativeLibrary.SetDllImportResolver(typeof(NativeApi).Assembly, (name, _, _) =>
            {
                // iOS links llama.cpp + MTMD into an embedded llama.framework.
                // Resolve every native entry point to that one framework binary.
                if (OperatingSystem.IsIOS() &&
                    (name == "llama" || name == "mtmd" || name == ggmlLibraryName || name == ggmlBaseLibraryName))
                {
                    if (_loadedLlamaHandle == IntPtr.Zero)
                    {
                        var frameworkBinary = System.IO.Path.Combine(
                            AppContext.BaseDirectory, "Frameworks", "llama.framework", "llama");
                        _loadedLlamaHandle = NativeLibrary.Load(frameworkBinary);
                    }
                    _loadedMtmdHandle = _loadedLlamaHandle;
                    return _loadedLlamaHandle;
                }
'@
if (!$content.Contains('AppContext.BaseDirectory, "Frameworks", "llama.framework", "llama"')) {
    if (!$content.Contains($marker)) { throw "Could not find LLamaSharp DllImportResolver patch point. Source version may have changed." }
    $content = $content.Replace($marker, $insert)
    Set-Content -Path $loadFile -Value $content -Encoding UTF8
}
Write-Host "LLamaSharp 0.30.0 source is ready and includes iOS llama.framework resolution."
