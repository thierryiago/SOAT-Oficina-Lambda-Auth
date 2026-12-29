"""Hook do LocalStack: publica a connection string no SSM, como faz o SOAT-Oficina-Infra-DB."""
import boto3

ssm = boto3.client(
    "ssm",
    endpoint_url="http://localhost:4566",
    region_name="us-east-1",
    aws_access_key_id="test",
    aws_secret_access_key="test",
)
ssm.put_parameter(
    Name="/oficina/db/connection-string",
    Type="SecureString",
    Overwrite=True,
    Value="Host=postgres;Port=5432;Database=oficina;Username=oficina;Password=local-only",
)
