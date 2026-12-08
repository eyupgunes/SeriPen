param([string]$OutputName = 'SeriPen.exe')

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$references = @('System.Windows.Forms.dll', 'System.Drawing.dll', 'WPF\WindowsBase.dll',
    'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll', 'System.Xaml.dll') |
    ForEach-Object { '/reference:' + (Join-Path $framework $_) }
$sources = @('Program.cs', 'InkOverlay.cs', 'SettingsWindow.cs', 'QuickWheel.cs', 'LauncherWindow.cs', 'Shortcuts.cs') |
    ForEach-Object { Join-Path $PSScriptRoot $_ }
$manifest = Join-Path $PSScriptRoot 'app.manifest'
$output = Join-Path $PSScriptRoot $OutputName
& $compiler /nologo /target:winexe /platform:anycpu /optimize+ @references "/win32manifest:$manifest" "/out:$output" @sources
if ($LASTEXITCODE) { throw "Compilation failed with exit code $LASTEXITCODE." }
