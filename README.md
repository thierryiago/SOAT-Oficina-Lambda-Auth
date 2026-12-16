# SOAT-Oficina-Lambda-Auth

Function serverless que vai autenticar os clientes da oficina por CPF (Tech Challenge, Fase 3).

Este repositório contém, por enquanto, a **estrutura do projeto** (LAMBDA-1): a function responde a `POST /auth/cpf`, mas a autenticação ainda não foi implementada.

## Tecnologias

- .NET 10 sobre a imagem base `public.ecr.aws/lambda/dotnet:10` do AWS Lambda
- `Amazon.Lambda.APIGatewayEvents` (envelope de requisição e resposta HTTP)
- **Imagem de container** (`linux/amd64`) publicada no Amazon ECR
- xUnit
- Docker com o Runtime Interface Emulator (RIE), para execução local

## Estrutura

```text
src/Oficina.Auth.Lambda/     function (handler HTTP)
tests/Oficina.Auth.Tests/    testes unitários
events/auth-cpf.json         evento de exemplo para invocação local
scripts/                     publicação da imagem no ECR (PowerShell e sh)
Dockerfile                   estágios de build, teste, publicação e imagem do Lambda
compose.yml                  perfis `rie` e `test`
.github/workflows/ci.yml     build, testes e validação da imagem
```

Handler: `Oficina.Auth.Lambda::Oficina.Auth.Lambda.Function::FunctionHandler`

## Comportamento atual

| Requisição | HTTP | Corpo |
| --- | --- | --- |
| `POST /auth/cpf` | 501 | `{"message":"Autenticação ainda não implementada."}` |
| Outro método em `/auth/cpf` | 405, com `Allow: POST` | `{"message":"Método não permitido."}` |
| Outra rota | 404 | `{"message":"Rota não encontrada."}` |

As letras acentuadas podem aparecer como sequências `\uXXXX`, que são equivalentes em JSON.

O código da function não fixa nenhum endpoint da AWS nem lê variáveis de ambiente.

## Build e testes

Com o SDK do .NET 10:

```powershell
dotnet build Oficina.Auth.slnx -c Release
dotnet test Oficina.Auth.slnx -c Release
```

Sem o SDK, usando o Docker:

```powershell
docker compose --profile test run --rm --build tests
```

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

A imagem `public.ecr.aws/lambda/dotnet:10` já inclui o RIE, que simula a API de invocação do Lambda. Não é preciso ter conta na AWS.

```powershell
docker compose --profile rie up -d --build
```

Invoque a function com o evento de exemplo:

```powershell
curl.exe -X POST http://localhost:9000/2015-03-31/functions/function/invocations -H "Content-Type: application/json" --data-binary "@events/auth-cpf.json"
```

No Linux ou macOS, use `curl` no lugar de `curl.exe`.

O RIE responde HTTP 200 à invocação. O status da function vem no campo `statusCode` do JSON retornado, que hoje é `501`.

Para encerrar:

```powershell
docker compose --profile rie down
```

Para usar outra porta, copie `.env.example` para `.env` e altere `RIE_PORT`.

## Próximas issues

- [LAMBDA-2](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/2): validar o CPF e consultar o cliente na base
- [LAMBDA-3](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/3): gerar e devolver o JWT do cliente
- [LAMBDA-4](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/4): Terraform da function e rota no API Gateway
- [LAMBDA-5](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/5): observabilidade da function
- [LAMBDA-6](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/6): CI/CD da function
- [LAMBDA-7](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/7): README completo do repositório
- [LAMBDA-8](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/8): notificações serverless (opcional)
- [LAMBDA-9](https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth/issues/9): feature flag de provedor (LocalStack ou AWS)
