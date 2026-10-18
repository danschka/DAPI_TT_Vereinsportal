[CmdletBinding()]
param(
    [ValidatePattern('^[a-zA-Z0-9.-]+$')][string]$Server = '116.203.86.126',
    [ValidatePattern('^[a-z_][a-z0-9_-]*$')][string]$RemoteUser = 'ttadmin',
    [string]$SshKey = (Join-Path $env:USERPROFILE '.ssh/tt_bogen_ed25519'),
    [switch]$InteractiveSsh,
    [switch]$LocalWebsiteStopped,
    [switch]$PrepareOnly,
    [switch]$Apply
)
$ErrorActionPreference = 'Stop'
if (!$LocalWebsiteStopped) { throw 'Lokale Website fuer eine zusammenpassende Daten-/Uploadkopie zuerst beenden und -LocalWebsiteStopped angeben.' }
if ($PrepareOnly -and $Apply) { throw '-PrepareOnly und -Apply sind nicht kombinierbar.' }
$repository = $PSScriptRoot
if (!$PrepareOnly) {
    if (!(Test-Path -LiteralPath $SshKey -PathType Leaf)) { throw 'SSH-Schluesseldatei fehlt; -SshKey pruefen.' }
    $batchMode = 'yes'
    if ($InteractiveSsh) { $batchMode = 'no' }
    $sshOptions = @('-o',"BatchMode=$batchMode",'-o','StrictHostKeyChecking=yes','-o','ConnectTimeout=10','-o','IdentitiesOnly=yes','-i',$SshKey)
    $target = "$RemoteUser@$Server"
    & ssh @sshOptions $target 'true'
    if ($LASTEXITCODE -ne 0) { throw 'SSH-Vorabtest fehlgeschlagen. Server/Key pruefen; bei Passphrase ssh-add oder -InteractiveSsh verwenden.' }
}
$id = [Guid]::NewGuid().ToString('N')
$staging = Join-Path $repository ".secrets/initial-transfer-$id"
foreach ($file in @('.secrets/database.key','tt_website.encrypted.db','appsettings.Authentication.json')) {
    if (!(Test-Path -LiteralPath (Join-Path $repository $file))) { throw "Erforderliche Datei fehlt: $file" }
}
New-Item -ItemType Directory -Path $staging | Out-Null
if ($env:OS -eq 'Windows_NT') {
    $account = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    & icacls $staging /inheritance:r /grant:r "${account}:(OI)(CI)F" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Privates Transferverzeichnis konnte nicht geschuetzt werden.' }
}
Push-Location $repository
try {
    & dotnet build TT_Website.csproj -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Build fehlgeschlagen.' }
    & dotnet bin/Release/net10.0/TT_Website.dll --backup-database (Join-Path $staging 'tt_website.encrypted.db')
    if ($LASTEXITCODE -ne 0) { throw 'Verschluesselte konsistente Kopie fehlgeschlagen.' }
    Copy-Item -LiteralPath (Join-Path $repository '.secrets/database.key') -Destination (Join-Path $staging 'database.key')
    Copy-Item -LiteralPath (Join-Path $repository 'appsettings.Authentication.json') -Destination (Join-Path $staging 'secrets.json')
    # SMTP settings are configured on the server; local Development credentials are not transferred.
    & tar -czf (Join-Path $staging 'uploads.tar.gz') -C (Join-Path $repository 'wwwroot/uploads') .
    if ($LASTEXITCODE -ne 0) { throw 'Uploadkopie fehlgeschlagen.' }
    Write-Output 'Private Erstkopie vorbereitet. Sie enthaelt den vorhandenen Schluessel; nicht weitergeben oder in Git aufnehmen.'
    if ($PrepareOnly) { Write-Output $staging; return }
    $remote = ".local/share/tt-bogen-initial/$id"
    & ssh @sshOptions $target "set -eu; umask 077; mkdir -p '$remote'; chmod 700 '$remote'"
    if ($LASTEXITCODE -ne 0) { throw 'SSH fehlgeschlagen.' }
    foreach ($name in @('database.key','tt_website.encrypted.db','secrets.json','uploads.tar.gz')) {
        & scp @sshOptions (Join-Path $staging $name) "${target}:$remote/$name"
        if ($LASTEXITCODE -ne 0) { throw 'Privater Ersttransfer fehlgeschlagen.' }
        $sha = (Get-FileHash -LiteralPath (Join-Path $staging $name) -Algorithm SHA256).Hash.ToLowerInvariant()
        & ssh @sshOptions $target "set -eu; chmod 600 '$remote/$name'; cd '$remote'; printf '%s  %s\n' '$sha' '$name' | sha256sum --status -c -"
        if ($LASTEXITCODE -ne 0) { throw 'Transferpruefung fehlgeschlagen.' }
    }
    Write-Output "Privater Transfer abgeschlossen: ~/$remote"
    if ($Apply) {
        & ssh @sshOptions -t $target "sudo /usr/local/lib/tt-bogen/import-data.sh --apply ~/$remote"
        if ($LASTEXITCODE -ne 0) { throw 'Erstimport fehlgeschlagen; vorhandene Dateien werden nicht ueberschrieben.' }
    }
} finally { Pop-Location }
