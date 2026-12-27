param(
    [string]$Dotnet = 'dotnet',
    [string]$OutputDirectory = 'dist',
    [switch]$WindowsTests
)

$ErrorActionPreference = 'Stop'

function Invoke-TranslatorDotNet {
    & $Dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed ($LASTEXITCODE)" }
}

Push-Location $PSScriptRoot
try {
    Invoke-TranslatorDotNet build SimpleAITranslator.slnx '-m:1' -c Release
    $testOptions = @()
    if ($WindowsTests) { $testOptions += '--windows' }
    Invoke-TranslatorDotNet run --project tests -c Release --no-build -- @testOptions
    Invoke-TranslatorDotNet publish src/SimpleAITranslator.csproj -c Release -r win-x64 --self-contained false `
        '-p:PublishSingleFile=true' '-p:EnableSingleFileAnalyzer=false' '-p:DebugType=None' -o $OutputDirectory
}
finally {
    Pop-Location
}
