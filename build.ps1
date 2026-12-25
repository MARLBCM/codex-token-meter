[CmdletBinding()]
param(
    [switch] $Test,
    [string] $ImeFixture = ''
)
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot 'src'
$tests=Join-Path $PSScriptRoot 'tests'
$bin=Join-Path $PSScriptRoot 'bin'
$license=Join-Path $PSScriptRoot 'LICENSE'
if (-not (Test-Path -LiteralPath $license -PathType Leaf)) {throw 'The MITNC license file is required.'}
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {throw 'Use x64 Windows with .NET Framework 4.8.'}
New-Item -ItemType Directory -Force -Path $bin | Out-Null
$sources=@(Get-ChildItem -LiteralPath $src -Filter '*.cs' -File | Sort-Object Name | ForEach-Object { $_.FullName })
$common=@(
    '/nologo','/platform:x64','/optimize+','/codepage:65001','/warn:4','/warnaserror+',
    '/reference:System.Web.Extensions.dll,System.Windows.Forms.dll,System.Drawing.dll',
    ("/win32manifest:"+(Join-Path $src 'app.manifest')),
    ("/win32icon:"+(Join-Path $src 'Meter.ico')),
    ("/resource:"+$license+",LICENSE"),
    ("/resource:"+(Join-Path $PSScriptRoot 'data\openai-prices.txt')+",openai-prices.txt"),
    ("/resource:"+(Join-Path $PSScriptRoot 'data\exchange-rates.json')+",exchange-rates.json"),
    ("/resource:"+(Join-Path $PSScriptRoot 'data\update-key.txt')+",update-key.txt")
)
function Build-CodexTokenBinary {
    param([string]$FileName,[string]$EntryPoint,[string]$TestFile='')
    $outFile=Join-Path $bin $FileName
    $argsForCompiler=$common+@("/main:$EntryPoint","/out:$outFile")
    if($TestFile){
        if($EntryPoint -eq 'ExitLoopTest'){$argsForCompiler+='/define:METER_LIFETIME_TEST'}
        $argsForCompiler+=@('/target:exe',(Join-Path $tests $TestFile))
    }else{
        $argsForCompiler+='/target:winexe'
    }
    $argsForCompiler+=$sources
    & $compiler @argsForCompiler
    if($LASTEXITCODE -ne 0){throw "Failed to build $FileName"}
}
Build-CodexTokenBinary -FileName 'CodexTokenMeter.exe' -EntryPoint 'CodexTokenMeter.Program'
$built=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $bin 'CodexTokenMeter.exe')))
$resource=$built.GetManifestResourceStream('LICENSE')
if ($null -eq $resource) {throw 'License missing from the program.'}
try {
    $reader=[IO.StreamReader]::new($resource,[Text.Encoding]::UTF8)
    if ($reader.ReadToEnd() -cne [IO.File]::ReadAllText($license)) {throw 'Embedded license differs from LICENSE.'}
} finally {
    $resource.Dispose()
}
if($Test) {
    & (Join-Path $tests 'Test-Update.ps1')
    if($LASTEXITCODE -ne 0){throw 'Update transaction tests failed.'}
    Build-CodexTokenBinary -FileName 'LayoutTest.exe' -EntryPoint 'LayoutTest' -TestFile 'LayoutTest.cs'
    Build-CodexTokenBinary -FileName 'UsageTest.exe' -EntryPoint 'UsageTest' -TestFile 'UsageTest.cs'
    Build-CodexTokenBinary -FileName 'BillingTest.exe' -EntryPoint 'BillingTest' -TestFile 'BillingTest.cs'
    Build-CodexTokenBinary -FileName 'LanguageTest.exe' -EntryPoint 'LanguageTest' -TestFile 'LanguageTest.cs'
    Build-CodexTokenBinary -FileName 'SyncTest.exe' -EntryPoint 'SyncTest' -TestFile 'SyncTest.cs'
    Build-CodexTokenBinary -FileName 'LifetimeTest.exe' -EntryPoint 'LifetimeTest' -TestFile 'LifetimeTest.cs'
    Build-CodexTokenBinary -FileName 'WindowTest.exe' -EntryPoint 'WindowTest' -TestFile 'WindowTest.cs'
    Build-CodexTokenBinary -FileName 'ExitLoopTest.exe' -EntryPoint 'ExitLoopTest' -TestFile 'ExitLoopTest.cs'
    & (Join-Path $bin 'SyncTest.exe')
    if($LASTEXITCODE -ne 0){throw 'Private sync tests failed.'}
    & (Join-Path $bin 'BillingTest.exe')
    if($LASTEXITCODE -ne 0){throw 'Billing or FX tests failed.'}
    & (Join-Path $bin 'LanguageTest.exe')
    if($LASTEXITCODE -ne 0){throw 'Language tests failed.'}
    & (Join-Path $bin 'LayoutTest.exe') $bin $ImeFixture
    if($LASTEXITCODE -ne 0){throw 'Layout tests failed.'}
    & (Join-Path $bin 'UsageTest.exe') $bin
    if($LASTEXITCODE -ne 0){throw 'Data or routing tests failed.'}
    & (Join-Path $bin 'LifetimeTest.exe')
    if($LASTEXITCODE -ne 0){throw 'Lifecycle tests failed.'}
    & (Join-Path $bin 'WindowTest.exe')
    if($LASTEXITCODE -ne 0){throw 'Window tests failed.'}
    $fixture=Join-Path $bin ('empty-profile-'+[Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $fixture | Out-Null
    try{
        & (Join-Path $bin 'ExitLoopTest.exe') $fixture
        if($LASTEXITCODE -ne 0){throw 'The real application message loop did not exit cleanly.'}
    }finally{
        if([IO.Directory]::GetFileSystemEntries($fixture).Length -eq 0){[IO.Directory]::Delete($fixture)}
    }
}
Write-Output (Join-Path $bin 'CodexTokenMeter.exe')
