#Requires -Version 7.4
# Take a consistent local snapshot. Only stop services already running in this project.
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
Set-Location (Split-Path $PSScriptRoot)
$state=Join-Path $env:LOCALAPPDATA 'AgenticRAG-hub'
$env:HUB_STATE=$state.Replace('\','/')
$envFile=Join-Path $state 'local.env'
$folder=Join-Path $state ('backups/'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $folder | Out-Null
$running=@(docker compose --env-file $envFile ps --status running --services)
if('people' -notin $running){throw 'Start the local stack before taking a snapshot.'}
$writers=@($running | Where-Object {$_ -ne 'directory-db'})
$mounts=@()
foreach($service in $writers) {
    $volume="agenticrag-hub_${service}-data"
    $null=docker volume inspect $volume
    $mounts+=@('--mount',"type=volume,source=$volume,target=/snapshot/$service,readonly")
}
try {
    docker compose --env-file $envFile stop @writers
    docker run --rm --network none @mounts --mount "type=bind,source=$folder,target=/backup" --entrypoint sh postgres:17.6-alpine -ec 'cd /snapshot && find . -type f -exec sha256sum {} + > /backup/files.sha256 && tar czf /backup/volumes.tgz .'
    if('directory-db' -in $running){
        docker compose --env-file $envFile exec -T directory-db pg_dump -U postgres -Fc --no-owner -d directory > (Join-Path $folder 'directory.dump')
    }
} finally {
    docker compose --env-file $envFile start @writers
}
Get-ChildItem $folder -File | Get-FileHash | ForEach-Object { "$($_.Hash.ToLowerInvariant())  $(Split-Path $_.Path -Leaf)" } | Set-Content (Join-Path $folder 'archive.sha256') -Encoding ascii
Write-Output $folder
