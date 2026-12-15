#Requires -Version 7
param([ValidateSet('up','down','status','init')] [string]$Action='up',[switch]$Public)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
Set-Location $PSScriptRoot
$state=Join-Path $env:LOCALAPPDATA 'AgenticRAG-hub'
$project=if($Public){'arm-public'}else{'arm-guest'}
$envFile=Join-Path $state $(if($Public){'public.env'}else{'guest.env'})
if ($Public -and !(Test-Path $envFile)) {throw 'Configure public.env first. See docs/PublicDemo.md.'}
if (!(Test-Path $envFile)) {
    New-Item -ItemType Directory -Force $state | Out-Null
    @('DEMO_HOST=127.0.0.1','DEMO_ORIGIN=http://127.0.0.1:5218','TELEGRAM_TOKEN=','TELEGRAM_CHAT_ID=','EXCLUDED_IP=') +
      (0..3 | ForEach-Object {"GUEST_KEY_$_=$([Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24)))"}) | Set-Content $envFile
}
$compose=@('compose','-p',$project,'-f','compose.guest.yaml','--env-file',$envFile)
switch($Action){
    'init' {Write-Host $envFile}
    'up' {docker @compose build; docker @compose up -d --no-build}
    'down' {docker @compose down}
    'status' {docker @compose ps}
}
