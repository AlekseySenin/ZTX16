# Builds the C++ VM (native/ztx16vm/ztx16vm.cpp) into native/bin/<runtime>/:
#
#   win-x64        ztx16vm.dll       with Zig (zig c++), https://ziglang.org
#   linux-x64      libztx16vm.so     with Zig, for glibc 2.28 and newer (Debian 10+, Ubuntu 18.10+)
#   android-arm64  libztx16vm.so     with the Android NDK's clang (android-x64 too, for the emulator)
#
# The built libraries are kept in the repository, so building ZTX16 itself needs neither tool; run this after
# changing the C++ code.
#
# Usage:  powershell -ExecutionPolicy Bypass -File tools/build-native.ps1 [-Zig <zig.exe>] [-Ndk <ndk folder>]
# Defaults: zig from PATH or C:\Tools\zig-*\zig.exe; the NDK from ANDROID_NDK_HOME or C:\Tools\android-sdk\ndk\*.
param([string]$Zig, [string]$Ndk)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$source = Join-Path $root "native/ztx16vm/ztx16vm.cpp"
$bin = Join-Path $root "native/bin"
# Same results as the managed interpreter: no fused multiply-add, no fast-math.
$flags = @("-std=c++20", "-O2", "-ffp-contract=off", "-fno-exceptions", "-fno-rtti", "-fvisibility=hidden", "-Wall", "-Wextra")

if (-not $Zig) {
    $Zig = (Get-Command zig -ErrorAction SilentlyContinue).Source
    if (-not $Zig) { $Zig = (Get-ChildItem "C:\Tools\zig-*\zig.exe" -ErrorAction SilentlyContinue | Select-Object -First 1).FullName }
}
if (-not $Zig) { throw "Zig was not found: install it (https://ziglang.org/download) or pass -Zig <path to zig.exe>." }

New-Item -ItemType Directory -Force (Join-Path $bin "win-x64"), (Join-Path $bin "linux-x64"), (Join-Path $bin "android-arm64"), (Join-Path $bin "android-x64") | Out-Null

& $Zig c++ @flags -shared -s -target x86_64-windows-gnu -o (Join-Path $bin "win-x64/ztx16vm.dll") $source
if ($LASTEXITCODE -ne 0) { throw "win-x64 build failed" }
Get-ChildItem (Join-Path $bin "win-x64") -Include *.lib, *.pdb -Recurse | Remove-Item

& $Zig c++ @flags -fPIC -shared -s -target x86_64-linux-gnu.2.28 -o (Join-Path $bin "linux-x64/libztx16vm.so") $source
if ($LASTEXITCODE -ne 0) { throw "linux-x64 build failed" }

if (-not $Ndk) {
    $Ndk = $env:ANDROID_NDK_HOME
    if (-not $Ndk) { $Ndk = (Get-ChildItem "C:\Tools\android-sdk\ndk" -Directory -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -Last 1).FullName }
}
if ($Ndk) {
    $clang = Join-Path $Ndk "toolchains/llvm/prebuilt/windows-x86_64/bin/clang++.exe"
    & $clang @flags -fPIC -shared -s --target=aarch64-linux-android26 "-static-libstdc++" "-Wl,-z,max-page-size=16384" `
        -o (Join-Path $bin "android-arm64/libztx16vm.so") $source
    if ($LASTEXITCODE -ne 0) { throw "android-arm64 build failed" }
    # x86_64: for the Android emulator on a PC (publish-android.ps1 -Emulator).
    & $clang @flags -fPIC -shared -s --target=x86_64-linux-android26 "-static-libstdc++" "-Wl,-z,max-page-size=16384" `
        -o (Join-Path $bin "android-x64/libztx16vm.so") $source
    if ($LASTEXITCODE -ne 0) { throw "android-x64 build failed" }
} else {
    Write-Warning "No Android NDK found: android-arm64 was not rebuilt."
}

Get-ChildItem $bin -Recurse -File | ForEach-Object { Write-Host ("{0,-40} {1,9:N0} bytes" -f $_.FullName.Substring($root.Length + 1), $_.Length) }
