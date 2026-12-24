[CmdletBinding()]
param(
    [ValidatePattern('^[a-zA-Z0-9.-]+$')][string]$Server = '116.203.86.126',
    [ValidatePattern('^[a-z_][a-z0-9_-]*$')][string]$RemoteUser = 'ttadmin',
    [string]$SshKey = (Join-Path $env:USERPROFILE '.ssh/tt_bogen_ed25519'),
    [switch]$InteractiveSsh,
    [switch]$PublishOnly,
    [switch]$Activate,
    [switch]$AllowMigrations,
    [switch]$VerifyDeployment
)
$ErrorActionPreference = 'Stop'
if ($PublishOnly -and $Activate) { throw '-PublishOnly und -Activate sind nicht kombinierbar.' }
if ($AllowMigrations -and !$Activate) { throw '-AllowMigrations setzt -Activate voraus.' }
if ($VerifyDeployment -and !$Activate) { throw '-VerifyDeployment setzt -Activate voraus.' }
$repository = $PSScriptRoot
if ($VerifyDeployment) {
    $website = 'https://tischtennis-bogen.de/'
    $curl = Get-Command curl.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (!$curl) { throw 'curl.exe fehlt. HTTPS-Pruefung nicht moeglich. Deployment nicht gestartet.' }
}
if (!$PublishOnly) {
    if (!(Test-Path -LiteralPath $SshKey -PathType Leaf)) { throw 'SSH-Schluesseldatei fehlt; -SshKey pruefen.' }
    $batchMode = 'yes'
    if ($InteractiveSsh) { $batchMode = 'no' }
    $sshOptions = @('-o',"BatchMode=$batchMode",'-o','StrictHostKeyChecking=yes','-o','ConnectTimeout=10','-o','IdentitiesOnly=yes','-i',$SshKey)
    $target = "$RemoteUser@$Server"
    Write-Host "Pruefe SSH-Zugang zu $target ..."
    & ssh @sshOptions $target 'true'
    if ($LASTEXITCODE -ne 0) { throw 'SSH-Vorabtest fehlgeschlagen. Bei Timeout Verbindung zu Port 22 pruefen. Bei Anmeldefehlern Key, Passphrase und geprueften Hostschluessel kontrollieren.' }
}
$project = Join-Path $repository 'TT_Website.csproj'
$releaseId = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ') + '-' + [Guid]::NewGuid().ToString('N').Substring(0,8)
$output = Join-Path $repository "artifacts/hetzner/$releaseId"
$publish = Join-Path $output 'app'
New-Item -ItemType Directory -Path $publish -Force | Out-Null
Push-Location $repository
try {
    Write-Host 'Baue TT_Website und fuehre alle Tests aus ...'
    & dotnet test 'Tests/TT_Website.Tests/TT_Website.Tests.csproj' -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Build oder Tests fehlgeschlagen.' }
    Write-Host "Erstelle und pruefe Linux-Release $releaseId ..."
    & dotnet publish $project -c Release -r linux-x64 --self-contained false -o $publish
    if ($LASTEXITCODE -ne 0) { throw 'Linux-Publish fehlgeschlagen.' }
    foreach ($name in @('TT_Website.dll','TT_Website.deps.json','TT_Website.runtimeconfig.json','libe_sqlcipher.so','libSkiaSharp.so')) {
        if (!(Test-Path -LiteralPath (Join-Path $publish $name))) { throw "Publish unvollstaendig: $name" }
    }
    $files = Get-ChildItem -LiteralPath $publish -Recurse -Force -File
    $bad = $files | Where-Object {
        $_.FullName -match '[\\/](\.secrets|uploads)[\\/]|appsettings\.(Development|Authentication)|\.(db|key|pem|pfx|p12)($|-)' -or
        ($_.Attributes -band [IO.FileAttributes]::ReparsePoint)
    }
    if ($bad) { throw 'Daten, Secrets, Benutzeruploads oder Links im Publish gefunden; Transfer abgebrochen.' }
    $settings = Get-Content -LiteralPath (Join-Path $publish 'appsettings.json') -Raw | ConvertFrom-Json
    if ($settings.AdminSettings.PasswordHash -or $settings.AdminSettings.Users -or $settings.MemberSettings.PasswordHash -or $settings.PreviewAccess.PasswordHash -or $settings.EmailSettings.Password -or $settings.Instagram.AppSecret -or $settings.Instagram.AccessToken) {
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
    Write-Host "Lade Release $releaseId hoch und pruefe SHA-256 ..."
    & ssh @sshOptions $target "set -eu; umask 077; mkdir -p '$stage'; chmod 700 '$stage'"
    if ($LASTEXITCODE -ne 0) { throw 'SSH fehlgeschlagen. Eigenen Key und geprueften Hostschluessel einrichten.' }
    & scp @sshOptions $archive "${target}:$stage/app.tar.gz"
    if ($LASTEXITCODE -ne 0) { throw 'Pakettransfer fehlgeschlagen.' }
    & scp @sshOptions -r (Join-Path $repository 'hosting') "${target}:$stage/hosting"
    if ($LASTEXITCODE -ne 0) { throw 'Transfer der Servervorlagen fehlgeschlagen.' }
    & ssh @sshOptions $target "set -eu; cd '$stage'; printf '%s  %s\n' '$sha' app.tar.gz | sha256sum -c -"
    if ($LASTEXITCODE -ne 0) { throw 'Pruefsumme des Transfers stimmt nicht.' }
    Write-Output "Upload und SHA-256 geprueft: ~/$stage"
    if (!$Activate) { Write-Output "Release $releaseId bereitgestellt, noch nicht aktiviert." }
    if ($Activate) {
        Write-Host "Aktiviere Release $releaseId mit serverseitigem Backup und Datenbankpruefung ..."
        $migrationFlag = ''
        if ($AllowMigrations) { $migrationFlag = '--allow-migrations' }
        # This opt-in changes the active service. Requires installed root-owned operations scripts.
        & ssh @sshOptions -t $target "sudo /usr/local/lib/tt-bogen/activate.sh ~/$stage/app.tar.gz '$releaseId' $migrationFlag"
        if ($LASTEXITCODE -ne 0) { throw 'Aktivierung fehlgeschlagen. Rollback-/Migrationshinweise im Serverlog beachten.' }
        Write-Host "Aktivierung von $releaseId erfolgreich."
    }
    if ($VerifyDeployment) {
        Write-Host 'Pruefe tt-bogen.service und das Ziel von /var/www/tt-bogen/current ...'
        $expected = "/var/www/tt-bogen/releases/$releaseId"
        & ssh @sshOptions $target "systemctl is-active --quiet tt-bogen.service || exit 10; readlink -f /var/www/tt-bogen/current | grep -Fx -- '$expected' || exit 11"
        if ($LASTEXITCODE -eq 10) { throw 'Nach Aktivierung: tt-bogen.service ist nicht als aktiv bestaetigt. Dienststatus und Journal pruefen.' }
        if ($LASTEXITCODE -eq 11) { throw "Nach Aktivierung: current verweist nicht nachweislich auf $expected." }
        if ($LASTEXITCODE -ne 0) { throw 'Aktivierung erfolgt, aber SSH-Nachkontrolle fehlgeschlagen. Serverstatus pruefen.' }

        # Nginx blocks /health/ externally. The public site may redirect to /preview-login.
        Write-Host "Dienst aktiv. Pruefe $website ..."
        $status = & $curl.Source --disable --silent --show-error --fail --location --max-redirs 5 --proto '=https' --proto-redir '=https' --connect-timeout 10 --max-time 30 --output NUL --write-out '%{http_code}' $website
        if ($LASTEXITCODE -ne 0 -or $status -notmatch '^2[0-9]{2}$') {
            throw "Release $releaseId wurde aktiviert, aber die HTTPS-Pruefung fuer $website ist fehlgeschlagen (HTTP $status). Kein automatischer Rollback."
        }
        Write-Host "Release $releaseId geprueft. HTTPS liefert HTTP $status."
    }
} finally { Pop-Location }
