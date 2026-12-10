# Compila in Release, verifica il manifest unito, firma con la chiave del dogfooding e aggiorna Recordum sul telefono
# via adb. Gemello Windows di install-phone.sh; chiave e password da create-signing-key.ps1.
#
#   powershell -ExecutionPolicy Bypass -File scripts\android\install-phone.ps1
#   powershell -ExecutionPolicy Bypass -File scripts\android\install-phone.ps1 -Reinstall
#
# -Reinstall: se l'app sul telefono è firmata con un'altra chiave (per esempio quella di Fedora), la disinstalla e la
# reinstalla. DISINSTALLARE CANCELLA TUTTI I DATI DELL'APP SUL TELEFONO: solo finché non ci sono dati da tenere.
# -NoBackupPrompt: salta la domanda sul «Backup ora» (solo finché sul telefono non ci sono dati veri).
[CmdletBinding()]
param([switch]$Reinstall, [switch]$NoBackupPrompt)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$signingDir = if ($env:RECORDUM_SIGNING_DIR) { $env:RECORDUM_SIGNING_DIR } else { Join-Path $env:LOCALAPPDATA 'Recordum\signing' }
$keystore = Join-Path $signingDir 'recordum-dogfood.jks'
$passFile = Join-Path $signingDir 'recordum-dogfood.pass.dpapi'
$package = 'io.github.lufo336.recordum'

# adb: PATH, poi ANDROID_HOME / ANDROID_SDK_ROOT, poi la cartella di default dell'SDK su Windows.
$sdkDir = $null
foreach ($d in @($env:ANDROID_HOME, $env:ANDROID_SDK_ROOT, (Join-Path $env:LOCALAPPDATA 'Android\Sdk'))) {
    if ($d -and (Test-Path (Join-Path $d 'platform-tools\adb.exe'))) { $sdkDir = $d; break }
}
$adbCmd = Get-Command adb -ErrorAction SilentlyContinue
$adb = if ($adbCmd) { $adbCmd.Source } elseif ($sdkDir) { Join-Path $sdkDir 'platform-tools\adb.exe' } else { $null }
if (-not $adb) { Write-Error 'adb non trovato (PATH, ANDROID_HOME, ANDROID_SDK_ROOT, %LOCALAPPDATA%\Android\Sdk).'; exit 1 }

# Deve esserci un solo telefono collegato e autorizzato.
$devicesOutput = & $adb devices
$connected = @($devicesOutput | Select-Object -Skip 1 | ForEach-Object {
    $parts = $_ -split '\s+'
    if ($parts.Count -ge 2 -and $parts[1] -eq 'device') { $parts[0] }
})
if ($connected.Count -eq 0) {
    [Console]::Error.WriteLine(($devicesOutput -join "`n"))
    Write-Error "Nessun dispositivo Android autorizzato trovato da 'adb devices' (USB passato alla VM, o adb pair/connect col debug wireless)."
    exit 1
}
if ($connected.Count -gt 1) {
    [Console]::Error.WriteLine(($devicesOutput -join "`n"))
    Write-Error "Trovati più dispositivi Android ($($connected.Count)). Lasciarne collegato uno solo."
    exit 1
}
$serial = $connected[0]

# Regola del dogfooding: un backup manuale prima di ogni installazione sul telefono.
$answer = if ($NoBackupPrompt) { 's' } else { Read-Host 'Hai fatto «Backup ora» sul telefono (o non ci sono dati da tenere)? [s/N]' }
if ($answer -notin @('s', 'S', 'si', 'sì')) { Write-Error 'Interrotto: prima fai «Backup ora» sul telefono.'; exit 1 }

if (-not (Test-Path -LiteralPath $keystore)) {
    Write-Error "Keystore non trovato in $keystore. Prima installazione: lancia scripts\android\create-signing-key.ps1 (o copia lì il .jks di un'altra macchina)."
    exit 1
}
if (-not (Test-Path -LiteralPath $passFile)) {
    Write-Error "Password di firma non trovata in $passFile. Lancia scripts\android\create-signing-key.ps1 (o, con un .jks copiato, salva la password con: Read-Host -AsSecureString | ConvertFrom-SecureString | Set-Content '$passFile')."
    exit 1
}

