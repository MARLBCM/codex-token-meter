# Optional owner-only provisioning helper. A trusted local client supplies the
# private Site connection over hidden standard input, never command arguments.
[CmdletBinding()]
param([string]$MeterPath = (Join-Path $PSScriptRoot 'CodexTokenMeter.exe'))
$ErrorActionPreference='Stop'
$binary=(Resolve-Path -LiteralPath $MeterPath).Path
if([IO.Path]::GetFileName($binary) -ne 'CodexTokenMeter.exe'){throw 'Select CodexTokenMeter.exe first.'}
if([Version]([Diagnostics.FileVersionInfo]::GetVersionInfo($binary).FileVersion) -lt [Version]'1.3.0.0'){throw 'Version 1.3.0 or later is required.'}
$builder=[Text.StringBuilder]::new()
$proc=[Diagnostics.Process]::new()
try {
    [Console]::WriteLine('Ready for private Recall JSON on stdin (input is hidden).')
    if([Console]::IsInputRedirected){
        $line=[Console]::ReadLine()
    }else{
        while($true){
            $key=[Console]::ReadKey($true)
            if($key.Key -eq [ConsoleKey]::Enter -or $key.KeyChar -eq [char]10){break}
            if($key.Key -eq [ConsoleKey]::Escape -or $builder.Length -ge 2000000){throw 'Cancelled or oversized input.'}
            if([int]$key.KeyChar -ge 32){[void]$builder.Append($key.KeyChar)}
        }
        $line=$builder.ToString()
    }
    if([string]::IsNullOrWhiteSpace($line)){throw 'No configuration was provided.'}
    $proc.StartInfo.FileName=$binary
    $proc.StartInfo.Arguments='--pair-stdin'
    $proc.StartInfo.UseShellExecute=$false
    $proc.StartInfo.CreateNoWindow=$true
    $proc.StartInfo.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
    $proc.StartInfo.RedirectStandardInput=$true
    $proc.StartInfo.RedirectStandardOutput=$true
    $proc.StartInfo.RedirectStandardError=$true
    if(-not $proc.Start()){throw 'Cannot start the meter.'}
    $bytes=[Text.Encoding]::UTF8.GetBytes($line+[char]10)
    try{
        $proc.StandardInput.BaseStream.Write($bytes,0,$bytes.Length)
        $proc.StandardInput.Close()
    }finally{[Array]::Clear($bytes,0,$bytes.Length)}
    if(-not $proc.WaitForExit(20000)){throw 'No response from the meter.'}
    $result=$proc.StandardOutput.ReadToEnd().Trim()
    if($proc.ExitCode -ne 0 -or $result -notmatch '^PAIRED [a-f0-9]{64} (account-bound|listed-only)$'){
        throw ('Could not connect this device. Check your Site, account and allowed chat list. Exit '+$proc.ExitCode)
    }
    [Console]::WriteLine($result)
}finally{
    $line=$null
    $key=$null
    [void]$builder.Clear()
    $proc.Dispose()
}
