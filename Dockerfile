# Preenchidos no build (--build-arg); alimentam as labels OCI.
ARG VERSION=dev
ARG VCS_REF=unknown

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY global.json Directory.Build.props Oficina.Auth.slnx ./
COPY src/ src/
COPY tests/ tests/
COPY infra/local/seed.sql infra/local/
RUN dotnet restore Oficina.Auth.slnx

FROM build AS test
ENTRYPOINT ["dotnet", "test", "Oficina.Auth.slnx", "--no-restore", "-c", "Release"]

FROM build AS publish
RUN dotnet publish src/Oficina.Auth.Lambda -c Release -r linux-x64 --self-contained false -o /publish

# Imagem implantada no Lambda. A base da AWS já inclui o Runtime Interface Emulator (RIE),
# então a mesma imagem roda localmente.
FROM public.ecr.aws/lambda/dotnet:10 AS runtime
ARG VERSION
ARG VCS_REF
LABEL org.opencontainers.image.title="oficina-auth" \
      org.opencontainers.image.source="https://github.com/thierryiago/SOAT-Oficina-Lambda-Auth" \
      org.opencontainers.image.version="${VERSION}" \
      org.opencontainers.image.revision="${VCS_REF}"
COPY --from=publish /publish/ ${LAMBDA_TASK_ROOT}/
CMD ["Oficina.Auth.Lambda::Oficina.Auth.Lambda.Function::FunctionHandler"]
