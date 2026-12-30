$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$version = [System.Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $projectRoot 'release/NetTrawler.exe')).ProductVersion
$savedSha = $env:GITHUB_SHA
$savedRepo = $env:GH_REPO
$env:GITHUB_SHA = '0123456789012345678901234567890123456789'
$env:GH_REPO = 'StefanNaven/NetTrawler'
$global:netTrawlerTestMode = ''
$global:netTrawlerTestCalls = [System.Collections.Generic.List[string]]::new()
function gh {
    $call = $args -join ' '
    $global:netTrawlerTestCalls.Add($call)
    $global:LASTEXITCODE = 0
    if ($call -like 'api --paginate*') {
        if ($global:netTrawlerTestMode -eq 'published') { return ('[[{"tag_name":"v' + $version + '","draft":false}]]') }
        if (@($global:netTrawlerTestCalls | Where-Object { $_ -like 'release upload*' }).Count) {
            $assets = foreach ($name in @('NetTrawler-windows-x64.zip','NetTrawler.exe','SHA256SUMS.txt')) {
                $digest = 'sha256:' + (Get-FileHash -LiteralPath (Join-Path $projectRoot "release/$name") -Algorithm SHA256).Hash.ToLowerInvariant()
                if ($global:netTrawlerTestMode -eq 'digest-failure') { $digest = 'sha256:wrong' }
                @{ name=$name; state='uploaded'; digest=$digest }
            }
            return ('[[' + (@{tag_name="v$version";draft=$true;assets=@($assets)} | ConvertTo-Json -Depth 4 -Compress) + ']]')
        }
        return '[[]]'
    }
    if ($call -like 'api *git/matching-refs*') { return '[]' }
    if ($call -like 'release create*') { return }
    if ($call -like 'release upload*') {
        if ($global:netTrawlerTestMode -eq 'upload-failure') { $global:LASTEXITCODE = 1 }
        return
    }
    if ($call -like 'api *releases/tags*') {
        $assets = foreach ($name in @('NetTrawler-windows-x64.zip','NetTrawler.exe','SHA256SUMS.txt')) {
            $digest = 'sha256:' + (Get-FileHash -LiteralPath (Join-Path $projectRoot "release/$name") -Algorithm SHA256).Hash.ToLowerInvariant()
            if ($global:netTrawlerTestMode -eq 'digest-failure') { $digest = 'sha256:wrong' }
            @{ name=$name; state='uploaded'; digest=$digest }
        }
        return (@{assets=@($assets)} | ConvertTo-Json -Depth 4 -Compress)
    }
    if ($call -like 'release edit*') { return }
    throw "Oväntat gh-anrop: $call"
}
try {
    foreach ($mode in @('success','published','upload-failure','digest-failure')) {
        $global:netTrawlerTestMode = $mode
        $global:netTrawlerTestCalls.Clear()
        $failed = $false
        try { & (Join-Path $projectRoot 'publish-release.ps1') -Version $version -Prerelease $true } catch { $failed = $true; if ($mode -eq 'success') { throw } }
        $edits = @($global:netTrawlerTestCalls | Where-Object { $_ -like 'release edit*' })
        if ($mode -eq 'success') {
            if ($failed -or $edits.Count -ne 1 -or $edits[0] -notlike '*--draft=false*--prerelease=true*--latest=false*') { throw 'Komplett uppladdning publicerades inte korrekt.' }
            $create = $global:netTrawlerTestCalls.FindIndex([Predicate[string]]{param($x) $x -like 'release create*--draft*'})
            $upload = $global:netTrawlerTestCalls.FindIndex([Predicate[string]]{param($x) $x -like 'release upload*'})
            if ($create -lt 0 -or $upload -le $create) { throw 'Filer måste laddas upp till ett utkast.' }
        } elseif (!$failed -or $edits.Count -ne 0) { throw "Publiceringen stoppades inte för $mode" }
        Write-Output "OK (simulerad GitHub): $mode"
    }
} finally {
    $env:GITHUB_SHA = $savedSha
    $env:GH_REPO = $savedRepo
}

