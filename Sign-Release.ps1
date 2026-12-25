# Publisher tool only. The desktop meter never opens the signing key.
[CmdletBinding(DefaultParameterSetName='Release')]
param(
    [Parameter(Mandatory=$true,ParameterSetName='Init')][switch]$InitializeKey,
    [Parameter(Mandatory=$true,ParameterSetName='Release')][ValidatePattern('^(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})$')][string]$Version
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$keyName='CodexTokenMeter.Release.MARLBCM.v1'
$provider=[System.Security.Cryptography.CngProvider]::MicrosoftSoftwareKeyStorageProvider
$publicFile=Join-Path $PSScriptRoot 'data\update-key.txt'
$encoding=[Text.UTF8Encoding]::new($false)
$sha=[Security.Cryptography.HashAlgorithmName]::SHA256
$pss=[Security.Cryptography.RSASignaturePadding]::Pss
$key=$null
$rsa=$null
try{
    if([Security.Cryptography.CngKey]::Exists($keyName,$provider)){
        $key=[Security.Cryptography.CngKey]::Open($keyName,$provider)
    }elseif($InitializeKey -and -not (Test-Path -LiteralPath $publicFile)){
        $options=[Security.Cryptography.CngKeyCreationParameters]::new()
        $options.Provider=$provider
        $options.KeyUsage=[Security.Cryptography.CngKeyUsages]::Signing
        $options.ExportPolicy=[Security.Cryptography.CngExportPolicies]::None
        $length=[Security.Cryptography.CngProperty]::new('Length',[BitConverter]::GetBytes([int]3072),[Security.Cryptography.CngPropertyOptions]::None)
        $options.Parameters.Add($length)
        $key=[Security.Cryptography.CngKey]::Create([Security.Cryptography.CngAlgorithm]::Rsa,$keyName,$options)
    }else{
        throw 'Publisher key unavailable. Use the original signing account and PC. Never replace an existing public key automatically.'
    }
    if($key.IsEphemeral -or $key.IsMachineKey -or [int]$key.ExportPolicy -ne 0 -or $key.KeySize -ne 3072 -or $key.KeyUsage -ne [Security.Cryptography.CngKeyUsages]::Signing){
        throw 'Unexpected signing key policy.'
    }
    $rsa=[Security.Cryptography.RSACng]::new($key)
    $pub=$rsa.ExportParameters($false)
    if([Convert]::ToBase64String($pub.Exponent) -cne 'AQAB'){throw 'Unexpected public exponent.'}
    $modulus=[Convert]::ToBase64String($pub.Modulus)
    if($InitializeKey -and -not (Test-Path -LiteralPath $publicFile)){
        $file=[IO.File]::Open($publicFile,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write)
        try{$bytes=$encoding.GetBytes($modulus+[char]10);$file.Write($bytes,0,$bytes.Length)}finally{$file.Dispose()}
    }
    if([IO.File]::ReadAllText($publicFile).Trim() -cne $modulus){throw 'Signing key does not match the pinned public key.'}
    if($InitializeKey){
        Write-Output 'Verified current-user Windows CNG signing key. Private export is disabled.'
        Write-Output ('Public key file SHA-256 '+(Get-FileHash -LiteralPath $publicFile -Algorithm SHA256).Hash)
        return
    }
    $bin=Join-Path $PSScriptRoot 'bin'
    $exe=Join-Path $bin 'CodexTokenMeter.exe'
    $helper=Join-Path $PSScriptRoot 'Connect-Recall.ps1'
    $vi=[Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
    $an=[Reflection.AssemblyName]::GetAssemblyName($exe)
    if($vi.FileVersion -cne ($Version+'.0') -or $vi.ProductName -cne 'Codex Token Meter' -or $an.Name -cne 'CodexTokenMeter' -or $an.Version.ToString() -cne ($Version+'.0')){
        throw 'Build the exact release and run its tests before signing.'
    }
    $size=(Get-Item -LiteralPath $exe).Length
    if($size -lt 65536 -or $size -gt 16777216){throw 'Unexpected EXE size.'}
    if(-not [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($exe)).Contains($modulus)){
        throw 'The EXE was built with a different update key.'
    }
    $exeHash=(Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
    $helperHash=(Get-FileHash -LiteralPath $helper -Algorithm SHA256).Hash.ToLowerInvariant()
    $release=[ordered]@{
        format='codex-token-meter-update-v1'
        repository='MARLBCM/codex-token-meter'
        version=$Version
        file='CodexTokenMeter.exe'
        size=[long]$size
        sha256=$exeHash
        helperSha256=$helperHash
    }
    $lines=@($release.format,$release.repository,$release.version,$release.file,$size.ToString([Globalization.CultureInfo]::InvariantCulture),$exeHash,$helperHash,'')
    $message=$encoding.GetBytes(($lines -join [char]10))
    $signature=$rsa.SignData($message,$sha,$pss)
    if(-not $rsa.VerifyData($message,$signature,$sha,$pss)){throw 'Failed to verify the release signature.'}
    $release['signature']=[Convert]::ToBase64String($signature)
    $folder=Join-Path $bin 'release'
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    Copy-Item -LiteralPath $exe,$helper -Destination $folder -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LICENSE') -Destination (Join-Path $folder 'LICENSE.txt') -Force
    $copyHash=(Get-FileHash -LiteralPath (Join-Path $folder $release.file)).Hash
    $copyHelper=(Get-FileHash -LiteralPath (Join-Path $folder 'Connect-Recall.ps1')).Hash
    if($copyHash -ne $exeHash -or $copyHelper -ne $helperHash){throw 'Files changed while signing.'}
    $json=ConvertTo-Json -InputObject $release -Depth 3 -Compress
    [IO.File]::WriteAllText((Join-Path $folder 'update.json'),$json+[char]10,$encoding)
    $checks=$exeHash+'  CodexTokenMeter.exe'+[char]10+$helperHash+'  Connect-Recall.ps1'+[char]10
    [IO.File]::WriteAllText((Join-Path $folder 'SHA256SUMS.txt'),$checks,$encoding)
    Write-Output ("Signed release v"+$Version+" in "+$folder)
    Write-Output ('EXE SHA-256 '+$exeHash)
}finally{
    if($null -ne $rsa){$rsa.Dispose()}
    if($null -ne $key){$key.Dispose()}
}
