[CmdletBinding()]
param([switch]$Test)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The 64-bit .NET Framework compiler is missing. Install .NET Framework 4.8 on Windows.'
}

function Invoke-DabTimerCompiler {
    param([string[]]$Options)
    & $compiler /nologo /langversion:5 /codepage:65001 /platform:x64 /optimize+ /win32manifest:app.manifest @Options
    if ($LASTEXITCODE -ne 0) {
        throw "C# compilation failed with exit code $LASTEXITCODE."
    }
}

# Use paths relative to the repository, including for checkouts with spaces or commas.
Push-Location -LiteralPath $PSScriptRoot
try {
    [void][System.IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'bin'))
    $app = 'bin\Dab Timer.exe'
    $setup = 'bin\DabTimerSetup-2.2.0.exe'
    $appOptions = @(
        '/win32icon:assets\app.ico'
        '/resource:assets\app.ico,DabTimer.app.ico'
        '/reference:System.Core.dll,System.Xaml.dll,System.Xml.dll,System.Drawing.dll,System.Windows.Forms.dll'
        "/lib:$framework\WPF"
        '/reference:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll'
    )
    # Only ship the v2 sounds. A developer's other local audio must stay private.
    foreach ($cue in @('heat', 'finish', 'complete')) {
        $appOptions += "/resource:assets\$cue.wav,DabTimer.$cue.wav"
    }
    $appOptions += '/resource:src\DabTimer\Dashboard.xaml,DabTimer.Dashboard.xaml'
    $sources = 'src\DabTimer\*.cs'
    Invoke-DabTimerCompiler -Options ($appOptions + @('/target:winexe', '/main:DabTimer.Program', "/out:$app", $sources))

    if ($Test) {
        $runner = 'bin\DabTimer.Tests.exe'
        Invoke-DabTimerCompiler -Options ($appOptions + @(
            '/target:exe', '/main:DabTimer.TestRunner', "/out:$runner", $sources, 'tests\*.cs'
        ))
        & ".\$runner"
        if ($LASTEXITCODE -ne 0) { throw "Dab Timer tests failed with exit code $LASTEXITCODE." }
    }

    Invoke-DabTimerCompiler -Options @(
        '/target:winexe'
        '/main:DabTimerInstaller.Program'
        "/out:$setup"
        '/win32icon:assets\app.ico'
        '/reference:System.Windows.Forms.dll'
        "/resource:$app,DabTimerInstaller.Payload.Dab Timer.exe"
        'src\DabTimerInstaller\*.cs'
    )
    if ($Test) {
        # Check the actual packaged payload without launching setup or writing to the user profile.
        $bytes = [System.IO.File]::ReadAllBytes((Join-Path $PSScriptRoot $setup))
        $package = [System.Reflection.Assembly]::Load($bytes)
        $payload = $package.GetManifestResourceStream('DabTimerInstaller.Payload.Dab Timer.exe')
        if ($null -eq $payload) { throw 'Installer payload missing.' }
        try {
            $embedded = (Get-FileHash -Algorithm SHA256 -InputStream $payload).Hash
            if ($embedded -ne (Get-FileHash -Algorithm SHA256 -LiteralPath $app).Hash) {
                throw 'Installer payload differs from the built executable.'
            }
        }
        finally {
            $payload.Dispose()
        }
        Write-Host 'PASS  Installer payload'
    }
    Write-Host "Built $app and $setup"
}
finally {
    Pop-Location
}
