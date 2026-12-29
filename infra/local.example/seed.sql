-- Dados fictícios para testes e execução local. Reproduz a tabela criada pelas migrations da aplicação.
CREATE TABLE public."Customers" (
    "Id" uuid PRIMARY KEY,
    "Name" varchar(100) NOT NULL,
    "Email" varchar(100) NOT NULL,
    "TelephoneNumber" varchar(20) NOT NULL,
    "CreateDate" timestamp with time zone NOT NULL,
    "Document" varchar(20) NOT NULL,
    "IsActive" boolean NOT NULL
);
CREATE UNIQUE INDEX "IX_Customers_Document" ON public."Customers" ("Document");
INSERT INTO public."Customers" VALUES
('11111111-1111-1111-1111-111111111111', 'Cliente Ativo', 'ativo@example.test', '11999990000', now(), '52998224725', true),
('22222222-2222-2222-2222-222222222222', 'Cliente Inativo', 'inativo@example.test', '11999990001', now(), '11144477735', false);
