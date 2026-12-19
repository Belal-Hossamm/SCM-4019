FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props assignment-config.json ./
COPY Contracts/ Contracts/
COPY Rentals/ Rentals/
RUN dotnet restore Rentals --locked-mode && dotnet publish Rentals -c Release --no-restore -o /out
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
ENV BIND=http://0.0.0.0:5019
USER $APP_UID
ENTRYPOINT ["dotnet","Rentals.dll"]
