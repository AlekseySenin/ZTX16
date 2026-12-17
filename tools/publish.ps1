# Publishes ZTX16 as one self-contained executable with the demo cartridge, ready to copy anywhere:
#
#   dist/ZTX16/ZTX16.exe               the whole machine: .NET runtime, SDL3, the Console and the code
#                                      editor, and everything needed to build cartridges are inside
#   dist/ZTX16/cartridges/*.ztx        the demo cartridge (samples/PlatformerDemo)
#
# ZTX16.exe works on its own; a system/ folder next to it can hold replacement system apps.
#
# Usage:  powershell -ExecutionPolicy Bypass -File tools/publish.ps1 [-Runtime win-x64]
#
# Other systems go to their own folder, e.g. -Runtime linux-x64 gives dist/ZTX16-linux-x64/ZTX16 (on Linux, run
# "chmod +x ZTX16" once after copying). .NET has no 32-bit Linux, so linux-x64 needs a 64-bit Linux.
# -Store also puts the packed build into builds/ of the repository (ZTX16-win-x64.zip or ZTX16-<runtime>.tar.gz),
# so a copy of the latest build travels with the sources (done on request and on merges to main, not on every build).
param([string]$Runtime = "win-x64", [switch]$Store)

$ErrorActionPreference = "Stop"
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = Join-Path $env:ProgramFiles "dotnet/dotnet.exe" }
if (-not (Test-Path $dotnet)) { throw "The .NET SDK (dotnet) was not found." }
$env:PATH = (Split-Path $dotnet) + [IO.Path]::PathSeparator + $env:PATH
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root $(if ($Runtime -eq "win-x64") { "dist/ZTX16" } else { "dist/ZTX16-$Runtime" })

# Refuse before touching anything if a previous ZTX16.exe is still running (it would be half deleted).
$exe = Join-Path $out $(if ($Runtime -like "win-*") { "ZTX16.exe" } else { "ZTX16" })
if (Test-Path $exe) {
    try { [IO.File]::Open($exe, 'Open', 'ReadWrite', 'None').Close() }
    catch { throw "$exe is in use: close ZTX16 and run this script again. Nothing was changed." }
}

if (Test-Path $out) { Remove-Item -Recurse -Force $out }
New-Item -ItemType Directory -Force (Join-Path $out "cartridges") | Out-Null

# Build the toolchain and the system apps first: cartridge builds use the plain (non-RID) toolchain output.
& $dotnet build (Join-Path $root "src/ZTX16.Toolchain") -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw "building the toolchain failed" }
Get-ChildItem (Join-Path $root "apps") -Directory | ForEach-Object {
    & $dotnet build (Get-ChildItem $_.FullName -Filter *.csproj | Select-Object -First 1).FullName -c Release --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw "building $($_.Name) failed" }
}

& $dotnet publish (Join-Path $root "src/ZTX16.Host") -c Release -r $Runtime -p:PublishSingleFile=true -o $out --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }
Get-ChildItem $out -File | Where-Object { $_.Extension -in ".pdb", ".xml" } | Remove-Item

# Only the platformer demo is shipped; the other samples stay in the repository for the tests.
$demo = Join-Path $root "samples/PlatformerDemo"
& $dotnet build (Join-Path $demo "PlatformerDemo.csproj") -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw "building PlatformerDemo failed" }
Get-ChildItem (Join-Path $demo "bin/Release") -Recurse -Filter *.ztx |
    Copy-Item -Destination (Join-Path $out "cartridges")

# The toolchain's core/ copy is embedded in ZTX16.exe; the published folder keeps only the executable.
$core = Join-Path $out "core"
if (Test-Path $core) { Remove-Item -Recurse -Force $core }

# Linux: a README with install steps, the installer and its icon, a version line, and one .tar.gz of the folder.
if ($Runtime -like "linux-*") {
    foreach ($file in "README.txt", "INSTALL-DEBIAN.txt", "install-ztx16.sh", "ztx16.png") {
        Copy-Item (Join-Path $PSScriptRoot "linux/$file") $out
    }

    # The installer updates from the release of the branch this build comes from (TAG in install-ztx16.sh):
    # main and editors give "latest-build", another branch X gives "X-build".
    $branch = $env:GITHUB_REF_NAME
    if (-not $branch) { $branch = (& git -C $root rev-parse --abbrev-ref HEAD 2>$null) }
    $tag = if (-not $branch -or $branch -in "main", "editors", "HEAD") { "latest-build" } else { "$branch-build" }
    $installer = Join-Path $out "install-ztx16.sh"
    $text = [IO.File]::ReadAllText($installer).Replace('TAG="${ZTX16_TAG:-latest-build}"', 'TAG="${ZTX16_TAG:-' + $tag + '}"')
    [IO.File]::WriteAllText($installer, $text)

    # The installer compares this line with the one it has, to know whether there is a newer build.
    $commit = (& git -C $root rev-parse --short HEAD 2>$null)
    if (-not $commit) { $commit = "local" }
    $version = (Get-Date).ToUniversalTime().ToString("yyyy-MM-dd HH:mm") + " UTC, commit " + $commit
    [IO.File]::WriteAllText((Join-Path $out "version.txt"), $version + "`n")

    $archive = "$out.tar.gz"
    if (Test-Path $archive) { Remove-Item -Force $archive }
    # Windows's own tar (bsdtar): Git's tar takes "C:" in a path for a remote host.
    & (Join-Path $env:SystemRoot "System32/tar.exe") -czf $archive -C (Split-Path $out) (Split-Path $out -Leaf)
    if ($LASTEXITCODE -ne 0) { throw "packing $archive failed" }
    Write-Host "Packed $archive"
}

if ($Store) {
    $builds = Join-Path $root "builds"
    New-Item -ItemType Directory -Force $builds | Out-Null
    if ($Runtime -like "linux-*") {
        Copy-Item "$out.tar.gz" $builds -Force
    }
    else {
        $zip = Join-Path $builds "ZTX16-$Runtime.zip"
        if (Test-Path $zip) { Remove-Item -Force $zip }
        Compress-Archive -Path $out -DestinationPath $zip -CompressionLevel Optimal
    }
    Write-Host "Stored in $builds"
}

Write-Host ""
Write-Host "Published to $out"
Get-ChildItem $out -Recurse -File |
    ForEach-Object { "  {0,-40} {1,12:N0} bytes" -f $_.FullName.Substring($out.Length + 1), $_.Length }
