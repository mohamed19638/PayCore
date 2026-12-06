FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /source

COPY PayCore.sln global.json Directory.Build.props ./
COPY src/PayCore.Domain/PayCore.Domain.csproj src/PayCore.Domain/
COPY src/PayCore.Application/PayCore.Application.csproj src/PayCore.Application/
COPY src/PayCore.Infrastructure/PayCore.Infrastructure.csproj src/PayCore.Infrastructure/
COPY src/PayCore.Api/PayCore.Api.csproj src/PayCore.Api/
RUN dotnet restore src/PayCore.Api/PayCore.Api.csproj

COPY src/ src/
RUN dotnet publish src/PayCore.Api/PayCore.Api.csproj --configuration Release --output /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "PayCore.Api.dll"]
