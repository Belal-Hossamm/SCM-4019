FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props assignment-config.json ./
COPY Contracts/ Contracts/
COPY Credits/ Credits/
RUN dotnet restore Credits --locked-mode && dotnet publish Credits -c Release --no-restore -o /out
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
ENV BIND=http://0.0.0.0:5419
USER $APP_UID
ENTRYPOINT ["dotnet","Credits.dll"]
