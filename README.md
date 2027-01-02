# SOAT-Oficina-Lambda-Auth

Function serverless que identifica os clientes da oficina por CPF (Tech Challenge, Fase 3).

Ela valida o CPF, consulta o cliente no banco da aplicação e, se ele estiver ativo, devolve um JWT que a API da Oficina aceita nas rotas do cliente.

## Tecnologias

- .NET 10 sobre a imagem base `public.ecr.aws/lambda/dotnet:10` do AWS Lambda
- `Amazon.Lambda.APIGatewayEvents` (envelope de requisição e resposta HTTP)
- **Imagem de container** (`linux/amd64`) publicada no Amazon ECR
- Npgsql, para consultar o PostgreSQL da aplicação
- `System.IdentityModel.Tokens.Jwt`, a mesma biblioteca e versão que a API usa para emitir e validar tokens
- AWS SDK, para ler a connection string no SSM Parameter Store
- xUnit e Testcontainers
- Docker com o Runtime Interface Emulator (RIE), para execução local
- Terraform 1.16, com a flag `cloud_provider` para LocalStack ou AWS Academy

## Estrutura

```text
src/Oficina.Auth.Lambda/          handler HTTP e composição das dependências
src/Oficina.Auth.Infrastructure/  PostgreSQL, SSM e emissão do JWT
src/Oficina.Auth.Application/     caso de uso e contratos do repositório e do token
src/Oficina.Auth.Domain/          validação do CPF
tests/Oficina.Auth.Tests/         testes unitários e de integração
infra/local.example/              modelo do ambiente local (copiado para infra/local/, fora do Git)
infra/terraform/                  Terraform da function por provedor (LocalStack ou AWS)
events/auth-cpf.json              evento de exemplo para invocação local
scripts/                          publicação da imagem no ECR e criação e leitura da chave do JWT (PowerShell e sh)
Dockerfile                        estágios de build, teste, publicação e imagem do Lambda
compose.yml                       perfis `rie` e `test`
.github/workflows/ci.yml          build, testes, validação da imagem e do Terraform
```

As dependências apontam para dentro: Lambda → Infrastructure → Application → Domain.

Handler: `Oficina.Auth.Lambda::Oficina.Auth.Lambda.Function::FunctionHandler`

## Contrato

`POST /auth/cpf`, com o CPF com ou sem máscara:

```json
{ "cpf": "529.982.247-25" }
```

| HTTP | Quando | Corpo |
| --- | --- | --- |
| 200 | Cliente ativo | `{"accessToken":"<jwt>","tokenType":"Bearer","expiresAt":"2026-12-29T02:00:00+00:00"}` |
| 400 | CPF inválido | `{"message":"CPF inválido."}` |
| 400 | Corpo ausente, malformado ou acima de 4096 caracteres | `{"message":"Requisição inválida."}` |
| 401 | Cliente não encontrado | `{"message":"Não foi possível autenticar."}` |
| 403 | Cliente inativo | `{"message":"Acesso não permitido."}` |
| 404 | Outra rota | `{"message":"Rota não encontrada."}` |
| 405 | Outro método, com `Allow: POST` | `{"message":"Método não permitido."}` |
| 500 | Configuração ausente ou erro inesperado | `{"message":"Erro interno."}` |
| 503 | Banco ou SSM indisponível, ou tempo esgotado | `{"message":"Serviço temporariamente indisponível."}` |

As letras acentuadas podem aparecer como sequências `\uXXXX`, que são equivalentes em JSON.

A resposta de sucesso tem o mesmo formato do `AccessTokenResponse` da API, e `expiresAt` é igual ao `exp` do token.

## Token

JWT HS256, no mesmo formato do token de admin emitido pela API:

| Claim | Valor |
| --- | --- |
| `iss` | `JWT_ISSUER`, igual ao `Jwt__Issuer` da API |
| `aud` | `JWT_AUDIENCE`, igual ao `Jwt__Audience` da API |
| `sub` | ID do cliente (`Customers.Id`) |
| `role` | `customer` |
| `jti` | GUID novo a cada token |
| `iat`, `nbf` | Momento da emissão |
| `exp` | Emissão + `JWT_EXPIRATION_MINUTES` |

