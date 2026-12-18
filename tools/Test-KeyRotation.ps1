#requires -Version 7.4
# Launch one temporary issuer and three independent MovieAPI processes on loopback.
# Run after dotnet build MovieAPI/MovieAPI.slnx. Requires a trusted development HTTPS certificate.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$children = [System.Collections.Generic.List[System.Diagnostics.Process]]::new()
$ports = [System.Collections.Generic.HashSet[int]]::new()

function New-LoopbackUrl {
    do {
        $listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, 0)
        $listener.Start()
        try { $port = $listener.LocalEndpoint.Port } finally { $listener.Stop() }
    } until ($ports.Add($port))
    return "https://localhost:$port"
}

function Start-RotationHost($project, $assembly, $settings) {
    $folder = Join-Path $root $project
    $dll = "bin/Debug/net10.0/$assembly.dll"
    if (!(Test-Path -LiteralPath (Join-Path $folder $dll))) { throw 'Build MovieAPI/MovieAPI.slnx first.' }
    $child = Start-Process -FilePath dotnet -ArgumentList $dll -WorkingDirectory $folder -Environment $settings -WindowStyle Hidden -PassThru
    $children.Add($child)
    return $child
}

function Wait-RotationHost($process, $url) {
    $deadline = [DateTime]::UtcNow.AddSeconds(25)
    do {
        if ($process.HasExited) { throw "Host exited before becoming ready at $url" }
        try {
            $null = Invoke-RestMethod $url -TimeoutSec 3 -MaximumRedirection 0
            return
        } catch { Start-Sleep -Milliseconds 500 }
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Timeout waiting for $url. Check the trusted localhost certificate."
}

function Get-DemoToken {
    $login = Invoke-RestMethod "$origin/api/auth/login" -Method Post -ContentType 'application/json' -MaximumRedirection 0 -Body '{"username":"admin","password":"hemligt"}'
    $header = $login.token.Split('.')[0].Replace('-', '+').Replace('_', '/')
    $json = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($header.PadRight([Math]::Ceiling($header.Length / 4) * 4, '=')))
    $info = $json | ConvertFrom-Json
    if ($info.alg -ne 'RS256' -or !$info.kid) { throw 'Expected an RS256 token with a key ID.' }
    return @{ Kid = $info.kid; Headers = @{ Authorization = "Bearer $($login.token)" } }
}

function Assert-ProtectedGreeting($url, $token) {
    $data = Invoke-RestMethod "$url/api/securedata" -Headers $token.Headers -MaximumRedirection 0 -TimeoutSec 5
    if ($data.message -notlike 'Grattis admin,*') { throw "Unexpected greeting from $url" }
}

$origin = New-LoopbackUrl
$settings = @{
    ASPNETCORE_URLS = $origin
    DOTNET_ENVIRONMENT = 'Development'
    ASPNETCORE_ENVIRONMENT = 'Development'
    JwtSettings__Issuer = $origin
    Rotation__IntervalSeconds = '30'
    Rotation__StatePath = ''
}
$instances = foreach ($name in 'a', 'b', 'c') {
    $credential = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    $settings["Rotation__Instances__$name"] = $credential
    @{ Name = $name; Url = New-LoopbackUrl; Credential = $credential }
}

try {
    $issuer = Start-RotationHost 'MovieAPI.Issuer' 'MovieAPI.Issuer' $settings
    Wait-RotationHost $issuer "$origin/.well-known/jwks.json"
    foreach ($api in $instances) {
        $api.Process = Start-RotationHost 'MovieAPI' 'MovieAPI.Exercise5' @{
            ASPNETCORE_URLS = $api.Url
            DOTNET_ENVIRONMENT = 'Production'
            ASPNETCORE_ENVIRONMENT = 'Production'
            ReviewRefresh__Enabled = 'false'
            JwtSettings__Mode = 'Remote'
            JwtSettings__Issuer = $origin
            JwtSettings__InstanceId = $api.Name
            JwtSettings__InstanceSecret = $api.Credential
        }
    }
    foreach ($api in $instances) { Wait-RotationHost $api.Process "$($api.Url)/health/keys" }
    $old = Get-DemoToken
    foreach ($api in $instances) { Assert-ProtectedGreeting $api.Url $old }
    Write-Output "A, B and C accepted key $($old.Kid). Waiting for rotation."
    $deadline = [DateTime]::UtcNow.AddSeconds(75)
    do {
        Start-Sleep -Seconds 2
        $fresh = Get-DemoToken
        if ([DateTime]::UtcNow -ge $deadline) { throw 'Rotation did not finish in time.' }
    } while ($old.Kid -ceq $fresh.Kid)
    foreach ($api in $instances) {
        Assert-ProtectedGreeting $api.Url $old
        Assert-ProtectedGreeting $api.Url $fresh
    }
    Write-Output "A, B and C accepted both the original token and the new key $($fresh.Kid)."
} finally {
    foreach ($child in $children) {
        if (!$child.HasExited) { $child.Kill(); $child.WaitForExit() }
        $child.Dispose()
    }
}
