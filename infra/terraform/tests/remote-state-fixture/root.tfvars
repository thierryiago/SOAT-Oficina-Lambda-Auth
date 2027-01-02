# Aponta a raiz para o state da fixture, no lugar dos states reais do SOAT-Oficina-Infra-K8s e do SOAT-Oficina-Infra-DB.
# terraform plan -var-file=tests/remote-state-fixture/root.tfvars
network_state_key = "fixture/remote-state/terraform.tfstate"
db_state_key      = "fixture/remote-state/terraform.tfstate"
