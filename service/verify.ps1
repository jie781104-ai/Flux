$ErrorActionPreference='Stop'
$account=Import-Clixml -LiteralPath (Join-Path $env:LOCALAPPDATA 'FluxConsole\account.xml')
$url=$account.UserName
if($url -notmatch '^https://flux-reports\.[a-z0-9-]+\.workers\.dev$'){throw 'Unexpected service address'}
$headers=@{Authorization='Bearer '+$account.GetNetworkCredential().Password}
$health=Invoke-RestMethod "$url/health" -MaximumRedirection 0 -TimeoutSec 12
if($health.service -ne 'flux-9'){throw 'Health failed'}
$code=(Invoke-WebRequest "$url/admin" -MaximumRedirection 0 -SkipHttpErrorCheck).StatusCode
if($code -ne 401){throw 'Not private'}
$null=Invoke-RestMethod "$url/admin" -Headers $headers -MaximumRedirection 0
$token=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)).ToLowerInvariant()
$fixture="QA synthetic "+[Guid]::NewGuid().ToString('N')
$report=@{version='9.0.0';kind='manual';scene='ranked';outcome='same';problem='skills';note=$fixture;at=-1;hardware=$null;stats=$null;consent=0}
function Send-Fixture([string]$path,$payload){
 Invoke-WebRequest -Uri "$url/$path" -Method Post -ContentType 'application/json; charset=utf-8' -Body ($payload|ConvertTo-Json -Depth 8 -Compress) -MaximumRedirection 0 -SkipHttpErrorCheck
}
function Find-Fixture {
 $rows=Invoke-RestMethod "$url/admin" -Headers $headers -MaximumRedirection 0
 return @($rows|Where-Object note -eq $fixture).Count
}
try{
 $deny=Send-Fixture 'report' @{report=$report;token=$token}
 if($deny.StatusCode -ne 422){throw "Consent check $($deny.StatusCode)"}
 $report.consent=1
 $ok=Send-Fixture 'report' @{report=$report;token=$token}
 if($ok.StatusCode -ne 200 -or (Find-Fixture) -ne 1){throw "Insert failed $($ok.StatusCode)"}
}finally{
 $withdraw=Send-Fixture 'withdraw' @{tokens=@($token)}
 if($withdraw.StatusCode -ne 200 -or (Find-Fixture) -ne 0){
    Write-Output "Retrying single receipt, first response $($withdraw.StatusCode)"
    Start-Sleep -Seconds 2
    $single=Send-Fixture 'withdraw' @{token=$token}
    if($single.StatusCode -ne 200 -or (Find-Fixture) -ne 0){throw 'Test withdrawal failed'}
 }
}
$source=(Resolve-Path (Join-Path $PSScriptRoot '..\src\Sharing.cs')).Path
$content=[IO.File]::ReadAllText($source)
if(!$content.Contains('const string Receiver="";') -and !$content.Contains($url)){throw 'Receiver already configured'}
[IO.File]::WriteAllText($source,$content.Replace('const string Receiver="";','const string Receiver="'+$url+'";'),[Text.UTF8Encoding]::new($false))
Write-Output 'Live checks passed. Private admin, explicit consent, synthetic submission and withdrawal.'
