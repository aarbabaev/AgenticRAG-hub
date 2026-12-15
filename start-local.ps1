#Requires -Version 7
param([ValidateSet('up','down','status','restart','build')] [string]$Action='up')
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$state = Join-Path $env:LOCALAPPDATA 'AgenticRAG-hub'
$env:HUB_STATE = $state.Replace('\','/')
$envFile = Join-Path $state 'local.env'
$realmFile = Join-Path $state 'hub-realm.json'
function New-HubSecret {
  [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
}
if (!(Test-Path $envFile)) {
  if ($Action -notin 'up','build') { throw 'Run setup first.' }
  New-Item -ItemType Directory -Force $state | Out-Null
  $config = Get-Content Specialist/appsettings.Local.json -Raw | ConvertFrom-Json
  $client = New-HubSecret
  $admin = New-HubSecret
  $accounts = @(
    @{ id=$config.LocalSSO.AdminId; firstName='Anna'; lastName='Volkova'; username='anna'; email='anna.volkova@example.com' }
    @{ id=$config.LocalSSO.ReaderId; firstName='Ivan'; lastName='Petrov'; username='ivan'; email='ivan.petrov@example.com' }
  )
  $logins = @("Keycloak master administrator (local-admin) = $admin")
  foreach ($account in $accounts) {
    $password = New-HubSecret
    $logins += "$($account.username) = $password"
    $account.enabled = $true
    $account.emailVerified = $true
    $account.credentials = @(@{type='password';value=$password;temporary=$false})
  }
  $realm = @{
    realm='hub'; displayName='Arm.AI Hub'; enabled=$true; sslRequired='none'; registrationAllowed=$false
    users=$accounts
    clients=@(@{
      clientId='hub'; name='Arm.AI Hub'; secret=$client; protocol='openid-connect'; publicClient=$false
      standardFlowEnabled=$true; directAccessGrantsEnabled=$false
      redirectUris=@('http://127.0.0.1:5210/signin-oidc')
      attributes=@{'post.logout.redirect.uris'='http://127.0.0.1:5210/signout-callback-oidc'}
    })
  }
  $realm | ConvertTo-Json -Depth 12 | Set-Content $realmFile
  $logins | Set-Content (Join-Path $state 'accounts.txt')
  @("KEYCLOAK_ADMIN_PASSWORD=$admin","CLIENT_SECRET=$client") + (0..4 | ForEach-Object {"KEY_$_=$(New-HubSecret)"}) | Set-Content $envFile
}
foreach ($name in 'PG_ROOT_KEY','DIRECTORY_APP_KEY') {
  if (!(Select-String -LiteralPath $envFile -Pattern "^$name=" -Quiet)) {
    Add-Content -LiteralPath $envFile -Value "$name=$(New-HubSecret)"
  }
}
[string[]]$arguments = switch ($Action) {
  'up' { 'up','-d','--no-build' }
  'build' { 'build' }
  'down' { 'down' }
  'status' { 'ps' }
  'restart' { 'restart' }
}
if ($Action -eq 'up') {
  docker compose --env-file $envFile build
  if ($LASTEXITCODE) { throw 'Image build failed.' }
}
docker compose --env-file $envFile @arguments
if ($LASTEXITCODE) { throw 'Docker Compose failed.' }
if ($Action -in 'up','restart') {
  foreach ($url in 'http://127.0.0.1:5216/realms/hub/.well-known/openid-configuration','http://127.0.0.1:5210/health') {
    $ready = $false
    for ($i=0; $i -lt 60; $i++) {
      try {
        $null = Invoke-WebRequest $url -TimeoutSec 3
        $ready = $true
        break
      } catch { Start-Sleep -Seconds 2 }
    }
    if (!$ready) { throw "Not ready: $url" }
  }
  Write-Host "Hub: http://127.0.0.1:5210  Local credentials: $state/accounts.txt"
}
