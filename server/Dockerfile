FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY . .
RUN dotnet restore src/SharpNote.Host/SharpNote.Host.csproj
RUN dotnet publish src/SharpNote.Host/SharpNote.Host.csproj -c Release -o /app/publish /p:UseAppHost=false
RUN dotnet tool install --tool-path /tmp/ef dotnet-ef --version 10.0.10 \
    && ConnectionStrings__SharpNote="Host=localhost;Port=5432;Database=design;Username=design;Password=design" \
       /tmp/ef/dotnet-ef migrations bundle --project src/SharpNote.Infrastructure --startup-project src/SharpNote.Host --configuration Release --self-contained -r linux-x64 -o /app/publish/efbundle -f

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "SharpNote.Host.dll"]
