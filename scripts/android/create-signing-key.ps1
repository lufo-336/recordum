# Genera una volta il keystore di firma per il dogfooding Android di Recordum (gemello Windows di create-signing-key.sh).
# La password si salva cifrata con DPAPI (legata all'utente Windows) accanto al keystore, al posto di secret-tool.
#
#   powershell -ExecutionPolicy Bypass -File scripts\android\create-signing-key.ps1
#   powershell -ExecutionPolicy Bypass -File scripts\android\create-signing-key.ps1 -GeneratePassword
#
# -GeneratePassword: password casuale di 32 caratteri, salvata solo cifrata (DPAPI). Per rileggerla, da questo utente:
#   [Net.NetworkCredential]::new('', (Get-Content <cartella>\recordum-dogfood.pass.dpapi | ConvertTo-SecureString)).Password
#
# Cartella: %LOCALAPPDATA%\Recordum\signing (o $env:RECORDUM_SIGNING_DIR). Per usare la stessa chiave su un'altra
# macchina basta copiare il .jks e ricordare la password: il file .dpapi vale solo per questo utente su questo PC.
[CmdletBinding()]
param([switch]$GeneratePassword)

$ErrorActionPreference = 'Stop'

$keytool = Get-Command keytool -ErrorAction SilentlyContinue
if (-not $keytool -and $env:JAVA_HOME) {
    $candidate = Join-Path $env:JAVA_HOME 'bin\keytool.exe'
    if (Test-Path $candidate) { $keytool = Get-Command $candidate }
}
if (-not $keytool) { Write-Error 'keytool non trovato nel PATH né in JAVA_HOME (serve un JDK installato).'; exit 1 }

$signingDir = if ($env:RECORDUM_SIGNING_DIR) { $env:RECORDUM_SIGNING_DIR } else { Join-Path $env:LOCALAPPDATA 'Recordum\signing' }
$keystore = Join-Path $signingDir 'recordum-dogfood.jks'
$passFile = Join-Path $signingDir 'recordum-dogfood.pass.dpapi'

# Rifiuta sempre la rigenerazione: cambiare chiave impedisce di aggiornare l'app sul telefono senza disinstallarla.
if (Test-Path -LiteralPath $keystore) {
    Write-Error "Interrotto: il keystore esiste già in $keystore. Cambiare chiave obbliga a disinstallare l'app dal telefono (e a perderne i dati)."
    exit 1
}

function ConvertTo-PlainText([Security.SecureString]$secure) {
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
}

if ($GeneratePassword) {
    $bytes = New-Object byte[] 24
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $generated = [Convert]::ToBase64String($bytes).Replace('+', 'A').Replace('/', 'B')
    $secure1 = ConvertTo-SecureString $generated -AsPlainText -Force
    $secure2 = ConvertTo-SecureString $generated -AsPlainText -Force
    Remove-Variable generated, bytes
}
else {
    $secure1 = Read-Host -AsSecureString 'Password del keystore (minimo 12 caratteri)'
    $secure2 = Read-Host -AsSecureString 'Ripeti la password'
}
$pass1 = ConvertTo-PlainText $secure1
$pass2 = ConvertTo-PlainText $secure2
if ($pass1.Length -lt 12) { Write-Error 'Interrotto: la password deve avere almeno 12 caratteri.'; exit 1 }
if ($pass1 -ne $pass2) { Write-Error 'Interrotto: le due password non coincidono.'; exit 1 }
Remove-Variable pass2, secure2

New-Item -ItemType Directory -Force -Path $signingDir | Out-Null
# Solo l'utente corrente sulla cartella (equivalente di chmod 700).
& icacls $signingDir /inheritance:r /grant:r "$($env:USERNAME):(OI)(CI)F" | Out-Null

# Prima la password, poi il keystore: non deve restare un keystore la cui password nessuno ha salvato.
ConvertFrom-SecureString -SecureString $secure1 | Set-Content -LiteralPath $passFile -Encoding ASCII

$env:RECORDUM_KEYSTORE_PASS = $pass1
try {
    & $keytool.Source -genkeypair `
        -keystore $keystore `
        -alias recordum `
        -keyalg RSA `
        -keysize 4096 `
        -validity 10950 `
        -dname 'CN=Recordum dogfood' `
        -storepass:env RECORDUM_KEYSTORE_PASS `
        -keypass:env RECORDUM_KEYSTORE_PASS
    $rc = $LASTEXITCODE
}
finally {
    Remove-Item Env:RECORDUM_KEYSTORE_PASS -ErrorAction SilentlyContinue
    Remove-Variable pass1 -ErrorAction SilentlyContinue
}

if ($rc -ne 0) {
    Remove-Item -LiteralPath $passFile, $keystore -Force -ErrorAction SilentlyContinue
    Write-Error 'Interrotto: keytool non ha creato il keystore; password salvata tolta.'
    exit 1
}

Write-Output "Keystore creato in $keystore e password cifrata (DPAPI, solo questo utente) in $passFile."