A API aceita o token porque valida com a mesma chave, `iss` e `aud`, e lê `role` e `sub` sem mapeamento de claims (`MapInboundClaims = false`). Com ele, o cliente acessa só os próprios dados: rotas de admin respondem `403`. Os testes repetem a validação do `Program.cs` da API, e a mesma conferência foi feita com a API real: `GET /api/v1/service-orders/track` responde `200` com o token da Lambda e `401` sem ele ou com a assinatura alterada.

A chave e o token nunca são registrados em log.

A validação do CPF segue a mesma regra do `Customer` da aplicação. Clientes cadastrados com CNPJ não são atendidos por esta rota. O CPF nunca é registrado em log.

## Configuração

| Variável | Obrigatória | Conteúdo |
| --- | --- | --- |
| `DB_CONNECTION_STRING_PARAMETER` | Sim | **Nome** do parâmetro no SSM, e não a connection string. Na infraestrutura do projeto, `/oficina/db/connection-string`, publicado pelo SOAT-Oficina-Infra-DB |
| `JWT_SIGNING_KEY_PARAMETER` | Sim | **Nome** do parâmetro SecureString com a chave do JWT, `/oficina/jwt/signing-key`. A chave tem pelo menos 32 bytes em UTF-8 e precisa ser a mesma do `Jwt__SigningKey` da API |
| `JWT_ISSUER` | Não | Padrão `Oficina.Api` |
| `JWT_AUDIENCE` | Não | Padrão `Oficina.Administration` |
| `JWT_EXPIRATION_MINUTES` | Não | Padrão `120`, igual ao token de admin da API; inteiro maior ou igual a 1 |

A connection string é lida na primeira consulta e reaproveitada, com a conexão, enquanto o ambiente de execução existir. Se a senha do banco mudar, é preciso um novo ambiente, por exemplo com um novo deploy. A Lambda define os limites: 3 segundos para conectar, 3 segundos por comando e uma conexão por ambiente.

A chave do JWT é lida só quando um cliente ativo se autentica, e também fica guardada no ambiente de execução. Uma chave com menos de 32 bytes resulta em `500`, com o nome da variável no log. Configuração ausente ou inválida também responde `500`.

A function precisa de `ssm:GetParameter` nos dois parâmetros e de rota até o SSM e o banco. O código não fixa endpoint nem credenciais: o SDK usa a cadeia padrão e respeita `AWS_ENDPOINT_URL`, que o LocalStack injeta nas functions.

## Chave de assinatura do JWT

A chave pertence a este repositório, porque a Lambda é quem emite o token. A API só valida, com o mesmo valor no `Jwt__SigningKey`. O parâmetro `/oficina/jwt/signing-key` é criado uma única vez por ambiente, por script, e não pelo Terraform: assim a chave não fica gravada no state.

Windows:

```powershell
./scripts/ensure-signing-key.ps1 -CloudProvider localstack
```

```powershell
./scripts/ensure-signing-key.ps1 -CloudProvider aws
```

Linux ou macOS:

```sh
CLOUD_PROVIDER=localstack sh scripts/ensure-signing-key.sh
CLOUD_PROVIDER=aws sh scripts/ensure-signing-key.sh
```

- Se o parâmetro não existe, o script gera 48 bytes aleatórios e cria o SecureString.
- Se já existe e `JWT_SIGNING_KEY` não foi definida, não altera nada, para não invalidar tokens nem desalinhar a API. Só confere se tem pelo menos 32 bytes.
- Para adotar uma chave que a API já usa, defina `JWT_SIGNING_KEY` antes de rodar. Se o parâmetro já existe com esse valor, nada muda. Se existe com **outro** valor, o script falha sem alterar nada, porque a API responderia `401` aos tokens da Lambda.
- Para substituir mesmo assim, rode com `-Overwrite` (PowerShell) ou `JWT_SIGNING_KEY_OVERWRITE=true` (sh). Isso cria uma nova versão do parâmetro e invalida todos os tokens já emitidos. A Lambda só lê a nova chave num novo ambiente de execução, então publique uma nova versão dela.
- Nenhum valor é impresso, e a chave vai para a AWS CLI por arquivo temporário, não pela linha de comando.
- Usa as mesmas variáveis `CLOUD_PROVIDER`, `AWS_REGION` e `LOCALSTACK_ENDPOINT` do script de publicação. O nome do parâmetro pode ser trocado por `JWT_SIGNING_KEY_PARAMETER` (`-ParameterName` no PowerShell).

