# === PURPOSE: Taxman Mayhem regression checks — deploy drift, dud cards, duplicate ids, Harmony targets ===
# Run from anywhere:  powershell -ExecutionPolicy Bypass -File verify-install.ps1
# Exit code 1 = something failed. Static checks only; in-game behaviour is NOT covered.
$ErrorActionPreference = 'Stop'
$root  = Split-Path -Parent $MyInvocation.MyCommand.Path
$src   = Join-Path $root 'src'
$aug   = Get-Content (Join-Path $src 'Augments.cs') -Raw
$eff   = Get-Content (Join-Path $src 'Effects.cs') -Raw
$plug  = Get-Content (Join-Path $src 'Plugin.cs') -Raw
$fail  = @()

function Check([bool]$ok, [string]$label) { if ($ok) { Write-Output "  PASS  $label" } else { Write-Output "  FAIL  $label"; $script:fail += $label } }

Write-Output "1) Source integrity"
$ids = [regex]::Matches($aug, 'Add\("([a-z0-9_]+)"') | ForEach-Object { $_.Groups[1].Value }
Check ($ids.Count -eq 120) "120 augments defined (found $($ids.Count))"
Check (@($ids | Group-Object | Where-Object Count -gt 1).Count -eq 0) "no duplicate augment ids"
$rows = [regex]::Matches($aug, 'Add\("[a-z0-9_]+",\s*(\w+),\s*(\w+),')   # Add("id", side alias, tier alias, ...)
$groups = $rows | ForEach-Object { '{0}.{1}' -f $_.Groups[1].Value, $_.Groups[2].Value } | Group-Object
Check ($groups.Count -eq 6 -and @($groups | Where-Object Count -ne 20).Count -eq 0) "exactly 20 cards in each of the 6 side/tier pools"
Check ($aug -notmatch ',\s*false\s*,\s*new Eff') "no card left Live=false"
$used = [regex]::Matches($aug, 'Kind\.(\w+)') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique
$handled = $used | Where-Object { $eff -match ('Kind\.' + $_ + '\b') }
Check ($handled.Count -eq $used.Count) "every Kind used by a card is referenced by the engine ($($used.Count) kinds)"
Check ($plug -match 'public const string Version = "([\d.]+)";') "version const present"
$ver = $Matches[1]
$manifest = Get-Content (Join-Path $root 'package\manifest.json') -Raw
Check ($manifest -match [regex]::Escape($ver)) "manifest.json version matches ($ver)"

Write-Output "2) Harmony targets exist in the decompiled game"
$dec = Join-Path (Split-Path $root) 'decomp\Assembly-CSharp'
$targets = [regex]::Matches($eff + $plug, '\[HarmonyPatch\(typeof\((\w+)\),\s*"(\w+)"\)\]')
$missing = @()
foreach ($t in $targets) {
    $file = Join-Path $dec ($t.Groups[1].Value + '.cs')
    if (!(Test-Path $file) -or !(Select-String -Path $file -Pattern ('\s' + $t.Groups[2].Value + '\s*\(') -Quiet)) { $missing += $t.Groups[1].Value + '.' + $t.Groups[2].Value }
}
Check ($missing.Count -eq 0) "all $($targets.Count) Harmony patch targets resolve $(if ($missing.Count) { '(missing: ' + ($missing -join ', ') + ')' })"

Write-Output "3) Deploy state (every copy must be the same bytes)"
$bin = Join-Path $root 'bin\TaxmanMayhem.dll'
if (!(Test-Path $bin)) { Check $false "bin\TaxmanMayhem.dll exists (run build.ps1 first)" }
else {
    $want = (Get-FileHash $bin -Algorithm MD5).Hash
    $copies = [ordered]@{
        'game plugins folder' = 'C:\Program Files (x86)\Steam\steamapps\common\REPO\BepInEx\plugins\TaxmanMayhem\TaxmanMayhem.dll'
        'r2modman profile'    = "$env:APPDATA\r2modmanPlus-local\REPO\profiles\Default\BepInEx\plugins\Reeve-Taxman_Mayhem\TaxmanMayhem\TaxmanMayhem.dll"
        "r2modman cache $ver" = "$env:APPDATA\r2modmanPlus-local\REPO\cache\Reeve-Taxman_Mayhem\$ver\plugins\TaxmanMayhem\TaxmanMayhem.dll"
        'thunderstore zip dll'= $null
    }
    foreach ($k in $copies.Keys) {
        $p = $copies[$k]
        if ($k -eq 'thunderstore zip dll') {
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            $zpath = Join-Path $root 'TaxmanMayhem-thunderstore.zip'
            if (!(Test-Path $zpath)) { Check $false "$k (zip missing)"; continue }
            $z = [System.IO.Compression.ZipFile]::OpenRead($zpath)
            $e = $z.Entries | Where-Object FullName -eq 'plugins\TaxmanMayhem\TaxmanMayhem.dll'
            $s = $e.Open(); $sha = [System.Security.Cryptography.MD5]::Create().ComputeHash($s); $s.Close(); $z.Dispose()
            $h = ($sha | ForEach-Object { $_.ToString('x2') }) -join ''
            Check ($h -eq $want) "$k matches"
            continue
        }
        if (!(Test-Path $p)) { Check $false "$k (file missing)"; continue }
        Check ((Get-FileHash $p -Algorithm MD5).Hash -eq $want) "$k matches"
    }
}

if ($fail.Count) { Write-Output "`nRESULT: $($fail.Count) FAILED"; exit 1 }
Write-Output "`nRESULT: all checks passed"
