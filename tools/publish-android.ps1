# Builds ZTX16 for Android phones and tablets (arm64, Android 8 and newer) into dist/ZTX16-android-arm64.apk,
# a signed APK to install by hand ("install unknown apps"). -Store also copies it into builds/.
#
# Needs the .NET Android workload (dotnet workload install android), the Android SDK and a JDK. Defaults:
# C:\Tools\android-sdk and C:\Tools\jdk (both installed by: dotnet build src/ZTX16.Android
# -t:InstallAndroidDependencies -f net10.0-android -p:AndroidSdkDirectory=C:\Tools\android-sdk
# -p:JavaSdkDirectory=C:\Tools\jdk -p:AcceptAndroidSDKLicenses=True).
#
# Signing: Android installs an update only over an app signed with the same key. The key is kept outside the
# repository, in %USERPROFILE%\.android\ztx16.keystore (made on the first build). Keep a copy of it: without it the
# next build cannot replace the installed app (it would have to be removed first, with its workspace).
# -Emulator builds for x86_64 instead (dist/ZTX16-android-x64.apk), to try it in the Android emulator on a PC.
param([string]$Sdk = "C:\Tools\android-sdk", [string]$Jdk = "C:\Tools\jdk", [switch]$Store, [switch]$Emulator)
$rid = if ($Emulator) { "android-x64" } else { "android-arm64" }

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = Join-Path $env:ProgramFiles "dotnet/dotnet.exe" }

$keystore = Join-Path $env:USERPROFILE ".android\ztx16.keystore"
$password = "ztx16-android"
if (-not (Test-Path $keystore)) {
    New-Item -ItemType Directory -Force (Split-Path $keystore) | Out-Null
    & (Join-Path $Jdk "bin\keytool.exe") -genkeypair -v -keystore $keystore -alias ztx16 -keyalg RSA -keysize 2048 `
        -validity 20000 -storepass $password -keypass $password -dname "CN=ZTX16, O=ZTX16"
    if ($LASTEXITCODE -ne 0) { throw "making the signing key failed" }
}

# The system apps are embedded in the APK: build them first (as tools/publish.ps1 does).
& $dotnet build (Join-Path $root "src/ZTX16.Toolchain") -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw "building the toolchain failed" }
Get-ChildItem (Join-Path $root "apps") -Directory | ForEach-Object {
    & $dotnet build (Get-ChildItem $_.FullName -Filter *.csproj | Select-Object -First 1).FullName -c Release --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw "building $($_.Name) failed" }
}

$out = Join-Path $root "src/ZTX16.Android/obj/publish-$rid"  # intermediate output; only the APK goes to dist/
if (Test-Path $out) { Remove-Item -Recurse -Force $out }
& $dotnet publish (Join-Path $root "src/ZTX16.Android") -c Release -f net10.0-android -r $rid "-p:RuntimeIdentifiers=$rid" -o $out --nologo `
    "-p:AndroidSdkDirectory=$Sdk" "-p:JavaSdkDirectory=$Jdk" `
    -p:AndroidKeyStore=true "-p:AndroidSigningKeyStore=$keystore" -p:AndroidSigningKeyAlias=ztx16 `
    "-p:AndroidSigningKeyPass=$password" "-p:AndroidSigningStorePass=$password"
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

$apk = Get-ChildItem $out -Filter "*-Signed.apk" | Select-Object -First 1
if (-not $apk) { throw "no signed APK in $out" }
$target = Join-Path $root "dist/ZTX16-$rid.apk"
Copy-Item $apk.FullName $target -Force
Write-Host ("{0}  {1:N0} bytes" -f $target, (Get-Item $target).Length)

if ($Store) {
    New-Item -ItemType Directory -Force (Join-Path $root "builds") | Out-Null
    Copy-Item $target (Join-Path $root "builds/ZTX16-$rid.apk") -Force
    Write-Host "Stored builds/ZTX16-android-arm64.apk"
}
