# Builds the release package for GitHub Releases: Cueflow-<version>-win-x64.zip + .sha256 next to it.
# Upload both files to a release tagged v<version>; installed copies find it through Settings → Updates.
param([string]$Out = "$PSScriptRoot\..\dist")
$ErrorActionPreference = 'Stop'
$proj = "$PSScriptRoot\..\src\Cueflow.App\Cueflow.App.csproj"
$version = ([xml](Get-Content $proj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$stage = Join-Path $Out "Cueflow-$version"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
$dotnet = if ($dotnet) { $dotnet.Source } else { "$env:ProgramFiles\dotnet\dotnet.exe" }
& $dotnet publish $proj -c Release -r win-x64 --self-contained false -o $stage -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "publish failed" }
Get-ChildItem $stage -Recurse -Include *.lib, *.pdb, *.xml | Remove-Item -Force
# The unpacked browser extension travels with the app (Settings → Browser extension → Open folder).
Copy-Item "$PSScriptRoot\..\browser-extension" (Join-Path $stage "browser-extension") -Recurse
$zip = Join-Path $Out "Cueflow-$version-win-x64.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path "$stage\*" -DestinationPath $zip -CompressionLevel Optimal
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $(Split-Path $zip -Leaf)" | Set-Content "$zip.sha256" -Encoding ascii
"{0}  {1:N1} MB  sha256 {2}" -f (Split-Path $zip -Leaf), ((Get-Item $zip).Length / 1MB), $hash
