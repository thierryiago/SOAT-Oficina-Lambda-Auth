# SOAT-Oficina-Lambda-Auth

Function serverless que identifica os clientes da oficina por CPF (Tech Challenge, Fase 3).

Hoje ela valida o CPF e consulta o cliente no banco da aplicação. O token JWT entra na LAMBDA-3; até lá, o sucesso devolve só o identificador do cliente.

## Tecnologias

- .NET 10 sobre a imagem base `public.ecr.aws/lambda/dotnet:10` do AWS Lambda
- `Amazon.Lambda.APIGatewayEvents` (envelope de requisição e resposta HTTP)
- **Imagem de container** (`linux/amd64`) publicada no Amazon ECR
- Npgsql, para consultar o PostgreSQL da aplicação
- AWS SDK, para ler a connection string no SSM Parameter Store
- xUnit e Testcontainers
- Docker com o Runtime Interface Emulator (RIE), para execução local

## Estrutura

```text
src/Oficina.Auth.Lambda/          handler HTTP e composição das dependências
src/Oficina.Auth.Infrastructure/  PostgreSQL e SSM
src/Oficina.Auth.Application/     caso de uso e contrato do repositório
src/Oficina.Auth.Domain/          validação do CPF
tests/Oficina.Auth.Tests/         testes unitários e de integração
infra/local.example/              modelo do ambiente local (copiado para infra/local/, fora do Git)
events/auth-cpf.json              evento de exemplo para invocação local
scripts/                          publicação da imagem no ECR (PowerShell e sh)
Dockerfile                        estágios de build, teste, publicação e imagem do Lambda
compose.yml                       perfis `rie` e `test`
.github/workflows/ci.yml          build, testes e validação da imagem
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
| 200 | Cliente ativo | `{"customerId":"<uuid>"}` (provisório, até a LAMBDA-3) |
| 400 | CPF inválido | `{"message":"CPF inválido."}` |
| 400 | Corpo ausente, malformado ou acima de 4096 caracteres | `{"message":"Requisição inválida."}` |
| 401 | Cliente não encontrado | `{"message":"Não foi possível autenticar."}` |
| 403 | Cliente inativo | `{"message":"Acesso não permitido."}` |
| 404 | Outra rota | `{"message":"Rota não encontrada."}` |
| 405 | Outro método, com `Allow: POST` | `{"message":"Método não permitido."}` |
| 500 | Configuração ausente ou erro inesperado | `{"message":"Erro interno."}` |
| 503 | Banco ou SSM indisponível, ou tempo esgotado | `{"message":"Serviço temporariamente indisponível."}` |

As letras acentuadas podem aparecer como sequências `\uXXXX`, que são equivalentes em JSON.

A validação do CPF segue a mesma regra do `Customer` da aplicação. Clientes cadastrados com CNPJ não são atendidos por esta rota. O CPF nunca é registrado em log.

## Configuração

| Variável | Conteúdo |
| --- | --- |
| `DB_CONNECTION_STRING_PARAMETER` | **Nome** do parâmetro no SSM, e não a connection string. Na infraestrutura do projeto, `/oficina/db/connection-string`, publicado pelo SOAT-Oficina-Infra-DB |

A connection string é lida na primeira consulta e reaproveitada, com a conexão, enquanto o ambiente de execução existir. Se a senha do banco mudar, é preciso um novo ambiente, por exemplo com um novo deploy. A Lambda define os limites: 3 segundos para conectar, 3 segundos por comando e uma conexão por ambiente.

A function precisa de `ssm:GetParameter` no parâmetro e de rota até o SSM e o banco. O código não fixa endpoint nem credenciais: o SDK usa a cadeia padrão e respeita `AWS_ENDPOINT_URL`, que o LocalStack injeta nas functions.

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

Os dados desse ambiente ficam em `infra/local/`, que não é versionada. Na primeira execução, copie o modelo (no Linux ou macOS, `cp -r infra/local.example infra/local`):

```powershell
Copy-Item -Recurse infra/local.example infra/local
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

Para encerrar:

```powershell
docker compose --profile rie down
```

Para usar outra porta, copie `.env.example` para `.env` e altere `RIE_PORT`.

## Próximas issues

- [LAMBDA-3](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/3): gerar e devolver o JWT do cliente
- [LAMBDA-4](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/4): Terraform da function e rota no API Gateway
- [LAMBDA-5](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/5): observabilidade da function
- [LAMBDA-6](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/6): CI/CD da function
- [LAMBDA-7](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/7): README completo do repositório
- [LAMBDA-8](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/8): notificações serverless (opcional)
- [LAMBDA-9](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/9): feature flag de provedor (LocalStack ou AWS)
