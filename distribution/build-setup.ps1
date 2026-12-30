param([string]$Archive="Flux-Liquid-10.2.0-Windows-x64.zip")
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
if(!(Test-Path delivery\site)){New-Item -ItemType Directory -Path delivery\site|Out-Null}
$opts=@('/nologo','/platform:x64','/target:winexe','/optimize+','/codepage:65001','/win32icon:assets\Flux.ico','/win32manifest:assets\app.manifest','/r:Microsoft.CSharp.dll','/r:Microsoft.VisualBasic.dll','/r:System.IO.Compression.dll',"/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\WindowsBase.dll",'/r:System.Xaml.dll','/resource:assets\mark.png,logo',"/resource:$Archive,payload",'/out:delivery\site\Flux-Setup.exe')
& "$fx\csc.exe" @opts distribution\Setup.cs
if($LASTEXITCODE -ne 0){throw 'Could not build installer'}
$exe=(Resolve-Path 'delivery\site\Flux-Setup.exe').Path
foreach($arg in '--verify','--screenshot'){
 $p=Start-Process -FilePath $exe -ArgumentList $arg -PassThru -WindowStyle Hidden -WorkingDirectory $PWD
 if(!$p.WaitForExit(13000) -or $p.ExitCode -ne 0){throw "$arg failed"}
}
Get-Content (Join-Path (Get-ChildItem tools\SetupQA-* -Directory|Sort-Object LastWriteTime -Descending|Select-Object -First 1).FullName 'verify.log')
(Get-FileHash $exe).Hash+'  Flux-Setup.exe'|Set-Content delivery\site\SHA256SUMS.txt -Encoding ascii
