param([Parameter(Mandatory=$true)][string]$Repository)
$ErrorActionPreference='Stop'
if($Repository -cnotmatch '\A[A-Za-z0-9](?:[A-Za-z0-9-]{0,37}[A-Za-z0-9])?/[A-Za-z0-9][A-Za-z0-9_.-]{0,99}\z'){
    throw 'Expected GitHub owner/repository'
}
Push-Location -LiteralPath $PSScriptRoot
try {
    $site=(Resolve-Path docs\site.js).Path
    $js=[IO.File]::ReadAllText($site)
    $pattern="(?m)^const repo='[A-Za-z0-9_./-]*'"
    if([regex]::Matches($js,$pattern).Count -ne 1){throw 'Unknown channel format'}
    [IO.File]::WriteAllText((Join-Path $PSScriptRoot "assets\channel.txt"),$Repository+"`n",[Text.Encoding]::ASCII)
    if(!(Test-Path preview)){New-Item -ItemType Directory -Path preview|Out-Null}
    & .\build.ps1
    & .\package.ps1 -UseCurrentBuild
    $zip=Get-ChildItem -File -Filter 'Flux-Liquid-11.0.0-Windows-x64*.zip' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if(!$zip){throw 'Missing portable archive'}
    & .\distribution\build-setup.ps1 -Archive $zip.Name
    $hash=(Get-FileHash delivery\site\Flux-Setup.exe).Hash
    if((Get-Content delivery\site\SHA256SUMS.txt) -ne "$hash  Flux-Setup.exe"){throw 'Invalid checksum'}
    [IO.File]::WriteAllText($site,($js -replace $pattern,"const repo='$Repository'"),[Text.UTF8Encoding]::new($false))
    Write-Output "Local build for $Repository. No publication or Git operations performed."
    Write-Output "Release assets in delivery\site. Publish docs only after verifying the release."
} finally { Pop-Location }
