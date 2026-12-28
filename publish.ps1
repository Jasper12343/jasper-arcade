# Copies the newest release of each game to the public launcher repo and updates the game list.
# Every launcher picks the new versions up the next time it opens.
# -Launcher also builds and releases JasperArcade.exe itself, e.g. -Launcher 1.1
param([string]$Launcher)
$ErrorActionPreference = 'Stop'; Set-Location $PSScriptRoot
$public = 'Jasper12343/jasper-arcade'
function Run { $exe, $rest = $args; & $exe @rest; if ($LASTEXITCODE) { throw "$exe failed: $rest" } }

$old = @{}
if (Test-Path catalog.json) { (Get-Content catalog.json -Raw -Encoding UTF8 | ConvertFrom-Json).games | Where-Object { $_.id } | ForEach-Object { $old[$_.id] = $_ } }
$list = foreach ($g in (Get-Content games.json -Raw -Encoding UTF8 | ConvertFrom-Json).games) {
    $rel = Run gh api "repos/$($g.repo)/releases/latest" | Out-String | ConvertFrom-Json
    $zip = @($rel.assets | Where-Object { $_.name -like '*Windows*.zip' })
    if ($zip.Count -ne 1) { throw "$($g.title): expected one Windows zip in release $($rel.tag_name)" }
    $zip = $zip[0]; $version = $rel.tag_name.TrimStart('v'); $sha = $zip.digest -replace '^sha256:', ''
    if ($sha -notmatch '^[0-9a-f]{64}$') { throw "$($g.title): GitHub gave no checksum" }
    # The checksum in the tag keeps a re-uploaded build with the same version apart.
    $tag = "$($g.id)-$version-$($sha.Substring(0,8))"
    if ($old[$g.id].sha256 -ne $sha) {
        Write-Host "$($g.title) $version is new, publishing it"
        $dir = "build\release\$tag"; New-Item -ItemType Directory -Force $dir | Out-Null
        Run gh release download $rel.tag_name -R $g.repo -p $zip.name -D $dir --clobber | Out-Host
        if ((Get-FileHash "$dir\$($zip.name)").Hash.ToLower() -ne $sha) { throw "$($g.title): damaged download" }
        $there = @(Run gh release list -R $public --limit 200 --json tagName --jq '.[].tagName') -contains $tag
        if ($there) { Run gh release upload $tag "$dir\$($zip.name)" -R $public --clobber | Out-Host }
        else { Run gh release create $tag "$dir\$($zip.name)" -R $public --latest=false --title "$($g.title) $version" --notes "Game files for Jasper Arcade." | Out-Host }
    } else { Write-Host "$($g.title) $version is already published" }
    [ordered]@{ id = $g.id; title = $g.title; tagline = $g.tagline; version = $version
        url = "https://github.com/$public/releases/download/$tag/$($zip.name)"; sha256 = $sha; size = $zip.size
        exe = $g.exe; cover = "https://github.com/$public/raw/main/covers/$($g.cover)" }
}
if (@($list | Where-Object { -not $_.sha256 }).Count) { throw "The game list is damaged, not publishing it" }
# The list goes last, so a launcher never sees a game that is not uploaded yet.
[IO.File]::WriteAllText("$PWD\catalog.json", ([ordered]@{ games = @($list) } | ConvertTo-Json -Depth 4))
Run git add catalog.json games.json covers
git diff --cached --quiet
if ($LASTEXITCODE) { Run git commit -q -m "Update game list"; Run git push -q origin main }

if ($Launcher) {
    Run powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
    Run gh release create "launcher-$Launcher" build\JasperArcade.exe -R $public --latest --title "Jasper Arcade $Launcher" --notes "Download JasperArcade.exe and open it. It installs the games by itself."
}
Write-Host 'Done'
