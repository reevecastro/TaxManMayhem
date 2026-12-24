# === PURPOSE: Compile TaxmanMayhem.dll with the dotnet SDK's Roslyn against the game's own assemblies, then install ===
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$game = 'C:\Program Files (x86)\Steam\steamapps\common\REPO'
$m = Join-Path $game 'REPO_Data\Managed'
$core = Join-Path $game 'BepInEx\core'
$sdkLine = (dotnet --list-sdks | Select-Object -Last 1)
$sdkVer = ($sdkLine -split ' ')[0]
$sdkDir = ($sdkLine -split '\[' | Select-Object -Last 1).TrimEnd(']')
$csc = Join-Path $sdkDir "$sdkVer\Roslyn\bincore\csc.dll"
if (!(Test-Path $csc)) { throw "csc not found at $csc" }

$out = Join-Path $root 'bin\TaxmanMayhem.dll'
New-Item -ItemType Directory -Force (Join-Path $root 'bin') | Out-Null
if (Test-Path $out) { Remove-Item $out -Force }  # a failed compile must never reinstall a stale DLL

$refs = @(
  'mscorlib.dll','netstandard.dll','System.dll','System.Core.dll',
  'Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll',
  'UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.IMGUIModule.dll','UnityEngine.AIModule.dll',
  'UnityEngine.PhysicsModule.dll','UnityEngine.AudioModule.dll','UnityEngine.TextRenderingModule.dll','UnityEngine.AnimationModule.dll',
  'UnityEngine.InputLegacyModule.dll','UnityEngine.UI.dll','Unity.TextMeshPro.dll',
  'PhotonUnityNetworking.dll','PhotonRealtime.dll','Photon3Unity3D.dll','Unity.InputSystem.dll'
) | ForEach-Object { "-r:`"$m\$_`"" }
$refs += "-r:`"$core\BepInEx.dll`""
$refs += "-r:`"$core\0Harmony.dll`""

$sources = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { "`"$($_.FullName)`"" }

Write-Host "Compiling with Roslyn $sdkVer ..."
$argList = @($csc, '-nologo', '-nostdlib', '-noconfig', '-target:library', "-out:`"$out`"", '-langversion:9', '-optimize+', '-nowarn:CS0649,CS0169,CS0414,CS0618,CS1701,CS1702', '-warn:1') + $refs + $sources
$log = & dotnet @argList 2>&1 | Out-String
Write-Host $log
if (!(Test-Path $out)) { throw "BUILD FAILED" }

$plugins = Join-Path $game 'BepInEx\plugins\TaxmanMayhem'
New-Item -ItemType Directory -Force $plugins | Out-Null
Copy-Item $out (Join-Path $plugins 'TaxmanMayhem.dll') -Force
$hash = (Get-FileHash (Join-Path $plugins 'TaxmanMayhem.dll') -Algorithm MD5).Hash
Write-Host "INSTALLED -> $plugins\TaxmanMayhem.dll  ($hash, $((Get-Item $out).Length) bytes)"
