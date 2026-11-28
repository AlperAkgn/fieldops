#Requires -Version 7.0
param([ValidateSet('up','web','logs','stop')][string]$Action = 'up')
$ErrorActionPreference = 'Stop'
Set-Location (Resolve-Path (Join-Path $PSScriptRoot '../..'))
$directory = Join-Path (Get-Location) 'artifacts/portfolio'
$config = Join-Path $directory 'local.json'
$checkout = [Text.Encoding]::UTF8.GetBytes((Get-Location).Path)
$checkoutHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($checkout)).ToLowerInvariant()
$project = "fieldops-portfolio-$($checkoutHash.Substring(0, 12))"
function Run([string]$program, [string[]]$arguments) {
    & $program @arguments
    if ($LASTEXITCODE) { throw "$program failed with exit code $LASTEXITCODE." }
}
function New-Secret { [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)) }

if ($Action -eq 'up' -and ($env:DOTNET_ENVIRONMENT -in @('Production', 'Staging') -or
    $env:ASPNETCORE_ENVIRONMENT -in @('Production', 'Staging'))) {
    throw 'The portfolio seed requires a local development environment.'
}

if ($Action -ne 'web') {
    $endpoint = if ($env:DOCKER_CONTEXT -or !$env:DOCKER_HOST) {
        docker context inspect --format '{{.Endpoints.docker.Host}}'
        if ($LASTEXITCODE) { throw 'Could not inspect the Docker context.' }
    } else { $env:DOCKER_HOST }
    if ($endpoint -notmatch '^(npipe:|unix:)') { throw 'Select a local Docker engine for the portfolio demo.' }
    $volumes = @(docker volume ls --filter "label=com.docker.compose.project=$project" --format '{{.Name}}')
    if ($LASTEXITCODE) { throw 'Could not inspect the local portfolio volumes.' }
    if ($volumes.Count -gt 0 -and !(Test-Path -LiteralPath $config)) {
        throw 'Portfolio volumes already exist. Use the checkout with their original local settings.'
    }
}

if ($Action -eq 'up' -and !(Test-Path $config)) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
    if (!$IsWindows) { Run chmod @('700', $directory) }
    $values = [ordered]@{
        POSTGRES_DB='fieldops_portfolio'; POSTGRES_USER='portfolio'; POSTGRES_PASSWORD=(New-Secret); POSTGRES_PORT='5588'
        API_PORT='5088'; API_HTTPS_PORT='5488'; API_BIND_ADDRESS='127.0.0.1'; JWT_SIGNING_KEY=(New-Secret)
        MAILPIT_WEB_PORT='8088'; MAILPIT_SMTP_PORT='1088'; MINIO_API_PORT='9088'; MINIO_CONSOLE_PORT='9089'
        MINIO_ROOT_USER='portfolio'; MINIO_ROOT_PASSWORD=(New-Secret)
        FIELDOPS_HTTPS_CERT_PATH='./artifacts/portfolio/localhost.pfx'; FIELDOPS_HTTPS_CERT_PASSWORD=(New-Secret)
        FIELDOPS_DEMO_PASSWORD=('Rf!' + (New-Secret))
    }
    # Persist one credential set, including across an interrupted first startup.
    $file = [IO.File]::Open($config, 'CreateNew', 'Write', 'None')
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes(($values | ConvertTo-Json))
        $file.Write($bytes, 0, $bytes.Length)
    } finally { $file.Dispose() }
}
$values = Get-Content -Raw -LiteralPath $config | ConvertFrom-Json -AsHashtable
if ($Action -eq 'web') {
    $env:FIELDOPS_HTTPS_CERT_PATH = $values.FIELDOPS_HTTPS_CERT_PATH
    $env:FIELDOPS_HTTPS_CERT_PASSWORD = $values.FIELDOPS_HTTPS_CERT_PASSWORD
    $env:VITE_API_BASE_URL = 'https://localhost:5488'
    Run npm @('run','dev','--workspace=@fieldops/admin-web','--','--port','5188')
    return
}
foreach ($key in $values.Keys) { [Environment]::SetEnvironmentVariable($key, $values[$key], 'Process') }
$envFile = Join-Path $directory 'compose.env'
if (!(Test-Path $envFile)) { [IO.File]::WriteAllText($envFile, "# Settings supplied by portfolio.ps1") }
$compose = @('compose','--env-file',$envFile,'-p',$project,'-f','docker-compose.yml','-f','infrastructure/demo/compose.yml')
if ($Action -eq 'stop') { Run docker ($compose + 'stop'); return }
if ($Action -eq 'logs') { Run docker ($compose + @('logs','--tail','20','migrate','api')); return }

$pfx = Join-Path $directory 'localhost.pfx'
if (!(Test-Path $pfx)) {
    $rsa = [Security.Cryptography.RSA]::Create(3072)
    try {
        $req = [Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=localhost', $rsa,
            [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
        $san = [Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder]::new()
        $san.AddDnsName('localhost')
        $san.AddIpAddress([Net.IPAddress]::Loopback)
        $req.CertificateExtensions.Add($san.Build())
        $usage = [Security.Cryptography.OidCollection]::new()
        [void]$usage.Add([Security.Cryptography.Oid]::new('1.3.6.1.5.5.7.3.1'))
        $req.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension]::new($usage, $false))
        $cert = $req.CreateSelfSigned([DateTimeOffset]::UtcNow.AddMinutes(-5), [DateTimeOffset]::UtcNow.AddDays(90))
        try {
            [IO.File]::WriteAllText((Join-Path $directory 'localhost.crt'), $cert.ExportCertificatePem())
            [IO.File]::WriteAllBytes($pfx, $cert.Export('Pfx', $values.FIELDOPS_HTTPS_CERT_PASSWORD))
        } finally { $cert.Dispose() }
    } finally { $rsa.Dispose() }
}
Run docker ($compose + @('config','--quiet'))
Run docker ($compose + @('up','-d','--build','--wait'))
$env:FIELDOPS_DEMO_DB_PASSWORD = $values.POSTGRES_PASSWORD
$env:DOTNET_ENVIRONMENT = 'Development'
Run dotnet @('restore','infrastructure/demo/FieldOps.Demo.csproj','--locked-mode')
Run dotnet @('run','--project','infrastructure/demo','-c','Release','--no-restore')
Write-Output 'Demo ready. Local account owner@relay.example. Find FIELDOPS_DEMO_PASSWORD in artifacts/portfolio/local.json.'
