# Verifica il manifest Android unito: vieta INTERNET e CAMERA, impone android:allowBackup="false" e la query IMAGE_CAPTURE.
# Gemello Windows di check-manifest.sh.
#
#   scripts\android\check-manifest.ps1               # cerca il manifest unito più recente sotto obj\Release
#   scripts\android\check-manifest.ps1 <percorso>    # controlla il file indicato
[CmdletBinding()]
param([string]$Manifest)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path

if (-not $Manifest) {
    $releaseObj = Join-Path $repo 'src\Recordum.Android\obj\Release'
    # Solo il manifest UNITO (android\manifest\): quello in obj\...\android-arm64\ è precedente all'unione delle
    # dipendenze e non vedrebbe un permesso portato da un AAR (review Argon del Task 4).
    if (Test-Path $releaseObj) {
        $found = Get-ChildItem -Path $releaseObj -Recurse -File -Filter 'AndroidManifest.xml' |
            Where-Object { $_.FullName -match '[\\/]android[\\/]manifest[\\/]AndroidManifest\.xml$' } |
            Sort-Object LastWriteTime -Descending |
            Select-Object -First 1
        if ($found) { $Manifest = $found.FullName }
    }
}

if (-not $Manifest -or -not (Test-Path -LiteralPath $Manifest -PathType Leaf)) {
    Write-Error "Manifest Android unito non trovato (eseguire prima la build Release di Recordum.Android)."
    exit 1
}

$text = [System.IO.File]::ReadAllText($Manifest)
$failed = $false
if ($text.Contains('android.permission.INTERNET')) {
    [Console]::Error.WriteLine("Errore: il manifest unito ($Manifest) contiene android.permission.INTERNET.")
    $failed = $true
}
if ($text.Contains('android.permission.CAMERA')) {
    [Console]::Error.WriteLine("Errore: il manifest unito ($Manifest) contiene android.permission.CAMERA.")
    $failed = $true
}
if (-not $text.Contains('android:allowBackup="false"')) {
    [Console]::Error.WriteLine("Errore: il manifest unito ($Manifest) non contiene android:allowBackup=`"false`".")
    $failed = $true
}
if (-not $text.Contains('android.media.action.IMAGE_CAPTURE')) {
    [Console]::Error.WriteLine("Errore: il manifest unito ($Manifest) non contiene android.media.action.IMAGE_CAPTURE.")
    $failed = $true
}
if ($failed) { exit 1 }

Write-Output "manifest ok: $Manifest"
