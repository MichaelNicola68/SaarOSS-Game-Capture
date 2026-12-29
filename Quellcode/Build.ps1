[CmdletBinding()]
param([string]$RustOrdner='', [string]$NugetQuelle='', [string]$Compiler='')
$ErrorActionPreference='Stop'
$vorher=$env:Path
Push-Location -LiteralPath $PSScriptRoot
try {
    if($RustOrdner){
        $pfad=(Resolve-Path -LiteralPath $RustOrdner).Path
        $env:Path="$pfad\bin;$pfad\lib\rustlib\x86_64-pc-windows-gnu\bin;$env:Path"
    }
    $rust=(Get-Command rustc.exe -CommandType Application -ErrorAction Stop).Source
    if((& $rust -Vv) -notcontains 'host: x86_64-pc-windows-gnu'){throw 'Rust x86_64-pc-windows-gnu verwenden.'}
    if(!$Compiler){
        $Compiler=(Get-ChildItem 'C:\Program Files\Microsoft Visual Studio\*\*\VC\Tools\MSVC\*\bin\Hostx64\x64\cl.exe' -ErrorAction SilentlyContinue |Sort-Object FullName -Descending|Select-Object -First 1).FullName
        if(!$Compiler){$Compiler=(Get-Command cl.exe -CommandType Application).Source}
    }
    $out=Join-Path $PSScriptRoot ('Build-'+[guid]::NewGuid().ToString('N').Substring(0,8))
    $ziel=Join-Path $out 'Programm'
    New-Item -ItemType Directory -Path $ziel|Out-Null
    $objekt=Join-Path $out 'abi.obj'
    $dll=Join-Path $out 'SaarOSS.Direct.dll'
    $tests=Join-Path $out 'Rust-Test.exe'
    & $Compiler /nologo /c /O2 /Zl /U_WIN32 /U_WIN64 /IRust\shim "/Fo$objekt" Rust\abi.c
    if($LASTEXITCODE){throw 'NVENC-Adapter konnte nicht gebaut werden.'}
    & $rust --edition=2021 -O --test Rust\direct.rs -C "link-arg=$objekt" -o $tests
    if($LASTEXITCODE){throw 'Rust-Test konnte nicht gebaut werden.'}
    & $tests
    if($LASTEXITCODE){throw 'Rust-Test fehlgeschlagen.'}
    & $rust --edition=2021 -C opt-level=3 -C strip=symbols -C panic=abort -C codegen-units=1 --crate-type cdylib Rust\direct.rs -C "link-arg=$objekt" -o $dll
    if($LASTEXITCODE){throw 'Rust-Build fehlgeschlagen.'}
    $hash=(Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
    $quelle=@()
    if($NugetQuelle){$quelle=@('--source',$NugetQuelle)}
    dotnet restore Capture.csproj -r win-x64 -p:SelfContained=true @quelle
    if($LASTEXITCODE){throw 'NuGet-Abhängigkeiten fehlen.'}
    dotnet publish Capture.csproj -c Release -r win-x64 --self-contained true "-p:RustHash=$hash" -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true --no-restore -o $ziel
    if($LASTEXITCODE){throw 'C#-Build fehlgeschlagen.'}
    Copy-Item -LiteralPath $dll -Destination $ziel
    Get-FileHash -LiteralPath (Join-Path $ziel 'SaarOSS-Game-Capture.exe'),$dll -Algorithm SHA256
    Write-Host "Programm in $ziel"
} finally {
    $env:Path=$vorher
    Pop-Location
}
