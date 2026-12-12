FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["PantryPal/PantryPal.csproj", "PantryPal/"]
RUN dotnet restore "PantryPal/PantryPal.csproj"

COPY PantryPal/ PantryPal/
WORKDIR /src/PantryPal
RUN dotnet publish "PantryPal.csproj" -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
EXPOSE 8080

COPY --from=build /app/publish .

# Render supplies PORT at runtime; default to 8080 for local Docker runs.
ENTRYPOINT ["sh", "-c", "dotnet PantryPal.dll --urls http://0.0.0.0:${PORT:-8080}"]
