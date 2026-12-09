# Build stage
FROM mcr.microsoft.com/dotnet/sdk:5.0 AS build
WORKDIR /src

COPY TabibConnect.Api.csproj ./
RUN dotnet restore TabibConnect.Api.csproj

COPY . ./
RUN dotnet publish TabibConnect.Api.csproj -c Release -o /app/publish --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:5.0 AS runtime
WORKDIR /app

EXPOSE 5190
ENV ASPNETCORE_URLS=http://0.0.0.0:5190

COPY --from=build /app/publish ./
ENTRYPOINT ["dotnet", "TabibConnect.Api.dll"]