Para a API usar a mesma chave, o `get-signing-key` lê o parâmetro do mesmo provedor e preenche `Jwt__SigningKey`, a variável que o `k8s/scripts/create-secrets.ps1` da aplicação já aceita. O valor não é exibido. No modo `localstack`, ele usa o endpoint do LocalStack e as credenciais `test`, então nunca consulta a AWS real. No modo `aws`, recusa rodar se `AWS_ENDPOINT_URL` estiver definida.

Windows, na mesma sessão em que o `create-secrets.ps1` vai rodar:

```powershell
./scripts/get-signing-key.ps1 -CloudProvider localstack
```

```powershell
./scripts/get-signing-key.ps1 -CloudProvider aws
```

Linux ou macOS:

```sh
eval "$(CLOUD_PROVIDER=localstack sh scripts/get-signing-key.sh --export)"
eval "$(CLOUD_PROVIDER=aws sh scripts/get-signing-key.sh --export)"
```

Depois de trocar a chave, atualize o Secret da API com o `get-signing-key` e o `create-secrets.ps1`, e publique uma nova versão da Lambda.

## Build e testes

Com o SDK do .NET 10:

```powershell
dotnet build Oficina.Auth.slnx -c Release
dotnet test Oficina.Auth.slnx -c Release
```

Os testes de integração usam o Testcontainers, que sobe um PostgreSQL descartável. Por isso o Docker precisa estar em execução. Para rodar só os unitários, acrescente `--filter Category!=Integration`.

Sem o SDK, usando o Docker:

```powershell
docker compose --profile test run --rm --build tests
```

Esse comando monta o socket do Docker no container de testes, para o Testcontainers criar o banco.

## Imagem e publicação no ECR

O artefato de implantação é uma **imagem de container**, e não mais o zip previsto originalmente na LAMBDA-1. O motivo é seguir o enunciado e o padrão da aplicação da Oficina, que também é entregue como imagem a partir de um Dockerfile. A diferença é o registro: a aplicação usa o Docker Hub, e o Lambda só aceita imagens do ECR. A mesma imagem roda no emulador local, no LocalStack e na AWS, sem recompilar.

O destino é escolhido por `CLOUD_PROVIDER`, com os mesmos valores da variável `cloud_provider` do Terraform dos outros repositórios:

| | `localstack` (padrão) | `aws` (Learner Lab) |
| --- | --- | --- |
| Credenciais | `test`/`test`, definidas pelo script | Do Learner Lab, pelo ambiente |
| Endpoint | `LOCALSTACK_ENDPOINT` | O da AWS |
| Registro | O endereço devolvido pelo LocalStack | `<conta>.dkr.ecr.<região>.amazonaws.com` |

Pré-requisitos:

- Docker e AWS CLI v2.
- **LocalStack:** em execução com `LOCALSTACK_AUTH_TOKEN` de um plano que inclua ECR. A versão sem token não oferece esse serviço; nesse caso, use o RIE.
- **AWS:** Learner Lab iniciado, com `AWS_ACCESS_KEY_ID`, `AWS_SECRET_ACCESS_KEY` e `AWS_SESSION_TOKEN` exportadas.

Windows:

```powershell
./scripts/publish-image.ps1 -CloudProvider localstack
```

```powershell
./scripts/publish-image.ps1 -CloudProvider aws
```

Linux ou macOS:

```sh
CLOUD_PROVIDER=localstack sh scripts/publish-image.sh
CLOUD_PROVIDER=aws sh scripts/publish-image.sh
```

O script cria o repositório no ECR se ele não existir, envia a imagem e imprime a URI com o digest, que será usada no Terraform da function.

| Variável | Parâmetro no PowerShell | Padrão |
| --- | --- | --- |
| `CLOUD_PROVIDER` | `-CloudProvider` | `localstack` |
| `AWS_REGION` | `-AwsRegion` | `us-east-1` |
| `ECR_REPOSITORY` | `-EcrRepository` | `oficina-auth` |
| `IMAGE_TAG` | `-ImageTag` | Commit curto do Git, com `-dirty` se houver alterações não commitadas |
| `LOCALSTACK_ENDPOINT` | `-LocalstackEndpoint` | `http://localhost:4566` |

