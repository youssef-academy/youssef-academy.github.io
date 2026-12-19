# واجهة API لأكاديمية التكنولوجي — .NET 10 + SQLite
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY backend/YoussefAcademy.Api/YoussefAcademy.Api.csproj backend/YoussefAcademy.Api/
RUN dotnet restore backend/YoussefAcademy.Api/YoussefAcademy.Api.csproj
COPY . .
RUN dotnet publish backend/YoussefAcademy.Api/YoussefAcademy.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://0.0.0.0:7860
ENV ASPNETCORE_ENVIRONMENT=Production
ENV ConnectionStrings__Default="Data Source=/data/academy.db"
RUN mkdir -p /data && chown -R 1000:1000 /data /app
USER 1000
EXPOSE 7860
ENTRYPOINT ["dotnet","YoussefAcademy.Api.dll"]
