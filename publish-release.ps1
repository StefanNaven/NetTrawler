param([Parameter(Mandatory)][string]$Version, [bool]$Prerelease = $true)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$') { throw 'Ogiltigt versionsnummer.' }
$tag = "v$Version"
$releaseDir = Join-Path $PSScriptRoot 'release'
$assetPaths = @('NetTrawler-windows-x64.zip','NetTrawler.exe','SHA256SUMS.txt') | ForEach-Object { Join-Path $releaseDir $_ }
foreach ($assetPath in $assetPaths) { if (!(Test-Path -LiteralPath $assetPath)) { throw "Saknad releasefil: $assetPath" } }
if ([System.Diagnostics.FileVersionInfo]::GetVersionInfo($assetPaths[1]).ProductVersion -ne $Version) { throw 'Programversion och releaseversion stämmer inte.' }
# List before creating: API/authentication failures must not be mistaken for a missing release.
$releasesJson = & gh api --paginate --slurp 'repos/{owner}/{repo}/releases?per_page=100'
if ($LASTEXITCODE -ne 0) { throw 'Kunde inte läsa befintliga releaser.' }
$existing = @($releasesJson | ConvertFrom-Json | ForEach-Object { $_ } | Where-Object { $_.tag_name -eq $tag })
if ($existing.Count -gt 0 -and !$existing[0].draft) { throw "Release $tag är redan publicerad. Välj ett nytt versionsnummer." }
$refsJson = & gh api "repos/{owner}/{repo}/git/matching-refs/tags/$tag"
if ($LASTEXITCODE -ne 0) { throw 'Kunde inte kontrollera versionstaggen.' }
$tagExists = @($refsJson | ConvertFrom-Json | Where-Object { $_.ref -eq "refs/tags/$tag" }).Count -gt 0
if ($tagExists) {
    $tagCommit = & gh api "repos/{owner}/{repo}/commits/$tag" --jq '.sha'
    if ($LASTEXITCODE -ne 0 -or $tagCommit -ne $env:GITHUB_SHA) { throw 'Taggen pekar på annan källkod än bygget.' }
}
$notesPath = Join-Path $releaseDir 'RELEASE-NOTES.md'
@"
NetTrawler $Version från Rossolution.

Ladda ned NetTrawler-windows-x64.zip, packa upp och starta NetTrawler.exe.
Kräver Windows 10/11 x64 och .NET Framework 4.8. Ingen installation behövs.
Programfilen är inte digitalt signerad.

Källkod: https://github.com/$env:GH_REPO/tree/$tag
"@ | Set-Content -LiteralPath $notesPath -Encoding utf8
if ($existing.Count -eq 0) {
    & gh release create $tag --target $env:GITHUB_SHA --title "NetTrawler $Version" --notes-file $notesPath --draft
    if ($LASTEXITCODE -ne 0) { throw 'Kunde inte skapa releaseutkast.' }
}
& gh release upload $tag @assetPaths --clobber
if ($LASTEXITCODE -ne 0) { throw 'Uppladdningen misslyckades. Releasen lämnas som utkast.' }
$releaseJson = & gh api --paginate --slurp 'repos/{owner}/{repo}/releases?per_page=100'
if ($LASTEXITCODE -ne 0) { throw 'Kunde inte verifiera uppladdningen.' }
$uploaded = @($releaseJson | ConvertFrom-Json | ForEach-Object { $_ } | Where-Object { $_.tag_name -eq $tag -and $_.draft })
if ($uploaded.Count -ne 1) { throw 'Kunde inte hitta det uppladdade releaseutkastet.' }
$release = $uploaded[0]
foreach ($assetPath in $assetPaths) {
    $name = Split-Path $assetPath -Leaf
    $asset = @($release.assets | Where-Object { $_.name -eq $name -and $_.state -eq 'uploaded' })
    $expectedDigest = 'sha256:' + (Get-FileHash -LiteralPath $assetPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($asset.Count -ne 1 -or $asset[0].digest -ne $expectedDigest) { throw "Felaktig uppladdning: $name. Releasen lämnas som utkast." }
}
$prereleaseFlag = $Prerelease.ToString().ToLowerInvariant()
$latestFlag = (!$Prerelease).ToString().ToLowerInvariant()
& gh release edit $tag --draft=false "--prerelease=$prereleaseFlag" "--latest=$latestFlag"
if ($LASTEXITCODE -ne 0) { throw 'Kunde inte publicera releasen.' }
Write-Host "Publicerad: https://github.com/$env:GH_REPO/releases/tag/$tag"