O build usa `--provenance=false` e `--sbom=false` porque o Lambda só aceita o manifesto de uma única imagem. Sem essas opções, o `buildx` publica um índice e a criação da function falha.

## Execução local com o RIE

A imagem `public.ecr.aws/lambda/dotnet:10` já inclui o RIE, que simula a API de invocação do Lambda. O perfil `rie` sobe também um PostgreSQL com clientes fictícios e um LocalStack só com o SSM. Não é preciso ter conta na AWS nem token do LocalStack.

Os dados desse ambiente ficam em `infra/local/`, que não é versionada. Copie o modelo na primeira execução e sempre que `infra/local.example/` mudar. Desde a LAMBDA-3, ele também publica a chave do JWT; com uma cópia anterior, o LocalStack do perfil não fica saudável. A cópia sobrescreve os dois arquivos:

```powershell
New-Item -ItemType Directory -Force infra/local | Out-Null; Copy-Item infra/local.example/seed.sql, infra/local.example/put_parameter.py infra/local -Force
```

No Linux ou macOS:

```sh
mkdir -p infra/local && cp infra/local.example/seed.sql infra/local.example/put_parameter.py infra/local/
```

```powershell
docker compose --profile rie up -d --build --wait
```

Invoque a function com o evento de exemplo:

```powershell
curl.exe -X POST http://localhost:9000/2015-03-31/functions/function/invocations -H "Content-Type: application/json" --data-binary "@events/auth-cpf.json"
```

No Linux ou macOS, use `curl` no lugar de `curl.exe`.

O RIE responde HTTP 200 à invocação. O status da function vem no campo `statusCode` do JSON retornado.

Troque o CPF em `events/auth-cpf.json` para testar os outros casos:

| CPF fictício | `statusCode` |
| --- | --- |
| `529.982.247-25` | 200 |
| `111.444.777-35` | 403 |
| `012.345.678-90` | 401 |
| `111.444.777-36` | 400 |

No caso 200, o cabeçalho e o payload do JWT são Base64URL e podem ser decodificados localmente. Não cole tokens de outros ambientes em sites externos. No ambiente local, a chave é a de `infra/local/put_parameter.py`; para a API local aceitar o token, use o mesmo valor no `Jwt__SigningKey` dela.

Para encerrar:

```powershell
docker compose --profile rie down
```

Para usar outra porta, copie `.env.example` para `.env` e altere `RIE_PORT`.

## Infraestrutura (Terraform)

O Terraform da function fica em `infra/terraform/`, para não se misturar com a solution .NET. Ele segue o padrão `cloud_provider` (ORG-3) do SOAT-Oficina-Infra-DB e do SOAT-Oficina-Infra-K8s: mesmos nomes de variáveis, backend parcial em `backend/`, tags `Project` e `Environment`, e o `.terraform.lock.hcl` versionado com hashes para Linux, Windows e macOS.

Por enquanto (LAMBDA-9) ele cria só a base: o provider por provedor, a leitura dos states da rede e do banco e a role da function. A function, o alias e a rota no API Gateway entram na [LAMBDA-4](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/4).

| `cloud_provider` | Credenciais | Endpoints | Role da function |
| --- | --- | --- | --- |
| `localstack` | `test`/`test` | `localstack_endpoint` para `apigatewayv2`, `ec2`, `ecr`, `iam`, `lambda`, `logs`, `s3`, `ssm` e `sts` | Criada pelo Terraform, com `AWSLambdaBasicExecutionRole`, `AWSLambdaVPCAccessExecutionRole` e `ssm:GetParameter` só nos dois parâmetros |
| `aws` | Learner Lab, das variáveis `AWS_ACCESS_KEY_ID`, `AWS_SECRET_ACCESS_KEY` e `AWS_SESSION_TOKEN` | Nenhum customizado | `LabRole`, porque o Learner Lab não permite criar roles |

A `new_relic_enabled` (padrão `false`) é a chave da extension do New Relic usada pela [LAMBDA-5](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/5). Desligada, o deploy no LocalStack não depende da license key.

O código é o mesmo nos dois provedores: a **mesma imagem** roda no LocalStack e na AWS sem recompilar. Não há endpoint fixo; o SDK usa a cadeia padrão de credenciais e o `AWS_ENDPOINT_URL` que o LocalStack injeta nas functions, o que foi validado nas issues 2 e 3.

### Ordem de aplicação

