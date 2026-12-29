[CmdletBinding()]
param([string]$Programm='', [string]$UI='')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(!$Programm){$Programm=Join-Path $root 'Portable'}
if(!$UI){$UI=Join-Path $HOME '.wix\extensions\WixToolset.UI.wixext\7.0.1\wixext7\WixToolset.UI.wixext.dll'}
$UI=(Resolve-Path -LiteralPath $UI).Path
$Programm=(Resolve-Path -LiteralPath $Programm).Path
$build=Join-Path $PSScriptRoot ('MSI-'+[guid]::NewGuid().ToString('N').Substring(0,8))
New-Item $build -ItemType Directory|Out-Null
Copy-Item -LiteralPath "$root\Quellcode\Capture.ico","$PSScriptRoot\Capture.wxs","$PSScriptRoot\Lizenz.rtf" -Destination $build
Push-Location -LiteralPath $build
try{
    wix build Capture.wxs -arch x64 -ext $UI -culture de-DE -d "App=$Programm" -intermediateFolder "$build\obj" -out "$build\Setup.msi"
    if($LASTEXITCODE){throw 'MSI-Build fehlgeschlagen.'}
    Get-FileHash -LiteralPath "$build\Setup.msi" -Algorithm SHA256
    Write-Host "$build\Setup.msi"
}finally{Pop-Location}
