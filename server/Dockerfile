FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

RUN dotnet tool install --tool-path /tmp/ef dotnet-ef --version 10.0.10

COPY src/SharpNote.Domain/SharpNote.Domain.csproj src/SharpNote.Domain/
COPY src/SharpNote.Application/SharpNote.Application.csproj src/SharpNote.Application/
COPY src/SharpNote.Infrastructure/SharpNote.Infrastructure.csproj src/SharpNote.Infrastructure/
COPY src/SharpNote.Host/SharpNote.Host.csproj src/SharpNote.Host/
RUN dotnet restore src/SharpNote.Host/SharpNote.Host.csproj

COPY src/ src/
RUN dotnet publish src/SharpNote.Host/SharpNote.Host.csproj -c Release --no-restore -o /app/publish /p:UseAppHost=false
RUN ConnectionStrings__SharpNote="Host=localhost;Port=5432;Database=design;Username=design;Password=design" \
    Media__Endpoint="https://design.r2.cloudflarestorage.com" \
    Media__Bucket="design" \
    Media__AccessKeyId="design" \
    Media__SecretAccessKey="design" \
    /tmp/ef/dotnet-ef migrations bundle \
      --project src/SharpNote.Infrastructure \
      --startup-project src/SharpNote.Host \
      --configuration Release \
      --no-build \
      -o /app/publish/efbundle -f

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "SharpNote.Host.dll"]
