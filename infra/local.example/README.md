# Ambiente local (exemplo)

Arquivos usados pelo perfil `rie` do `compose.yml`: clientes fictícios no PostgreSQL e o parâmetro do SSM no LocalStack. A senha `local-only` vale só para o container local.

A pasta `infra/local/` fica fora do Git (`.gitignore`), para que cada pessoa ajuste o próprio ambiente de testes. Copie este exemplo antes de subir o perfil `rie`:

```powershell
Copy-Item -Recurse infra/local.example infra/local
```

```sh
cp -r infra/local.example infra/local
```
