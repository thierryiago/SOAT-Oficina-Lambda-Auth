# Ambiente local (exemplo)

Arquivos usados pelo perfil `rie` do `compose.yml`: clientes fictícios no PostgreSQL e os parâmetros do SSM no LocalStack (connection string e chave do JWT). A senha e a chave `local-only` valem só para os containers locais.

A pasta `infra/local/` fica fora do Git (`.gitignore`), para que cada pessoa ajuste o próprio ambiente de testes. Copie este exemplo antes de subir o perfil `rie`:

```powershell
Copy-Item -Recurse infra/local.example infra/local
```

```sh
cp -r infra/local.example infra/local
```
