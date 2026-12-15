#Requires -Version 7.4
param([Parameter(Mandatory)][string]$Folder)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$path=(Resolve-Path -LiteralPath $Folder).Path
$secret=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
$id=docker run -d --rm --network none --mount "type=bind,source=$path,target=/backup,readonly" -e "POSTGRES_PASSWORD=$secret" postgres:17.6-alpine
try {
    docker exec $id sh -ec 'cd /backup && tr -d "\r" < archive.sha256 > /tmp/checksums && sha256sum -c /tmp/checksums && mkdir /tmp/restore && cd /tmp/restore && tar xzf /backup/volumes.tgz && sha256sum -c /backup/files.sha256'
    if (Test-Path (Join-Path $path 'directory.dump')) {
        docker exec $id sh -ec 'for i in $(seq 1 60); do if pg_isready -q -h 127.0.0.1 -U postgres; then exit 0; fi; sleep 1; done; exit 1'
        docker exec $id createdb -U postgres restored
        docker exec $id pg_restore -U postgres --exit-on-error --no-owner --no-privileges -d restored /backup/directory.dump
        docker exec $id psql -U postgres -d restored -v ON_ERROR_STOP=1 -c 'SELECT (SELECT count(*) FROM employees) AS employees,(SELECT count(*) FROM topicgrants) AS grants,(SELECT count(*) FROM identities) AS identities,(SELECT count(*) FROM administrators) AS admins,(SELECT count(*) FROM banks) AS banks,(SELECT max(version) FROM directorymigrations) AS migration;'
    }
} finally {
    docker stop -t 5 $id | Out-Null
}
