# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG GITHUB_ACTOR=github-actions
WORKDIR /src
COPY NuGet.Config Directory.Build.targets ./
COPY src/ src/
RUN --mount=type=secret,id=github_token,required=true \
    export NuGetPackageSourceCredentials_github="Username=${GITHUB_ACTOR};Password=$(cat /run/secrets/github_token);ValidAuthenticationTypes=Basic" && \
    dotnet restore src/Galago.Courier.Workers/Galago.Courier.Workers.csproj --configfile NuGet.Config
RUN dotnet publish src/Galago.Courier.Workers/Galago.Courier.Workers.csproj -c Release --no-restore -o /app/publish /p:UseAppHost=false
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
RUN apt-get update && apt-get install -y --no-install-recommends libreoffice-writer fonts-crosextra-carlito fonts-liberation && rm -rf /var/lib/apt/lists/*
ENV TZ=America/Costa_Rica
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet","Galago.Courier.Workers.dll"]
