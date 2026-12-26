$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$metadata = Join-Path $env:windir 'System32\WinMetadata'
$references = @(
    "$framework\WPF\UIAutomationClient.dll"
    "$framework\WPF\UIAutomationTypes.dll"
    "$framework\WPF\WindowsBase.dll"
    "$framework\System.Runtime.dll"
    "$framework\System.Runtime.WindowsRuntime.dll"
    "$metadata\Windows.Media.winmd"
    "$metadata\Windows.Foundation.winmd"
    "$metadata\Windows.Storage.winmd"
)
$refs = foreach ($path in $references) {
    if (!(Test-Path -LiteralPath $path)) { throw "Missing dependency $path" }
    "/reference:$path"
}
& "$framework\csc.exe" /nologo /target:winexe /optimize+ @refs "/out:$PSScriptRoot\MusicBar.exe" "$PSScriptRoot\MusicBar.cs"
if ($LASTEXITCODE -ne 0) { throw "Compilation failed ($LASTEXITCODE)" }

