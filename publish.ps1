# === PURPOSE: Publish TaxmanMayhem-thunderstore.zip to Thunderstore via the legacy upload API (bypasses tcli's author-name bug) ===
param(
  [string]$Zip = 'C:\Users\reeve\Desktop\repo-mod\TaxmanMayhem\TaxmanMayhem-thunderstore.zip',
  [string]$Team = 'Reeve',
  [string]$Community = 'repo',
  [string]$Category = 'mods'
)
$ErrorActionPreference = 'Stop'
$token = (Get-Content 'C:\Users\reeve\Desktop\repo-mod\TaxmanMayhem\.tcli-token' -Raw).Trim()
if (!(Test-Path $Zip)) { throw "zip not found: $Zip" }
$meta = @{ author_name = $Team; categories = @($Category); communities = @($Community); has_nsfw_content = $false } | ConvertTo-Json -Compress
$curl = Get-Command curl.exe -ErrorAction Stop | Select-Object -ExpandProperty Source
# write meta to a file so quoting never touches it
$metaFile = Join-Path $env:TEMP ('ts-meta-' + [guid]::NewGuid().ToString('N') + '.json')
[System.IO.File]::WriteAllText($metaFile, $meta, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "Publishing $Zip as $Team -> community '$Community', category '$Category'"
& $curl -s -w "`nHTTP_STATUS:%{http_code}`n" -X POST 'https://thunderstore.io/api/experimental/submission/upload/' `
  -H "Authorization: Bearer $token" `
  -F "metadata=<$metaFile" `
  -F "file=@$Zip"
Remove-Item $metaFile -Force -ErrorAction SilentlyContinue
