"""Hook do LocalStack: publica os parâmetros do SSM, como fará a infraestrutura do projeto."""
import boto3

ssm = boto3.client(
    "ssm",
    endpoint_url="http://localhost:4566",
    region_name="us-east-1",
    aws_access_key_id="test",
    aws_secret_access_key="test",
)
parameters = {
    "/oficina/db/connection-string": "Host=postgres;Port=5432;Database=oficina;Username=oficina;Password=local-only",
    # Chave fictícia, só para o ambiente local. Para a API aceitar o token, use o mesmo valor no Jwt__SigningKey dela.
    "/oficina/jwt/signing-key": "chave-local-only-do-jwt-com-mais-de-32-bytes",
}
for name, value in parameters.items():
    ssm.put_parameter(Name=name, Type="SecureString", Overwrite=True, Value=value)
