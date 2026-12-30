# Cria a chave de assinatura do JWT no SSM do provedor escolhido, se ela ainda não existir.
# A Lambda emite o token com essa chave e a API valida com a mesma (Jwt__SigningKey).
# Uso: ./scripts/ensure-signing-key.ps1 -CloudProvider localstack|aws
# Para adotar uma chave que a API já usa, defina $env:JWT_SIGNING_KEY antes de rodar.
# Se o parâmetro já existe com outro valor, o script falha; -Overwrite substitui.
# Nenhum valor é impresso.
param(
    [string]$CloudProvider = $(if ($env:CLOUD_PROVIDER) { $env:CLOUD_PROVIDER } else { 'localstack' }),
    [string]$AwsRegion = $(if ($env:AWS_REGION) { $env:AWS_REGION } else { 'us-east-1' }),
    [string]$ParameterName = $(if ($env:JWT_SIGNING_KEY_PARAMETER) { $env:JWT_SIGNING_KEY_PARAMETER } else { '/oficina/jwt/signing-key' }),
    [string]$LocalstackEndpoint = $(if ($env:LOCALSTACK_ENDPOINT) { $env:LOCALSTACK_ENDPOINT } else { 'http://localhost:4566' }),
    # Substitui um parâmetro que já existe com valor diferente de JWT_SIGNING_KEY.
    [switch]$Overwrite
)
$ErrorActionPreference = 'Stop'
$minimumBytes = 32

if ($CloudProvider -cnotin 'localstack', 'aws') { throw "CloudProvider deve ser `"localstack`" ou `"aws`" (recebido: `"$CloudProvider`")." }
if (-not (Get-Command aws -ErrorAction SilentlyContinue)) { throw 'AWS CLI v2 não encontrado no PATH.' }

$awsVariables = 'AWS_REGION', 'AWS_DEFAULT_REGION', 'AWS_PAGER', 'AWS_PROFILE', 'AWS_ACCESS_KEY_ID', 'AWS_SECRET_ACCESS_KEY', 'AWS_SESSION_TOKEN'
$previous = @{}
foreach ($name in $awsVariables) { $previous[$name] = [Environment]::GetEnvironmentVariable($name) }
$valueFile = $null
$current = $null
$key = $null
try {
    $env:AWS_REGION = $AwsRegion
    $env:AWS_DEFAULT_REGION = $AwsRegion
    $env:AWS_PAGER = ''
    if ($CloudProvider -eq 'localstack') {
        # Credenciais fictícias: nunca usa as da AWS real contra o LocalStack.
        $env:AWS_PROFILE = $null
        $env:AWS_SESSION_TOKEN = $null
        $env:AWS_ACCESS_KEY_ID = 'test'
        $env:AWS_SECRET_ACCESS_KEY = 'test'
        $endpoint = @('--endpoint-url', $LocalstackEndpoint)
        $identityHint = "O LocalStack não respondeu em $LocalstackEndpoint."
    }
    else {
        if ($env:AWS_ENDPOINT_URL) { throw 'AWS_ENDPOINT_URL está definida. Remova-a para usar a AWS.' }
        $endpoint = @()
        $identityHint = 'Credenciais da AWS ausentes ou expiradas. Inicie o Learner Lab e exporte as novas.'
    }

    $account = aws @endpoint sts get-caller-identity --query Account --output text
    if ($LASTEXITCODE -ne 0) { throw $identityHint }
    Write-Output "Destino: $CloudProvider, conta $account, região $AwsRegion, parâmetro $ParameterName"

    $version = aws @endpoint ssm describe-parameters --parameter-filters "Key=Name,Values=$ParameterName" --query 'Parameters[0].Version' --output text
    if ($LASTEXITCODE -ne 0) { throw 'Não foi possível consultar o SSM.' }
    $overwriteFlag = @()
    if ($version -and $version -ne 'None') {
        $current = aws @endpoint ssm get-parameter --name $ParameterName --with-decryption --query Parameter.Value --output text
        if ($LASTEXITCODE -ne 0) { throw "Não foi possível ler $ParameterName." }
        if (-not $env:JWT_SIGNING_KEY) {
            # Sem chave informada: não troca, para não invalidar os tokens nem desalinhar a API. Só confere o tamanho.
            if ([Text.Encoding]::UTF8.GetByteCount($current) -lt $minimumBytes) {
                throw "$ParameterName existe, mas tem menos de $minimumBytes bytes. Troque o valor com cuidado: a API precisa da mesma chave."
            }
            Write-Output "A chave já existe (versão $version). JWT_SIGNING_KEY não foi informada, então nada foi alterado."
            return
        }
        if ($current -ceq $env:JWT_SIGNING_KEY) {
            Write-Output "A chave do SSM já é a informada (versão $version); nada alterado."
            return
        }
        if (-not $Overwrite) {
            throw ("JWT_SIGNING_KEY é diferente da chave em $ParameterName (versão $version), que não foi alterada. " +
                'Com chaves diferentes, a API responde 401 aos tokens da Lambda. Para substituir o valor do SSM, rode de novo com -Overwrite. ' +
                'Isso invalida todos os tokens já emitidos, e a Lambda só lê a nova chave em um novo ambiente de execução (cold start ou novo deploy).')
        }
        $overwriteFlag = @('--overwrite')
    }

    if ($env:JWT_SIGNING_KEY) {
        $key = $env:JWT_SIGNING_KEY
        $origin = 'valor de JWT_SIGNING_KEY'
    }
    else {
        $buffer = New-Object byte[] 48
        [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($buffer)
        $key = [Convert]::ToBase64String($buffer)
        $origin = 'gerada com 48 bytes aleatórios'
    }
    if ([Text.Encoding]::UTF8.GetByteCount($key) -lt $minimumBytes) { throw "A chave precisa ter pelo menos $minimumBytes bytes em UTF-8." }

    # Pelo arquivo, e não pela linha de comando, para a chave não aparecer na lista de processos.
    $valueFile = [IO.Path]::GetTempFileName()
    [IO.File]::WriteAllText($valueFile, $key, (New-Object Text.UTF8Encoding $false))
    $newVersion = aws @endpoint ssm put-parameter --name $ParameterName --type SecureString @overwriteFlag `
        --description 'Chave HS256 do JWT do cliente, compartilhada entre a Lambda de autenticação e a API' `
        --value "file://$valueFile" --query Version --output text
    if ($LASTEXITCODE -ne 0) { throw "Não foi possível gravar $ParameterName." }
    if ($overwriteFlag) {
        Write-Output "Chave substituída ($origin), versão $newVersion. Atualize o Jwt__SigningKey da API e publique uma nova versão da Lambda."
    }
    else {
        Write-Output "Chave criada ($origin), versão $newVersion."
    }
}
finally {
    # Remove-Item em vez de SetEnvironmentVariable: no PowerShell 7, $null vira "" e a variável ficaria vazia.
    foreach ($name in $awsVariables) {
        if ($null -eq $previous[$name]) { Remove-Item "env:$name" -ErrorAction SilentlyContinue }
        else { Set-Item "env:$name" $previous[$name] }
    }
    if ($valueFile) { Remove-Item $valueFile -ErrorAction SilentlyContinue }
    $current = $null
    $key = $null
}
