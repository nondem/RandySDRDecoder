$ErrorActionPreference = "Stop"
$release = "20260715"
$asset = "dsd-fme-x86-64-cygwin-portable-$release.zip"
$expectedHash = "006cfa420e79033b51ded97ed4d2d0a9715e350ffcfe35c41e89b9e6ef00e9f8"
$destination = Join-Path $PSScriptRoot "tools\dsd-fme"
$executable = Join-Path $destination "dsd-fme-portable\dsd-fme\dsd-fme.exe"
if (Test-Path -LiteralPath $executable) {
    Write-Host "Decoder already installed: $executable"
    exit 0
}
if (Test-Path -LiteralPath $destination) {
    throw "Incomplete decoder installation at $destination. Inspect it before retrying."
}
$archive = Join-Path ([IO.Path]::GetTempPath()) ("dsd-fme-" + [Guid]::NewGuid().ToString("N") + ".zip")
try {
    Invoke-WebRequest "https://github.com/lwvmobile/dsd-fme/releases/download/$release/$asset" -OutFile $archive
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expectedHash) {
        throw "Decoder download failed SHA-256 verification."
    }
    Expand-Archive -LiteralPath $archive -DestinationPath $destination
    if (-not (Test-Path -LiteralPath $executable)) {
        throw "Decoder archive did not contain the expected executable."
    }
    Write-Host "Installed official DSD-FME ${release}: $executable"
    Write-Host "Keep the portable runtime intact. Redistribution requires its upstream licenses."
}
finally {
    if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive }
}