$secure = Get-Content -LiteralPath $passFile | ConvertTo-SecureString
$bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
try { $env:RECORDUM_SIGN_PASS = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) }
finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }

$publishArgs = @(
    'publish', (Join-Path $repo 'src\Recordum.Android\Recordum.Android.csproj'),
    '-c', 'Release',
    '-p:AndroidKeyStore=true',
    "-p:AndroidSigningKeyStore=$keystore",
    '-p:AndroidSigningKeyAlias=recordum',
    '-p:AndroidSigningStorePass=env:RECORDUM_SIGN_PASS',
    '-p:AndroidSigningKeyPass=env:RECORDUM_SIGN_PASS'
)
if ($sdkDir) { $publishArgs += "-p:AndroidSdkDirectory=$sdkDir" }

# Pulizia prima della publish (dotnet publish non accetta --no-incremental): una build incrementale dopo una modifica
# del solo manifest ha prodotto un APK che muore all'avvio (UnsatisfiedLinkError su n_onCreate, sonda).
& dotnet clean (Join-Path $repo 'src\Recordum.Android\Recordum.Android.csproj') -c Release -v q
if ($LASTEXITCODE -ne 0) { Remove-Item Env:RECORDUM_SIGN_PASS -ErrorAction SilentlyContinue; exit $LASTEXITCODE }
try {
    & dotnet @publishArgs
    $rc = $LASTEXITCODE
}
finally { Remove-Item Env:RECORDUM_SIGN_PASS -ErrorAction SilentlyContinue }
if ($rc -ne 0) { exit $rc }

& (Join-Path $PSScriptRoot 'check-manifest.ps1')
if ($LASTEXITCODE -ne 0) { exit 1 }

$apk = Get-ChildItem -Path (Join-Path $repo 'src\Recordum.Android\bin\Release') -Recurse -File -Filter '*-Signed.apk' -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match '[\\/]publish[\\/]' } |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1
if (-not $apk) {
    Write-Error 'APK firmato (*-Signed.apk) non trovato in una cartella publish\ sotto src\Recordum.Android\bin\Release\ (una build senza publish è firmata con la chiave di debug).'
    exit 1
}

# Windows PowerShell 5.1: con 'Stop', lo stderr di adb rediretto con 2>&1 diventa un'eccezione e il ramo -Reinstall
# non si raggiunge mai (provato il 2026-12-10). Qui l'esito si legge da $LASTEXITCODE e dal testo.
$ErrorActionPreference = 'Continue'
$installOut = & $adb -s $serial install -r $apk.FullName 2>&1 | Out-String
$installRc = $LASTEXITCODE
$ErrorActionPreference = 'Stop'
Write-Output $installOut

if ($installRc -ne 0 -and $installOut -match 'INSTALL_FAILED_UPDATE_INCOMPATIBLE') {
    if (-not $Reinstall) {
        [Console]::Error.WriteLine("L'app sul telefono è firmata con un'altra chiave (INSTALL_FAILED_UPDATE_INCOMPATIBLE).")
        [Console]::Error.WriteLine("Se non ci sono dati da tenere, rilancia con -Reinstall (disinstalla: cancella i dati dell'app).")
        exit $installRc
    }
    Write-Output "Chiave diversa: disinstallo $package (i dati dell'app sul telefono vanno persi, come richiesto con -Reinstall)."
    & $adb -s $serial uninstall $package
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & $adb -s $serial install $apk.FullName
    $installRc = $LASTEXITCODE
}
if ($installRc -ne 0) { exit $installRc }

Write-Output "Installato $($apk.FullName) su $serial."
Write-Output "Per vedere la riga d'avvio: & '$adb' logcat -s Recordum"
