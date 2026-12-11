# Etapa base com ASP.NET 8.0
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
RUN apt-get update && apt-get install -y --no-install-recommends ffmpeg && rm -rf /var/lib/apt/lists/*
WORKDIR /app
EXPOSE 80

# Etapa de build com SDK 8.0
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY . .
# So linux-x64: sem o RID a publicacao leva as bibliotecas nativas (e simbolos) de Windows, macOS e ARM, uns 470 MB.
RUN dotnet restore APIBack.csproj -r linux-x64
RUN dotnet publish APIBack.csproj -c Release -r linux-x64 --self-contained false -o /app/publish --no-restore

# Etapa final
FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "APIBack.dll"]