1. SOAT-Oficina-Infra-K8s: `bootstrap/` (bucket dos states) e depois a rede e o cluster.
2. SOAT-Oficina-Infra-DB: banco e parâmetro `/oficina/db/connection-string`.
3. `scripts/ensure-signing-key` deste repositório: parâmetro `/oficina/jwt/signing-key`.
4. Este Terraform.
5. Deploy da aplicação, com o mesmo `Jwt__SigningKey`.

### Contrato consumido

| State (key) | Outputs |
| --- | --- |
| `infra-k8s/terraform.tfstate` | `vpc_id`, `private_subnet_ids` |
| `infra-db/terraform.tfstate` | `db_client_security_group_id`, `db_connection_string_parameter_name`, `db_connection_string_parameter_arn` |

O ARN da chave do JWT é montado a partir de `jwt_signing_key_parameter_name`, conta e região, sem `data "aws_ssm_parameter"`, que gravaria a chave no state. O ID do API Gateway HTTP entra quando a INFRA-4 publicar o output no state da rede.

Os outputs deste state (`lambda_role_arn`, `private_subnet_ids`, `db_client_security_group_id`, os nomes e ARNs dos parâmetros e `new_relic_enabled`) são o que a LAMBDA-4 usa para criar a function.

### Como usar

Os comandos rodam dentro de `infra/terraform/`. Sem Terraform instalado, use o container `hashicorp/terraform:1.16.4` montando a pasta.

```bash
cp terraform.tfvars.example terraform.tfvars        # escolha um dos cenários

# LocalStack
terraform init -backend-config=backend/localstack.s3.tfbackend

# AWS Academy
cp backend/aws.s3.tfbackend.example backend/aws.s3.tfbackend   # informe o bucket
terraform init -backend-config=backend/aws.s3.tfbackend -reconfigure

terraform plan
terraform apply
terraform output
terraform destroy
```

O state fica na key `lambda-auth/terraform.tfstate`, com `use_lockfile = true`. `terraform.tfvars` e `backend/aws.s3.tfbackend` não são versionados.

### Teste local por provedor

**Sem nuvem nenhuma** (o mesmo que o CI roda): `terraform test` simula o provider e os states remotos e verifica os dois ramos. Com `aws`, nenhuma role é criada e a function usa a `LabRole`; com `localstack`, a role é criada com as policies e a leitura restrita aos dois parâmetros. Também confere que um provedor inválido é recusado.

```bash
terraform init -backend=false
terraform test
```

**LocalStack, sem a rede e o banco reais:** a fixture `tests/remote-state-fixture/` grava nas keys `infra-k8s` e `infra-db` só os outputs do contrato, com IDs fictícios. Não use num LocalStack com a rede ou o banco aplicados, porque ela sobrescreveria esses states.

```bash
aws --endpoint-url http://localhost:4566 s3 mb s3://oficina-tfstate-local   # se o bootstrap do Infra-K8s não rodou
cd tests/remote-state-fixture
TF_DATA_DIR=.terraform-network terraform init -backend-config=../../backend/localstack.s3.tfbackend -backend-config="key=infra-k8s/terraform.tfstate"
TF_DATA_DIR=.terraform-network terraform apply
TF_DATA_DIR=.terraform-db terraform init -backend-config=../../backend/localstack.s3.tfbackend -backend-config="key=infra-db/terraform.tfstate"
TF_DATA_DIR=.terraform-db terraform apply
cd ../..
terraform init -backend-config=backend/localstack.s3.tfbackend
terraform plan        # 4 a criar: a role, as duas policies gerenciadas e a policy do SSM
terraform apply
terraform destroy     # depois, o destroy da fixture com os mesmos TF_DATA_DIR
```

**AWS Academy:** com o Learner Lab iniciado, as credenciais exportadas e a rede e o banco aplicados, `terraform plan` com `cloud_provider = "aws"` não cria nenhum recurso (só consulta a `LabRole`) e mostra os outputs vindos dos states reais.

## Próximas issues

- [LAMBDA-4](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/4): Terraform da function e rota no API Gateway
- [LAMBDA-5](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/5): observabilidade da function
- [LAMBDA-6](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/6): CI/CD da function
- [LAMBDA-7](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/7): README completo do repositório
- [LAMBDA-8](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/8): notificações serverless (opcional)
