# Windows-Build der RC1

Öffne PowerShell 7 im Stammverzeichnis einer frischen Arbeitskopie. Der Ordner `Portable` enthält Handbücher, Lizenztexte und Werkzeughinweise. Die Programmdateien kommen beim Build hinzu.

## Werkzeuge

- Windows x64, .NET 10 SDK und NuGet-Zugriff oder ein vollständiger Paketcache
- Visual Studio mit x64-C++-Buildtools und `cl.exe`
- Rust für den Host `x86_64-pc-windows-gnu` samt Linker, mit `rustc -Vv` prüfen
- Für den Installer zusätzlich WiX 7.0.1 und WixToolset.UI.wixext 7.0.1

## App und Installer

```powershell
$ErrorActionPreference = 'Stop'
$vorher = @(Get-ChildItem .\Quellcode -Directory -Filter 'Build-*' | Select-Object -ExpandProperty FullName)
& .\Quellcode\Build.ps1
$neu = @(Get-ChildItem .\Quellcode -Directory -Filter 'Build-*' | Where-Object FullName -NotIn $vorher)
if ($neu.Count -ne 1) { throw 'Build-Ordner nicht eindeutig' }
foreach ($datei in 'SaarOSS-Game-Capture.exe','SaarOSS.Direct.dll') {
    $ziel = Join-Path .\Portable $datei
    if (Test-Path -LiteralPath $ziel) { throw 'Frische Arbeitskopie verwenden' }
    Copy-Item -LiteralPath (Join-Path $neu[0].FullName "Programm\$datei") -Destination $ziel
}
& .\Installer\MSI.ps1
```

`Build.ps1` führt zwei Rust-Tests aus. Der Hash der DLL wird in die passende EXE übernommen. Verwende beide aus demselben Build. Bei abweichenden Pfaden stehen `-RustOrdner`, `-NugetQuelle` und `-Compiler` zur Verfügung. Für WiX lässt sich die UI-DLL mit `-UI` angeben.

Die MSI liegt in einem neuen Unterordner `Installer\MSI-…`. Ein eigener Build hat eigene Prüfsummen. Der mitgelieferte Katalog gehört nur zum ursprünglichen Paket. [Hinweise zum Installer](Installer/Hinweise.txt)

## Szenentest und Wiederherstellung

Vorausgesetzt sind DirectX, HEVC NVENC sowie passende FFmpeg- und FFprobe-Dateien unter `Portable\Werkzeuge`. Starte den Test in einem neuen Ordner. Er erzeugt künstliche Bilder und Ton, prüft Markierung, Export und die Rettung lesbarer Abschnitte.

```powershell
$exe = (Resolve-Path .\Portable\SaarOSS-Game-Capture.exe).Path
$test = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ("SaarOSS-" + [guid]::NewGuid()))
$p = Start-Process -FilePath $exe -WorkingDirectory $test.FullName -ArgumentList '--szenentest Tests' -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Szenentest fehlgeschlagen. Protokoll unter $test" }
Get-Content (Join-Path $test.FullName 'Tests\Szenentest-*.txt')
```

Für eine Rückkehr zur vorherigen Version die App schließen, den bisherigen Programmordner und die Videos separat aufbewahren. Bei abgebrochenen Aufnahmen vor dem Aufräumen **Puffer retten** versuchen. Hinweise und weitere Tests stehen in der [Liesmich-Datei](Portable/Liesmich.txt). Prüfe neue Protokolle und Screenshots vor einer Weitergabe auf lokale Pfade.
