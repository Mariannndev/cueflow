# Builds the release files for GitHub Releases into dist\:
#   Cueflow-<version>-win-x64.exe         one file, runs without installing .NET (Windows 10 1809+ / 11, WebView2)
#   Cueflow-<version>-win-x64.exe.sha256
# With -Zip also Cueflow-<version>-win-x64.zip (+ .sha256): the smaller build that needs the .NET 8 Desktop Runtime,
# in the shape the in-app updater installs.
# No debug files, and no paths of the building computer inside the binaries (they are checked at the end).
param([string]$Out = "$PSScriptRoot\..\dist", [switch]$Zip)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..").Path
$proj = "$root\src\Cueflow.App\Cueflow.App.csproj"
$version = ([xml](Get-Content $proj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
$dotnet = if ($dotnet) { $dotnet.Source } else { "$env:ProgramFiles\dotnet\dotnet.exe" }
# Source paths become "\Cueflow\…" and no .pdb (nor its path) is written.
# The build goes to its own folder: the app being used from bin\Release keeps running.
$build = Join-Path $Out ".build"
$clean = @('-p:DebugType=none', '-p:DebugSymbols=false', "-p:PathMap=$root=\Cueflow", '-p:Deterministic=true', "-p:OutputPath=$build/")

function Write-Hash($file) {
    $hash = (Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $(Split-Path $file -Leaf)" | Set-Content "$file.sha256" -Encoding ascii
    "{0}  {1:N1} MB  sha256 {2}" -f (Split-Path $file -Leaf), ((Get-Item $file).Length / 1MB), $hash
}

# Nothing of the building computer may be inside: its user folder, or the folders above the project (the project's own is just "Cueflow").
function Test-Clean($dir) {
    $needles = @($env:USERPROFILE, "Users\$env:USERNAME", "Users/$env:USERNAME", (Split-Path $root -Parent), 'Documents\Skills') | Where-Object { $_ } | Select-Object -Unique
    $bad = @()
    foreach ($f in Get-ChildItem $dir -Recurse -File -Include *.dll, *.exe, *.json) {
        $bytes = [IO.File]::ReadAllBytes($f.FullName)
        $texts = @([Text.Encoding]::UTF8.GetString($bytes), [Text.Encoding]::Unicode.GetString($bytes))
        foreach ($n in $needles) { if ($texts | Where-Object { $_.IndexOf($n, [StringComparison]::OrdinalIgnoreCase) -ge 0 }) { $bad += "$($f.Name): '$n'" } }
    }
    if ($bad) { throw "the build holds local paths: $($bad -join '; ')" }
}

# 1. One self-contained file.
$single = Join-Path $Out "single"
if (Test-Path $single) { Remove-Item $single -Recurse -Force }
# The same build unbundled first: the scan reads it (the bundle itself is compressed).
& $dotnet publish $proj -c Release -r win-x64 --self-contained true -o "$single\scan" -nologo -v q @clean
if ($LASTEXITCODE -ne 0) { throw "publish failed" }
Test-Clean "$single\scan"
& $dotnet publish $proj -c Release -r win-x64 --self-contained true -o "$single\out" -nologo -v q @clean `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
if ($LASTEXITCODE -ne 0) { throw "single-file publish failed" }
$exe = Join-Path $Out "Cueflow-$version-win-x64.exe"
Copy-Item "$single\out\Cueflow.exe" $exe -Force
Remove-Item $single -Recurse -Force
Write-Hash $exe

# 2. Optional: the zip for the updater.
if ($Zip) {
    $stage = Join-Path $Out "Cueflow-$version"
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    & $dotnet publish $proj -c Release -r win-x64 --self-contained false -o $stage -nologo -v q @clean
    if ($LASTEXITCODE -ne 0) { throw "publish failed" }
    Get-ChildItem $stage -Recurse -Include *.lib, *.pdb, *.xml | Remove-Item -Force
    Test-Clean $stage
    # The unpacked browser extension travels with the app (Settings → Browser extension → Open folder).
    Copy-Item "$root\browser-extension" (Join-Path $stage "browser-extension") -Recurse
    $zipFile = Join-Path $Out "Cueflow-$version-win-x64.zip"
    if (Test-Path $zipFile) { Remove-Item $zipFile -Force }
    Compress-Archive -Path "$stage\*" -DestinationPath $zipFile -CompressionLevel Optimal
    Remove-Item $stage -Recurse -Force
    Write-Hash $zipFile
}
if (Test-Path $build) { Remove-Item $build -Recurse -Force }
