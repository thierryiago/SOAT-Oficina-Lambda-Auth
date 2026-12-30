# Ambiente local (exemplo)

Arquivos usados pelo perfil `rie` do `compose.yml`: clientes fictícios no PostgreSQL e os parâmetros do SSM no LocalStack (connection string e chave do JWT). A senha e a chave `local-only` valem só para os containers locais.

A pasta `infra/local/` fica fora do Git (`.gitignore`), para que cada pessoa ajuste o próprio ambiente de testes. Copie este exemplo antes de subir o perfil `rie`, e de novo sempre que ele mudar. A cópia sobrescreve os arquivos de `infra/local/`:

```powershell
New-Item -ItemType Directory -Force infra/local | Out-Null; Copy-Item infra/local.example/seed.sql, infra/local.example/put_parameter.py infra/local -Force
```

```sh
mkdir -p infra/local && cp infra/local.example/seed.sql infra/local.example/put_parameter.py infra/local/
```
