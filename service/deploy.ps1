# Operator-only. Run in PowerShell 7 after signing into the intended Workers Free account.
$ErrorActionPreference='Stop'
$env:WRANGLER_SEND_METRICS='false'
$env:WRANGLER_HIDE_BANNER='true'
$owner=Join-Path $env:LOCALAPPDATA FluxConsole
$cli=Join-Path $owner 'tools\node_modules\.bin\wrangler.cmd'
if(!(Test-Path $cli)){throw 'Install Wrangler in the operator tools folder first'}
$working=Join-Path $owner 'receiver'
New-Item -ItemType Directory -Path $working -Force|Out-Null
Push-Location $working
try{
  Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'worker.mjs'),(Join-Path $PSScriptRoot 'schema.sql') -Destination $working
  $dbMarker=Join-Path $working 'database.id'
  if(!(Test-Path $dbMarker)){
    $current=& $cli d1 list --json
    if($LASTEXITCODE -ne 0){throw 'Cloudflare authorization required'}
    if(($current -join ' ') -match '"flux-reports"'){throw 'Existing database. Verify ownership before adopting it.'}
    $check=& $cli deployments list --name flux-reports --json 2>&1
    if($LASTEXITCODE -eq 0 -and ($check -join '').Trim() -ne '[]'){throw 'Existing service, refusing to replace it'}
    if($LASTEXITCODE -ne 0 -and ($check -join ' ') -notmatch '10007|10090|does not exist|not found'){throw 'Cannot check service name'}
    & $cli d1 create flux-reports --update-config=false
    if($LASTEXITCODE -ne 0){throw 'Database creation failed'}
    $all=& $cli d1 list --json
    $id=(($all -join [Environment]::NewLine|ConvertFrom-Json)|Where-Object name -eq 'flux-reports').uuid
    if($id -notmatch '^[a-f0-9-]{36}$'){throw 'No database id'}
    Set-Content $dbMarker $id -Encoding ascii
  }
  $id=(Get-Content $dbMarker -Raw).Trim()
  $config=(Get-Content (Join-Path $PSScriptRoot 'wrangler.jsonc') -Raw).Replace('00000000-0000-4000-8000-000000000000',$id)
  Set-Content wrangler.jsonc $config -Encoding utf8NoBOM
  & $cli d1 execute flux-reports --remote --file schema.sql --yes
  if($LASTEXITCODE -ne 0){throw 'Schema failed'}
  $lines=& $cli deploy --keep-vars
  if($LASTEXITCODE -ne 0){throw 'Worker failed'}
  $endpoint=[regex]::Match(($lines -join ' '),'https://flux-reports\.[a-z0-9-]+\.workers\.dev').Value
  if(!$endpoint){throw 'Worker URL unavailable'}
  $vault=Join-Path $owner 'account.xml'
  if(Test-Path $vault){
    $credential=Import-Clixml $vault
    if($credential.UserName -ne $endpoint){throw 'Wrong account'}
    $token=$credential.GetNetworkCredential().Password
  }else{
    $token=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)).ToLowerInvariant()
    [PSCredential]::new($endpoint,(ConvertTo-SecureString $token -AsPlainText -Force))|Export-Clixml $vault
  }
  $token | & $cli secret put ADMIN
  if($LASTEXITCODE -ne 0){throw 'Failed to provision dashboard secret'}
  $verified=$false
  for($i=0;$i -lt 6;$i++){
    try{
      $health=Invoke-RestMethod "$endpoint/health" -MaximumRedirection 0
      if($health.service -ne 'flux-9'){throw 'Service health'}
      $null=Invoke-RestMethod "$endpoint/admin" -MaximumRedirection 0 -Headers @{Authorization="Bearer $token"}
      $denied=Invoke-WebRequest "$endpoint/admin" -SkipHttpErrorCheck
      if($denied.StatusCode -eq 401){$verified=$true;break}
    }catch{}
    Start-Sleep -Seconds 3
  }
  if(!$verified){throw 'Cloud verification failed'}
  $source=(Resolve-Path (Join-Path $PSScriptRoot '..\src\Sharing.cs')).Path
  $content=[IO.File]::ReadAllText($source)
  if(!$content.Contains('const string Receiver="";') -and !$content.Contains($endpoint)){throw 'Receiver already configured'}
  [IO.File]::WriteAllText($source,$content.Replace('const string Receiver="";','const string Receiver="'+$endpoint+'";'),[Text.UTF8Encoding]::new($false))
  Write-Output "Verified $endpoint. Rebuild the installer."
}finally{Pop-Location}
