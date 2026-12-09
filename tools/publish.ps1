# Publishes ZTX16 as one self-contained executable with the sample cartridges, ready to copy anywhere:
#
#   dist/ZTX16/ZTX16.exe               the whole machine: .NET runtime, SDL3, the Console and the code
#                                      editor, and everything needed to build cartridges are inside
#   dist/ZTX16/cartridges/*.ztx        sample cartridges
#
# ZTX16.exe works on its own; a system/ folder next to it can hold replacement system apps.
#
# Usage:  powershell -ExecutionPolicy Bypass -File tools/publish.ps1 [-Runtime win-x64]
#
# Other systems go to their own folder, e.g. -Runtime linux-x64 gives dist/ZTX16-linux-x64/ZTX16 (on Linux, run
# "chmod +x ZTX16" once after copying). .NET has no 32-bit Linux, so linux-x64 needs a 64-bit Linux.
param([string]$Runtime = "win-x64")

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

Get-ChildItem (Join-Path $root "samples") -Directory | ForEach-Object {
    $project = Get-ChildItem $_.FullName -Filter *.csproj | Select-Object -First 1
    if ($project) {
        & $dotnet build $project.FullName -c Release --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw "building $($project.Name) failed" }
        Get-ChildItem (Join-Path $_.FullName "bin/Release") -Recurse -Filter *.ztx |
            Copy-Item -Destination (Join-Path $out "cartridges")
    }
}

# The toolchain's core/ copy is embedded in ZTX16.exe; the published folder keeps only the executable.
$core = Join-Path $out "core"
if (Test-Path $core) { Remove-Item -Recurse -Force $core }

# Linux: a README with install steps, the installer and its icon, a version line, and one .tar.gz of the folder.
if ($Runtime -like "linux-*") {
    foreach ($file in "README.txt", "INSTALL-DEBIAN.txt", "install-ztx16.sh", "ztx16.png") {
        Copy-Item (Join-Path $PSScriptRoot "linux/$file") $out
    }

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

Write-Host ""
Write-Host "Published to $out"
Get-ChildItem $out -Recurse -File |
    ForEach-Object { "  {0,-40} {1,12:N0} bytes" -f $_.FullName.Substring($out.Length + 1), $_.Length }
