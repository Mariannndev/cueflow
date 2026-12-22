# Installs the latest Cueflow for the current user, or updates it:
#   irm https://raw.githubusercontent.com/Mariannndev/cueflow/main/install.ps1 | iex
# It takes the exe of the newest GitHub release, compares its SHA-256 with the one GitHub reports, and puts it in
# %LOCALAPPDATA%\Programs\Cueflow. No administrator rights; no Windows setting is changed.
# CUEFLOW_TEST_DIR=<folder> only downloads and checks: the file goes to that folder, no shortcuts, nothing is started.
& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue' # Windows PowerShell downloads many times slower while it draws the bar
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

    if (-not [Environment]::Is64BitOperatingSystem) { throw 'Cueflow needs 64-bit Windows.' }
    $test = $env:CUEFLOW_TEST_DIR
    $dir = if ($test) { $test } else { Join-Path $env:LOCALAPPDATA 'Programs\Cueflow' }
    $exe = Join-Path $dir 'Cueflow.exe'
    $new = "$exe.download"

    $release = Invoke-RestMethod 'https://api.github.com/repos/Mariannndev/cueflow/releases/latest' -Headers @{ 'User-Agent' = 'cueflow-install' }
    $asset = $release.assets | Where-Object { $_.name -like 'Cueflow-*-win-x64.exe' } | Select-Object -First 1
    if (-not $asset) { throw "Release $($release.tag_name) has no Windows file." }
    if ($asset.digest -notmatch '^sha256:([0-9a-f]{64})$') { throw 'GitHub reports no SHA-256 for the file, so it cannot be checked.' }
    $expected = $Matches[1]

    Write-Host "Downloading Cueflow $($release.tag_name) ($([math]::Round($asset.size / 1MB)) MB)..."
    New-Item -ItemType Directory -Force $dir | Out-Null
    try {
        Invoke-WebRequest $asset.browser_download_url -OutFile $new -UseBasicParsing
        if ((Get-FileHash $new -Algorithm SHA256).Hash -ne $expected) { throw 'The downloaded file is damaged: its SHA-256 does not match. Nothing was installed.' }
        try { Move-Item $new $exe -Force }
        catch { throw "Cannot replace $exe. Close Cueflow and run the command again." }
    }
    finally { if (Test-Path $new) { Remove-Item $new -Force } }
    if ($test) { Write-Host "Checked: $exe"; return }

    # The Start menu always gets a shortcut; one on the desktop is only pointed at the new place (Cueflow makes it on its first run).
    $shell = New-Object -ComObject WScript.Shell
    $menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'Cueflow.lnk'
    $desktop = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Cueflow.lnk'
    foreach ($path in $menu, $desktop) {
        if ($path -eq $desktop -and -not (Test-Path $path)) { continue }
        $link = $shell.CreateShortcut($path)
        $link.TargetPath = $exe
        $link.WorkingDirectory = $dir
        $link.Save()
    }
    Start-Process $exe
    Write-Host "Cueflow $($release.tag_name) is installed. Next time open it from the Start menu."
}
