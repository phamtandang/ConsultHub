FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ConsultHub.sln ./
COPY src/ConsultHub/ConsultHub.csproj src/ConsultHub/
COPY tests/ConsultHub.Tests/ConsultHub.Tests.csproj tests/ConsultHub.Tests/
RUN dotnet restore src/ConsultHub/ConsultHub.csproj

COPY src/ src/
RUN dotnet publish src/ConsultHub/ConsultHub.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Development
EXPOSE 8080

COPY --from=build /app/publish .
RUN mkdir -p /app/Data

ENTRYPOINT ["dotnet", "ConsultHub.dll"]
