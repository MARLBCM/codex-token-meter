# Integration tests for the single-file updater. New local test-only key,
# isolated old and new meter processes, no network and no publisher account.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$bin=Join-Path $root 'bin'
$unique='update-fixture-'+[Guid]::NewGuid().ToString('N')
$base=Join-Path $bin $unique
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$src=Join-Path $root 'src'
$fixtureEntry=Join-Path $PSScriptRoot 'UpdateFixture.cs'
$utf=[Text.UTF8Encoding]::new($false)
$files=@(Get-ChildItem -LiteralPath $src -File -Filter '*.cs' | Where-Object Name -ne 'Program.cs' | ForEach-Object FullName)
$main=[IO.File]::ReadAllText((Join-Path $src 'Program.cs'))
$version=[regex]::Match($main,'const string Release="([0-9.]+)"').Groups[1].Value
if(-not $version){throw 'No release version.'}
New-Item -ItemType Directory -Path $base | Out-Null
$testKey=[Security.Cryptography.RSACng]::new(3072)
$pub=Join-Path $base 'ephemeral-public.txt'
try{
    if(-not $testKey.Key.IsEphemeral){throw 'Tests require an ephemeral key.'}
    [IO.File]::WriteAllText($pub,[Convert]::ToBase64String($testKey.ExportParameters($false).Modulus),$utf)
    $oldSource=Join-Path $base 'Previous.cs'
    [IO.File]::WriteAllText($oldSource,$main.Replace('const string Release="'+$version+'"','const string Release="0.0.1"'),$utf)
    $old=Join-Path $base 'previous'
    $offer=Join-Path $base 'candidate'
    foreach($dir in $old,$offer){
        New-Item -ItemType Directory -Path $dir | Out-Null
        $program=if($dir -eq $old){$oldSource}else{Join-Path $src 'Program.cs'}
        $argsForBuild=@('/nologo','/platform:x64','/target:winexe','/optimize+','/warn:4','/warnaserror+','/codepage:65001',
            '/main:UpdateFixture','/define:METER_UPDATE_FIXTURE,METER_LIFETIME_TEST',
            '/reference:System.Web.Extensions.dll,System.Windows.Forms.dll,System.Drawing.dll',
            ("/out:"+(Join-Path $dir 'CodexTokenMeter.exe')),("/resource:"+$pub+",update-key.txt"),
            $fixtureEntry,$program)+$files
        & $compiler @argsForBuild
        if($LASTEXITCODE -ne 0){throw 'Updater fixture build failed.'}
    }
    $nextExe=Join-Path $offer 'CodexTokenMeter.exe'
    $oldExe=Join-Path $old 'CodexTokenMeter.exe'
    $nextHash=(Get-FileHash -LiteralPath $nextExe).Hash.ToLowerInvariant()
    $previousHash=(Get-FileHash -LiteralPath $oldExe).Hash.ToLowerInvariant()
    $m=[ordered]@{format='codex-token-meter-update-v1';repository='MARLBCM/codex-token-meter';version=$version;file='CodexTokenMeter.exe';size=(Get-Item -LiteralPath $nextExe).Length;sha256=$nextHash;helperSha256=('0'*64)}
    $bytes=$utf.GetBytes((@($m.format,$m.repository,$m.version,$m.file,$m.size,$m.sha256,$m.helperSha256,'') -join [char]10))
    $m['signature']=[Convert]::ToBase64String($testKey.SignData($bytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pss))
    [IO.File]::WriteAllText((Join-Path $offer 'update.json'),(ConvertTo-Json -InputObject $m -Compress),$utf)
    foreach($scenario in 'success','startup-failure'){
        $dir=Join-Path $base $scenario
        $folder=Join-Path $dir 'offer'
        New-Item -ItemType Directory -Path $folder -Force | Out-Null
        $current=Join-Path $dir 'CodexTokenMeter.exe'
        Copy-Item -LiteralPath $oldExe -Destination $current
        Copy-Item -LiteralPath $nextExe,(Join-Path $offer 'update.json') -Destination $folder
        [IO.File]::WriteAllText((Join-Path $dir 'preserve.txt'),'settings', $utf)
        if($scenario -eq 'startup-failure'){New-Item -ItemType File -Path (Join-Path $dir 'simulate-crash') | Out-Null}
        $p=Start-Process -FilePath $current -ArgumentList '--fixture' -PassThru -WindowStyle Hidden
        if(-not $p.WaitForExit(25000)){throw 'Old process did not exit.'}
        if($p.ExitCode -ne 0){
            $diagnostics=Join-Path $dir 'fixture-error.txt'
            if(Test-Path -LiteralPath $diagnostics){Write-Output ([IO.File]::ReadAllText($diagnostics))}
            throw ('Fixture process exited with '+$p.ExitCode)
        }
        $status=Join-Path $dir 'fixture-status.txt'
        $restored=Join-Path $dir 'restored.txt'
        $timer=[Diagnostics.Stopwatch]::StartNew()
        while($timer.Elapsed.TotalSeconds -lt 32){
            if((Test-Path -LiteralPath $status) -and ($scenario -eq 'success' -or (Test-Path -LiteralPath $restored))){break}
            Start-Sleep -Milliseconds 125
        }
        if(-not (Test-Path -LiteralPath $status)){throw 'No update result.'}
        $actual=(Get-FileHash -LiteralPath $current).Hash
        $logged=[IO.File]::ReadAllText($status)
        if($scenario -eq 'success'){
            if($actual -ne $nextHash -or $logged -notmatch '\|installed\|'){throw 'Verified update did not complete.'}
        }else{
            if($actual -ne $previousHash -or $logged -notmatch '\|rolledback\|' -or [IO.File]::ReadAllText($restored) -ne '0.0.1'){throw 'Failed launch did not restore the prior executable.'}
        }
        if([IO.File]::ReadAllText((Join-Path $dir 'preserve.txt')) -ne 'settings'){throw 'Unrelated file was modified.'}
        $count=[IO.File]::ReadAllText((Join-Path $dir 'checks.txt'))
        Write-Output ("Update fixture $scenario passed, $count validation checks and real cross-process replacement.")
    }
}finally{
    $testKey.Dispose()
}
# The two short-lived fixture processes can still be releasing executable locks.
$parent=[IO.Path]::GetFullPath($bin)
$resolved=(Resolve-Path -LiteralPath $base).Path
if([IO.Path]::GetDirectoryName($resolved) -ne $parent -or [IO.Path]::GetFileName($resolved) -ne $unique -or
    [IO.Path]::GetFileName($resolved) -notmatch '^update-fixture-[a-f0-9]{32}$' -or
    ((Get-Item -LiteralPath $resolved -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Invalid temporary output path.'}
for($attempt=0;$attempt -lt 15;$attempt++){
    try{Remove-Item -LiteralPath $resolved -Recurse -Force -ErrorAction Stop;break}
    catch{if($attempt -eq 14){throw};Start-Sleep -Milliseconds 175}
}
