# Run on the maintainer's signing machine from a clean source commit on main.
# Requires GitHub CLI (gh) authenticated with release / push privileges.
param([Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
      [Parameter(Mandatory)][string]$Notes)
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
$repo='jie781104-ai/Flux'
$tag="v$Version"
if(!(Test-Path -LiteralPath $Notes) -or (git branch --show-current) -ne 'main' -or (git status --porcelain)){throw 'Check notes and use a clean main checkout'}
if((git remote get-url origin) -notin @("https://github.com/$repo.git","https://github.com/$repo","git@github.com:$repo.git")){throw 'Check origin'}
$head=git rev-parse HEAD
if(!(git ls-remote origin refs/heads/main).StartsWith($head)){throw 'Publish and verify source first'}
if(Test-Path "Flux-Liquid-$Version-Windows-x64.zip"){throw 'Use a clean build folder'}
& .\package.ps1
& .\distribution\build-setup.ps1 -Archive "Flux-Liquid-$Version-Windows-x64.zip"
$exe='delivery\site\Flux-Setup.exe'
if((Get-Item $exe).VersionInfo.FileVersion -ne "$Version.0"){throw 'Version mismatch'}
& .\distribution\sign-feed.ps1 -LocalOnly
& .\tests\updates.ps1 -LocalOnly
if((Get-FileHash $exe).Hash -ne (Get-Content delivery\site\SHA256SUMS.txt).Split(' ')[0]){throw 'Package changed'}
gh release create $tag $exe delivery/site/SHA256SUMS.txt --repo $repo --target $head --latest --title "Flux $Version · Windows x64" --notes-file $Notes
if($LASTEXITCODE){throw 'Release not created'}
foreach($route in @("download/$tag","latest/download")){
 $check="dist\verified-$([guid]::NewGuid()).exe"
 Invoke-WebRequest -UseBasicParsing "https://github.com/$repo/releases/$route/Flux-Setup.exe" -OutFile $check
 if((Get-FileHash $check).Hash -ne (Get-FileHash $exe).Hash){throw 'Distribution check failed. Feed not published.'}
}
Copy-Item dist\candidate.json docs\stable.json
git add -- docs/stable.json
git commit --only -m "Enable verified update $tag" -- docs/stable.json
if($LASTEXITCODE){throw 'Review local feed'}
git push origin HEAD:main
if($LASTEXITCODE){throw 'Review pending feed commit'}
