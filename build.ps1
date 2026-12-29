$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
foreach($dir in @('tools','dist')){if(!(Test-Path $dir)){New-Item -ItemType Directory -Path $dir | Out-Null}}
if(!(Test-Path 'tools\sdk\lib\net462\Microsoft.Web.WebView2.Core.dll')){
  Invoke-WebRequest -UseBasicParsing 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4402.50/microsoft.web.webview2.1.0.4402.50.nupkg' -OutFile tools\webview.zip
  Expand-Archive -LiteralPath tools\webview.zip -DestinationPath tools\sdk
}
if(!(Test-Path 'node_modules\glisse')){
    pnpm install --frozen-lockfile --ignore-scripts
    if($LASTEXITCODE -ne 0){throw 'Install failed'}
}
node tools/build.mjs
if($LASTEXITCODE -ne 0){throw 'UI build failed'}
Copy-Item tools\sdk\lib\net462\Microsoft.Web.WebView2.Core.dll,tools\sdk\lib\net462\Microsoft.Web.WebView2.Wpf.dll,tools\sdk\runtimes\win-x64\native\WebView2Loader.dll -Destination dist
Copy-Item tools\sdk\LICENSE.txt dist\WebView2-LICENSE.txt
Copy-Item tools\sdk\NOTICE.txt dist\WebView2-NOTICE.txt
foreach($dep in @('glisse','react','react-dom','lucide-react')){
    Copy-Item "node_modules\$dep\LICENSE" "dist\$dep-LICENSE.txt"
}
$flags=@('/nologo','/platform:x64','/optimize+','/codepage:65001','/win32manifest:assets\app.manifest','/win32icon:assets\Flux.ico','/resource:assets\Flux.ico,icon','/r:System.Security.dll','/r:System.Management.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Xml.Linq.dll','/r:System.Web.Extensions.dll',"/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\WindowsBase.dll","/r:$fx\System.Xaml.dll",'/r:dist\Microsoft.Web.WebView2.Core.dll','/r:dist\Microsoft.Web.WebView2.Wpf.dll')
foreach($file in @('app.js','style.css','day.png','night.png','index.html')){ $flags+="/resource:web\$file,$file" }
$flags+='/resource:assets\channel.txt,channel'
$sources=(Get-ChildItem -LiteralPath src -Filter '*.cs' | Where-Object Name -ne 'Glass.cs').FullName
& "$fx\csc.exe" @flags /t:winexe /out:dist\Flux.exe @sources
if($LASTEXITCODE -ne 0){throw 'Desktop build failed'}


Copy-Item -LiteralPath vendor\PresentMon-2.6.1-x64.exe,vendor\PresentMon-LICENSE.txt -Destination dist
