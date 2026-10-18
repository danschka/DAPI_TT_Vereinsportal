[CmdletBinding()]
param(
    [ValidatePattern('^[a-zA-Z0-9.-]+$')][string]$Server = '116.203.86.126',
    [ValidatePattern('^[a-z_][a-z0-9_-]*$')][string]$RemoteUser = 'ttadmin',
    [string]$SshKey = (Join-Path $env:USERPROFILE '.ssh/tt_bogen_ed25519'),
    [switch]$InteractiveSsh,
    [switch]$PublishOnly,
    [switch]$Activate,
    [switch]$AllowMigrations
)
$ErrorActionPreference = 'Stop'
if ($PublishOnly -and $Activate) { throw '-PublishOnly und -Activate sind nicht kombinierbar.' }
if ($AllowMigrations -and !$Activate) { throw '-AllowMigrations setzt -Activate voraus.' }
$repository = $PSScriptRoot
if (!$PublishOnly) {
    if (!(Test-Path -LiteralPath $SshKey -PathType Leaf)) { throw 'SSH-Schluesseldatei fehlt; -SshKey pruefen.' }
    $batchMode = 'yes'
    if ($InteractiveSsh) { $batchMode = 'no' }
    $sshOptions = @('-o',"BatchMode=$batchMode",'-o','StrictHostKeyChecking=yes','-o','ConnectTimeout=10','-o','IdentitiesOnly=yes','-i',$SshKey)
    $target = "$RemoteUser@$Server"
    & ssh @sshOptions $target 'true'
    if ($LASTEXITCODE -ne 0) { throw 'SSH-Vorabtest fehlgeschlagen. Server/Key pruefen; bei Passphrase ssh-add oder -InteractiveSsh verwenden.' }
}
$project = Join-Path $repository 'TT_Website.csproj'
$releaseId = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ') + '-' + [Guid]::NewGuid().ToString('N').Substring(0,8)
$output = Join-Path $repository "artifacts/hetzner/$releaseId"
$publish = Join-Path $output 'app'
New-Item -ItemType Directory -Path $publish -Force | Out-Null
Push-Location $repository
try {
    & dotnet test 'Tests/TT_Website.Tests/TT_Website.Tests.csproj' -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Tests fehlgeschlagen.' }
    & dotnet publish $project -c Release -r linux-x64 --self-contained false -o $publish
    if ($LASTEXITCODE -ne 0) { throw 'Linux-Publish fehlgeschlagen.' }
    foreach ($name in @('TT_Website.dll','TT_Website.deps.json','TT_Website.runtimeconfig.json','libe_sqlcipher.so')) {
        if (!(Test-Path -LiteralPath (Join-Path $publish $name))) { throw "Publish unvollstaendig: $name" }
    }
    $files = Get-ChildItem -LiteralPath $publish -Recurse -Force -File
    $bad = $files | Where-Object {
        $_.FullName -match '[\\/](\.secrets|uploads)[\\/]|appsettings\.(Development|Authentication)|\.(db|key|pem|pfx|p12)($|-)' -or
        ($_.Attributes -band [IO.FileAttributes]::ReparsePoint)
    }
    if ($bad) { throw 'Daten, Secrets, Benutzeruploads oder Links im Publish gefunden; Transfer abgebrochen.' }
    $settings = Get-Content -LiteralPath (Join-Path $publish 'appsettings.json') -Raw | ConvertFrom-Json
    if ($settings.AdminSettings.PasswordHash -or $settings.MemberSettings.PasswordHash -or $settings.EmailSettings.Password) {
        throw 'Vertrauliche Einstellungen im Publish; Transfer abgebrochen.'
    }
    $archive = Join-Path $output 'app.tar.gz'
    & tar -czf $archive -C $publish .
    if ($LASTEXITCODE -ne 0) { throw 'Paketierung fehlgeschlagen.' }
    $sha = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $output 'SHA256.txt'), "$sha  app.tar.gz`n")
    Write-Output "Linux-Release vorbereitet: $output"
    if ($PublishOnly) { return }
    $stage = ".local/share/tt-bogen-deploy/$releaseId"
    & ssh @sshOptions $target "set -eu; umask 077; mkdir -p '$stage'; chmod 700 '$stage'"
    if ($LASTEXITCODE -ne 0) { throw 'SSH fehlgeschlagen. Eigenen Key und geprueften Hostschluessel einrichten.' }
    & scp @sshOptions $archive "${target}:$stage/app.tar.gz"
    if ($LASTEXITCODE -ne 0) { throw 'Pakettransfer fehlgeschlagen.' }
    & scp @sshOptions -r (Join-Path $repository 'hosting') "${target}:$stage/hosting"
    if ($LASTEXITCODE -ne 0) { throw 'Transfer der Servervorlagen fehlgeschlagen.' }
    & ssh @sshOptions $target "set -eu; cd '$stage'; printf '%s  %s\n' '$sha' app.tar.gz | sha256sum -c -"
    if ($LASTEXITCODE -ne 0) { throw 'Pruefsumme des Transfers stimmt nicht.' }
    Write-Output "Release bereitgestellt, noch nicht aktiviert: ~/$stage"
    if ($Activate) {
        $migrationFlag = ''
        if ($AllowMigrations) { $migrationFlag = '--allow-migrations' }
        # This opt-in changes the active service. Requires installed root-owned operations scripts.
        & ssh @sshOptions -t $target "sudo /usr/local/lib/tt-bogen/activate.sh ~/$stage/app.tar.gz '$releaseId' $migrationFlag"
        if ($LASTEXITCODE -ne 0) { throw 'Aktivierung fehlgeschlagen. Rollback-/Migrationshinweise im Serverlog beachten.' }
    }
} finally { Pop-Location }
