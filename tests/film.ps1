param([int]$WarmSeconds=62,[switch]$MeasureOnly,[switch]$Panels)
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
. .\build.ps1
& "$fx\csc.exe" @flags /define:FILM /t:winexe /out:dist\Film.exe /main:Flux.FilmCheck @sources tests\Film.cs
if($LASTEXITCODE -ne 0){throw 'Film build failed'}
$env:FLUX_FILM_SECONDS=$WarmSeconds
$env:FLUX_MEASURE_ONLY=if($MeasureOnly){'1'}else{'0'}
$env:FLUX_PANELS=if($Panels){'1'}else{'0'}
$env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS="--disable-backgrounding-occluded-windows --disable-renderer-backgrounding --disable-background-timer-throttling"
$env:FLUX_MOVIE_FOLDER=(New-Item -ItemType Directory -Path "tools\film-$(Get-Date -Format HHmmss)").FullName
$film=Start-Process -FilePath (Resolve-Path 'dist\Film.exe') -WorkingDirectory $PWD -WindowStyle Hidden -PassThru
$film.Id
$env:FLUX_MOVIE_FOLDER
