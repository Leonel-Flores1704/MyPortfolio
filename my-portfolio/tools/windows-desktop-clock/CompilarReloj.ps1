$ErrorActionPreference = 'Stop'

$framework = 'Framework64', 'Framework' | ForEach-Object {
    Join-Path $env:windir "Microsoft.NET\$_\v4.0.30319"
} | Where-Object {
    (Test-Path -LiteralPath (Join-Path $_ 'csc.exe')) -and
    (Test-Path -LiteralPath (Join-Path $_ 'WPF\PresentationFramework.dll'))
} | Select-Object -First 1

if (!$framework) { throw 'Se necesita .NET Framework con WPF en Windows.' }

$salida = Join-Path $PSScriptRoot 'dist'
New-Item -Path $salida -ItemType Directory -Force | Out-Null
$exe = Join-Path $salida 'Reloj de escritorio.exe'
$temporal = Join-Path $salida ('Reloj-' + [Guid]::NewGuid() + '.exe')
$wpf = Join-Path $framework 'WPF'
$manifest = Join-Path $PSScriptRoot 'RelojEscritorio.manifest'
$editor = Join-Path $PSScriptRoot 'PersonalizarReloj.xaml'
$selector = Join-Path $PSScriptRoot 'SelectorColor.xaml'
$fuentes = 'RelojEscritorio.cs', 'HoraReloj.cs', 'EstadoSistema.cs', 'PanelSistema.cs',
    'AparienciaReloj.cs', 'PersonalizarReloj.cs', 'SelectorColor.cs', 'CuentagotasPantalla.cs' |
    ForEach-Object { Join-Path $PSScriptRoot $_ }

$opciones = @(
    '/nologo', '/target:winexe', '/optimize+', '/codepage:65001'
    "/win32manifest:$manifest", "/out:$temporal"
    "/resource:$editor,PersonalizarReloj.xaml", "/resource:$selector,SelectorColor.xaml"
    "/reference:$wpf\WindowsBase.dll", "/reference:$wpf\PresentationCore.dll"
    "/reference:$wpf\PresentationFramework.dll", '/reference:System.Xaml.dll'
    '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll'
)

try {
    & (Join-Path $framework 'csc.exe') @opciones @fuentes
    if ($LASTEXITCODE -ne 0) { throw "No se pudo compilar el reloj (código $LASTEXITCODE)." }
    Move-Item -LiteralPath $temporal -Destination $exe -Force
    Get-Item -LiteralPath $exe
} finally {
    if (Test-Path -LiteralPath $temporal) { Remove-Item -LiteralPath $temporal }
}
